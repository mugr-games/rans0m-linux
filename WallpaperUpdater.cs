using System.Text.RegularExpressions;
using SkiaSharp;

namespace rans0m
{
    /// <summary>
    /// Turns the desktop background dark red during a ransom, and puts the original back.
    /// There's no single wallpaper API on Linux, so this supports the common desktops:
    /// GNOME (and Ubuntu/Budgie/Pantheon/Unity), Cinnamon, MATE, KDE Plasma, XFCE, swww (Hyprland/sway...) and feh.
    /// The original values are saved in the state file so they're restored even after a crash.
    /// </summary>
    internal static class WallpaperUpdater
    {
        private static readonly object _lock = new();
        private static string RedPath => Path.Combine(Paths.CacheDir, "darkred_wallpaper.png");

        private static int _generation;

        public static void SetDarkRedWallpaper()
        {
            int generation = Volatile.Read(ref _generation);
            Task.Run(() =>
            {
                lock (_lock)
                {
                    try
                    {
                        if (generation != _generation) return; // Restored before we even got to run
                        if (State.Load().Wallpaper != null) return; // Already red (and the original is saved)

                        Directory.CreateDirectory(Paths.CacheDir);
                        using (SKBitmap bmp = new SKBitmap(1920, 1080))
                        {
                            bmp.Erase(new SKColor(50, 0, 0));
                            IconImage.SavePng(bmp, RedPath);
                        }

                        SavedSettings? saved = Apply(RedPath);
                        if (saved != null) State.Update(s => s.Wallpaper = saved);
                    }
                    catch { }
                }
            });
        }

        public static void RestoreWallpaper()
        {
            Interlocked.Increment(ref _generation);
            lock (_lock)
            {
                try
                {
                    SavedSettings? saved = State.Load().Wallpaper;
                    if (saved != null) Restore(saved);
                    State.Update(s => s.Wallpaper = null);
                    if (File.Exists(RedPath)) File.Delete(RedPath);
                }
                catch { }
            }
        }

        // ---------------- BACKENDS ----------------

        private static readonly (string Schema, string[] Keys)[] GSettingsBackends =
        {
            ("org.cinnamon.desktop.background", new[] { "picture-uri" }),
            ("org.mate.background", new[] { "picture-filename" }),
            ("org.gnome.desktop.background", new[] { "picture-uri", "picture-uri-dark" }),
        };

