using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SkiaSharp;

namespace rans0m
{
    /// <summary>
    /// Animated GIF control (replaces XamlAnimatedGif). Frames are decoded one at a time on a background
    /// thread with Skia, so big GIFs (repent.gif is 343 frames of 1000x1000) don't need gigabytes of RAM.
    /// Decoding pauses while the control is hidden or fully transparent.
    /// </summary>
    public class GifImage : Control
    {
        public static readonly StyledProperty<string?> SourceProperty =
            AvaloniaProperty.Register<GifImage, string?>(nameof(Source));
        public static readonly StyledProperty<Stretch> StretchProperty =
            AvaloniaProperty.Register<GifImage, Stretch>(nameof(Stretch), Stretch.Uniform);
        public static readonly StyledProperty<int> RepeatCountProperty =
            AvaloniaProperty.Register<GifImage, int>(nameof(RepeatCount), 0);

        /// <summary>Asset path inside Assets/, e.g. "static.gif"</summary>
        public string? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
        public Stretch Stretch { get => GetValue(StretchProperty); set => SetValue(StretchProperty, value); }
        /// <summary>0 = loop forever</summary>
        public int RepeatCount { get => GetValue(RepeatCountProperty); set => SetValue(RepeatCountProperty, value); }

        public event EventHandler? AnimationCompleted;

        private SKCodec? _codec;
        private SKCodecFrameInfo[] _frames = Array.Empty<SKCodecFrameInfo>();
        private SKBitmap? _canvas;      // decode target, holds the last decoded frame
        private int _canvasFrame = -1;
        private WriteableBitmap? _shown;
        private readonly object _lock = new();
        private CancellationTokenSource? _cts;
        private volatile bool _active;
        private Size _pixelSize;

        static GifImage()
        {
            AffectsRender<GifImage>(SourceProperty, StretchProperty);
            AffectsMeasure<GifImage>(SourceProperty, StretchProperty);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == SourceProperty) Load(Source);
            if (change.Property == OpacityProperty || change.Property == IsVisibleProperty) UpdateActive();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            UpdateActive();
            if (_cts == null && _codec != null) StartLoop();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            _cts?.Cancel();
            _cts = null;
        }

        private void UpdateActive() => _active = Opacity > 0 && IsVisible;

        /// <summary>
        /// Restarts the animation from the first frame
        /// </summary>
        public void Restart()
        {
            if (_codec == null) return;
            _cts?.Cancel();
            lock (_lock) _canvasFrame = -1;
            StartLoop();
        }

        private void Load(string? source)
        {
            _cts?.Cancel();
            _cts = null;
            lock (_lock)
            {
                _codec?.Dispose();
                _codec = null;
                _canvas?.Dispose();
                _canvas = null;
                _canvasFrame = -1;
                if (string.IsNullOrEmpty(source)) return;

                try
                {
                    SKData data = SKData.CreateCopy(Global.GetBytesFromResource(source));
                    _codec = SKCodec.Create(data);
                    if (_codec == null) return;
                    _frames = _codec.FrameInfo;
                    if (_frames.Length == 0) _frames = new[] { new SKCodecFrameInfo { Duration = 100, RequiredFrame = -1 } };
                    SKImageInfo info = new SKImageInfo(_codec.Info.Width, _codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                    _canvas = new SKBitmap(info);
                    _pixelSize = new Size(info.Width, info.Height);
                    _shown = new WriteableBitmap(new PixelSize(info.Width, info.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"rans0m: couldn't load {source}: {e.Message}");
                    _codec = null;
                }
            }
            InvalidateMeasure();
            if (VisualRoot != null && _codec != null) StartLoop();
        }

        private void StartLoop()
        {
            CancellationTokenSource cts = new CancellationTokenSource();
            _cts = cts;
            int repeat = RepeatCount;
            Task.Run(() => Loop(cts.Token, repeat));
        }

        private async Task Loop(CancellationToken token, int repeat)
        {
            int loops = 0;
            bool decodedFirst = false;
            while (!token.IsCancellationRequested)
            {
                for (int i = 0; i < _frames.Length && !token.IsCancellationRequested; i++)
                {
                    // Don't burn CPU while invisible (but always decode frame 0 so something's ready to show)
                    while (!_active && decodedFirst && !token.IsCancellationRequested)
                        await Task.Delay(50).ConfigureAwait(false);

                    long start = Environment.TickCount64;
                    if (!DecodeFrame(i)) return;
                    decodedFirst = true;
                    Dispatcher.UIThread.Post(Present);

                    int duration = _frames[i].Duration;
                    if (duration <= 10) duration = 100; // Same as browsers
                    int wait = duration - (int)(Environment.TickCount64 - start);
                    try { await Task.Delay(Math.Max(1, wait), token).ConfigureAwait(false); }
                    catch { return; }
                }

                loops++;
                if (_frames.Length <= 1 || (repeat > 0 && loops >= repeat))
                {
                    Dispatcher.UIThread.Post(() => AnimationCompleted?.Invoke(this, EventArgs.Empty));
                    return;
                }
            }
        }

        private bool DecodeFrame(int index)
        {
            lock (_lock)
            {
                if (_codec == null || _canvas == null) return false;
                try { DecodeInto(index, 0); return true; }
                catch { return false; }
            }
        }

        private void DecodeInto(int index, int depth)
        {
            int required = _frames[index].RequiredFrame;
            if (required >= 0 && required != _canvasFrame && depth < 64)
                DecodeInto(required, depth + 1);

            if (required < 0) _canvas!.Erase(SKColors.Transparent);
            SKCodecOptions options = new SKCodecOptions(index, required < 0 ? -1 : required);
            _codec!.GetPixels(_canvas!.Info, _canvas.GetPixels(), _canvas.RowBytes, options);
            _canvasFrame = index;
        }

        private unsafe void Present()
        {
            lock (_lock)
            {
                if (_canvas == null || _shown == null) return;
                using ILockedFramebuffer fb = _shown.Lock();
                int rows = Math.Min(fb.Size.Height, _canvas.Height);
                int bytes = Math.Min(fb.RowBytes, _canvas.RowBytes);
                byte* src = (byte*)_canvas.GetPixels();
                byte* dst = (byte*)fb.Address;
                for (int y = 0; y < rows; y++)
                    Buffer.MemoryCopy(src + y * _canvas.RowBytes, dst + y * fb.RowBytes, bytes, bytes);
            }
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (_pixelSize.Width <= 0) return new Size();
            return Stretch.CalculateSize(availableSize, _pixelSize);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_pixelSize.Width <= 0) return finalSize;
            return Stretch.CalculateSize(finalSize, _pixelSize);
        }

        public override void Render(DrawingContext context)
        {
            if (_shown == null || _pixelSize.Width <= 0) return;
            Rect viewPort = new Rect(Bounds.Size);
            Vector scale = Stretch.CalculateScaling(Bounds.Size, _pixelSize);
            Size scaledSize = _pixelSize * scale;
            Rect destRect = viewPort.CenterRect(new Rect(scaledSize)).Intersect(viewPort);
            Rect sourceRect = new Rect(_pixelSize).CenterRect(new Rect(destRect.Size / scale));
            context.DrawImage(_shown, sourceRect, destRect);
        }
    }
}
