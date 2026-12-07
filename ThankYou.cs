using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace rans0m
{
    public class ThankYou : Window
    {
        private readonly double previousLeft;
        private readonly double previousTop;

        private readonly Grid grid;
        private readonly Image img_oksign;
        private readonly Image img_thx;
        private readonly Image img_ransom;
        private readonly ScaleTransform scaleOkSign = new ScaleTransform(1, 1);
        private readonly ScaleTransform scaleTxtThx = new ScaleTransform(1, 1);

        public ThankYou(double left, double top)
        {
            Title = "RANS0M";
            Width = 560;
            Height = 350;
            Ui.PopupWindow(this);
            Background = Brushes.Black;

            previousLeft = left;
            previousTop = top;

            grid = new Grid
            {
                Width = 560,
                Height = 350,
                Background = Ui.Vertical(
                    ("#FE7DDC00", 0), ("#FE7DDC00", 0.25), ("#FE5BBF00", 0.255), ("#FE5BBF00", 0.458),
                    ("#FE4AB100", 0.458), ("#FE4AB100", 0.632), ("#FE309900", 0.64), ("#FE309900", 0.876),
                    ("#FE117F00", 0.884)),
            };

            img_oksign = Ui.Place(Ui.Img("ok_sign.png"), 183, 97, 194, 194);
            img_oksign.RenderTransform = scaleOkSign;
            img_oksign.RenderTransformOrigin = new RelativePoint(0.5, 0.3, RelativeUnit.Relative);

            img_thx = Ui.Place(Ui.Img("thx_txt.png"), 36, 14, 488, 87);
            img_thx.RenderTransform = scaleTxtThx;
            img_thx.RenderTransformOrigin = new RelativePoint(0.5, 1, RelativeUnit.Relative);

            img_ransom = Ui.Place(Ui.Img("ransom_idle.png"), 28, 12, 188, 188);

            grid.Children.Add(img_oksign);
            grid.Children.Add(img_thx);
            grid.Children.Add(img_ransom);

            Content = Ui.WithTitleBar(this, new Viewbox { Stretch = Stretch.UniformToFill, Child = grid });

            Global.SetWindowPos(this, left, top);
            Opened += (_, _) => PlayAnimation();
        }

        private static async Task Grow(ScaleTransform t, int ms)
        {
            const int step = 15;
            for (int elapsed = 0; elapsed <= ms; elapsed += step)
            {
                double s = Global.Lerp(0.1, 1.0, Math.Min(1, elapsed / (double)ms));
                t.ScaleX = s;
                t.ScaleY = s;
                await Task.Delay(step);
            }
            t.ScaleX = t.ScaleY = 1;
        }

        private async void PlayAnimation()
        {
            Global.RansomPayed?.Invoke();

            IBrush? ogBackground = grid.Background;
            grid.Background = Brushes.Black;
            img_thx.Opacity = 0;
            img_oksign.Opacity = 0;

            double x = previousLeft, y = previousTop;
            Global.SetWindowPos(this, x, y);

            var (screenW, screenH) = Global.OverlaySizeDips();

            double totalWidth = Width * 1.3;
            double totalHeight = Height * 1.3;
            double centerLeft = (screenW / 2) - totalWidth / 2;
            double centerTop = (screenH / 2) - totalHeight / 2;

            await Task.Delay(200);
            x = Global.Lerp(x, centerLeft, 0.5);
            y = Global.Lerp(y, centerTop, 0.5);
            Width = Global.Lerp(Width, totalWidth, 0.5);
            Height = Global.Lerp(Height, totalHeight, 0.5);
            Global.SetWindowPos(this, x, y);

            await Task.Delay(100);
            Width = totalWidth;
            Height = totalHeight;
            Global.SetWindowPos(this, centerLeft, centerTop);

            await Task.Delay(200);
            grid.Background = ogBackground;
            img_ransom.Opacity = 0;
            img_oksign.Opacity = 1;

            SoundHandle.PlayOnce("Sounds/thankyou.wav");

            Global.CenterWindow(this);

            img_thx.Opacity = 0;
            _ = Grow(scaleOkSign, 300);

            await Task.Delay(400);
            img_thx.Opacity = 1;
            await Grow(scaleTxtThx, 200);

            await Task.Delay(4000);
            Close();
        }
    }
}