        private static SavedSettings? Apply(string image)
        {
            string uri = new Uri(image).AbsoluteUri;

            // KDE Plasma
            if (Shell.IsDesktop("kde"))
            {
                SavedSettings saved = new SavedSettings { Backend = "plasma" };
                foreach (var (id, plugin, img) in ReadPlasmaDesktops())
                {
                    saved.Values[$"{id}.plugin"] = plugin;
                    saved.Values[$"{id}.image"] = img;
                }

                bool applied = false;
                try
                {
                    SessionBus.EvaluatePlasmaScript(
                        "desktops().forEach(function (d) {" +
                        " d.wallpaperPlugin = 'org.kde.image';" +
                        " d.currentConfigGroup = ['Wallpaper', 'org.kde.image', 'General'];" +
                        $" d.writeConfig('Image', {Js(uri)});" +
                        " d.reloadConfig(); });").GetAwaiter().GetResult();
                    applied = true;
                }
                catch (Exception e) { Log.Write("plasma wallpaper script failed: " + e.Message); }

                if (!applied && Shell.Has("plasma-apply-wallpaperimage"))
                    applied = Shell.Run("plasma-apply-wallpaperimage", image).Exit == 0;
                if (applied) return saved;
            }

            // XFCE (one property per monitor/workspace)
            if (Shell.IsDesktop("xfce") && Shell.Has("xfconf-query"))
            {
                SavedSettings saved = new SavedSettings { Backend = "xfce" };
                string list = Shell.Run("xfconf-query", "-c", "xfce4-desktop", "-l").Output;
                foreach (string prop in list.Split('\n').Select(p => p.Trim()).Where(p => p.EndsWith("/last-image")))
                {
                    saved.Values[prop] = Shell.Run("xfconf-query", "-c", "xfce4-desktop", "-p", prop).Output;
                    Shell.Run("xfconf-query", "-c", "xfce4-desktop", "-p", prop, "-s", image);
                }
                if (saved.Values.Count > 0) return saved;
            }

            // GNOME family (gsettings)
            if (Shell.Has("gsettings"))
            {
                foreach (var (schema, keys) in GSettingsBackends)
                {
                    bool matches = schema switch
                    {
                        "org.cinnamon.desktop.background" => Shell.IsDesktop("x-cinnamon", "cinnamon"),
                        "org.mate.background" => Shell.IsDesktop("mate"),
                        _ => Shell.IsDesktop("gnome", "ubuntu", "unity", "budgie", "budgie-desktop", "pantheon", "gnome-classic", "gnome-flashback"),
                    };
                    if (!matches) continue;

                    SavedSettings saved = new SavedSettings { Backend = "gsettings:" + schema };
                    foreach (string key in keys)
                    {
                        (int exit, string value) = Shell.Run("gsettings", "get", schema, key);
                        if (exit != 0) continue;
                        saved.Values[key] = Shell.Unquote(value);
                        Shell.Run("gsettings", "set", schema, key, key == "picture-filename" ? image : uri);
                    }
                    if (saved.Values.Count > 0) return saved;
                }
            }

            // swww (Hyprland, sway, niri, river...)
            if (Shell.Has("swww"))
            {
                (int exit, string query) = Shell.Run("swww", "query");
                if (exit == 0)
                {
                    Match m = Regex.Match(query, @"image:\s*(\S.*)$", RegexOptions.Multiline);
                    if (Shell.Run("swww", "img", "--transition-type", "none", image).Exit == 0)
                        return new SavedSettings { Backend = "swww", Values = { ["image"] = m.Success ? m.Groups[1].Value.Trim() : "" } };
                }
            }

            // feh (i3, bspwm, openbox...). ~/.fehbg restores whatever was set before.
            string fehbg = Path.Combine(Paths.Home, ".fehbg");
            if (!Shell.IsWayland && Shell.Has("feh") && File.Exists(fehbg))
            {
                if (Shell.Run("feh", "--no-fehbg", "--bg-fill", image).Exit == 0)
                    return new SavedSettings { Backend = "feh", Values = { ["script"] = fehbg } };
            }

            return null; // Unsupported desktop, the rest of the ransom still works
        }

        private static void Restore(SavedSettings saved)
        {
            string backend = saved.Backend;
            if (backend == "plasma")
            {
                RestorePlasma(saved);
            }
            else if (backend == "xfce")
            {
                foreach (var (prop, value) in saved.Values)
                    Shell.Run("xfconf-query", "-c", "xfce4-desktop", "-p", prop, "-s", value);
            }
            else if (backend.StartsWith("gsettings:"))
            {
                string schema = backend["gsettings:".Length..];
                foreach (var (key, value) in saved.Values)
                    Shell.Run("gsettings", "set", schema, key, value);
            }
            else if (backend == "swww")
            {
                string image = saved.Values.GetValueOrDefault("image", "");
                if (File.Exists(image)) Shell.Run("swww", "img", "--transition-type", "none", image);
            }
            else if (backend == "feh")
            {
                Shell.Run("sh", saved.Values.GetValueOrDefault("script", Path.Combine(Paths.Home, ".fehbg")));
            }
        }

        private static string Js(string value) =>
            "'" + value.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\n", "") + "'";

        private static string PlasmaDefaultWallpaper()
        {
            foreach (string name in new[] { "Next", "Mountain", "Flow" })
            {
                string dir = Path.Combine("/usr/share/wallpapers", name);
                if (Directory.Exists(dir)) return new Uri(dir + "/").AbsoluteUri;
            }
            return "";
        }

