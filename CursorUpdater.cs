using SkiaSharp;

namespace rans0m
{
    /// <summary>
    /// Swaps the system arrow cursor for the infected one.
    /// Windows used SetSystemCursor; on Linux we write a tiny Xcursor theme (which inherits everything
    /// else from your current theme) and switch to it through the desktop's settings.
    /// Supported: GNOME family, Cinnamon, MATE, KDE Plasma, XFCE. Our own windows always get it.
    /// </summary>
    internal static class CursorUpdater
    {
        private const string ThemeName = "rans0m-infected";
        private static readonly object _lock = new();
        private static string ThemeDir => Path.Combine(Paths.DataHome, "icons", ThemeName);

        // Every name toolkits use for the regular arrow
        private static readonly string[] ArrowNames = { "left_ptr", "default", "arrow", "top_left_arrow", "left_arrow" };
        private static readonly int[] Sizes = { 24, 32, 48, 64, 96 };

        private static int _generation;

        public static void SetInfectedCursor()
        {
            int generation = Volatile.Read(ref _generation);
            Task.Run(() =>
            {
                lock (_lock)
                {
                    try
                    {
                        if (generation != _generation) return; // Restored before we even got to run
                        if (State.Load().Cursor != null) return;

                        string original = CurrentTheme() ?? "Adwaita";
                        if (original == ThemeName) return;
                        WriteTheme(original);

                        SavedSettings? saved = Apply(original);
                        if (saved != null) State.Update(s => s.Cursor = saved);
                    }
                    catch { }
                }
            });
        }

        public static void RestoreCursor()
        {
            Interlocked.Increment(ref _generation);
            lock (_lock)
            {
                try
                {
                    SavedSettings? saved = State.Load().Cursor;
                    if (saved != null) Restore(saved);
                    State.Update(s => s.Cursor = null);
                    if (Directory.Exists(ThemeDir)) Directory.Delete(ThemeDir, true);
                }
                catch { }
            }
        }

        // ---------------- THEME FILE ----------------

        private static void WriteTheme(string inherits)
        {
            using SKBitmap? src = IconImage.DecodeLargest(Global.GetBytesFromResource("infectedcursor.cur"));
            if (src == null) throw new InvalidDataException("cursor");

            string cursors = Path.Combine(ThemeDir, "cursors");
            Directory.CreateDirectory(cursors);
            File.WriteAllText(Path.Combine(ThemeDir, "index.theme"),
                $"[Icon Theme]\nName={ThemeName}\nComment=Temporary RANS0M cursor\nInherits={inherits}\n");

            byte[] xcursor = BuildXcursor(src);
            foreach (string name in ArrowNames)
                File.WriteAllBytes(Path.Combine(cursors, name), xcursor);
        }

        /// <summary>
        /// Xcursor file format (see man 3 Xcursor): header, table of contents, one image chunk per size
        /// </summary>
        private static byte[] BuildXcursor(SKBitmap src)
        {
            using MemoryStream ms = new MemoryStream();
            using BinaryWriter w = new BinaryWriter(ms);

            const uint ImageType = 0xfffd0002;
            int headerSize = 16, tocSize = 12 * Sizes.Length;

            w.Write("Xcur"u8.ToArray());
            w.Write((uint)headerSize);
            w.Write((uint)0x10000);
            w.Write((uint)Sizes.Length);

            uint position = (uint)(headerSize + tocSize);
            foreach (int size in Sizes)
            {
                w.Write(ImageType);
                w.Write((uint)size);
                w.Write(position);
                position += (uint)(36 + size * size * 4);
            }

            foreach (int size in Sizes)
            {
                using SKBitmap img = IconImage.Resize(src, size); // premultiplied BGRA == Xcursor's ARGB little-endian
                w.Write((uint)36);
                w.Write(ImageType);
                w.Write((uint)size);
                w.Write((uint)1);
                w.Write((uint)size);   // width
                w.Write((uint)size);   // height
                w.Write((uint)0);      // xhot (arrow tip, top-left)
                w.Write((uint)0);      // yhot
                w.Write((uint)0);      // delay
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        SKColor c = img.GetPixel(x, y); // unpremultiplied
                        uint a = c.Alpha;
                        uint r = c.Red * a / 255, g = c.Green * a / 255, b = c.Blue * a / 255;
                        w.Write((a << 24) | (r << 16) | (g << 8) | b);
                    }
            }

