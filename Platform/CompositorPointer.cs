using Tmds.DBus.Protocol;

namespace rans0m
{
    /// <summary>
    /// KDE Plasma on Wayland: KWin can tell us when the cursor moves. During the "don't move" phase we load a
    /// tiny KWin script that calls back into our D-Bus connection on every cursor move, then unload it.
    /// No extra permissions or packages needed.
    /// </summary>
    public static class KWinCursor
    {
        private const string ScriptName = "rans0m-cursor-watch";
        private const string ObjectPath = "/io/github/rans0m";
        private const string Interface = "io.github.rans0m.Watcher";

        private static bool _handlerAdded;
        private static Action? _onMove;
        private static int _session; // ignore callbacks/loads from an older spy phase

        public static bool Applicable => OperatingSystem.IsLinux() && Shell.IsWayland && Shell.IsDesktop("kde");

        public static async Task Start(Action onMove)
        {
            int session = Interlocked.Increment(ref _session);
            _onMove = onMove;
            try
            {
                DBusConnection? c = await SessionBus.Get();
                if (c == null || c.UniqueName == null) return;
                if (!_handlerAdded)
                {
                    c.AddMethodHandler(new Handler());
                    _handlerAdded = true;
                }

                Directory.CreateDirectory(Paths.CacheDir);
                string file = Path.Combine(Paths.CacheDir, "kwin-cursor-watch.js");
                File.WriteAllText(file,
                    "workspace.cursorPosChanged.connect(function () {\n" +
                    $"    callDBus(\"{c.UniqueName}\", \"{ObjectPath}\", \"{Interface}\", \"Moved\");\n" +
                    "});\n");

                await Unload();
                if (session != _session) return;
                await SessionBus.Call("org.kde.KWin", "/Scripting", "org.kde.kwin.Scripting", "loadScript", "ss",
                    (ref MessageWriter w) => { w.WriteString(file); w.WriteString(ScriptName); },
                    (m, _) => m.GetBodyReader().ReadInt32());
                await SessionBus.Call("org.kde.KWin", "/Scripting", "org.kde.kwin.Scripting", "start");
            }
            catch (Exception e)
            {
                Log.Write("KWin cursor watch failed: " + e.Message);
            }
        }

        public static async Task Stop()
        {
            Interlocked.Increment(ref _session);
            _onMove = null;
            try { await Unload(); } catch { }
        }

        private static Task<bool> Unload() =>
            SessionBus.Call("org.kde.KWin", "/Scripting", "org.kde.kwin.Scripting", "unloadScript", "s",
                (ref MessageWriter w) => w.WriteString(ScriptName), (m, _) => m.GetBodyReader().ReadBool());

        private class Handler : IPathMethodHandler
        {
            public string Path => ObjectPath;
            public bool HandlesChildPaths => false;

            public ValueTask HandleMethodAsync(MethodContext context)
            {
                if (context.Request.MemberAsString == "Moved") _onMove?.Invoke();
                if (!context.NoReplyExpected)
                {
                    using MessageWriter w = context.CreateReplyWriter(null!);
                    context.Reply(w.CreateMessage());
                }
                return default;
            }
        }
    }

    /// <summary>
    /// GNOME on Wayland: no app can read the pointer, so RANS0M installs a ~20 line GNOME Shell extension
    /// that answers one D-Bus call with the pointer position. GNOME only loads new extensions at login,
    /// so it works after logging out and back in once.
    /// </summary>
    public static class GnomePointer
    {
        public const string Uuid = "rans0m-pointer@rans0m.github.io";
        private const string Version = "1";

        public static bool Applicable => OperatingSystem.IsLinux() && Shell.IsWayland &&
            Shell.IsDesktop("gnome", "ubuntu", "unity", "pantheon", "budgie", "budgie-desktop", "gnome-classic", "gnome-flashback");

        public static bool Working { get; private set; }

        private static string ExtensionDir => Path.Combine(Paths.DataHome, "gnome-shell", "extensions", Uuid);

        public static async Task<(int X, int Y, uint Mods)?> Get()
        {
            try
            {
                return await SessionBus.Call("org.gnome.Shell", "/io/github/rans0m/Pointer", "io.github.rans0m.Pointer", "Get",
                    null, null, (m, _) =>
                    {
                        Reader r = m.GetBodyReader();
                        return ((int X, int Y, uint Mods)?)(r.ReadInt32(), r.ReadInt32(), r.ReadUInt32());
                    });
            }
            catch { return null; }
        }

