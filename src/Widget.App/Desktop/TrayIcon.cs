using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Widget.App.Desktop;

/// Значок у часов. Левое нажатие показывает виджет, правое – меню. Возвращается сам, если проводник перезапустился.
sealed class TrayIcon : IDisposable
{
    const int Message = 0x8001;
    readonly HwndSource _window = new(new HwndSourceParameters("Виджет ДНК: значок у часов") { WindowStyle = 0, Width = 0, Height = 0 });
    readonly uint _taskbar = RegisterWindowMessageW("TaskbarCreated");
    readonly nint _icon;
    public Action? Show, Menu;
    public nint Handle => _window.Handle;

    public TrayIcon()
    {
        var png = Picture();
        _icon = CreateIconFromResourceEx(png, png.Length, true, 0x30000, 0, 0, 0);
        _window.AddHook((nint _, int m, nint _, nint l, ref bool _) =>
        {
            if (m == _taskbar) Add();
            else if (m == Message && (l & 0xFFFF) == Native.WmLUp) Show?.Invoke();
            else if (m == Message && (l & 0xFFFF) == Native.WmRUp) Menu?.Invoke();
            return 0;
        });
        Add();
    }

    Data Make() => new() { Size = Marshal.SizeOf<Data>(), Window = _window.Handle, Id = 1, Flags = 7, Message = Message, Icon = _icon, Tip = "Виджет ДНК" };
    void Add() { var d = Make(); Shell_NotifyIconW(0, ref d); }

    /// Две нити и перекладины: видно и в 16 точках, на светлой и тёмной панели.
    static byte[] Picture()
    {
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(11, 18, 30)), null, new Rect(0, 0, 32, 32), 7, 7);
            Pen Line(byte r, byte g, byte b, double w) => new(new SolidColorBrush(Color.FromRgb(r, g, b)), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            foreach (var y in new[] { 7.5, 24.5 }) d.DrawLine(Line(150, 170, 195, 2), new(11, y), new(21, y));
            d.DrawGeometry(null, Line(255, 186, 51, 3.4), Geometry.Parse("M9 4C9 12 23 20 23 28"));
            d.DrawGeometry(null, Line(51, 204, 255, 3.4), Geometry.Parse("M23 4C23 12 9 20 9 28"));
        }
        var b = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32); b.Render(v);
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b));
        using var s = new MemoryStream(); e.Save(s); return s.ToArray();
    }

    public void Dispose()
    {
        var d = Make(); Shell_NotifyIconW(2, ref d);
        if (_icon != 0) DestroyIcon(_icon);
        _window.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Data
    {
        public int Size; public nint Window; public uint Id, Flags; public int Message; public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? Title;
        public uint InfoFlags; public Guid Guid; public nint Balloon;
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint act, ref Data d);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32")] static extern nint CreateIconFromResourceEx(byte[] bits, int size, bool icon, uint version, int w, int h, uint flags);
    [DllImport("user32")] static extern bool DestroyIcon(nint icon);
}
