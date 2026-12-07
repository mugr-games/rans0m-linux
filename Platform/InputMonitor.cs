using System.Runtime.InteropServices;

namespace rans0m
{
    /// <summary>
    /// Detects mouse movement / key presses anywhere on the desktop during RANSOM's "don't move" phase.
    /// Replaces the Windows low-level keyboard hook + Cursor.Position.
    ///
    ///  - evdev (/dev/input/event*): works on X11 *and* Wayland, but needs read access to the devices
    ///    (user in the 'input' group).
    ///  - X11 polling (XQueryPointer/XQueryKeymap): no permissions needed, works on X11. On Wayland it only
    ///    sees the pointer while it's over XWayland windows.
    /// Both run together when available; either one noticing input counts.
    /// </summary>
    public static class InputMonitor
    {
        private static volatile bool _spying;
        private static volatile bool _activity;
        private static bool _started;
        private static readonly List<FileStream> _devices = new();

        public static int EvdevDeviceCount => _devices.Count;

        /// <summary>
        /// True when we probably can't see input on this session
        /// (Wayland, no evdev access, and no compositor helper)
        /// </summary>
        public static bool IsDegraded => OperatingSystem.IsLinux() && Shell.IsWayland && _devices.Count == 0
                                         && !KWinCursor.Applicable && !GnomePointer.Working;

        public static string Describe() =>
            $"evdev devices: {_devices.Count}, X11: {X11.Available}, KWin watcher: {UseKWin}, GNOME helper: {GnomePointer.Working}, wayland: {Shell.IsWayland}";

        private static bool UseKWin => _devices.Count == 0 && KWinCursor.Applicable;

        public static void Start()
        {
            if (_started) return;
            _started = true;
            if (OperatingSystem.IsLinux()) StartEvdev();
        }

        // ---------------- SPY PHASE ----------------

        private static CancellationTokenSource? _pollCts;

        public static void BeginSpy()
        {
            _activity = false;
            _spying = true;

            _pollCts?.Cancel();
            _pollCts = new CancellationTokenSource();
            CancellationToken token = _pollCts.Token;

            // Polls the pointer (X11 / GNOME helper / Win32) and the X11 keymap
            Task.Run(async () =>
            {
                (int, int, uint)? startPointer = await PointerAsync();
                byte[]? startKeys = X11.Keymap();
                while (!token.IsCancellationRequested && _spying)
                {
                    try { await Task.Delay(15, token); } catch { break; }

                    (int, int, uint)? now = await PointerAsync();
                    if (startPointer != null && now != null && now != startPointer) _activity = true;

                    byte[]? keys = X11.Keymap();
                    if (startKeys != null && keys != null && NewKeyDown(startKeys, keys)) _activity = true;
                }
            });

            // KDE Wayland: KWin reports cursor moves to us
            if (UseKWin) _ = KWinCursor.Start(() => { if (_spying) _activity = true; });
        }

        /// <returns>true if the user moved the mouse or pressed a key since BeginSpy()</returns>
        public static bool EndSpy()
        {
            _spying = false;
            _pollCts?.Cancel();
            if (UseKWin) _ = KWinCursor.Stop();
            return _activity;
        }

        private static bool NewKeyDown(byte[] before, byte[] now)
        {
            for (int i = 0; i < 32; i++)
                if ((now[i] & ~before[i]) != 0) return true;
            return false;
        }

        /// <summary>
        /// Pointer position (+ keyboard modifiers when the source knows them)
        /// </summary>
        private static async Task<(int, int, uint)?> PointerAsync()
        {
            if (OperatingSystem.IsWindows())
                return GetCursorPos(out POINT p) ? (p.X, p.Y, 0u) : null;

            if (GnomePointer.Working)
            {
                var g = await GnomePointer.Get();
                // Only keyboard modifier bits (shift/lock/ctrl/alt/super), not mouse buttons
                if (g != null) return (g.Value.X, g.Value.Y, g.Value.Mods & 0xFF);
            }

            (int X, int Y)? x = X11.PointerPosition();
            return x == null ? null : (x.Value.X, x.Value.Y, 0u);
        }

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);

        // ---------------- EVDEV ----------------

        private const ushort EV_KEY = 1, EV_REL = 2, EV_ABS = 3;
        private const ushort BTN_MISC = 0x100;

        private static void StartEvdev()
        {
            foreach (string path in KeyboardAndMouseDevices())
            {
                try
                {
                    FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, false);
                    _devices.Add(fs);
                    new Thread(() => ReadLoop(fs)) { IsBackground = true, Name = "evdev " + path }.Start();
                }
                catch { } // No permission (not in the 'input' group) - fine, X11 polling still works
            }
        }

        /// <summary>
        /// Picks keyboards and mice/touchpads from /proc/bus/input/devices (skipping gamepads, which
        /// constantly report jittery axes)
        /// </summary>
        private static IEnumerable<string> KeyboardAndMouseDevices()
        {
            string[] lines;
            try { lines = File.ReadAllLines("/proc/bus/input/devices"); }
            catch { yield break; }

            foreach (string line in lines)
            {
                if (!line.StartsWith("H: Handlers=")) continue;
                string[] handlers = line["H: Handlers=".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                bool isMouse = handlers.Any(h => h.StartsWith("mouse"));
                bool isKbd = handlers.Contains("kbd") && !handlers.Any(h => h.StartsWith("js"));
                if (!isMouse && !isKbd) continue;

                string? ev = handlers.FirstOrDefault(h => h.StartsWith("event"));
                if (ev != null) yield return "/dev/input/" + ev;
            }
        }

        private static void ReadLoop(FileStream fs)
        {
            // struct input_event: struct timeval (2 longs) + u16 type + u16 code + s32 value
            int timeSize = IntPtr.Size * 2;
            int size = timeSize + 8;
            byte[] buf = new byte[size * 64];

            try
            {
                while (true)
                {
                    int read = fs.Read(buf, 0, buf.Length);
                    if (read <= 0) break;
                    if (!_spying) continue;

                    for (int off = 0; off + size <= read; off += size)
                    {
                        ushort type = BitConverter.ToUInt16(buf, off + timeSize);
                        ushort code = BitConverter.ToUInt16(buf, off + timeSize + 2);
                        int value = BitConverter.ToInt32(buf, off + timeSize + 4);

                        bool moved =
                            (type == EV_KEY && code < BTN_MISC && value == 1) ||        // keyboard key down
                            (type == EV_REL && (code == 0 || code == 1) && value != 0) || // REL_X / REL_Y
                            (type == EV_ABS && (code == 0 || code == 1));                // touchpad / tablet X/Y

                        if (moved) { _activity = true; break; }
                    }
                }
            }
            catch { }
        }
    }
}
