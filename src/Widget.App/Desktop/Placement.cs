using System.IO;
using System.Text.Json;

namespace Widget.App.Desktop;

/// Место виджета: монитор и доля его рабочей области, а не точки.
sealed record Placement(string Device, double X, double Y)
{
    public static readonly Placement Default = new("", 1, .35);

    public static Placement Load(string file)
    {
        try { return JsonSerializer.Deserialize<Placement>(File.ReadAllText(file)) ?? Default; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return Default; }
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try { File.WriteAllText(file, JsonSerializer.Serialize(this)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Widget.Core.State.ErrorLog.Write(Path.GetDirectoryName(file)!, Path.GetFileName(file), e.Message); }
    }

    /// Место закрытой фигуры в точках, масштаб и размеры рабочей области монитора.
    public (Native.Rect Figure, double Scale, Native.Rect Work) Resolve(double width, double minHeight, double maxHeight, double size)
    {
        var (info, scale) = Monitors().FirstOrDefault(m => m.Info.Device == Device) is { Scale: > 0 } saved
            ? saved
            : Monitors().FirstOrDefault(m => (m.Info.Flags & 1) != 0);
        // Монитор переключается, и Windows на миг не отдаёт ни одного. Потом придёт новое сообщение, и место посчитается заново.
        if (scale <= 0) (info, scale) = (new() { Work = new() { Right = 1920, Bottom = 1040 } }, 1);
        scale *= size;
        // Экран низкий – сначала укорачиваем фигуру, потом уменьшаем всё.
        var height = Math.Clamp(info.Work.Height / scale, minHeight, maxHeight);
        scale *= Math.Min(1, Math.Min(info.Work.Width / (width * scale), info.Work.Height / (height * scale)));
        int w = (int)(width * scale), h = (int)(height * scale);
        int x = info.Work.Left + (int)((info.Work.Width - w) * Math.Clamp(X, 0, 1));
        int y = info.Work.Top + (int)((info.Work.Height - h) * Math.Clamp(Y, 0, 1));
        return (new() { Left = x, Top = y, Right = x + w, Bottom = y + h }, scale, info.Work);
    }

    public static Placement From(Native.Rect r)
    {
        var w = Info(Native.MonitorFromPoint(new() { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 }, 2)).Info;
        return new(w.Device,
            Math.Clamp((r.Left - w.Work.Left) / (double)Math.Max(1, w.Work.Width - r.Width), 0, 1),
            Math.Clamp((r.Top - w.Work.Top) / (double)Math.Max(1, w.Work.Height - r.Height), 0, 1));
    }

    public static Native.Rect WorkOf(Native.Rect r) =>
        Info(Native.MonitorFromPoint(new() { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 }, 2)).Info.Work;

    public static double ScaleOf(Native.Rect r) => Info(Native.MonitorFromPoint(new() { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 }, 2)).Scale;

    /// Часть прямоугольника, которая попадает на его монитор.
    public static Native.Rect Clip(Native.Rect r)
    {
        var m = Info(Native.MonitorFromPoint(new() { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 }, 2)).Info.Monitor;
        return new() { Left = Math.Max(r.Left, m.Left), Top = Math.Max(r.Top, m.Top), Right = Math.Min(r.Right, m.Right), Bottom = Math.Min(r.Bottom, m.Bottom) };
    }

    static (Native.MonitorInfo Info, double Scale) Info(nint m)
    {
        var i = new Native.MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<Native.MonitorInfo>() };
        Native.GetMonitorInfoW(m, ref i);
        return (i, Native.GetDpiForMonitor(m, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1);
    }

    static IEnumerable<(Native.MonitorInfo Info, double Scale)> Monitors()
    {
        var list = new List<(Native.MonitorInfo, double)>();
        EnumDisplayMonitors(0, 0, (m, _, _, _) => { list.Add(Info(m)); return true; }, 0);
        return list;
    }

    delegate bool MonitorProc(nint m, nint dc, nint rect, nint data);
    [System.Runtime.InteropServices.DllImport("user32")]
    static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc p, nint data);
}
