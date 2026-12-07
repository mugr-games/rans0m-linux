using System.Text.Json;

namespace rans0m
{
    /// <summary>
    /// Everything RANS0M changed on the system, persisted so it can be undone even after a crash/kill.
    /// Replaces the HKCU\Software\RANSOM registry key of the Windows version.
    /// </summary>
    public class SavedSettings
    {
        public string Backend { get; set; } = "";
        public Dictionary<string, string> Values { get; set; } = new();
    }

    public class StateData
    {
        public List<string> GoldCoins { get; set; } = new();
        public List<string> GoldDirectories { get; set; } = new();
        public SavedSettings? Wallpaper { get; set; }
        public SavedSettings? Cursor { get; set; }
        public bool MimeRegistered { get; set; }
    }

    public static class State
    {
        private static readonly object _lock = new();
        private static string FilePath => Path.Combine(Paths.StateDir, "state.json");

        public static StateData Load()
        {
            lock (_lock)
            {
                try
                {
                    if (File.Exists(FilePath))
                        return JsonSerializer.Deserialize<StateData>(File.ReadAllText(FilePath)) ?? new();
                }
                catch { }
                return new();
            }
        }

        public static void Update(Action<StateData> change)
        {
            lock (_lock)
            {
                StateData data = Load();
                change(data);
                try
                {
                    Paths.EnsurePrivateDir(Paths.StateDir);
                    string tmp = FilePath + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
                    File.Move(tmp, FilePath, true);
                }
                catch { }
            }
        }
    }
}
