using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace rans0m
{
    public class Global
    {
        public static Overlay? overlayWindow;
        public static bool SpawnOnStart;
        public static bool ConfigOnStart;

        // Titles used by the pop up windows
        public static readonly List<string> tauntTitles = new() {
            "RANS0M",
            "MOSNAR",
            "RANSOM",
            "M0NARS",
            "YOU ARE AN IDIOT",
            "Untitled",
            "Untitled (3)",
            "I FOUND YOU",
            "RANSOM.exe",
            "RAANNNSSSSOOOOOMMMMMM",
            "times up",
            "GIVE MONEY",
            "ERROR",
            "DHAUFGH",
            "_________",
            "IMG.JPG"
        };

        // Images used by the pop up windows
        private static List<Bitmap>? _tauntImages;
        public static List<Bitmap> tauntImages => _tauntImages ??= new()
        {
            LoadBitmap("Taunts/glitch1.jpg"),
            LoadBitmap("Taunts/glitch2.jpeg"),
            LoadBitmap("Taunts/glitch3.jpg"),
            LoadBitmap("Taunts/glitch4.jpg"),
            LoadBitmap("Taunts/glitch5.jpg"),
            LoadBitmap("Taunts/idiot.png"),
            LoadBitmap("Taunts/tauntface.png"),
            LoadBitmap("Taunts/tauntflower.png"),
        };

        // Infected cursor for our own windows (works on every desktop, unlike the system-wide one)
        private static Avalonia.Input.Cursor? _infectedCursor;
        private static bool _cursorTried;
        public static Avalonia.Input.Cursor? InfectedCursor
        {
            get
            {
                if (_cursorTried) return _infectedCursor;
                _cursorTried = true;
                try
                {
                    using SkiaSharp.SKBitmap? src = IconImage.DecodeLargest(GetBytesFromResource("infectedcursor.cur"));
                    if (src == null) return null;
                    using SkiaSharp.SKBitmap small = IconImage.Resize(src, 32);
                    using SkiaSharp.SKData png = small.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                    using MemoryStream ms = new MemoryStream(png.ToArray());
                    _infectedCursor = new Avalonia.Input.Cursor(new Bitmap(ms), new PixelPoint(0, 0));
                }
                catch { }
                return _infectedCursor;
            }
        }

        // ----------------- GLOBAL VARIABLES -----------------

        public static int ransomLeft = 0; // Cash to pay
        public static int ransomTimeLeft = 0; // 3rd phase countdown
        public static volatile bool underRansom = false;
        public static Action? RansomPayed;
        public static List<string> usedCoins = new(); // this is to avoid people from copy pasting coins, not that secure tho

        public static bool crucifixUsed = false;
        public static bool canAttack = true;

        public static Random rng = new Random();

        // ---------------------- SCREEN / DIP HELPERS ----------------------
        // Avalonia positions windows in physical pixels but sizes them in DIPs; everything here works in
        // DIPs relative to the overlay's screen, like the WPF version.

        private static Screen? OverlayScreen =>
            overlayWindow?.Screens.ScreenFromWindow(overlayWindow) ?? overlayWindow?.Screens.Primary;

        public static double Scaling => OverlayScreen?.Scaling ?? 1.0;
        private static PixelPoint Origin => OverlayScreen?.Bounds.Position ?? new PixelPoint(0, 0);

        /// <summary>
        /// Size of the overlay in DIPs. Falls back to the screen size if the overlay isn't laid out yet.
        /// </summary>
        public static (double Width, double Height) OverlaySizeDips()
        {
            Overlay? o = overlayWindow;
            if (o != null && o.Bounds.Width > 0 && o.Bounds.Height > 0)
                return (o.Bounds.Width, o.Bounds.Height);

            Screen? s = OverlayScreen;
            if (s != null) return (s.Bounds.Width / s.Scaling, s.Bounds.Height / s.Scaling);
            return (1920, 1080);
        }

        public static void SetWindowPos(Window w, double left, double top)
        {
            double scale = Scaling;
            PixelPoint o = Origin;
            w.Position = new PixelPoint(o.X + (int)Math.Round(left * scale), o.Y + (int)Math.Round(top * scale));
        }

        public static (double Left, double Top) GetWindowPos(Window w)
        {
            double scale = Scaling;
            PixelPoint o = Origin;
            return ((w.Position.X - o.X) / scale, (w.Position.Y - o.Y) / scale);
        }

        private static double ElementWidth(Control e) => e.Bounds.Width > 0 ? e.Bounds.Width : (double.IsNaN(e.Width) ? 0 : e.Width);
        private static double ElementHeight(Control e) => e.Bounds.Height > 0 ? e.Bounds.Height : (double.IsNaN(e.Height) ? 0 : e.Height);

        // ---------------------- PUBLIC METHODS ----------------------

        public static double Lerp(double a, double b, double t)
        {
            return a + (b - a) * t;
        }

        private static Uri AssetUri(string path) => new Uri($"avares://rans0m/Assets/{path}");

        public static Bitmap LoadBitmap(string path)
        {
            using Stream s = AssetLoader.Open(AssetUri(path));
            return new Bitmap(s);
        }

        static public byte[] GetBytesFromResource(string path)
        {
            using Stream s = AssetLoader.Open(AssetUri(path));
            using MemoryStream ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }

        static public Thickness CombineThickness(Thickness a, Thickness b)
        {
            return new Thickness(a.Left + b.Left, a.Top + b.Top, a.Right + b.Right, a.Bottom + b.Bottom);
        }

        /// <summary>
        /// Randomly positions a window within the overlay's DIP bounds.
        /// </summary>
        public static void RandomPosWindow(Window window)
        {
            var (w, h) = OverlaySizeDips();

            int maxX = (int)Math.Max(0, w - window.Width);
            int maxY = (int)Math.Max(0, h - window.Height);

            SetWindowPos(window, rng.Next(0, Math.Max(1, maxX)), rng.Next(0, Math.Max(1, maxY)));
        }

        /// <summary>
        /// Randomly positions a control within the overlay's DIP bounds.
        /// </summary>
        public static void RandomPosControl(Control element)
        {
            var (w, h) = OverlaySizeDips();

            int maxX = (int)Math.Max(0, w - ElementWidth(element));
            int maxY = (int)Math.Max(0, h - ElementHeight(element));

            int x = rng.Next(0, Math.Max(1, maxX));
            int y = rng.Next(0, Math.Max(1, maxY));

            element.HorizontalAlignment = HorizontalAlignment.Left;
            element.VerticalAlignment = VerticalAlignment.Top;
            element.Margin = new Thickness(x, y, 0, 0);
        }

        /// <summary>
        /// Centers a control within the overlay's DIP bounds.
        /// </summary>
        public static void CenterControl(Control element)
        {
            var (w, h) = OverlaySizeDips();

            double x = (w - ElementWidth(element)) / 2;
            double y = (h - ElementHeight(element)) / 2;

            element.HorizontalAlignment = HorizontalAlignment.Left;
            element.VerticalAlignment = VerticalAlignment.Top;
            element.Margin = new Thickness(x, y, 0, 0);
        }

        /// <summary>
        /// Centers a window within the overlay's DIP bounds.
        /// </summary>
        public static void CenterWindow(Window window)
        {
            var (w, h) = OverlaySizeDips();
            SetWindowPos(window, (w - window.Width) / 2, (h - window.Height) / 2);
        }

        /// <summary>
        /// Cool glitch idle animation, used for the ransom pop ups
        /// </summary>
        public static async void GlitchIdle(Window control, bool divideAndTaunt = false)
        {
            (double x, double y) = GetWindowPos(control);
            bool closed = false;
            control.Closed += (_, _) => closed = true;

            while (true)
            {
                await Task.Delay(200);
                if (closed) break;
                try
                {
                    if (!Global.underRansom)
                    {
                        control.Close();
                        break;
                    }

                    if (divideAndTaunt && Global.rng.Next(1, 100) <= 2)
                    {
                        var (w, h) = OverlaySizeDips();
                        x = Global.rng.Next(0, (int)Math.Max(1, w - control.Width));
                        y = Global.rng.Next(0, (int)Math.Max(1, h - control.Height));
                        new TauntWindow().Show();
                    }

                    SetWindowPos(control, x + Global.rng.Next(-5, 5), y + Global.rng.Next(-5, 5));
                }
                catch
                {
                    break;
                }
            }
        }

        /// <summary>
        /// Platform window handle (an X11 window id on Linux)
        /// </summary>
        public static IntPtr NativeHandle(TopLevel window) => window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

        public static void Ui(Action a) => Dispatcher.UIThread.Post(a);
    }
}
