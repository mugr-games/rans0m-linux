using System.Diagnostics;
using Avalonia;
using Avalonia.Threading;

namespace rans0m
{
    /// <summary>
    /// rans0m --doctor: checks sound, input detection and file icons on this machine and says what's missing
    /// </summary>
    internal static class Doctor
    {
        public static int Run()
        {
            Console.WriteLine("rans0m doctor\n");

            Info("OS", Environment.OSVersion.ToString());
            if (OperatingSystem.IsLinux())
            {
                Info("Desktop", Env("XDG_CURRENT_DESKTOP"));
                Info("Session", Env("XDG_SESSION_TYPE") + (Shell.IsWayland ? " (Wayland)" : ""));
                Info("DISPLAY", Env("DISPLAY"));
            }
            Info("Config", Path.Combine(Paths.ConfigDir, "ransomconfig.json") + (Config.LoadConfig() ? "" : " (not created yet, defaults)"));
            Info("Auto spawn", Config.SpawnAutomatically
                ? $"on, every {Math.Min(Config.MinSpawnDelay, Config.MaxSpawnDelay)}-{Math.Max(Config.MinSpawnDelay, Config.MaxSpawnDelay)} s"
                : "OFF (turn on 'Spawn automatically' in the settings)");
            Info("Log", Path.Combine(Paths.StateDir, "rans0m.log"));
            Console.WriteLine();

            try
            {
                Program.BuildAvaloniaApp().SetupWithoutStarting();
                Ok("UI toolkit", "started");
            }
            catch (Exception e)
            {
                Bad("UI toolkit", "couldn't start: " + e.Message);
                return 1;
            }

            CheckSound();
            CheckInput();
            CheckIcons();

            Console.WriteLine("\nDone. If something says FAIL, the hint next to it says what to install.");
            return 0;
        }

        private static void CheckSound()
        {
            string backend = Audio.Describe();
            if (Audio.Backend == "none")
            {
                Bad("Sound", "no way to play sound. Install one of: openal (Arch) / libopenal1 (Mint, Ubuntu), " +
                             "or pulseaudio-utils (paplay) / pipewire (pw-play) / alsa-utils (aplay)");
                return;
            }

            Console.WriteLine($"  ..   Sound: playing a test sound through {backend} ...");
            SoundHandle s = SoundHandle.Create("Sounds/spawn.wav");
            s.Play();
            Pump(400);
            bool playing = s.IsPlaying;
            Pump(2100);
            s.Stop();
            if (playing) Ok("Sound", backend + " (if you heard nothing, check the volume / output device)");
            else Bad("Sound", backend + " didn't start playing - see the log for its error" +
                              (OperatingSystem.IsLinux() ? "; installing 'openal' / 'libopenal1' usually fixes it" : ""));
        }

        private static void CheckInput()
        {
            InputMonitor.Start();
            if (OperatingSystem.IsLinux() && InputMonitor.EvdevDeviceCount == 0)
            {
                try { GnomePointer.EnsureReady().Wait(3000); } catch { }
            }
            Info("Input", InputMonitor.Describe());

            Console.WriteLine("  ..   Input: move your mouse or press a key in the next 3 seconds ...");
            Pump(800);
            InputMonitor.BeginSpy();
            Pump(3000);
            bool seen = InputMonitor.EndSpy();
            if (seen) Ok("Input", "movement detected - RANSOM can catch you");
            else
            {
                string hint = OperatingSystem.IsLinux() && Shell.IsWayland
                    ? "on Wayland run: sudo usermod -aG input $USER (then log out and back in)"
                    : "nothing seen (did you move?)";
                Bad("Input", "no movement detected - " + hint);
            }
        }

        private static void CheckIcons()
        {
            FileTypeRegister.RegisterAll();
            if (!OperatingSystem.IsLinux())
            {
                Ok("File icons", OperatingSystem.IsWindows() ? "registered for .gold1-6 / .crucifix" : "not supported here");
                FileTypeRegister.UnregisterAll();
                return;
            }

            string dir = Path.Combine(Paths.CacheDir, "doctor");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "test.gold1");
            File.WriteAllBytes(file, new byte[] { 0x52, 0x41, 0x4e, 0x53, 0x30, 0x4d, 0x00, 0x01 });
            try
            {
                string icon = Path.Combine(Paths.DataHome, "icons", "hicolor", "48x48", "mimetypes", "application-x-rans0m-gold1.png");
                if (File.Exists(icon)) Ok("Icon files", Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(icon)))!);
                else Bad("Icon files", "weren't written to " + icon);

                if (Shell.Has("xdg-mime"))
                {
                    string type = Shell.Run("xdg-mime", "query", "filetype", file).Output.Trim();
                    if (type.StartsWith("application/x-rans0m")) Ok("File type", type);
                    else Bad("File type", $"'{type}' - is update-mime-database (shared-mime-info) installed?");
                }

                if (Shell.Has("gio"))
                {
                    string info = Shell.Run("gio", "info", "-a", "standard::icon,standard::content-type", file).Output;
                    string? line = info.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("standard::icon"));
                    if (line != null && line.Contains("rans0m")) Ok("GTK icon name", line.Substring(line.IndexOf(':', 11) + 1).Trim());
                    else if (line != null) Bad("GTK icon name", line);
                }

                Console.WriteLine($"  ..   A test coin is at {file} - open that folder in your file manager to check the icon.");
                Console.WriteLine("       Press Enter when you're done looking (the test file types are removed afterwards).");
                if (!Console.IsInputRedirected) Console.ReadLine();
            }
            finally
            {
                try { File.Delete(file); Directory.Delete(dir); } catch { }
                FileTypeRegister.UnregisterAll();
            }
        }

        private static void Pump(int ms)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                try { Dispatcher.UIThread.RunJobs(); } catch { }
                Thread.Sleep(30);
            }
        }

        private static string Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : "(not set)";
        private static void Info(string what, string text) => Console.WriteLine($"  --   {what}: {text}");
        private static void Ok(string what, string text) => Console.WriteLine($"  OK   {what}: {text}");
        private static void Bad(string what, string text) => Console.WriteLine($"  FAIL {what}: {text}");
    }
}
