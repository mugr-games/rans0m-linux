using Avalonia.Controls;
using Avalonia.Media;

namespace rans0m
{
    public class TauntWindow : Window
    {
        private bool _closed = false;

        public TauntWindow()
        {
            Ui.PopupWindow(this);
            Background = Ui.Hex("#FF320000");

            // Sets random window title, image and size
            Title = Global.tauntTitles[Global.rng.Next(Global.tauntTitles.Count)];
            Width = Global.rng.Next(200, 400);
            Height = Global.rng.Next(200, 400);

            Border image = new Border
            {
                Background = new ImageBrush(Global.tauntImages[Global.rng.Next(Global.tauntImages.Count)]) { Stretch = Stretch.Fill },
            };
            Content = Ui.WithTitleBar(this, image);

            // Random pos
            Global.RandomPosWindow(this);

            Closed += (_, _) => _closed = true;
            Opened += Window_Loaded;
        }

        private void Window_Loaded(object? sender, EventArgs e)
        {
            SoundHandle.PlayOnce("Sounds/tauntSpawn.wav");

            // Glitch Idle Effect
            Global.GlitchIdle(this);

            // Closes after 4-10 seconds
            _ = CloseAfterDelayAsync();
        }

        private async Task CloseAfterDelayAsync()
        {
            await Task.Delay(Global.rng.Next(4000, 10 * 1000));
            // ResetRansom's cleanup sweep may have already closed this while the timer was counting down
            if (_closed) return;
            SoundHandle.PlayOnce("Sounds/tauntLeave.wav");
            Close();
        }
    }
}
