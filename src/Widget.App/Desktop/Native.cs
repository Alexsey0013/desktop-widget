using System.Runtime.InteropServices;

namespace Widget.App.Desktop;

/// Функции Windows, которыми пользуется виджет.
static class Native
{
    public delegate nint WndProc(nint h, uint msg, nint w, nint l);
    public delegate bool EnumProc(nint h, nint l);

    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MonitorInfo
    {
        public int Size; public Rect Monitor, Work; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WndClass
    {
        public uint Size, Style; public nint Proc; public int ClsExtra, WndExtra;
        public nint Instance, Icon, Cursor, Background; public string? Menu; public string Name; public nint IconSm;
    }

    public const int GwlStyle = -16, GwlExStyle = -20, GwlOwner = -8;
    public const uint WsPopup = 0x80000000;
    public const uint ExTransparent = 0x20, ExToolWindow = 0x80, ExLayered = 0x80000,
        ExNoRedirection = 0x200000, ExNoActivate = 0x08000000, ExTopmost = 8;
    public const uint SwpNoSize = 1, SwpNoMove = 2, SwpNoActivate = 0x10, SwpFrameChanged = 0x20, SwpNoOwnerZ = 0x200;
    public const uint WmDestroy = 2, WmPosChanging = 0x46, WmMouseActivate = 0x21, WmDisplayChange = 0x7E,
        WmDpiChanged = 0x2E0, WmHotKey = 0x312, WmLDown = 0x201, WmLUp = 0x202, WmMouseMove = 0x200, WmCaptureChanged = 0x215, WmActivate = 6, WmKeyDown = 0x100, WmMouseWheel = 0x20A, WmRUp = 0x205;
    public static readonly nint Top = 0, Bottom = 1, Topmost = -1, NoTopmost = -2;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(nint h, [Out] char[] s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassExW(ref WndClass c);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint p);
    [DllImport("user32")] public static extern nint DefWindowProcW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] public static extern bool DestroyWindow(nint h);
    [DllImport("user32")] public static extern bool ShowWindow(nint h, int cmd);
    [DllImport("user32")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] public static extern nint GetWindowLongPtrW(nint h, int i);
    [DllImport("user32")] public static extern nint SetWindowLongPtrW(nint h, int i, nint v);
    [DllImport("user32")] public static extern bool SetLayeredWindowAttributes(nint h, uint key, byte alpha, uint flags);
    [DllImport("user32")] public static extern int SetWindowRgn(nint h, nint rgn, bool redraw);
    [DllImport("gdi32")] public static extern nint CreateEllipticRgn(int l, int t, int r, int b);
    [DllImport("gdi32")] public static extern nint CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32")] public static extern int CombineRgn(nint dst, nint a, nint b, int mode);
    [DllImport("gdi32")] public static extern bool DeleteObject(nint o);
    [DllImport("user32")] public static extern bool GetCursorPos(out Point p);
    [DllImport("user32")] public static extern bool GetWindowRect(nint h, out Rect r);
    [DllImport("user32")] public static extern uint GetDpiForWindow(nint h);
    [DllImport("user32")] public static extern nint MonitorFromPoint(Point p, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfoW(nint m, ref MonitorInfo i);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(nint m, int type, out uint x, out uint y);
    [DllImport("user32")] public static extern bool RegisterHotKey(nint h, int id, uint mod, uint key);
    [DllImport("user32")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(nint h, [Out] char[] s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindowW(string? cls, string? name);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindowExW(nint parent, nint after, string? cls, string? name);
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc p, nint l);
    [DllImport("user32")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] public static extern bool IsWindow(nint h);
    [DllImport("user32")] public static extern nint WindowFromPoint(Point p);
    [DllImport("user32")] public static extern bool IsIconic(nint h);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32")] public static extern nint SetCapture(nint h);
    [DllImport("user32")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern uint GetDoubleClickTime();
    [DllImport("user32")] public static extern nint LoadCursorW(nint inst, nint id);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandleW(string? n);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint h, int a, out int v, int size);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint h, int a, out Rect v, int size);

    public static string ClassOf(nint h)
    {
        var s = new char[128];
        return new string(s, 0, GetClassNameW(h, s, s.Length));
    }

    /// Окно рабочего стола, внутри которого лежат значки. В разных версиях Windows это Progman или WorkerW.
    public static nint DesktopHost()
    {
        var progman = FindWindowW("Progman", null);
        if (FindWindowExW(progman, 0, "SHELLDLL_DefView", null) != 0) return progman;
        nint found = 0;
        EnumWindows((h, _) =>
        {
            if (ClassOf(h) != "WorkerW" || FindWindowExW(h, 0, "SHELLDLL_DefView", null) == 0) return true;
            found = h;
            return false;
        }, 0);
        return found != 0 ? found : progman;
    }
}
