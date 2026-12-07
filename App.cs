using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;

namespace rans0m
{
    public class App : Application
    {
        private readonly List<PosixSignalRegistration> _signals = new();

        public override void Initialize()
        {
            Styles.Add(new Avalonia.Themes.Simple.SimpleTheme());
            RequestedThemeVariant = ThemeVariant.Light;
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                Dispatcher.UIThread.UnhandledException += (_, e) =>
                {
                    Log.Write("unhandled error: " + e.Exception);
                    e.Handled = true;
                };

                // Clean up when killed with Ctrl+C / kill / logout
                if (!OperatingSystem.IsWindows())
                {
                    foreach (PosixSignal sig in new[] { PosixSignal.SIGTERM, PosixSignal.SIGINT, PosixSignal.SIGHUP })
                    {
                        _signals.Add(PosixSignalRegistration.Create(sig, ctx =>
                        {
                            ctx.Cancel = true;
                            Dispatcher.UIThread.Post(() => desktop.Shutdown());
                        }));
                    }
                }

                new Overlay().Show();
                SetupTrayIcon(desktop);

                Ipc.Listen(cmd => Dispatcher.UIThread.Post(() =>
                {
                    if (cmd == "quit") desktop.Shutdown();
                    else if (cmd == "spawn" && Global.overlayWindow != null) _ = Global.overlayWindow.SpawnRansom();
                    else ShowConfig();
                }));
                if (Global.ConfigOnStart) Dispatcher.UIThread.Post(ShowConfig, DispatcherPriority.Background);
            }

            base.OnFrameworkInitializationCompleted();
        }

        /// <summary>
        /// Setup the TrayIcon to close the app and open configuration menu
        /// (StatusNotifierItem: works on KDE, XFCE, Cinnamon, waybar...; GNOME needs the AppIndicator extension)
        /// </summary>
        private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
        {
            NativeMenuItem configItem = new NativeMenuItem("Configuration");
            configItem.Click += (_, _) => ShowConfig();
            NativeMenuItem closeItem = new NativeMenuItem("Close");
            closeItem.Click += (_, _) => desktop.Shutdown();

            TrayIcon tray = new TrayIcon
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://rans0m/Assets/CD-1.png"))),
                ToolTipText = "RANS0M",
                Menu = new NativeMenu { Items = { configItem, closeItem } },
            };
            tray.Clicked += (_, _) => ShowConfig();
            TrayIcon.SetIcons(this, new TrayIcons { tray });
        }

        private ConfigWindow? _config;

        /// <summary>
        /// Opens (or brings back) the single configuration window
        /// </summary>
        public void ShowConfig()
        {
            if (_config != null)
            {
                _config.Activate();
                return;
            }
            _config = new ConfigWindow();
            _config.Closed += (_, _) => _config = null;
            _config.Show();
            _config.Activate();
        }
    }
}
