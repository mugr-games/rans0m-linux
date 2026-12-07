using Tmds.DBus.Protocol;

namespace rans0m
{
    /// <summary>
    /// Our own session D-Bus connection (Tmds.DBus.Protocol, which Avalonia already ships).
    /// Used to talk to KWin, Plasma and GNOME Shell.
    /// </summary>
    public delegate void ArgWriter(ref MessageWriter writer);

    public static class SessionBus
    {
        private static Task<DBusConnection?>? _connecting;

        public static Task<DBusConnection?> Get() => _connecting ??= ConnectAsync();

        private static async Task<DBusConnection?> ConnectAsync()
        {
            if (!OperatingSystem.IsLinux()) return null;
            try
            {
                string? address = DBusAddress.Session;
                if (string.IsNullOrEmpty(address)) return null;
                DBusConnection c = new DBusConnection(address);
                await c.ConnectAsync();
                return c;
            }
            catch (Exception e)
            {
                Log.Write("session bus unavailable: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// Calls a method and reads the reply. Throws on D-Bus errors.
        /// </summary>
        public static async Task<T> Call<T>(string destination, string path, string iface, string member,
            string? signature, ArgWriter? writeArgs, MessageValueReader<T> readReply)
        {
            DBusConnection c = await Get() ?? throw new InvalidOperationException("no session bus");
            MessageBuffer message = Build(c, destination, path, iface, member, signature, writeArgs);
            return await c.CallMethodAsync(message, readReply, null);
        }

        public static async Task Call(string destination, string path, string iface, string member,
            string? signature = null, ArgWriter? writeArgs = null)
        {
            DBusConnection c = await Get() ?? throw new InvalidOperationException("no session bus");
            MessageBuffer message = Build(c, destination, path, iface, member, signature, writeArgs);
            await c.CallMethodAsync(message);
        }

        // Kept out of the async methods: MessageWriter is a ref struct
        private static MessageBuffer Build(DBusConnection c, string destination, string path, string iface, string member,
            string? signature, ArgWriter? writeArgs)
        {
            MessageWriter w = c.GetMessageWriter();
            try
            {
                w.WriteMethodCallHeader(destination, path, iface, member, signature, MessageFlags.None);
                writeArgs?.Invoke(ref w);
                return w.CreateMessage();
            }
            finally { w.Dispose(); }
        }

        /// <summary>
        /// Broadcasts a signal on the session bus
        /// </summary>
        public static async Task Signal(string path, string iface, string member, string? signature = null, ArgWriter? writeArgs = null)
        {
            DBusConnection? c = await Get();
            if (c == null) return;
            c.TrySendMessage(BuildSignal(c, path, iface, member, signature, writeArgs));
        }

        private static MessageBuffer BuildSignal(DBusConnection c, string path, string iface, string member,
            string? signature, ArgWriter? writeArgs)
        {
            MessageWriter w = c.GetMessageWriter();
            try
            {
                w.WriteSignalHeader(null, path, iface, member, signature);
                writeArgs?.Invoke(ref w);
                return w.CreateMessage();
            }
            finally { w.Dispose(); }
        }

        /// <summary>
        /// Runs a Plasma shell script (same mechanism plasma-apply-wallpaperimage uses)
        /// </summary>
        public static Task EvaluatePlasmaScript(string script) =>
            Call("org.kde.plasmashell", "/PlasmaShell", "org.kde.PlasmaShell", "evaluateScript", "s", (ref MessageWriter w) => w.WriteString(script));
    }
}
