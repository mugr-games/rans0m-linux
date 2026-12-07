using System.Net.Sockets;
using System.Text;

namespace rans0m
{
    /// <summary>
    /// Lets a second launch talk to the running instance (open the config window / quit).
    /// Needed on desktops without a tray (stock GNOME): launching RANS0M again, or the app icon's
    /// right-click actions, is how you reach the settings there.
    /// </summary>
    public static class Ipc
    {
        private static string SocketPath => Path.Combine(Paths.StateDir, "control.sock");
        private static Socket? _listener;

        public static bool TrySend(string command)
        {
            try
            {
                using Socket s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                s.Connect(new UnixDomainSocketEndPoint(SocketPath));
                s.Send(Encoding.UTF8.GetBytes(command + "\n"));
                return true;
            }
            catch { return false; }
        }

        public static void Listen(Action<string> onCommand)
        {
            try
            {
                Paths.EnsurePrivateDir(Paths.StateDir);
                if (File.Exists(SocketPath)) File.Delete(SocketPath);
                _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                _listener.Bind(new UnixDomainSocketEndPoint(SocketPath));
                _listener.Listen(4);

                Task.Run(async () =>
                {
                    while (true)
                    {
                        try
                        {
                            using Socket client = await _listener.AcceptAsync();
                            byte[] buf = new byte[64];
                            int n = await client.ReceiveAsync(buf, SocketFlags.None);
                            string cmd = Encoding.UTF8.GetString(buf, 0, n).Trim();
                            if (cmd != "") onCommand(cmd);
                        }
                        catch (ObjectDisposedException) { break; }
                        catch { }
                    }
                });
            }
            catch (Exception e) { Log.Write("control socket unavailable: " + e.Message); }
        }

        public static void Close()
        {
            try { _listener?.Dispose(); } catch { }
            try { if (File.Exists(SocketPath)) File.Delete(SocketPath); } catch { }
        }
    }
}
