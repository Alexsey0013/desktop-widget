using System.Numerics;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Mathematics;
using Widget.App.Graphics;
using Widget.Core.Layout;
using static System.MathF;
using Box = Widget.Core.Layout.Box;

namespace Widget.App.Looks;

/// Общие кисти всех обликов: плашка, свечение, бусина, знак, солнце, запись под мышью, число во сне, пометка режима.
/// Облик наследует их и рисует только своё.
abstract class Painter : IPainter
{
    protected readonly ID2D1DeviceContext _dc;
    protected readonly ID2D1Factory1 _factory;
    protected readonly TextFactory _text;
    readonly ID2D1SolidColorBrush _brush;
    readonly Star _star;
    readonly float _starSize;
    static readonly Vector3 Light = new(1, .84f, .46f);
    /// Свечение и бусина для каждого цвета из Palette.All.
    protected readonly ID2D1Bitmap1[] _glow, _beads;
    readonly Dictionary<string, ID2D1PathGeometry> _icons = [];
    /// Общая прозрачность всего, что рисуется сейчас.
    protected float _fade = 1;
    /// Во сне окно узкое, и фигура сдвигается в его середину.
    protected Matrix3x2 _base = Matrix3x2.Identity;
    string? _note; float _noteWide;

    protected Painter(GpuSurface surface, TextFactory text, float starSize)
    {
        (_dc, _factory, _text, _starSize) = (surface.Context, surface.Factory, text, starSize);
        _brush = _dc.CreateSolidColorBrush(new Color4(1, 1, 1, 1));
        _glow = [.. Palette.All.Select(k => Radial(64, new(32, 32), [(0, Shade(k, 1.7f), .95f), (.16f, Shade(k, 1.3f), .62f), (.4f, k, .16f), (1, k, 0)]))];
        // Тёмная бусина со светящейся кромкой, а не ровный цвет.
        _beads = [.. Palette.All.Select(k => Radial(32, new(12, 11), [(0, Shade(k, 1.55f), 1), (.3f, Shade(k, .62f), 1), (.72f, Shade(k, .2f), 1), (1, Shade(k, 1.2f), 1)]))];
        _star = new(surface, starSize);
    }

    public abstract void Prepare();
    public abstract void Draw();

    protected ID2D1Bitmap1 Radial(float size, Vector2 light, (float At, Vector3 Color, float Alpha)[] stops) => Bitmap(size, size, () =>
    {
        float r = size / 2;
        using var set = _dc.CreateGradientStopCollection([.. stops.Select(s => new GradientStop(s.At, new Color4(s.Color, s.Alpha)))]);
        using var b = _dc.CreateRadialGradientBrush(new RadialGradientBrushProperties(new(r, r), light - new Vector2(r, r), r, r), set);
        _dc.FillEllipse(new Ellipse(new(r, r), r, r), b);
    });

    protected static Vector3 Shade(Vector3 c, float l) => l <= 1 ? c * l : c + (Vector3.One - c) * Min(1, l - 1);
    protected ID2D1Brush Paint(Vector3 c, float alpha) { _brush.Color = new Color4(c, alpha * _fade); return _brush; }

