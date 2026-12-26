namespace Widget.App.Desktop;

/// Видно ли виджет хоть немного. Полностью закрытый не рисуется.
static class Visibility
{
    public static bool IsCovered(nint self, Native.Rect me)
    {
        var left = new List<Native.Rect> { me };
        Native.GetWindowThreadProcessId(self, out var mine);
        Native.EnumWindows((h, _) =>
        {
            if (h == self) return false;           // дальше идут окна под виджетом
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            Native.GetWindowThreadProcessId(h, out var pid);
            if (pid == mine) return true;
            // Полупрозрачные и скрытые системой окна ничего не закрывают.
            if ((Native.GetWindowLongPtrW(h, Native.GwlExStyle) & (nint)(Native.ExLayered | Native.ExTransparent | Native.ExNoRedirection)) != 0) return true;
            if (Native.DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
            if (Native.DwmGetWindowAttribute(h, 9, out Native.Rect r, 16) != 0) return true;
            left = left.SelectMany(p => Subtract(p, r)).ToList();
            return left.Count > 0;
        }, 0);
        return left.Count == 0;
    }

    static IEnumerable<Native.Rect> Subtract(Native.Rect a, Native.Rect b)
    {
        int l = Math.Max(a.Left, b.Left), t = Math.Max(a.Top, b.Top), r = Math.Min(a.Right, b.Right), d = Math.Min(a.Bottom, b.Bottom);
        if (l >= r || t >= d) { yield return a; yield break; }
        if (a.Top < t) yield return new() { Left = a.Left, Top = a.Top, Right = a.Right, Bottom = t };
        if (d < a.Bottom) yield return new() { Left = a.Left, Top = d, Right = a.Right, Bottom = a.Bottom };
        if (a.Left < l) yield return new() { Left = a.Left, Top = t, Right = l, Bottom = d };
        if (r < a.Right) yield return new() { Left = r, Top = t, Right = a.Right, Bottom = d };
    }
}
