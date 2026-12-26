using System.Numerics;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using FontStyle = Vortice.DirectWrite.FontStyle;

namespace Widget.App.Graphics;

/// Шрифт и готовые строки. Не зависит от видеоустройства, поэтому переживает его потерю.
sealed class TextFactory : IDisposable
{
    readonly IDWriteFactory _write = DWrite.DWriteCreateFactory<IDWriteFactory>();
    readonly IDWriteTextFormat _plain, _bold, _plate, _count, _word;
    readonly Dictionary<(string, bool), IDWriteTextLayout> _ready = [];
    readonly Dictionary<char, (IDWriteTextLayout, float, float)> _glyphs = [];

    public TextFactory()
    {
        _plain = _write.CreateTextFormat("Bahnschrift", FontWeight.Normal, FontStyle.Normal, 14);
        _bold = _write.CreateTextFormat("Bahnschrift", FontWeight.SemiBold, FontStyle.Normal, 14);
        _plate = _write.CreateTextFormat("Bahnschrift", FontWeight.SemiBold, FontStyle.Normal, 15);
        // Для спящей фигуры: её окно рисуется уменьшенным втрое.
        _count = _write.CreateTextFormat("Bahnschrift", FontWeight.Bold, FontStyle.Normal, 124);
        _word = _write.CreateTextFormat("Bahnschrift", FontWeight.SemiBold, FontStyle.Normal, 46);
        foreach (var f in new[] { _plain, _bold, _plate, _count, _word }) f.WordWrapping = WordWrapping.NoWrap;
    }

    /// Ширина строки, с жирностью: обычная всегда не шире.
    public float Measure(string s)
    {
        using var l = _write.CreateTextLayout(s, _bold, 4000, 40);
        return l.Metrics.WidthIncludingTrailingWhitespace;
    }

    public (IDWriteTextLayout Layout, float Width, float Height) Glyph(char ch)
    {
        if (_glyphs.TryGetValue(ch, out var g)) return g;
        var l = _write.CreateTextLayout(ch == ' ' ? "\u00A0" : ch.ToString(), _plate, 100, 40);
        return _glyphs[ch] = (l, l.Metrics.WidthIncludingTrailingWhitespace, l.Metrics.Height);
    }

    /// Рисует строку, at – левый край и середина по высоте.
    public void Draw(ID2D1DeviceContext dc, string s, bool bold, Vector2 at, ID2D1Brush brush)
    {
        if (_ready.Count > 600) { foreach (var o in _ready.Values) o.Dispose(); _ready.Clear(); }
        if (!_ready.TryGetValue((s, bold), out var l)) l = _ready[(s, bold)] = _write.CreateTextLayout(s, bold ? _bold : _plain, 4000, 40);
        dc.DrawTextLayout(at - new Vector2(0, l.Metrics.Height / 2), l, brush);
    }

    /// Ширина крупного слова из Big.
    public float Word(string s) { using var l = _write.CreateTextLayout(s, _word, 4000, 200); return l.Metrics.Width; }

    /// Крупная надпись по середине at. halo – толщина тёмной каймы вокруг букв, 0 – сами буквы.
    public void Big(ID2D1DeviceContext dc, string s, bool number, Vector2 at, ID2D1Brush brush, float halo)
    {
        using var l = _write.CreateTextLayout(s, number ? _count : _word, 4000, 200);
        var p = at - new Vector2(l.Metrics.Width / 2, l.Metrics.Height / 2);
        if (halo == 0) { dc.DrawTextLayout(p, l, brush); return; }
        for (int i = 0; i < 12; i++) dc.DrawTextLayout(p + new Vector2(MathF.Cos(i * MathF.PI / 6), MathF.Sin(i * MathF.PI / 6)) * halo, l, brush);
    }

    public void Dispose()
    {
        foreach (var l in _ready.Values) l.Dispose();
        foreach (var (l, _, _) in _glyphs.Values) l.Dispose();
        _plain.Dispose(); _bold.Dispose(); _plate.Dispose(); _count.Dispose(); _word.Dispose(); _write.Dispose();
    }
}
