namespace rans0m
{
    /// <summary>
    /// XDG base directories (replaces the exe folder / registry / %LOCALAPPDATA% used on Windows)
    /// </summary>
    public static class Paths
    {
        public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        private static string Xdg(string var, string fallback)
        {
            string? v = Environment.GetEnvironmentVariable(var);
            return !string.IsNullOrWhiteSpace(v) && Path.IsPathRooted(v) ? v : Path.Combine(Home, fallback);
        }

        public static string ConfigDir => Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "rans0m");
        public static string StateDir => Path.Combine(Xdg("XDG_STATE_HOME", Path.Combine(".local", "state")), "rans0m");
        public static string DataHome => Xdg("XDG_DATA_HOME", Path.Combine(".local", "share"));
        public static string CacheDir => Path.Combine(Xdg("XDG_CACHE_HOME", ".cache"), "rans0m");

        /// <summary>
        /// Reads ~/.config/user-dirs.dirs so localized folders (e.g. "Bilder", "Téléchargements") are found
        /// </summary>
        public static string UserDir(string key, string fallback)
        {
            try
            {
                string file = Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "user-dirs.dirs");
                if (File.Exists(file))
                {
                    foreach (string raw in File.ReadAllLines(file))
                    {
                        string line = raw.Trim();
                        if (!line.StartsWith($"XDG_{key}_DIR=")) continue;
                        string value = line[(line.IndexOf('=') + 1)..].Trim().Trim('"');
                        value = value.Replace("$HOME", Home);
                        if (Path.IsPathRooted(value)) return value;
                    }
                }
            }
            catch { }
            return Path.Combine(Home, fallback);
        }

        public static void EnsurePrivateDir(string dir)
        {
            Directory.CreateDirectory(dir);
            if (!OperatingSystem.IsWindows())
            {
                try { File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
                catch { }
            }
        }
    }
}
