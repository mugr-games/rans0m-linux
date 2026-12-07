using Avalonia;
using Avalonia.Controls;

namespace rans0m
{
    internal static class Program
    {
        private static FileStream? _instanceLock;

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Contains("--help") || args.Contains("-h"))
            {
                Console.WriteLine("""
                    rans0m - Linux port of RANS0M by Ixar

                      rans0m              start (lives in the system tray); if it's already
                                          running, opens the configuration window
                      rans0m --config     open the configuration window
                      rans0m --quit       close the running instance
                      rans0m --spawn      start and trigger a ransom right away
                      rans0m --cleanup    remove every coin/crucifix file, restore wallpaper,
                                          cursor and file types, then exit
                      rans0m --doctor     check sound, mouse detection and file icons
                      rans0m --uninstall-helpers
                                          also remove the GNOME Shell helper extension
                    """);
                return 0;
            }

            bool doctor = args.Contains("--doctor");
            if (!AcquireSingleInstance())
            {
                if (doctor)
                {
                    Console.Error.WriteLine("rans0m is running - close it first (rans0m --quit), then run rans0m --doctor.");
                    return 1;
                }
                // Already running: ask it to show the config window (or quit)
                string command = args.Contains("--quit") ? "quit" : args.Contains("--spawn") ? "spawn" : "config";
                if (Ipc.TrySend(command)) return 0;
                Console.Error.WriteLine("rans0m is already running (check your system tray).");
                return 1;
            }

            if (args.Contains("--quit")) return 0; // Nothing running

            if (doctor)
            {
                Log.ToConsole = false;
                Cleanup.FullCleanup();
                return Doctor.Run();
            }

            if (args.Contains("--uninstall-helpers"))
            {
                Cleanup.FullCleanup();
                GnomePointer.Uninstall();
                Console.WriteLine("rans0m: cleaned up and removed helpers.");
                return 0;
            }

            if (args.Contains("--cleanup"))
            {
                Cleanup.FullCleanup();
                Console.WriteLine("rans0m: cleaned up.");
                return 0;
            }

            // Leftovers from a previous run that crashed or was killed
            Cleanup.FullCleanup();

            Global.SpawnOnStart = args.Contains("--spawn");
            Global.ConfigOnStart = args.Contains("--config");

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
            Ipc.Close();
            Cleanup.FullCleanup();
            return 0;
        }

        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();

        private static bool AcquireSingleInstance()
        {
            try
            {
                Directory.CreateDirectory(Paths.StateDir);
                _instanceLock = new FileStream(Path.Combine(Paths.StateDir, "instance.lock"),
                    FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return true;
            }
            catch (IOException) { return false; }
        }
    }
}
