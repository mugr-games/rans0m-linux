namespace rans0m
{
    /// <summary>
    /// Appends to ~/.local/state/rans0m/rans0m.log (and stderr)
    /// </summary>
    public static class Log
    {
        private static readonly object _lock = new();
        public static bool ToConsole = true;

        public static void Write(string message)
        {
            string line = $"{DateTime.Now:HH:mm:ss.fff} {message}";
            lock (_lock)
            {
                if (ToConsole) try { Console.Error.WriteLine(line); } catch { }
                try
                {
                    Directory.CreateDirectory(Paths.StateDir);
                    File.AppendAllText(Path.Combine(Paths.StateDir, "rans0m.log"), line + Environment.NewLine);
                }
                catch { }
            }
        }
    }
}