        private static void RestorePlasma(SavedSettings saved)
        {
            string fallback = PlasmaDefaultWallpaper();
            List<string> parts = new();
            foreach (string key in saved.Values.Keys.Where(k => k.EndsWith(".plugin")))
            {
                string id = key[..^".plugin".Length];
                if (!int.TryParse(id, out _)) continue;
                string plugin = saved.Values[key];
                string img = saved.Values.GetValueOrDefault(id + ".image", "");
                if (img == "") img = fallback; // Plasma's default wallpaper was never written to the config
                parts.Add(
                    $"var d = desktopById({id}); if (d) {{" +
                    " d.currentConfigGroup = ['Wallpaper', 'org.kde.image', 'General'];" +
                    (img != "" ? $" d.writeConfig('Image', {Js(img)});" : "") +
                    $" d.wallpaperPlugin = {Js(plugin)};" +
                    " d.reloadConfig(); }");
            }

            if (parts.Count == 0)
            {
                // Couldn't read the old config: go back to the default wallpaper on every desktop
                parts.Add("desktops().forEach(function (d) { d.wallpaperPlugin = 'org.kde.image';" +
                          " d.currentConfigGroup = ['Wallpaper', 'org.kde.image', 'General'];" +
                          (fallback != "" ? $" d.writeConfig('Image', {Js(fallback)});" : "") +
                          " d.reloadConfig(); });");
            }

            try
            {
                SessionBus.EvaluatePlasmaScript(string.Join("\n", parts)).GetAwaiter().GetResult();
            }
            catch (Exception e)
            {
                Log.Write("plasma wallpaper restore failed: " + e.Message);
                string first = saved.Values.Where(kv => kv.Key.EndsWith(".image") && kv.Value != "").Select(kv => kv.Value).FirstOrDefault() ?? fallback;
                if (first.StartsWith("file://")) first = new Uri(first).LocalPath;
                if (first != "" && Shell.Has("plasma-apply-wallpaperimage")) Shell.Run("plasma-apply-wallpaperimage", first);
            }
        }

        /// <summary>
        /// Every desktop containment's wallpaper plugin and image, from plasma-org.kde.plasma.desktop-appletsrc
        /// </summary>
        private static List<(int Id, string Plugin, string Image)> ReadPlasmaDesktops()
        {
            Dictionary<int, (string? Plugin, string? Image, bool IsDesktop)> found = new();
            try
            {
                string file = Path.Combine(Paths.Home, ".config", "plasma-org.kde.plasma.desktop-appletsrc");
                if (!File.Exists(file)) return new();

                int? id = null;
                string group = "";
                foreach (string raw in File.ReadLines(file))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("["))
                    {
                        // e.g. [Containments][1]  or  [Containments][1][Wallpaper][org.kde.image][General]
                        Match m = Regex.Match(line, @"^\[Containments\]\[(\d+)\](.*)$");
                        id = m.Success ? int.Parse(m.Groups[1].Value) : null;
                        group = m.Success ? m.Groups[2].Value : "";
                        continue;
                    }
                    if (id == null) continue;

                    found.TryGetValue(id.Value, out var entry);
                    if (group == "")
                    {
                        if (line.StartsWith("wallpaperplugin=")) { entry.Plugin = line["wallpaperplugin=".Length..]; entry.IsDesktop = true; }
                        else if (line.StartsWith("plugin=") && line["plugin=".Length..] is "org.kde.plasma.folder" or "org.kde.desktopcontainment")
                            entry.IsDesktop = true;
                    }
                    else if (group == "[Wallpaper][org.kde.image][General]" && line.StartsWith("Image="))
                    {
                        entry.Image = line["Image=".Length..];
                    }
                    found[id.Value] = entry;
                }
            }
            catch { }

            return found.Where(kv => kv.Value.IsDesktop)
                .Select(kv => (kv.Key, kv.Value.Plugin ?? "org.kde.image", kv.Value.Image ?? ""))
                .ToList();
        }
    }
}