    protected ID2D1Bitmap1 Bitmap(float w, float h, Action draw)
    {
        _dc.GetDpi(out var dpi, out _);
        var b = _dc.CreateBitmap(new SizeI((int)Ceiling(w * dpi / 96), (int)Ceiling(h * dpi / 96)), new BitmapProperties1(
            new PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), dpi, dpi, BitmapOptions.Target));
        _dc.Target = b;
        _dc.BeginDraw();
        _dc.Clear(new Color4(0, 0, 0, 0));
        draw();
        _dc.EndDraw().CheckError();
        _dc.Target = null;
        return b;
    }

    protected ID2D1PathGeometry Path(ReadOnlySpan<Vector2> p, bool closed)
    {
        var g = _factory.CreatePathGeometry();
        using var s = g.Open();
        s.BeginFigure(p[0], closed ? FigureBegin.Filled : FigureBegin.Hollow);
        for (int i = 1; i < p.Length; i++) s.AddLine(p[i]);
        s.EndFigure(closed ? FigureEnd.Closed : FigureEnd.Open);
        s.Close();
        return g;
    }

    protected ID2D1PathGeometry Icon(string name)
    {
        if (_icons.TryGetValue(name, out var ready)) return ready;
        var g = _factory.CreatePathGeometry();
        using (var s = g.Open())
        {
            foreach (var line in Icons.Get(name))
            {
                s.BeginFigure(line[0], FigureBegin.Hollow);
                for (int i = 1; i < line.Length; i++) s.AddLine(line[i]);
                s.EndFigure(FigureEnd.Open);
            }
            s.Close();
        }
        return _icons[name] = g;
    }

    /// Рисует картинку повёрнутой вокруг середины.
    protected void Turned(ID2D1Bitmap1 b, Vector2 p, float turn, float half, float alpha, Rect? src = null)
    {
        _dc.Transform = Matrix3x2.CreateRotation(turn) * Matrix3x2.CreateTranslation(p) * _base;
        Sprite(b, default, half, alpha, src);
        _dc.Transform = _base;
    }

    protected void Sprite(ID2D1Bitmap1 b, Vector2 p, float half, float alpha, Rect? src = null) =>
        _dc.DrawBitmap(b, new Rect(p.X - half, p.Y - half, 2 * half, 2 * half), alpha * _fade, InterpolationMode.Linear, src, null);

    protected void Glow(int color, Vector2 p, float r, float alpha)
    {
        _dc.PrimitiveBlend = PrimitiveBlend.Add;
        Sprite(_glow[color], p, r, alpha);
        _dc.PrimitiveBlend = PrimitiveBlend.SourceOver;
    }

    protected void Pill(Box b, float radius, Vector3 edge, float line, float fill)
    {
        var r = new RoundedRectangle { Rect = new(b.X, b.Y, b.Right, b.Bottom), RadiusX = radius, RadiusY = radius };
        _dc.FillRoundedRectangle(r, Paint(Palette.Hull, fill));
        if (line > 0) _dc.DrawRoundedRectangle(r, Paint(edge, line), 1.2f);
    }

    protected ID2D1StrokeStyle1 Dash(float[] lengths, float width, float offset) => _factory.CreateStrokeStyle(
        new StrokeStyleProperties1 { DashStyle = DashStyle.Custom, DashOffset = offset / width, MiterLimit = 10 }, [.. lengths.Select(l => l / width)]);

    protected static void Clear<T>(Dictionary<T, ID2D1Bitmap1> d) where T : notnull { foreach (var b in d.Values) b.Dispose(); d.Clear(); }

    /// Знак темы. size – сторона в единицах Windows.
    protected void Sign(string icon, Vector2 middle, float size, Vector3 color)
    {
        _dc.Transform = Matrix3x2.CreateScale(size / 24) * Matrix3x2.CreateTranslation(middle - new Vector2(size / 2)) * _base;
        _dc.DrawGeometry(Icon(icon), Paint(color, 1), 2.2f);
        _dc.Transform = _base;
    }

    /// Короткая подпись сбоку от точки: side −1 – слева, 1 – справа.
    protected void Say(string say, Vector2 at, int side, float gap, Vector3 color, float line, Vector3? ink = null)
    {
        float w = _text.Measure(say) + 20, x = side < 0 ? at.X - gap - w : at.X + gap;
        Pill(new(x, at.Y - 13, w, 26), 13, color, line, .92f);
        _text.Draw(_dc, say, false, new(x + 10, at.Y), Paint(ink ?? color, 1));
    }

    /// Рисует солнце или чёрную дыру в картинку. Вызывается из Prepare.
    protected void PrepareStar(LookInput input, float time)
    {
        if (input.CanWrite) _star.Render(time, input.Hover?.Kind == HitKind.Sun, input.Star == StarKind.BlackHole);
    }

    void Shine(Vector2 c) { float half = _starSize / 2; _dc.DrawBitmap(_star.Picture, new Rect(c.X - half, c.Y - half, 2 * half, 2 * half), 1, InterpolationMode.Linear, null, null); }

    /// Солнце или чёрная дыра: нажатие открывает поле для мысли.
    protected void Sun(LookInput input, Vector2 c, int side)
    {
        if (!input.CanWrite) return;
        Shine(c);
        if (input.Hover?.Kind == HitKind.Sun) Say(input.Writing ? "Закрыть поле" : "Записать мысль", c, side, 92, Light, .8f, Shade(Light, 1.5f));
    }

    /// Спящая фигура: солнце и сколько записей накопилось. Скиллы не считаются.
    protected void Count(LookInput input, Vector2 sun, Vector2 at)
    {
        if (input.CanWrite) Shine(sun);
        int n = input.Board.Sections.Where(s => s.Id != "skills").Sum(s => s.Count); bool hot = input.Hover?.Kind == HitKind.Wake;
        _text.Big(_dc, n.ToString(), true, at - new Vector2(0, 22), Paint(Palette.Hull, .55f), 9);
        _text.Big(_dc, n.ToString(), true, at - new Vector2(0, 22), Paint(hot ? Vector3.One : Palette.Ink, 1), 0);
        string say = hot ? "разбудить" : Plural(n);
        _text.Big(_dc, say, false, at + new Vector2(0, 62), Paint(Palette.Hull, .55f), 7);
        _text.Big(_dc, say, false, at + new Vector2(0, 62), Paint(hot ? Vector3.One : Palette.Ink, 1), 0);
    }

    static string Plural(int n) => n % 100 is >= 11 and <= 14 ? "записей" : (n % 10) switch { 1 => "запись", 2 or 3 or 4 => "записи", _ => "записей" };

    /// Запись под мышью, пока её несут в другую тему.
    protected void Ghost(LookInput input, int side, Func<string, float, string> cut)
    {
        if (input.Drag is not { } d) return;
        var c = Palette.Topic(d.Color); var text = cut(d.Title, 240); float w = _text.Measure(text) + 16;
        Glow(Palette.TopicIndex(d.Color), new(d.X, d.Y), 26, 1);
        Sprite(_beads[Palette.TopicIndex(d.Color)], new(d.X, d.Y), 11, 1);
        float x = d.X + (side > 0 ? 18 : -18 - w);
        Pill(new(x, d.Y - 12, w, 24), 7, c, 1, .94f);
        _text.Draw(_dc, text, false, new(x + 8, d.Y), Paint(Shade(c, 1.6f), 1));
    }

    /// Пометка под фигурой, например «Пробный режим».
    protected void Note(LookInput input, float middle, float top, float height)
    {
        if (input.Note is not { } note) return;
        if (_note != note) { _note = note; _noteWide = _text.Measure(note); }
        Pill(new(middle - _noteWide / 2 - 9, top, _noteWide + 18, height), 9, new(1, .77f, .36f), .6f, .85f);
        _text.Draw(_dc, note, false, new(middle - _noteWide / 2, top + height / 2), Paint(new Vector3(1, .82f, .5f), 1));
    }

    public virtual void Dispose()
    {
        foreach (var g in _icons.Values) g.Dispose();
        foreach (var b in _glow.Concat(_beads)) b.Dispose();
        _star.Dispose(); _brush.Dispose();
    }
}
