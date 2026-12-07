using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace rans0m
{
    /// <summary>
    /// Fullscreen, transparent, click-through window RANSOM appears on
    /// </summary>
    public class Overlay : Window
    {
        private readonly DispatcherTimer topMostTimer;
        private readonly Border[] dpbSegments;

        private readonly Grid grid = new Grid();
        private readonly GifImage staticBg;
        private readonly Image img_idle;
        private readonly Image img_stopsign;
        private readonly GifImage img_attack;
        private readonly GifImage redVignette;
        private readonly Viewbox vb_download;
        private readonly TextBlock txt_download;
        private readonly Border downloadProgressBar;

        private readonly SoundHandle spawnSound = SoundHandle.Create("Sounds/spawn.wav");
        private readonly SoundHandle attackSound = SoundHandle.Create("Sounds/attack.wav");
        private readonly SoundHandle installSound = SoundHandle.Create("Sounds/install.wav");
        private readonly SoundHandle layer1 = SoundHandle.Create("Sounds/layer1.wav");
        private readonly SoundHandle layer2 = SoundHandle.Create("Sounds/layer2.wav");
        private readonly SoundHandle layer3 = SoundHandle.Create("Sounds/layer3.wav");

        public Overlay()
        {
            Global.overlayWindow = this;

            Title = "RANS0M";
            WindowDecorations = WindowDecorations.None;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            CanResize = false;
            Focusable = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Background = Brushes.Transparent;
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
            TransparencyBackgroundFallback = Brushes.Transparent;
            IsHitTestVisible = false;

            // ---- Layout (Overlay.xaml) ----
            staticBg = new GifImage { Source = "static.gif", Stretch = Stretch.Fill, Opacity = 0.1 };
            img_idle = Ui.Place(Ui.Img("ransom_idle.png"), 0, 0, 192, 192);
            img_stopsign = new Image { Source = Global.LoadBitmap("stop_sign.png"), Width = 192, Height = 192,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            img_attack = Ui.Place(new GifImage { Source = "ransom_attack.gif", Stretch = Stretch.Uniform }, 0, 0, 900, 900);
            redVignette = new GifImage { Source = "red_vignette.gif", Stretch = Stretch.Fill };

            txt_download = new TextBlock
            {
                Text = "DOWNLOADING",
                Foreground = Brushes.White,
                FontSize = 36,
                FontFamily = Ui.Mono,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
            };

            Grid segGrid = new Grid { Background = Ui.Hex("#0a0000") };
            dpbSegments = new Border[10];
            for (int i = 0; i < 10; i++)
            {
                segGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
                Border seg = new Border { Background = Brushes.Black, BorderBrush = Brushes.Black, BorderThickness = new Thickness(1) };
                Grid.SetColumn(seg, i);
                segGrid.Children.Add(seg);
                dpbSegments[i] = seg;
            }

            downloadProgressBar = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(3),
                Width = 669,
                Height = 42,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new Border { BorderBrush = Ui.Hex("#cc0000"), BorderThickness = new Thickness(2), Child = segGrid },
            };

            Grid downloadGrid = new Grid { Width = 668, Height = 88 };
            downloadGrid.Children.Add(txt_download);
            downloadGrid.Children.Add(downloadProgressBar);

            vb_download = new Viewbox
            {
                Width = 668,
                Height = 88,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = downloadGrid,
            };

            grid.Children.Add(staticBg);
            grid.Children.Add(img_idle);
            grid.Children.Add(img_stopsign);
            grid.Children.Add(img_attack);
            grid.Children.Add(redVignette);
            grid.Children.Add(vb_download);
            Content = grid;

            topMostTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };

            Opened += Window_Loaded;
            Closing += (_, e) => { if (!e.IsProgrammatic) e.Cancel = true; };
            ResetVisuals();
        }

        private bool _loadedOnce;

        /// <summary>
        /// Without a compositing manager (e.g. plain i3/openbox) a "transparent" window is drawn solid black,
        /// so in that case the overlay is only shown while an effect plays.
        /// </summary>
        private bool Composited => ActualTransparencyLevel != WindowTransparencyLevel.None;

        private void ShowOverlay()
        {
            if (IsVisible) return;
            Show();
            CoverScreen();
            MakeClickThrough();
        }

        private void HideOverlayIfOpaque()
        {
            if (!Composited && IsVisible) Hide();
        }

        private async void Window_Loaded(object? sender, EventArgs e)
        {
            if (_loadedOnce) return;
            _loadedOnce = true;
            Log.Write($"overlay opened (composited: {Composited})");

            // Nothing in here may stop the spawn loop from starting, so every step is on its own
            Step("cover screen", CoverScreen);
            Step("click-through", MakeClickThrough);
            Step("input monitor", InputMonitor.Start);
            if (InputMonitor.EvdevDeviceCount == 0) Step("gnome pointer", () => _ = GnomePointer.EnsureReady());

            try { await ResetRansom(); }
            catch (Exception ex) { Log.Write("reset failed: " + ex); Global.canAttack = true; }

            // Register file types and set the app to it's ready state
            try { await Task.Run(FileTypeRegister.RegisterAll); }
            catch (Exception ex) { Log.Write("file type registration failed: " + ex); }

            Step("topmost timer", SetupTopMostTimer);

            if (InputMonitor.IsDegraded)
            {
                Log.Write("Wayland session and no access to /dev/input - mouse/keyboard can only be " +
                          "detected over X11 windows. Add yourself to the 'input' group for full detection.");
            }

            bool firstRun = !Config.LoadConfig();

            Log.Write("ready (" + InputMonitor.Describe() + ")");
            Step("hide overlay", HideOverlayIfOpaque);

            // Starts the RansomLoop (async void, yields back to the UI thread immediately)
            RansomLoop();

            if (Global.SpawnOnStart) _ = SpawnRansom();

            // First run: show the settings, but don't hold the spawn loop hostage until they're closed
            if (firstRun) Step("first-run config", () => (Application.Current as App)?.ShowConfig());
        }

        private static void Step(string name, Action action)
        {
            try { action(); }
            catch (Exception ex) { Log.Write($"{name} failed: {ex}"); }
        }

        /// <summary>
        /// Stretches the overlay over the primary screen (WindowState=Maximized in WPF)
        /// </summary>
        private void CoverScreen()
        {
            Avalonia.Platform.Screen? screen = Screens.Primary ?? Screens.All.FirstOrDefault();
            if (screen == null) { WindowState = WindowState.Maximized; return; }

            Position = screen.Bounds.Position;
            Width = screen.Bounds.Width / screen.Scaling;
            Height = screen.Bounds.Height / screen.Scaling;
        }

        /// <summary>
        /// TopMost alone doesn't always stick, so this keeps raising the overlay without stealing focus
        /// </summary>
        private void SetupTopMostTimer()
        {
            topMostTimer.Tick += (s, e) =>
            {
                IntPtr handle = Global.NativeHandle(this);
                if (OperatingSystem.IsLinux()) X11.Raise(handle);
                else if (OperatingSystem.IsWindows())
                    SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010);
            };
            topMostTimer.Start();

            Closed += (s, e) => topMostTimer.Stop();
        }

        private void MakeClickThrough()
        {
            IntPtr handle = Global.NativeHandle(this);
            if (OperatingSystem.IsLinux())
            {
                X11.MakeClickThrough(handle);
            }
            else if (OperatingSystem.IsWindows())
            {
                int extendedStyle = GetWindowLong(handle, -20);
                SetWindowLong(handle, -20, extendedStyle | 0x20 | 0x80000); // WS_EX_TRANSPARENT | WS_EX_LAYERED
            }
        }

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        // -------------------- CORE --------------------

        private void ResetVisuals()
        {
            redVignette.Opacity = 0;
            staticBg.Opacity = 0;

            img_idle.Opacity = 0;
            img_attack.Opacity = 0;
            img_stopsign.Opacity = 0;
            vb_download.Opacity = 0;
            vb_download.Width = 668;
            vb_download.Height = 88;
            foreach (Border seg in dpbSegments)
            {
                seg.Background = Brushes.Black;
            }

            Background = Brushes.Transparent;
        }

        /// <summary>
        /// Reset the app to it's ready state
        /// </summary>
        public async Task ResetRansom()
        {
            await Task.Run(() => GoldCoinManager.DeleteAllCoins());

            Global.canAttack = true;
            Global.RansomPayed = null;
            Global.underRansom = false;
            Global.ransomLeft = 0;
            Global.usedCoins.Clear();
            Global.crucifixUsed = false;

            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                foreach (TauntWindow tauntWindow in desktop.Windows.OfType<TauntWindow>().ToList())
                {
                    tauntWindow.Close();
                }
            }

            ResetVisuals();
            HideOverlayIfOpaque();
            await Task.Run(() =>
            {
                WallpaperUpdater.RestoreWallpaper();
                CursorUpdater.RestoreCursor();
            });
        }

        /// <summary>
        /// Shakes img_attack around its center position for the given number of ticks (20ms apart)
        /// </summary>
        private async Task ShakeAsync(Thickness center, int ticks)
        {
            for (int i = 0; i <= ticks; i++)
            {
                await Task.Delay(20);
                try { img_attack.Margin = Global.CombineThickness(center, new Thickness(Global.rng.Next(-40, 40), Global.rng.Next(-40, 40), 0, 0)); }
                catch { break; }
            }
        }

        /// <summary>
        /// Ransom loop, keeps summoning ransom randomly
        /// </summary>
        private async void RansomLoop()
        {
            while (true)
            {
                try
                {
                    if (!Config.SpawnAutomatically)
                    {
                        await InterruptibleDelay(1000);
                        continue;
                    }

                    int minDelay = Math.Max(0, Math.Min(Config.MinSpawnDelay, Config.MaxSpawnDelay));
                    int maxDelay = Math.Max(0, Math.Max(Config.MinSpawnDelay, Config.MaxSpawnDelay));
                    int delay = Global.rng.Next(minDelay, maxDelay + 1); // Ransom Debounce, in seconds
                    Log.Write($"next automatic spawn in {delay}s");

                    // Wait in short steps so a settings change can start a new countdown
                    _configChanged = false;
                    DateTime due = DateTime.UtcNow.AddSeconds(delay);
                    bool restart = false;
                    while (DateTime.UtcNow < due)
                    {
                        int left = (int)Math.Ceiling((due - DateTime.UtcNow).TotalMilliseconds);
                        await InterruptibleDelay(Math.Clamp(left, 1, 1000));
                        if (_spawnNow) break;
                        if (_configChanged || !Config.SpawnAutomatically) { restart = true; break; }
                    }
                    _spawnNow = false;
                    if (restart) continue;

                    // A ransom that's already running (manual spawn) just restarts the countdown
                    if (Global.canAttack) await SpawnRansom();
                }
                catch (Exception ex)
                {
                    Log.Write("spawn loop error: " + ex);
                    await Task.Delay(1000);
                }
            }
        }

        private CancellationTokenSource? _spawnDelayCts;
        private volatile bool _configChanged, _spawnNow;

        /// <summary>
        /// Cuts the current wait short, the loop then tries to spawn and starts a new countdown
        /// </summary>
        public void RetriggerSpawnLoop()
        {
            _spawnNow = true;
            _spawnDelayCts?.Cancel();
        }

        /// <summary>
        /// Settings changed: start a new countdown with the new delays (without spawning)
        /// </summary>
        public void ConfigChanged()
        {
            _configChanged = true;
            _spawnDelayCts?.Cancel();
        }

        private async Task InterruptibleDelay(int ms)
        {
            // Fresh CTS each call so an old Cancel() can't carry over into a later delay
            _spawnDelayCts?.Dispose();
            _spawnDelayCts = new CancellationTokenSource();
            try { await Task.Delay(ms, _spawnDelayCts.Token); }
            catch { }
        }

        /// <summary>
        /// Summons Ransom, triggers each step of the ransom process
        /// </summary>
        public async Task SpawnRansom()
        {
            if (!Global.canAttack) return;
            Global.canAttack = false;
            try { await SpawnRansomCore(); }
            catch (Exception ex)
            {
                Log.Write("ransom failed: " + ex);
                try { await ResetRansom(); } catch { }
                Global.canAttack = true;
            }
        }

        private async Task SpawnRansomCore()
        {
            ShowOverlay();

            Log.Write("ransom spawned");
            bool mouseMoved = await RansomWarning();
            Log.Write(mouseMoved ? "caught moving" : "dodged");
            if (mouseMoved) // User moved the mouse
            {
                if (Config.a90Mode)
                {
                    await CrashJumpscare();
                    return;
                }

                int generatedGold = 0;
                try { generatedGold = await Task.Run(() => GoldCoinManager.GenerateCoins()); }
                catch (Exception ex) { Log.Write("coin generation failed: " + ex); }
                Log.Write($"generated {generatedGold} gold");

                try
                {
                    if (generatedGold <= 0) // hopefully doesn't happen
                    {
                        await CrashJumpscare();
                    }
                    else
                    {
                        await DownloadJumpscare();

                        if (await Ransomed(generatedGold)) // If user didn't pay the ransom in time
                        {
                            Global.underRansom = false;
                            await CrashJumpscare();
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("ransom failed: " + ex);
                    await ResetRansom();
                }
            }
            else await ResetRansom(); // User didn't move the mouse, dodged the ransom
        }

        // ------------------- RANSOM PHASES -------------------

        /// <summary>
        /// First phase of Ransom
        /// </summary>
        /// <returns>true if the mouse moved (or a key was pressed) during the warning phase</returns>
        public async Task<bool> RansomWarning()
        {
            spawnSound.Reset();
            spawnSound.Play();

            // Shows Ransom's face randomly on the screen
            Global.RandomPosControl(img_idle);
            img_idle.Opacity = 1;

            await Task.Delay(500); // Mouse spy phase

            InputMonitor.BeginSpy();

            // Center Ransom's face and show the warning sign
            img_stopsign.Opacity = 1;
            Global.CenterControl(img_idle);
            img_idle.Margin = new Thickness(img_idle.Margin.Left, img_idle.Margin.Top + 50, 0, 0);
            Background = new SolidColorBrush(Color.FromRgb(40, 0, 0));

            await Task.Delay(500); // End of spy phase

            bool mouseMoved = InputMonitor.EndSpy()
                || Environment.GetEnvironmentVariable("RANS0M_ALWAYS_CAUGHT") == "1"; // for testing

            // Hide the warning sign, show Ransom face's on the center with a red background
            img_stopsign.Opacity = 0;
            Background = new SolidColorBrush(Color.FromArgb(100, 100, 0, 0));

            int waitTime = mouseMoved ? 25 : 100;
            await Task.Delay(waitTime);
            Background = Brushes.Transparent;
            img_idle.Opacity = 0;

            return mouseMoved;
        }

        /// <summary>
        /// Second phase of Ransom, Jumpscare+Downloading effect
        /// </summary>
        public async Task DownloadJumpscare()
        {
            attackSound.Reset();
            attackSound.Play();

            Global.CenterControl(img_attack);
            Thickness imgAttackCenter = img_attack.Margin; // Store the center position of the attack image for the shake effect
            img_attack.Restart();
            img_attack.Opacity = 1;
            Background = new SolidColorBrush(Color.FromRgb(120, 0, 0));
            staticBg.Opacity = 0.05;

            // Ransom Face Shake Effect
            _ = ShakeAsync(imgAttackCenter, 40);

            await Task.Delay(800);

            // Downloading screen
            img_attack.Opacity = 0;

            installSound.Reset();
            installSound.Play();

            vb_download.Opacity = 1;

            LinearGradientBrush gradientBrush = Ui.Vertical(("#FFCC0000", 0), ("#FF960000", 0.5), ("#FFCC0000", 1));

            bool effect = true;
            _ = Dispatcher.UIThread.InvokeAsync(async () =>
            {
                while (effect)
                {
                    txt_download.Text = "DOWNLOADING";
                    txt_download.Foreground = Brushes.White;
                    await Task.Delay(120);
                    txt_download.Text = "DOWNLOADING.";
                    await Task.Delay(120);
                    txt_download.Text = "DOWNLOADING..";
                    await Task.Delay(120);
                    txt_download.Text = "DOWNLOADING...";
                    await Task.Delay(120);
                    txt_download.Text = "DOWNLOADING";
                    txt_download.Foreground = Brushes.Red;
                    await Task.Delay(120);
                }
            });

            _ = Dispatcher.UIThread.InvokeAsync(async () =>
            {
                foreach (Border seg in dpbSegments)
                {
                    await Task.Delay(120);
                    vb_download.Width = vb_download.Width + 20;
                    vb_download.Height = vb_download.Height + 20;
                    seg.Background = gradientBrush;
                }
            });

            // Text and download bar shake/glitch effect
            _ = Dispatcher.UIThread.InvokeAsync(async () =>
            {
                for (int i = 0; i <= 40; i++)
                {
                    await Task.Delay(40);
                    txt_download.Margin = new Thickness(Global.rng.Next(-5, 5), Global.rng.Next(-5, 5), 0, 0);
                    downloadProgressBar.Margin = new Thickness(Global.rng.Next(-20, 20), Global.rng.Next(-20, 20), 0, 0);
                }
            });

            await Task.Delay(1200);
            effect = false;

            Background = Brushes.Transparent;
            img_attack.Opacity = 0;
            vb_download.Opacity = 0;
            foreach (Border seg in dpbSegments) seg.Background = Brushes.Black;
            staticBg.Opacity = 0;
        }

        /// <summary>
        /// Third phase of Ransom, the actual ransom, plays the music, shows the Ransomed window, etc...
        /// </summary>
        /// <param name="generatedGold">Total value of the coins actually generated on disk for this run</param>
        public async Task<bool> Ransomed(int generatedGold)
        {
            // Both already do their work in the background
            try { WallpaperUpdater.SetDarkRedWallpaper(); } catch (Exception ex) { Log.Write("wallpaper failed: " + ex.Message); }
            try { CursorUpdater.SetInfectedCursor(); } catch (Exception ex) { Log.Write("cursor failed: " + ex.Message); }

            if (Composited)
            {
                // Red Flash
                _ = RedFlash();
                redVignette.Opacity = 1;
            }
            else HideOverlayIfOpaque(); // An opaque overlay would hide the whole desktop for the entire ransom

            // Clamp so an unlucky generation run can never leave the ransom unpayable
            Global.ransomLeft = Math.Min(Config.RansomAmount, generatedGold);
            Global.underRansom = true;

            // Lets payment wake the wait below immediately instead of only at the next layer boundary
            TaskCompletionSource<bool> paidSignal = new TaskCompletionSource<bool>();
            Global.RansomPayed = () => // Ransom payed event
            {
                layer1.Pause();
                layer2.Pause();
                layer3.Pause();

                Dispatcher.UIThread.Post(() => _ = ResetRansom());
                paidSignal.TrySetResult(true);
            };

            // Shows the main ransom window
            RansomNotification ransomNotification = new RansomNotification();
            ransomNotification.Show();

            int layer3Seconds = 26;
            int remainingSeconds = Math.Max(0, Config.InfectionDuration - layer3Seconds);
            int layer1Seconds = remainingSeconds / 2;
            int layer2Seconds = remainingSeconds - layer1Seconds;

            Global.ransomTimeLeft = Config.InfectionDuration;

            layer1.Reset();
            layer2.Reset();
            layer3.Reset();

            layer1.PlayLooping();
            bool startedLayer2 = false;
            bool startedLayer3 = false;

            int elapsed = 0;
            while (elapsed < Config.InfectionDuration)
            {
                // Ticking every second keeps ransomTimeLeft accurate, still wakes early on payment
                if (await Task.WhenAny(Task.Delay(1000), paidSignal.Task) == paidSignal.Task) return false;
                if (!Global.underRansom) return false;

                elapsed++;
                Global.ransomTimeLeft = Math.Max(0, Config.InfectionDuration - elapsed);

                if (!startedLayer2 && elapsed >= layer1Seconds)
                {
                    startedLayer2 = true;
                    layer1.Pause();
                    layer2.PlayLooping();
                }
                else if (startedLayer2 && !startedLayer3 && elapsed >= layer1Seconds + layer2Seconds)
                {
                    startedLayer3 = true;
                    layer2.Pause();
                    layer3.Play();
                }
            }

            // If the code reaches here, this means the user didn't pay the ransom in time
            layer1.Pause();
            layer2.Pause();
            layer3.Pause();
            ransomNotification.Close();

            redVignette.Opacity = 0;
            return true;
        }

        /// <summary>
        /// Full red screen fading out over 500ms (the WPF ColorAnimation)
        /// </summary>
        private async Task RedFlash()
        {
            const int steps = 25;
            for (int i = 0; i <= steps; i++)
            {
                if (!Global.underRansom && i > 0) break;
                byte alpha = (byte)(255 * (1 - i / (double)steps));
                Background = new SolidColorBrush(Color.FromArgb(alpha, 255, 0, 0));
                await Task.Delay(20);
            }
            Background = Brushes.Transparent;
        }

        /// <summary>
        /// Shows the jumpscare and shuts down/execs a command depending on the config
        /// </summary>
        public async Task CrashJumpscare()
        {
            ShowOverlay();
            attackSound.Reset();
            attackSound.Play();

            Background = new SolidColorBrush(Color.FromRgb(100, 0, 0));
            staticBg.Opacity = 0.05;

            Global.CenterControl(img_attack);
            Thickness imgAttackCenter = img_attack.Margin; // Store the center position of the attack image for the shake effect
            img_attack.Restart();
            img_attack.Opacity = 1;
            // Ransom Face Shake Effect
            _ = ShakeAsync(imgAttackCenter, 25);

            await Task.Delay(1000);

            if (Config.ExecCMDOnDeath && !string.IsNullOrWhiteSpace(Config.CMDOnDeath))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
                    psi.ArgumentList.Add("-c");
                    psi.ArgumentList.Add(Config.CMDOnDeath);
                    Process.Start(psi)?.Dispose();
                }
                catch { }
            }

            if (Config.CrashOnDeath)
            {
                // Clean up first, we won't get the chance after
                await Task.Run(Cleanup.FullCleanup);
                if (Shell.Has("systemctl")) Shell.Launch("systemctl", "poweroff");
                else Shell.Launch("loginctl", "poweroff");
            }

            await ResetRansom();
        }
    }
}
