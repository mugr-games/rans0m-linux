using System.Diagnostics;

namespace rans0m
{
    /// <summary>
    /// Small helpers to run desktop tools (gsettings, xfconf-query, plasma-apply-*, ...)
    /// </summary>
    public static class Shell
    {
        public static bool Has(string command)
        {
            string? path = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrEmpty(path)) return false;
            foreach (string dir in path.Split(Path.PathSeparator))
            {
                try
                {
                    if (File.Exists(Path.Combine(dir, command))) return true;
                }
                catch { }
            }
            return false;
        }

        /// <summary>
        /// Runs a program (no shell) and returns its exit code and trimmed stdout. -1 if it couldn't start.
        /// </summary>
        public static (int Exit, string Output) Run(string file, params string[] args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                foreach (string a in args) psi.ArgumentList.Add(a);

                using Process? p = Process.Start(psi);
                if (p == null) return (-1, "");
                Task<string> stdout = p.StandardOutput.ReadToEndAsync();
                _ = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(8000))
                {
                    try { p.Kill(true); } catch { }
                    return (-1, "");
                }
                return (p.ExitCode, stdout.Result.Trim());
            }
            catch { return (-1, ""); }
        }

        /// <summary>
        /// Starts a detached program and doesn't wait for it
        /// </summary>
        public static void Launch(string file, params string[] args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file) { UseShellExecute = false };
                foreach (string a in args) psi.ArgumentList.Add(a);
                Process.Start(psi)?.Dispose();
            }
            catch { }
        }

        /// <summary>
        /// Lower-cased XDG_CURRENT_DESKTOP entries, e.g. ["kde"], ["ubuntu","gnome"], ["hyprland"]
        /// </summary>
        public static string[] Desktops =>
            (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? Environment.GetEnvironmentVariable("DESKTOP_SESSION") ?? "")
            .ToLowerInvariant().Split(':', StringSplitOptions.RemoveEmptyEntries);

        public static bool IsDesktop(params string[] names) => Desktops.Any(d => names.Contains(d));

        public static bool IsWayland =>
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ||
            Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland";

        /// <summary>
        /// Strips the quotes gsettings puts around strings
        /// </summary>
        public static string Unquote(string s)
        {
            s = s.Trim();
            if (s.Length >= 2 && (s[0] == '\'' || s[0] == '"') && s[^1] == s[0]) s = s[1..^1];
            return s;
        }
    }
}