        /// <summary>
        /// Installs/enables the helper extension and checks whether GNOME Shell has it loaded
        /// </summary>
        public static async Task EnsureReady()
        {
            if (!Applicable) return;
            try
            {
                Install();
                Enable();
                Working = await Get() != null;
                Log.Write("GNOME pointer helper: " + (Working ? "active" : "installed, needs a re-login"));
                if (!Working)
                {
                    Shell.Launch("notify-send", "-a", "RANS0M", "-i", "dialog-warning", "RANS0M",
                        "Log out and back in once so RANS0M can see your mouse on GNOME (Wayland). Until then it can't tell if you moved.");
                }
            }
            catch (Exception e)
            {
                Log.Write("GNOME helper setup failed: " + e.Message);
            }
        }

        private static void Install()
        {
            string versionFile = Path.Combine(ExtensionDir, ".rans0m-version");
            if (File.Exists(versionFile) && File.ReadAllText(versionFile).Trim() == Version) return;

            Directory.CreateDirectory(ExtensionDir);
            File.WriteAllText(Path.Combine(ExtensionDir, "metadata.json"), $$"""
                {
                  "uuid": "{{Uuid}}",
                  "name": "RANS0M pointer helper",
                  "description": "Lets RANS0M (the Doors A-90 desktop prank) see whether the mouse moved, which Wayland doesn't allow apps to do. Remove it by uninstalling RANS0M.",
                  "shell-version": ["45", "46", "47", "48", "49", "50", "51", "52"],
                  "url": "https://github.com/Ixars/ransomdoors"
                }
                """);
            File.WriteAllText(Path.Combine(ExtensionDir, "extension.js"), """
                import Gio from 'gi://Gio';
                import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';

                const IFACE = `<node>
                  <interface name="io.github.rans0m.Pointer">
                    <method name="Get">
                      <arg type="i" direction="out" name="x"/>
                      <arg type="i" direction="out" name="y"/>
                      <arg type="u" direction="out" name="mods"/>
                    </method>
                  </interface>
                </node>`;

                export default class Rans0mPointer extends Extension {
                    enable() {
                        this._dbus = Gio.DBusExportedObject.wrapJSObject(IFACE, this);
                        this._dbus.export(Gio.DBus.session, '/io/github/rans0m/Pointer');
                    }

                    disable() {
                        this._dbus?.unexport();
                        this._dbus = null;
                    }

                    Get() {
                        const [x, y, mods] = global.get_pointer();
                        return [x, y, mods];
                    }
                }
                """);
            File.WriteAllText(versionFile, Version);
        }

        private static void Enable()
        {
            // Works right away if the shell already knows the extension (e.g. after a re-login)
            if (Shell.Has("gnome-extensions") && Shell.Run("gnome-extensions", "enable", Uuid).Exit == 0) return;

            // Otherwise add it to the list GNOME Shell reads at login
            if (!Shell.Has("gsettings")) return;
            (int exit, string list) = Shell.Run("gsettings", "get", "org.gnome.shell", "enabled-extensions");
            if (exit != 0 || list.Contains(Uuid)) return;
            string inner = list.Replace("@as", "").Trim().TrimStart('[').TrimEnd(']').Trim();
            string updated = inner == "" ? $"['{Uuid}']" : $"[{inner}, '{Uuid}']";
            Shell.Run("gsettings", "set", "org.gnome.shell", "enabled-extensions", updated);
        }

        public static void Uninstall()
        {
            try
            {
                if (Shell.Has("gnome-extensions")) Shell.Run("gnome-extensions", "disable", Uuid);
                if (Shell.Has("gsettings"))
                {
                    (int exit, string list) = Shell.Run("gsettings", "get", "org.gnome.shell", "enabled-extensions");
                    if (exit == 0 && list.Contains(Uuid))
                    {
                        string updated = list.Replace($", '{Uuid}'", "").Replace($"'{Uuid}', ", "").Replace($"'{Uuid}'", "");
                        if (updated.Replace(" ", "") == "[]") updated = "@as []";
                        Shell.Run("gsettings", "set", "org.gnome.shell", "enabled-extensions", updated);
                    }
                }
                if (Directory.Exists(ExtensionDir)) Directory.Delete(ExtensionDir, true);
            }
            catch { }
        }
    }
}
