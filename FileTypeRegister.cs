using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;
using SkiaSharp;

namespace rans0m
{
    /// <summary>
    /// Gives .gold1-6/.crucifix files their coin icons in file managers.
    /// Windows version: HKCU\Software\Classes + DefaultIcon. Linux: a shared-mime-info package and
    /// hicolor mimetype icons in ~/.local/share.
    /// </summary>
    public static class FileTypeRegister
    {
        private static readonly (string Ext, string Asset, string Comment)[] Types =
        {
            (".gold1", "Gold/Gold1.ico", "Gold coin (10)"),
            (".gold2", "Gold/Gold2.ico", "Gold coin (50)"),
            (".gold3", "Gold/Gold3.ico", "Gold coin (100)"),
            (".gold4", "Gold/Gold4.ico", "Gold coin (150)"),
            (".gold5", "Gold/Gold5.ico", "Gold coin (200)"),
            (".gold6", "Gold/HoneyPot.ico", "Honey pot (500)"),
            (".crucifix", "crucifix.ico", "Crucifix"),
        };

        private static readonly int[] IconSizes = { 32, 48, 64, 128, 256 };

        private static string MimeDir => Path.Combine(Paths.DataHome, "mime");
        private static string MimePackage => Path.Combine(MimeDir, "packages", "rans0m.xml");
        private static string IconTheme => Path.Combine(Paths.DataHome, "icons", "hicolor");

        private static string MimeType(string ext) => "application/x-rans0m-" + ext.TrimStart('.');
        private static string IconName(string ext) => MimeType(ext).Replace('/', '-');

        public static void RegisterAll()
        {
            if (OperatingSystem.IsWindows()) { RegisterWindows(); return; }
            if (!OperatingSystem.IsLinux()) return;
            try
            {
                StringBuilder xml = new StringBuilder();
                xml.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
                xml.AppendLine("<!-- Created by rans0m, removed when it closes -->");
                xml.AppendLine("<mime-info xmlns=\"http://www.freedesktop.org/standards/shared-mime-info\">");

                foreach (var (ext, asset, comment) in Types)
                {
                    xml.AppendLine($"  <mime-type type=\"{MimeType(ext)}\">");
                    xml.AppendLine($"    <comment>{comment}</comment>");
                    xml.AppendLine($"    <icon name=\"{IconName(ext)}\"/>");
                    xml.AppendLine($"    <glob pattern=\"*{ext}\" weight=\"100\"/>");
                    xml.AppendLine("  </mime-type>");

                    using SKBitmap? icon = IconImage.DecodeLargest(Global.GetBytesFromResource(asset));
                    if (icon == null) continue;
                    foreach (int size in IconSizes)
                    {
                        string dir = Path.Combine(IconTheme, $"{size}x{size}", "mimetypes");
                        Directory.CreateDirectory(dir);
                        using SKBitmap scaled = IconImage.Resize(icon, size);
                        IconImage.SavePng(scaled, Path.Combine(dir, IconName(ext) + ".png"));
                    }
                }
                xml.AppendLine("</mime-info>");

                Directory.CreateDirectory(Path.GetDirectoryName(MimePackage)!);
                File.WriteAllText(MimePackage, xml.ToString());
                State.Update(s => s.MimeRegistered = true);

                Refresh();
                Log.Write("file icons registered");
            }
            catch (Exception e)
            {
                Log.Write("couldn't register file icons: " + e.Message);
            }
        }

        /// <summary>
        /// Removes the mime package and every icon we wrote
        /// </summary>
        public static void UnregisterAll()
        {
            if (OperatingSystem.IsWindows()) { UnregisterWindows(); return; }
            if (!OperatingSystem.IsLinux()) return;
            bool hadAnything = false;
            try
            {
                if (File.Exists(MimePackage)) { File.Delete(MimePackage); hadAnything = true; }
                foreach (var (ext, _, _) in Types)
                {
                    foreach (int size in IconSizes)
                    {
                        string file = Path.Combine(IconTheme, $"{size}x{size}", "mimetypes", IconName(ext) + ".png");
                        if (File.Exists(file)) { File.Delete(file); hadAnything = true; }
                    }
                }
            }
            catch { }

            if (hadAnything || State.Load().MimeRegistered) Refresh();
            State.Update(s => s.MimeRegistered = false);
        }

