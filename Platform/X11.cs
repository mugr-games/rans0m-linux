using System.Runtime.InteropServices;

namespace rans0m
{
    /// <summary>
    /// Our own Xlib connection, used for what Avalonia doesn't expose:
    /// click-through windows, global pointer/keyboard state and re-raising the overlay.
    /// Works on X11 and on Wayland through XWayland (Avalonia itself runs on XWayland there).
    /// </summary>
    public static class X11
    {
        private const string LibX11 = "libX11.so.6";
        private const string LibXext = "libXext.so.6";

        [DllImport(LibX11)] private static extern IntPtr XOpenDisplay(IntPtr name);
        [DllImport(LibX11)] private static extern IntPtr XDefaultRootWindow(IntPtr dpy);
        [DllImport(LibX11)] private static extern int XFlush(IntPtr dpy);
        [DllImport(LibX11)] private static extern int XRaiseWindow(IntPtr dpy, IntPtr w);
        [DllImport(LibX11)] private static extern int XFree(IntPtr data);
        [DllImport(LibX11)] private static extern int XQueryKeymap(IntPtr dpy, byte[] keys);
        [DllImport(LibX11)]
        private static extern int XQueryPointer(IntPtr dpy, IntPtr w, out IntPtr root, out IntPtr child,
            out int rootX, out int rootY, out int winX, out int winY, out uint mask);
        [DllImport(LibX11)]
        private static extern int XQueryTree(IntPtr dpy, IntPtr w, out IntPtr root, out IntPtr parent,
            out IntPtr children, out uint count);
        [DllImport(LibXext)]
        private static extern void XShapeCombineRectangles(IntPtr dpy, IntPtr w, int destKind, int xOff, int yOff,
            IntPtr rects, int n, int op, int ordering);

        private const int ShapeInput = 2, ShapeSet = 0, Unsorted = 0;

        private static readonly object _lock = new();
        private static IntPtr _display;
        private static bool _tried;

        public static bool Available
        {
            get
            {
                if (!OperatingSystem.IsLinux() && !OperatingSystem.IsFreeBSD()) return false;
                lock (_lock)
                {
                    if (!_tried)
                    {
                        _tried = true;
                        try { _display = XOpenDisplay(IntPtr.Zero); }
                        catch { _display = IntPtr.Zero; }
                    }
                    return _display != IntPtr.Zero;
                }
            }
        }

        /// <summary>
        /// Gives the window (and its children) an empty input shape so every click goes through it
        /// (WS_EX_TRANSPARENT equivalent)
        /// </summary>
        public static void MakeClickThrough(IntPtr window)
        {
            if (!Available || window == IntPtr.Zero) return;
            lock (_lock)
            {
                try
                {
                    ApplyEmptyInput(window, 0);
                    XFlush(_display);
                }
                catch { }
            }
        }

        private static void ApplyEmptyInput(IntPtr w, int depth)
        {
            XShapeCombineRectangles(_display, w, ShapeInput, 0, 0, IntPtr.Zero, 0, ShapeSet, Unsorted);
            if (depth > 4) return;
            if (XQueryTree(_display, w, out _, out _, out IntPtr children, out uint count) != 0 && children != IntPtr.Zero)
            {
                for (int i = 0; i < count; i++)
                    ApplyEmptyInput(Marshal.ReadIntPtr(children, i * IntPtr.Size), depth + 1);
                XFree(children);
            }
        }

        public static void Raise(IntPtr window)
        {
            if (!Available || window == IntPtr.Zero) return;
            lock (_lock)
            {
                try { XRaiseWindow(_display, window); XFlush(_display); }
                catch { }
            }
        }

        public static (int X, int Y)? PointerPosition()
        {
            if (!Available) return null;
            lock (_lock)
            {
                try
                {
                    if (XQueryPointer(_display, XDefaultRootWindow(_display), out _, out _, out int x, out int y, out _, out _, out _) != 0)
                        return (x, y);
                }
                catch { }
                return null;
            }
        }

        /// <summary>
        /// 256-bit map of which keycodes are currently held down
        /// </summary>
        public static byte[]? Keymap()
        {
            if (!Available) return null;
            lock (_lock)
            {
                try
                {
                    byte[] keys = new byte[32];
                    XQueryKeymap(_display, keys);
                    return keys;
                }
                catch { return null; }
            }
        }
    }
}
