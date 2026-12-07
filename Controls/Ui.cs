using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace rans0m
{
    /// <summary>
    /// Small helpers to build the (originally XAML) layouts in code
    /// </summary>
    public static class Ui
    {
        public static readonly FontFamily Mono = new FontFamily("Consolas, DejaVu Sans Mono, Liberation Mono, Noto Sans Mono, monospace");
        public static readonly FontFamily Fancy = new FontFamily("Nyala, URW Chancery L, Z003, Liberation Serif, serif");

        public static IBrush Hex(string hex) => new SolidColorBrush(Color.Parse(hex));

        /// <summary>
        /// Absolute placement inside a Grid (WPF designer style: Left/Top alignment + margin)
        /// </summary>
        public static T Place<T>(T c, double x, double y, double w = double.NaN, double h = double.NaN) where T : Control
        {
            c.HorizontalAlignment = HorizontalAlignment.Left;
            c.VerticalAlignment = VerticalAlignment.Top;
            c.Margin = new Thickness(x, y, 0, 0);
            if (!double.IsNaN(w)) c.Width = w;
            if (!double.IsNaN(h)) c.Height = h;
            return c;
        }

        public static Image Img(string asset) => new Image { Source = Global.LoadBitmap(asset), Stretch = Stretch.Uniform };

        public static LinearGradientBrush Vertical(params (string Color, double Offset)[] stops)
        {
            LinearGradientBrush b = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            };
            foreach (var (color, offset) in stops) b.GradientStops.Add(new GradientStop(Color.Parse(color), offset));
            return b;
        }

        /// <summary>
        /// Windows-style title bar with the window's title and no buttons (the WPF version removed the
        /// system menu so the pop ups can't be closed). Dragging it moves the window.
        /// </summary>
        public static Control WithTitleBar(Window w, Control content)
        {
            TextBlock title = new TextBlock
            {
                Text = w.Title,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0),
                FontSize = 12,
                Foreground = Brushes.Black,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            w.PropertyChanged += (_, e) => { if (e.Property == Window.TitleProperty) title.Text = w.Title; };

            Border bar = new Border { Height = 30, Background = Brushes.White, Child = title };
            bar.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(bar).Properties.IsLeftButtonPressed) w.BeginMoveDrag(e);
            };

            DockPanel dock = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(bar, Dock.Top);
            dock.Children.Add(bar);
            dock.Children.Add(content);

            return new Border { BorderBrush = Hex("#5a5a5a"), BorderThickness = new Thickness(1), Child = dock };
        }

        /// <summary>
        /// Common setup for the pop up windows: no WM decorations (we draw our own title bar), always on top,
        /// not in the taskbar, and they can't be closed by the user (Alt+F4) - only by the game.
        /// </summary>
        public static void PopupWindow(Window w, bool closableByUser = false)
        {
            w.WindowDecorations = WindowDecorations.None;
            w.CanResize = false;
            w.ShowInTaskbar = false;
            w.Topmost = true;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            if (!closableByUser)
                w.Closing += (_, e) => { if (!e.IsProgrammatic) e.Cancel = true; };
            if (Global.InfectedCursor != null && Global.underRansom) w.Cursor = Global.InfectedCursor;
        }

        /// <summary>
        /// Restricts a TextBox to digits (NumericBehavior.NumericOnly)
        /// </summary>
        public static TextBox NumericOnly(TextBox tb)
        {
            tb.AddHandler(InputElement.TextInputEvent, (object? _, TextInputEventArgs e) =>
            {
                if (e.Text != null && !e.Text.All(char.IsDigit)) e.Handled = true;
            }, RoutingStrategies.Tunnel);
            return tb;
        }
    }
}