        private static void Refresh()
        {
            if (Shell.Has("update-mime-database")) Shell.Run("update-mime-database", MimeDir);

            // GTK (Nautilus, Nemo, Caja, Thunar) trusts a stale icon-theme.cache over the files next to it
            string gtkCache = Path.Combine(IconTheme, "icon-theme.cache");
            if (File.Exists(gtkCache))
            {
                if (Shell.Has("gtk-update-icon-cache")) Shell.Run("gtk-update-icon-cache", "-f", "-q", "-t", IconTheme);
                else try { File.Delete(gtkCache); } catch { }
            }

            // Icon loaders notice new icons by the theme directories' mtimes
            DateTime now = DateTime.UtcNow;
            foreach (int size in IconSizes)
            {
                Touch(Path.Combine(IconTheme, $"{size}x{size}", "mimetypes"), now);
                Touch(Path.Combine(IconTheme, $"{size}x{size}"), now);
            }
            Touch(IconTheme, now);
            Touch(Path.GetDirectoryName(IconTheme)!, now);

            if (Shell.IsDesktop("kde"))
            {
                // KDE (Dolphin) keeps its own mime/service cache...
                foreach (string sycoca in new[] { "kbuildsycoca6", "kbuildsycoca5" })
                    if (Shell.Has(sycoca)) { Shell.Run(sycoca); break; }
                // ...and an icon cache that running apps drop on this signal (KIconLoader::emitChange)
                try
                {
                    SessionBus.Signal("/KIconLoader", "org.kde.KIconLoader", "iconChanged", "i",
                        (ref Tmds.DBus.Protocol.MessageWriter w) => w.WriteInt32(0)).Wait(3000);
                }
                catch { }
            }
        }

        private static void Touch(string dir, DateTime when)
        {
            try { if (Directory.Exists(dir)) Directory.SetLastWriteTimeUtc(dir, when); } catch { }
        }

        // -------------------- Windows (same as the original) --------------------

        private static string WinIconDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "rans0m", "icons");
        private static string ProgId(string ext) => "rans0m" + ext;

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
        private const int SHCNE_ASSOCCHANGED = 0x08000000;

        [SupportedOSPlatform("windows")]
        private static void RegisterWindows()
        {
            try
            {
                Directory.CreateDirectory(WinIconDir);
                foreach (var (ext, asset, comment) in Types)
                {
                    string icon = Path.Combine(WinIconDir, ProgId(ext) + ".ico");
                    File.WriteAllBytes(icon, Global.GetBytesFromResource(asset));

                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ext))
                        k.SetValue("", ProgId(ext));
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId(ext)))
                        k.SetValue("", comment);
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId(ext) + @"\DefaultIcon"))
                        k.SetValue("", icon);
                }
                State.Update(s => s.MimeRegistered = true);
                SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
                Log.Write("file icons registered");
            }
            catch (Exception e)
            {
                Log.Write("couldn't register file icons: " + e.Message);
            }
        }

        [SupportedOSPlatform("windows")]
        private static void UnregisterWindows()
        {
            bool hadAnything = false;
            foreach (var (ext, _, _) in Types)
            {
                try
                {
                    using (RegistryKey? k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + ext))
                    {
                        if (k == null || k.GetValue("") as string != ProgId(ext)) continue; // not ours
                    }
                    Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + ext, false);
                    Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + ProgId(ext), false);
                    hadAnything = true;
                }
                catch { }
            }
            try { if (Directory.Exists(WinIconDir)) Directory.Delete(WinIconDir, true); } catch { }
            if (hadAnything) SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
            State.Update(s => s.MimeRegistered = false);
        }
    }
}
