using Avalonia.Controls;
using Avalonia.Media;

namespace rans0m
{
    public class CrucifixWindow : Window
    {
        private SoundHandle? _sound;
        private bool _closed;

        public CrucifixWindow(double left, double top)
        {
            Title = "RANS0M";
            Width = 560;
            Height = 400;
            Ui.PopupWindow(this);
            Background = Brushes.Transparent;
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };

            GifImage repent = new GifImage { Source = "repent.gif", Stretch = Stretch.Uniform, RepeatCount = 1 };
            repent.AnimationCompleted += (_, _) => Finish();
            Content = repent;

            Global.SetWindowPos(this, left, top);
            Closed += (_, _) => _closed = true;
            Opened += Window_Loaded;
        }

        private void Window_Loaded(object? sender, EventArgs e)
        {
            Global.RansomPayed?.Invoke();

            _sound = SoundHandle.Create("Sounds/crucifix.wav");
            _sound.Play();

            _ = CloseAfterFallbackDelayAsync();
        }

        private async Task CloseAfterFallbackDelayAsync()
        {
            await Task.Delay(15000);
            Finish();
        }

        private void Finish()
        {
            if (_closed) return;
            _sound?.Stop();
            Close();
        }
    }
}
