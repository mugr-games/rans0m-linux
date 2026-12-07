using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace rans0m
{
    /// <summary>
    /// The main ransom window: drag coin/crucifix files onto it to pay
    /// </summary>
    public class RansomNotification : Window
    {
        private readonly DispatcherTimer _timer;
        private readonly TextBlock txt_timer;
        private readonly TextBlock txt_ransomLeft;

        public RansomNotification()
        {
            Title = "RANS0M";
            Width = 560;
            Height = 400;
            Ui.PopupWindow(this);

            Grid g = new Grid { Background = Ui.Hex("#FFF82B1C") };

            g.Children.Add(Ui.Place(Ui.Img("ransom_idle.png"), 28, 12, 188, 188));
            g.Children.Add(Ui.Place(new TextBlock
            {
                Text = "YOUR FILES HAVE BEEN ENCRYPTED",
                Foreground = Brushes.White,
                FontSize = 42,
                FontFamily = Ui.Mono,
                FontWeight = FontWeight.Bold,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                ClipToBounds = true,
            }, 228, 9, 285, 154));

            TextBlock warning = Ui.Place(new TextBlock
            {
                Foreground = Brushes.White,
                FontSize = 23,
                FontFamily = Ui.Mono,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Background = Brushes.Black,
                Padding = new Thickness(4, 10, 4, 0),
            }, 12, 166, 520, 109);
            warning.Inlines = new InlineCollection
            {
                new Run("IF YOU DO NOT PAY THIS RANSOM BEFORE THE TIMER ENDS, YOUR FILES WILL BE ") { Foreground = Brushes.White },
                new Run("UNRECOVERABLE BY ANY MEANS.") { Foreground = Brushes.Red },
            };
            g.Children.Add(warning);

            txt_timer = Ui.Place(new TextBlock
            {
                Text = "TIME: 00:00",
                Foreground = Brushes.Black,
                Background = Brushes.Red,
                FontSize = 42,
                FontFamily = Ui.Mono,
                FontWeight = FontWeight.Bold,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Padding = new Thickness(0, 4, 0, 0),
            }, 218, 286, 314, 61);
            g.Children.Add(txt_timer);

            g.Children.Add(Ui.Place(new Border { BorderBrush = Ui.Hex("#FFFFCF25"), BorderThickness = new Thickness(2), Background = Brushes.Black }, 12, 286, 189, 62));
            txt_ransomLeft = Ui.Place(new TextBlock
            {
                Text = "500",
                Foreground = Ui.Hex("#FFFFCF25"),
                FontSize = 46,
                FontFamily = Ui.Mono,
                FontWeight = FontWeight.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis,
            }, 20, 290, 115, 59);
            g.Children.Add(txt_ransomLeft);
            g.Children.Add(Ui.Place(Ui.Img("Gold.png"), 136, 289, 59, 58));
            g.Children.Add(Ui.Place(new Border { BorderBrush = Brushes.White, BorderThickness = new Thickness(2) }, 12, 166, 520, 109));
            g.Children.Add(Ui.Place(new Border { BorderBrush = Brushes.White, BorderThickness = new Thickness(2) }, 218, 286, 314, 62));

            // Linux addition: a hint, since there's no Explorer-style "this file has an icon" guarantee
            g.Children.Add(new TextBlock
            {
                Text = "DRAG YOUR .gold FILES HERE  (or copy them and press Ctrl+V)",
                Foreground = Ui.Hex("#FFFFE0E0"),
                FontSize = 11,
                FontFamily = Ui.Mono,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 4),
            });

            Content = Ui.WithTitleBar(this, g);

            DragDrop.SetAllowDrop(this, true);
            AddHandler(DragDrop.DragOverEvent, Window_DragOver);
            AddHandler(DragDrop.DragEnterEvent, Window_DragOver);
            AddHandler(DragDrop.DropEvent, Window_Drop);
            KeyDown += Window_KeyDown;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += Timer_Tick;
            _timer.Start();
            Closed += (_, _) => _timer.Stop();
            Opened += Window_Loaded;

            Global.RandomPosWindow(this);
        }

        private void Window_Loaded(object? sender, EventArgs e)
        {
            // Init the window
            Timer_Tick(null, EventArgs.Empty);
            Global.RandomPosWindow(this);

            // Init 9 taunt windows
            for (int i = 0; i < 9; i++)
            {
                new TauntWindow().Show();
            }

            Global.GlitchIdle(this, true);
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            txt_ransomLeft.Text = Math.Max(0, Global.ransomLeft).ToString();
            txt_timer.Text = $"TIME: {Global.ransomTimeLeft / 60:D2}:{Global.ransomTimeLeft % 60:D2}";
        }

        private void Window_DragOver(object? sender, DragEventArgs e)
        {
            e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void Window_Drop(object? sender, DragEventArgs e)
        {
            IStorageItem[]? items = e.DataTransfer.TryGetFiles();
            if (items != null) Pay(items.Select(i => i.TryGetLocalPath()).OfType<string>());
            e.Handled = true;
        }

        /// <summary>
        /// Ctrl+V with coin files copied in the file manager
        /// </summary>
        private async void Window_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key != Key.V || !e.KeyModifiers.HasFlag(KeyModifiers.Control) || Clipboard == null) return;
            try
            {
                IStorageItem[]? items = await Clipboard.TryGetFilesAsync();
                if (items != null) Pay(items.Select(i => i.TryGetLocalPath()).OfType<string>());
            }
            catch { }
        }

        private void Pay(IEnumerable<string> files)
        {
            if (!Global.underRansom) return;

            bool sfxPlayed = false; // Prevent multiple sfx to play when user drags multiple coins
            foreach (string file in files) // technically it's easily cheat but who cares
            {
                string extension = Path.GetExtension(file);

                if (extension.StartsWith(".gold"))
                {
                    try
                    {
                        int goldType = Int32.Parse(extension.Replace(".gold", ""));
                        Dictionary<string, string>? goldFileData = GoldCoinManager.DecryptCoinFile(file);

                        if (goldFileData == null || !goldFileData.TryGetValue("RANSOM_COIN", out string? coinId))
                            continue; // Corrupt/foreign file

                        if (!Global.usedCoins.Contains(coinId)) // If coin hasn't been used yet (to prevent peoples from just copy pasting coins
                        {
                            if (!sfxPlayed)
                            {
                                SoundHandle.PlayOnce("Sounds/cash.wav");
                                sfxPlayed = true;
                            }

                            Global.usedCoins.Add(coinId);
                            Global.ransomLeft -= CoinValues.ExtensionValues[goldType];

                            File.Delete(file);
                        }
                    }
                    catch { }
                }
                else if (extension == ".crucifix")
                {
                    try
                    {
                        Dictionary<string, string>? crucifixData = GoldCoinManager.DecryptCoinFile(file);

                        if (crucifixData == null || !crucifixData.TryGetValue("RANSOM_COIN", out string? coinId))
                            continue; // Corrupt/foreign file

                        if (!Global.usedCoins.Contains(coinId))
                        {
                            Global.usedCoins.Add(coinId);
                            File.Delete(file);

                            Global.crucifixUsed = true;
                            Global.ransomLeft = 0;
                        }
                    }
                    catch { }
                }
            }

            Timer_Tick(null, EventArgs.Empty);

            if (Global.ransomLeft <= 0)
            {
                Global.underRansom = false;
                var (left, top) = Global.GetWindowPos(this);

                if (Global.crucifixUsed)
                    new CrucifixWindow(left, top).Show();
                else
                    new ThankYou(left, top).Show();

                Close();
            }
        }
    }
}