            w.Flush();
            return ms.ToArray();
        }

        // ---------------- DESKTOP BACKENDS ----------------

        private static (string Schema, string Key)? GSettingsKey()
        {
            if (Shell.IsDesktop("x-cinnamon", "cinnamon")) return ("org.cinnamon.desktop.interface", "cursor-theme");
            if (Shell.IsDesktop("mate")) return ("org.mate.peripherals-mouse", "cursor-theme");
            if (Shell.IsDesktop("gnome", "ubuntu", "unity", "budgie", "budgie-desktop", "pantheon", "gnome-classic", "gnome-flashback"))
                return ("org.gnome.desktop.interface", "cursor-theme");
            return null;
        }

        private static string? CurrentTheme()
        {
            if (Shell.IsDesktop("kde"))
            {
                foreach (string tool in new[] { "kreadconfig6", "kreadconfig5" })
                {
                    if (!Shell.Has(tool)) continue;
                    string v = Shell.Run(tool, "--file", "kcminputrc", "--group", "Mouse", "--key", "cursorTheme").Output;
                    return v == "" ? "breeze_cursors" : v;
                }
                return "breeze_cursors";
            }
            if (Shell.IsDesktop("xfce") && Shell.Has("xfconf-query"))
            {
                var (exit, v) = Shell.Run("xfconf-query", "-c", "xsettings", "-p", "/Gtk/CursorThemeName");
                return exit == 0 && v != "" ? v : "default";
            }
            if (GSettingsKey() is var (schema, key) && Shell.Has("gsettings"))
            {
                var (exit, v) = Shell.Run("gsettings", "get", schema, key);
                if (exit == 0) return Shell.Unquote(v);
            }
            return Environment.GetEnvironmentVariable("XCURSOR_THEME");
        }

        private static SavedSettings? Apply(string original)
        {
            if (Shell.IsDesktop("kde") && Shell.Has("plasma-apply-cursortheme"))
            {
                if (Shell.Run("plasma-apply-cursortheme", ThemeName).Exit == 0)
                    return new SavedSettings { Backend = "plasma", Values = { ["theme"] = original } };
            }
            if (Shell.IsDesktop("xfce") && Shell.Has("xfconf-query"))
            {
                if (Shell.Run("xfconf-query", "-c", "xsettings", "-p", "/Gtk/CursorThemeName", "-s", ThemeName).Exit == 0)
                    return new SavedSettings { Backend = "xfce", Values = { ["theme"] = original } };
            }
            if (GSettingsKey() is var (schema, key) && Shell.Has("gsettings"))
            {
                if (Shell.Run("gsettings", "set", schema, key, ThemeName).Exit == 0)
                    return new SavedSettings { Backend = "gsettings:" + schema + ":" + key, Values = { ["theme"] = original } };
            }
            return null;
        }

        private static void Restore(SavedSettings saved)
        {
            string theme = saved.Values.GetValueOrDefault("theme", "");
            if (theme == "" || theme == ThemeName) theme = "default";

            if (saved.Backend == "plasma") Shell.Run("plasma-apply-cursortheme", theme);
            else if (saved.Backend == "xfce") Shell.Run("xfconf-query", "-c", "xsettings", "-p", "/Gtk/CursorThemeName", "-s", theme);
            else if (saved.Backend.StartsWith("gsettings:"))
            {
                string[] parts = saved.Backend.Split(':');
                if (parts.Length == 3) Shell.Run("gsettings", "set", parts[1], parts[2], theme);
            }
        }
    }
}
