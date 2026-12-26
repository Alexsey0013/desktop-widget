using System.Numerics;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using Widget.App.Graphics;
using Widget.Core.Layout;
using Widget.Core.Model;
using static System.MathF;
using Box = Widget.Core.Layout.Box;

namespace Widget.App.Looks.Dna;

/// Рисует ДНК по готовой расстановке. Кубики, бусины, знаки и таблички готовятся заранее в видеопамяти.
sealed class DnaRenderer : Painter
{
    const int Yaws = 48, Lights = 4, Sizes = 2, NodeYaws = 5;
    const float Cell = 26, Node = 44, PlateH = 84, Band = DnaLayout.Band, Ry = DnaLayout.Ry;
    readonly DnaLayout _l;
    readonly ID2D1StrokeStyle _round;
    readonly ID2D1RadialGradientBrush _haze;
    readonly ID2D1PathGeometry[] _arcs = new ID2D1PathGeometry[6];
    /// Обводки колец, которые не меняются: готовятся один раз, а не считаются процессором каждый кадр.
    readonly ID2D1DeviceContext1 _dc1;
    readonly ID2D1GeometryRealization[] _rims = new ID2D1GeometryRealization[6];
    static readonly float[] Rims = [11, 4.5f, 1.5f];
    readonly ID2D1Bitmap1 _cubes;
    readonly Dictionary<(string Text, int Section, bool On), ID2D1Bitmap1> _plates = [];
    readonly Dictionary<(string Icon, int Color, bool On, int Yaw), ID2D1Bitmap1> _nodes = [];
    readonly Dictionary<(int Color, bool On), ID2D1Bitmap1> _wheels = [];
    /// Шестерёнка в нитке: место, поворот, радиус зацепления и ступенька (−1 у маленьких).
    readonly record struct Cog(float V, RailPoint At, float Turn, float Radius, int Row);
    readonly List<Cog>[] _chain = [[], []];
    readonly Dictionary<int, float>[] _big = [[], []];
    readonly List<float> _along = [];
    readonly List<(float Z, int Kind, int A, int B)> _order = [];
    readonly float _rx;

    public float Height => _l.Height;

    public DnaRenderer(GpuSurface surface, DnaLayout layout, TextFactory text) : base(surface, text, DnaLayout.StarSize)
    {
        (_l, _rx) = (layout, layout.Rx);
        _round = _factory.CreateStrokeStyle(new StrokeStyleProperties { LineJoin = LineJoin.Round });
        using (var stops = _dc.CreateGradientStopCollection([
            new GradientStop(0, new Color4(Palette.Hull, .9f)), new GradientStop(.62f, new Color4(Palette.Hull, .74f)), new GradientStop(1, new Color4(Palette.Hull, 0))]))
            _haze = _dc.CreateRadialGradientBrush(new RadialGradientBrushProperties(new(0, 0), new(0, 0), 230, _l.Span / 2), stops);
        float[] factors = [1, 1.13f, .88f];
        for (int i = 0; i < 3; i++) { _arcs[i * 2] = Arc(factors[i], false, _rx, Ry); _arcs[i * 2 + 1] = Arc(factors[i], true, _rx, Ry); }
        _dc1 = _dc.QueryInterface<ID2D1DeviceContext1>();
        for (int i = 0; i < 6; i++) _rims[i] = _dc1.CreateStrokedGeometryRealization(_arcs[i % 2], .1f / surface.Scale, Rims[i / 2], null);
        _cubes = Bitmap(Cell * Yaws * Sizes, Cell * Lights * Palette.FirstTopic, () =>
        {
            for (int c = 0; c < Palette.FirstTopic; c++) for (int l = 0; l < Lights; l++) for (int s = 0; s < Sizes; s++) for (int y = 0; y < Yaws; y++)
                Solid(new(Cell * (y + s * Yaws) + Cell / 2, Cell * (l + c * Lights) + Cell / 2), s == 0 ? 6.6f : 8f,
                    y * PI / 2 / Yaws, Palette.All[c], .5f + .5f * l / (Lights - 1));
        });
    }

    ID2D1PathGeometry Arc(float m, bool front, float Rx, float Ry)
    {
        var p = new Vector2[41];
        for (int i = 0; i <= 40; i++) { var t = (front ? -PI / 2 : PI / 2) + PI * i / 40; p[i] = new(Sin(t) * Rx * m, Cos(t) * Ry * m); }
        return Path(p, false);
    }

    void Solid(Vector2 c, float r, float yaw, Vector3 color, float light)
    {
        bool big = r > 10;
        switch (Palette.Skin)
        {
            case SkinKind.Organism: Alive(c, r * 1.2f, yaw, color, light); break;
            // Оборот кубика – 90°, двенадцатигранника – 72°.
            case SkinKind.Dodecahedron: Faceted(big ? Gem.Facing : Gem.Dodecahedron, c, r * (big ? FacingSize : 1.36f), big ? yaw : yaw * .8f, color, light); break;
            case SkinKind.Octahedron: Faceted(Gem.Octahedron, c, r * 1.55f, yaw, color, light); break;
            case SkinKind.Gears: Wheel(c, big ? 18 : Pitch, color, light); break;
            default: Cube(c, r, yaw, color, light); break;
        }
    }

    const float FacingSize = 1.46f, Pitch = 10.4f;
    const int Teeth = 8;
    /// Радиан в секунду: четверть оборота примерно за четыре секунды.
    const float OwnSpin = .4f;

    /// Шестерёнка. r – радиус, на котором она касается соседней: зубья выступают за него, впадины уходят внутрь.
    void Wheel(Vector2 c, float r, Vector3 color, float light)
    {
        var p = new Vector2[Teeth * 4]; float root = r * .82f, top = r * 1.17f, step = 2 * PI / Teeth;
        Vector2 At(float a, float R) => c + new Vector2(Cos(a), Sin(a)) * R;
        for (int i = 0; i < Teeth; i++)
        {
            float a = i * step;
            (p[i * 4], p[i * 4 + 1], p[i * 4 + 2], p[i * 4 + 3]) = (At(a - step * .3f, root), At(a - step * .14f, top), At(a + step * .14f, top), At(a + step * .3f, root));
        }
        using var g = Path(p, true);
        using var stops = _dc.CreateGradientStopCollection([new GradientStop(0, new Color4(Shade(color, .1f * light), 1)),
            new GradientStop(.6f, new Color4(Shade(color, .26f * light), 1)), new GradientStop(1, new Color4(Shade(color, .72f * light), 1))]);
        using var b = _dc.CreateRadialGradientBrush(new RadialGradientBrushProperties(c, new(0, 0), top, top), stops);
        _dc.FillGeometry(g, b);
        _dc.DrawGeometry(g, Paint(Shade(color, 1.25f * light), 1), r > 14 ? 1.2f : .9f);
        float hole = r * (r > 14 ? .62f : .34f);
        _dc.FillEllipse(new Ellipse(c, hole, hole), Paint(Palette.Hull, 1));
        _dc.DrawEllipse(new Ellipse(c, hole, hole), Paint(Shade(color, 1.05f * light), 1), 1);
    }

    /// Шестерёнки одной нитки сверху вниз: большие стоят на ступеньках, между ними ровно умещаются маленькие.
    /// Зуб каждой попадает во впадину соседней, поэтому соседние крутятся в разные стороны.
    void Mesh()
    {
        for (int side = 0; side < 2; side++)
        {
            var chain = _chain[side]; chain.Clear(); _big[side].Clear();
            float from = _l.First, R = 0; int row = 0;
            chain.Add(new(from, _l.Rail(from, side), 0, R = BigRadius(_l.Rows[0], side), 0));
            for (int i = 1; i <= _l.Rows.Count; i++)
            {
                bool end = i == _l.Rows.Count; var r = end ? _l.Rows[^1] : _l.Rows[i];
                if (!end && (r.Orbit || r.Plus || Open(r) <= .4f || _l.Edge(r) <= 0)) continue;
                if (end && row == i - 1) break;
                float next = end ? 0 : BigRadius(r, side);
                Fill(side, from, r.V, R, next);
                if (!end) chain.Add(new(r.V, _l.Rail(r.V, side), 0, next, i));
                (from, R, row) = (r.V, next, i);
            }
            float turn = _l.Time * (side == 0 ? .5f : -.5f);
            for (int i = 0; i < chain.Count; i++)
            {
                if (i > 0) { var d = chain[i].At.P - chain[i - 1].At.P; turn = IEEERemainder(2 * Atan2(d.Y, d.X) + PI - turn - PI / Teeth, 2 * PI); }
                chain[i] = chain[i] with { Turn = turn };
                if (chain[i].Row >= 0) _big[side][chain[i].Row] = turn;
            }
        }
    }

    /// Маленькие шестерёнки между двумя большими: число зависит только от высоты, чтобы при повороте фигуры они не мигали.
    void Fill(int side, float from, float to, float before, float after)
    {
        const int Parts = 6; int steps = Math.Max(2, (int)((to - from) * Parts)); float length = 0; _along.Clear(); var last = _l.Rail(from, side).P; _along.Add(0);
        for (int i = 1; i <= steps; i++) { var p = _l.Rail(from + (to - from) * i / steps, side).P; length += (p - last).Length(); _along.Add(length); last = p; }
        int n = (int)Round(((to - from) * _l.Gap - (before + after) / BigScale) / 14); if (n <= 0) return;
        float r = Max(2, (length - before - after) / (2 * n)); int k = 1;
        for (int i = 0; i < n; i++)
        {
            float at = before + r * (2 * i + 1);
            while (k < steps && _along[k] < at) k++;
            float v = from + (to - from) * (k - 1 + Math.Clamp((at - _along[k - 1]) / Max(.001f, _along[k] - _along[k - 1]), 0, 1)) / steps;
            _chain[side].Add(new(v, _l.Rail(v, side), 0, r, -1));
        }
    }

    const float BigScale = .97f;
    float Half(Row r, int side) => Node / 2 * (.88f + .12f * _l.Rail(r.V, side).Scale) * (.3f + .7f * Open(r));
    float BigRadius(Row r, int side) => Half(r, side) * 18 / (Node / 2);

    static Vector3 Turn(Vector3 v, float yaw)
    {
        float a = v.X * Cos(yaw) + v.Z * Sin(yaw), z = v.Z * Cos(yaw) - v.X * Sin(yaw);
        return new(a, v.Y * .94f + z * .34f, z * .94f - v.Y * .34f);
    }

    /// Многогранник из тёмного стекла со светящимися рёбрами.
    void Faceted(Gem gem, Vector2 c, float r, float yaw, Vector3 color, float light)
    {
        foreach (var (normal, points) in gem.Faces)
        {
            var n = Turn(normal, yaw);
            if (n.Z <= .02f) continue;
            Face([.. points.Select(p => { var t = Turn(p, yaw); return c + new Vector2(t.X, t.Y) * r; })], n, color, light, r > 14);
        }
    }

    /// Одна грань: свет падает слева сверху и гаснет к нижнему краю.
    void Face(Vector2[] p, Vector3 n, Vector3 color, float light, bool big)
    {
        float l = light * (.3f + .85f * Max(0, -.35f * n.X - .55f * n.Y + .75f * n.Z));
        Vector2 low = p.Aggregate(Vector2.Min), high = p.Aggregate(Vector2.Max);
        using var g = Path(p, true);
        using var stops = _dc.CreateGradientStopCollection([new GradientStop(0, new Color4(Shade(color, l * .85f), 1)),
            new GradientStop(.45f, new Color4(Shade(color, l * .36f), 1)), new GradientStop(1, new Color4(Shade(color, l * .14f + .03f), 1))]);
        using var b = _dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(low, high), stops);
        _dc.FillGeometry(g, b);
        _dc.DrawGeometry(g, Paint(Shade(color, Min(1.7f, (.75f + .6f * l) * light)), 1), big ? 1.2f : .9f, _round);
    }

    /// Живая клетка: прозрачная оболочка с яркой кромкой, внутри ядро, которое уходит в сторону при повороте.
    void Alive(Vector2 c, float r, float yaw, Vector3 color, float light)
    {
        void Fill(Vector2 at, float R, Vector2 shine, params (float At, Vector3 Color, float Alpha)[] stops)
        {
            using var set = _dc.CreateGradientStopCollection([.. stops.Select(s => new GradientStop(s.At, new Color4(s.Color, s.Alpha)))]);
            using var b = _dc.CreateRadialGradientBrush(new RadialGradientBrushProperties(at, shine, R, R), set);
            _dc.FillEllipse(new Ellipse(at, R, R), b);
        }
        Fill(c, r, new(-r * .3f, -r * .35f), (0, Shade(color, .5f * light), 1), (.55f, Shade(color, .22f * light), 1), (.86f, Shade(color, .4f * light), 1), (1, Shade(color, .95f * light), 1));
        // На больших клетках место ядра занимает знак темы.
        if (r < 12) Fill(c + new Vector2(Sin(yaw * 4) * r * .22f, r * .08f), r * .42f, new(-r * .1f, -r * .12f), (0, Shade(color, 1.5f * light), .95f), (1, Shade(color, .8f * light), .25f));
        _dc.DrawEllipse(new Ellipse(c, r, r), Paint(Shade(color, 1.15f * light), 1), r > 10 ? 1.3f : .8f);
        _dc.FillEllipse(new Ellipse(c + new Vector2(-r * .38f, -r * .5f), r * .24f, r * .13f), Paint(Vector3.One, .55f * light));
    }

    /// Тёмный кубик со светящимися рёбрами.
    void Cube(Vector2 c, float r, float yaw, Vector3 color, float light)
    {
        Vector3 T(Vector3 v) => Turn(v, yaw);
        (Vector3 N, Vector3 U, Vector3 V)[] faces =
        [
            (new(0, 0, 1), new(1, 0, 0), new(0, 1, 0)), (new(1, 0, 0), new(0, 0, -1), new(0, 1, 0)), (new(0, 0, -1), new(-1, 0, 0), new(0, 1, 0)),
            (new(-1, 0, 0), new(0, 0, 1), new(0, 1, 0)), (new(0, -1, 0), new(1, 0, 0), new(0, 0, 1)), (new(0, 1, 0), new(1, 0, 0), new(0, 0, -1)),
        ];
        foreach (var f in faces)
        {
            var n = T(f.N);
            if (n.Z <= .02f) continue;
            Vector3 u = T(f.U), v = T(f.V);
            Vector2 P(float a, float b) => c + new Vector2(n.X + u.X * a + v.X * b, n.Y + u.Y * a + v.Y * b) * r;
            Face([P(-1, -1), P(1, -1), P(1, 1), P(-1, 1)], n, color, light, r > 10);
        }
    }

    /// Готовит то, чего ещё нет в видеопамяти. Вызывается до начала кадра.
    public override void Prepare()
    {
        PrepareStar(_l.Input, _l.Time);
        if (_plates.Count > 24) Clear(_plates);
        if (_nodes.Count > 400) Clear(_nodes);
        for (int s = 0; s < _l.Board.Sections.Count; s++)
        {
            var key = (_l.PlateText(s), s, Lit(s));
            if (!_plates.ContainsKey(key)) _plates[key] = Plate(key.Item1, Palette.Section(s), key.Item3);
        }
        foreach (var r in _l.Rows)
        {
            if (r.Orbit || r.Plus || Open(r) < .02f || _l.Edge(r) <= 0) continue;
            for (int side = 0; side < 2; side++)
            {
                var key = NodeKey(r, side);
                if (!_nodes.ContainsKey(key)) _nodes[key] = Bitmap(Node, Node, () => NodeSprite(key));
                var wheel = (key.Item2, key.Item3);
                if (Palette.Skin == SkinKind.Gears && !_wheels.ContainsKey(wheel)) _wheels[wheel] = Bitmap(Node, Node, () => Solid(new(Node / 2, Node / 2), 13, 0, Palette.All[wheel.Item1], wheel.Item2 ? 1.35f : 1));
            }
        }
    }

    bool Lit(int s) => _l.Board.Sections[s].Id is var id && (_l.Input.Nav.Section == id || _l.Input.Hover is { Kind: HitKind.Section } h && h.Section == id);
    bool Lit(Row r) => _l.IsOpen(r.Section, r.Topic) || _l.Input.Hover is { Kind: HitKind.Topic } h && h.Section == _l.Board.Sections[r.Section].Id && h.Topic == TopicOf(r).Name;
    Topic TopicOf(Row r) => _l.Board.Sections[r.Section].Topics[r.Topic];

    /// Верхняя ступенька – не раздел: её кубики всегда большие.
    static float Open(Row r) => r.Section < 0 ? 1 : r.Open;
    bool Lit(Row r, int side) => r.Section < 0 ? _l.Input.Hover?.Kind == (side == 0 ? HitKind.Gear : HitKind.List) : Lit(r);

    (string, int, bool, int) NodeKey(Row r, int side)
    {
        var (icon, color) = r.Section < 0 ? (side == 0 ? "gear" : "list", 0) : (TopicOf(r).Icon, Palette.TopicIndex(TopicOf(r).Color));
        return (icon, color, Lit(r, side), Math.Clamp((int)((Sin(_l.Rail(r.V, side).Angle) + 1) / 2 * NodeYaws), 0, NodeYaws - 1));
    }

    void NodeSprite((string Icon, int Color, bool On, int Yaw) k)
    {
        var c = Palette.All[k.Color];
        if (Palette.Skin == SkinKind.Gears)
        {
            // Знак стоит на оси, а сама шестерёнка крутится под ним.
            _dc.Transform = Matrix3x2.CreateTranslation(-12, -12) * Matrix3x2.CreateScale(.66f) * Matrix3x2.CreateTranslation(Node / 2, Node / 2);
            _dc.DrawGeometry(Icon(k.Icon), Paint(Shade(c, k.On ? 1.9f : 1.7f), 1), 2.2f);
            _dc.Transform = Matrix3x2.Identity;
            return;
        }
        float yaw = -.38f + 1f * k.Yaw / (NodeYaws - 1), r = 13;
        Solid(new(Node / 2, Node / 2), r, yaw, c, k.On ? 1.35f : 1);
        // Знак лежит на передней грани и поворачивается вместе с ней. deep – как далеко грань от середины, z – размер знака.
        var (deep, z) = Palette.Skin switch
        {
            SkinKind.Dodecahedron => (r * FacingSize * .795f, r * 1.16f / 24),
            SkinKind.Octahedron => (r * .12f, r * 1.2f / 24),
            _ => (r, r * 1.45f / 24),
        };
        _dc.Transform = Matrix3x2.CreateTranslation(-12, -12) * new Matrix3x2(Cos(yaw) * z, Sin(yaw) * .34f * z, 0, .94f * z, Node / 2 + Sin(yaw) * deep, Node / 2 + Cos(yaw) * deep * .34f);
        // У восьмигранника спереди ребро, а не грань: тёмная кайма отделяет знак от него.
        if (Palette.Skin == SkinKind.Octahedron) _dc.DrawGeometry(Icon(k.Icon), Paint(Palette.Hull, .8f), 7);
        _dc.DrawGeometry(Icon(k.Icon), Paint(Shade(c, 1.75f), 1), 2);
        _dc.Transform = Matrix3x2.Identity;
    }

    float PlateW => _rx * 2 + 40;

    /// Стеклянная табличка с названием, изогнутая по орбите.
    ID2D1Bitmap1 Plate(string text, Vector3 color, bool on)
    {
        var glyphs = text.Select(ch => _text.Glyph(ch)).ToList();
        float tw = glyphs.Sum(g => g.Width), th0 = Min(1.35f, (tw / 2 + 14) / _rx);
        var o = new Vector2(PlateW / 2, PlateH / 2 - Ry);
        Vector2 P(float t, float d) => o + new Vector2(Sin(t) * _rx, Cos(t) * Ry + d);
        return Bitmap(PlateW, PlateH, () =>
        {
            var p = new List<Vector2>();
            for (int i = 0; i <= 20; i++) p.Add(P(-th0 + 2 * th0 * i / 20, -Band));
            p.Add(P(th0 + .09f, 0));
            for (int i = 20; i >= 0; i--) p.Add(P(-th0 + 2 * th0 * i / 20, Band));
            p.Add(P(-th0 - .09f, 0));
            using var g = Path(p.ToArray(), true);
            using var stops = _dc.CreateGradientStopCollection([new GradientStop(0, new Color4(Shade(color, on ? .42f : .2f), .94f)),
                new GradientStop(.5f, new Color4(Shade(color, .07f), .94f)), new GradientStop(1, new Color4(Shade(color, on ? .3f : .13f), .94f))]);
            using var b = _dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(o + new Vector2(0, -Band), o + new Vector2(0, Ry + Band)), stops);
            _dc.FillGeometry(g, b);
            _dc.DrawGeometry(g, Paint(color, .3f), on ? 6 : 3.5f);
            _dc.DrawGeometry(g, Paint(Shade(color, on ? 1.6f : 1.15f), 1), 1.2f);
            float u = -tw / 2;
            foreach (var (layout, w, h) in glyphs)
            {
                float th = (u + w / 2) / _rx; u += w;
                var at = P(th, 0);
                _dc.Transform = new Matrix3x2(Cos(th), -Sin(th) * Ry / _rx, 0, 1, at.X, at.Y);
                _dc.DrawTextLayout(new(-w / 2, -h / 2), layout, Paint(Shade(color, on ? 1.92f : 1.75f), 1));
            }
            _dc.Transform = Matrix3x2.Identity;
        });
    }

    public override void Draw()
    {
        _fade = 1; bool asleep = _l.Input.Asleep;
        _base = asleep ? Matrix3x2.CreateTranslation(DnaLayout.FigureWidth / 2 - _l.CenterX, 0) : Matrix3x2.Identity;
        _dc.Transform = _base;
        _dc.PrimitiveBlend = PrimitiveBlend.SourceOver;
        // Спящее окно узкое: дымка сжимается, чтобы не обрезалась по краю.
        _haze.Transform = Matrix3x2.CreateScale(asleep ? .68f : 1, 1) * Matrix3x2.CreateTranslation(_l.CenterX, _l.Middle);
        _dc.FillEllipse(new Ellipse(new(_l.CenterX, _l.Middle), 230, _l.Span / 2), _haze);

        float first = DnaLayout.Start, last = _l.Last;
        int links = Math.Max(1, (int)((last - first) * _l.Gap / 14));
        float dv = (last - first) / links;
        _order.Clear();
        bool gears = Palette.Skin == SkinKind.Gears;
        if (gears)
        {
            Mesh();
            for (int s = 0; s < 2; s++) for (int i = 0; i < _chain[s].Count; i++)
                if (_chain[s][i] is { Row: < 0 } c && _l.EdgeAt(c.V) > 0) _order.Add((c.At.Z - .02f, 5, i, s));
        }
        for (int i = 0; i <= links && !gears; i++)
        {
            float v = first + i * dv;
            if (_l.EdgeAt(v) <= 0 || (v - _l.First) * _l.Gap < 15) continue;   // выше верхней ступеньки ничего нет
            var row = _l.RowAt(v);
            if (!row.Orbit && !row.Plus && Open(row) > .4f && Abs(v - row.V) * _l.Gap < 15) continue;   // здесь стоит большой куб
            for (int s = 0; s < 2; s++) _order.Add((_l.Rail(v, s).Z - .02f, 0, i, s));
        }
        for (int i = 0; i < _l.Rows.Count; i++)
        {
            var r = _l.Rows[i];
            if (_l.Edge(r) <= 0) continue;
            if (r.Orbit) { _order.Add((-1.6f, 1, i, 0)); _order.Add((1.6f, 1, i, 1)); continue; }
            if (r.Plus) { _order.Add((1.4f, 4, i, 0)); continue; }
            float z0 = _l.Rail(r.V, 0).Z, z1 = _l.Rail(r.V, 1).Z;
            _order.Add(((z0 + z1) / 2 - .05f, 2, i, 0));
            if (Open(r) > .05f) { _order.Add((z0 + .12f, 3, i, 0)); _order.Add((z1 + .12f, 3, i, 1)); }
        }
        _order.Sort((a, b) => a.Z.CompareTo(b.Z));
        foreach (var (_, kind, a, b) in _order)
        {
            _fade = kind == 0 ? _l.EdgeAt(first + a * dv) : kind == 5 ? _l.EdgeAt(_chain[b][a].V) : _l.Edge(_l.Rows[a]);
            switch (kind)
            {
                case 0: Link(first + a * dv, dv, b, a); break;
                case 1: Orbit(_l.Rows[a], b == 1); break;
                case 2: Rung(_l.Rows[a]); break;
                case 4: PlusAt(_l.Rows[a]); break;
                case 5: Small(_chain[b][a]); break;
                default: NodeAt(_l.Rows[a], a, b); break;
            }
        }
        _fade = 1;
        if (asleep) Count(_l.Input, _l.Sun, new(_l.CenterX, _l.Middle));
        else { Thread(); Tags(); Sun(_l.Input, _l.Sun, _l.Side); ToolName(); Ghost(_l.Input, _l.Side, _l.Cut); }
        _dc.Transform = Matrix3x2.Identity;
    }

    /// Во сне фигура стоит, а поверх неё – сколько записей накопилось. Скиллы не считаются.
    /// Подпись кубика верхней ступеньки под мышью.
    void ToolName()
    {
        if (_l.Input.Hover?.Kind is not (HitKind.Gear or HitKind.List)) return;
        int side = _l.Input.Hover.Kind == HitKind.Gear ? 0 : 1; var c = _l.Tool(side);
        Say(side == 0 ? "Настройки" : "Списком", c, c.X < _l.CenterX ? -1 : 1, 24, Palette.Ink, .6f);
    }

    float Dim(Row r) => r.Section < 0 || _l.Input.Nav.Section is null || _l.Board.Sections[r.Section].Id == _l.Input.Nav.Section ? 1 : .72f;

    void Link(float v, float dv, int side, int index)
    {
        var p = _l.Rail(v, side); var row = _l.RowAt(v);
        int s = row.Section + 1; float dim = Dim(row);
        _dc.DrawLine(_l.Rail(v - dv, side).P, p.P, Paint(Shade(Palette.All[s], .42f * dim), 1), 3);
        // Кубик и двенадцатигранник ещё и медленно крутятся вокруг своей оси, соседние – в разные стороны.
        // Рисовать это не дороже: меняется только номер готовой картинки.
        float own = Palette.Skin is SkinKind.Crystal or SkinKind.Dodecahedron ? _l.Time * (index % 2 == 0 ? OwnSpin : -OwnSpin) : 0;
        float q = (p.Angle + own) / (PI / 2); q -= Floor(q);
        int yaw = Math.Min(Yaws - 1, (int)(q * Yaws)), light = Math.Clamp((int)((p.Z + 1) / 2 * Lights), 0, Lights - 1);
        if (dim < 1) light = Math.Max(0, light - 1);
        int size = index % 2; float k = p.Scale * .9f * Cell / 2;
        Sprite(_cubes, p.P, k, 1, new Rect(Cell * (yaw + size * Yaws), Cell * (light + s * Lights), Cell, Cell));
    }

    void Small(Cog c)
    {
        var row = _l.RowAt(c.V); int light = Math.Clamp((int)((c.At.Z + 1) / 2 * Lights), 0, Lights - 1); if (Dim(row) < 1) light = Math.Max(0, light - 1);
        Turned(_cubes, c.At.P, c.Turn, c.Radius / Pitch * Cell / 2, 1, new Rect(0, Cell * (light + (row.Section + 1) * Lights), Cell, Cell));
    }

    Vector2 Bead(Row r, int i, int n)
    {
        Vector2 a = _l.Rail(r.V, 0).P, b = _l.Rail(r.V, 1).P;
        return a + (b - a) * (n > 1 ? .2f + .6f * i / (n - 1) : .5f);
    }

    void Rung(Row r)
    {
        Vector2 a = _l.Rail(r.V, 0).P, b = _l.Rail(r.V, 1).P;
        float dim = Dim(r), z = r.Section < 0 ? 1 : r.Open;
        // Перекладина кончается у края больших фигурок, а не ложится на их знаки.
        Vector2 whole = b - a; float length = whole.Length(), cut = Min(12 * z, length * .3f);
        if (length > 1) { whole *= cut / length; a += whole; b -= whole; }
        int color = r.Topic < 0 ? 0 : z > .5f ? Palette.TopicIndex(TopicOf(r).Color) : r.Section + 1;
        var c = Palette.All[color]; bool lit = r.Topic >= 0 && Lit(r);
        _dc.DrawLine(a, b, Paint(Shade(c, .35f * dim), 1), 2 + 3 * z);
        _dc.DrawLine(a, b, Paint(Shade(c, (lit ? 1.4f : .95f) * dim), 1), 1 + z);
        if (r.Topic < 0) return;
        var items = TopicOf(r).Items; int n = Math.Min(items.Count, 12); float shut = 1 - _l.Reveal(r.Section, r.Topic);
        if (shut < .5f) return;
        float size = Min(8.5f, 62f / Math.Max(n, 1) + 1.2f) * (.5f + .5f * z) * shut;
        for (int i = 0; i < n; i++)
        {
            var p = Bead(r, i, n); float g = items[i].Glow;
            if (g > .75f) Glow(color, p, size * 2.2f, .55f * g * dim);
            Sprite(_beads[color], p, size, (.4f + .6f * g) * dim);
        }
    }

    /// Место под новую тему: пунктир вместо перекладины и «плюс» посередине.
    void PlusAt(Row r)
    {
        bool on = _l.Input.Hover?.Kind == HitKind.NewTopic; var c = Palette.Section(r.Section); float k = r.Open, y = _l.Y(r.V), R = (on ? 13 : 11) * k;
        _fade *= k; var o = new Vector2(_l.CenterX, y);
        using (var dash = Dash([5, 5], 1.4f, -_l.Time * 8))
        {
            _dc.DrawLine(_l.Rail(r.V, 0).P, o, Paint(c, on ? .9f : .5f), 1.4f, dash);
            _dc.DrawLine(_l.Rail(r.V, 1).P, o, Paint(c, on ? .9f : .5f), 1.4f, dash);
        }
        Glow(r.Section + 1, o, on ? 32 : 22, on ? .9f : .45f);
        _dc.FillEllipse(new Ellipse(o, R, R), Paint(Palette.Hull, .95f));
        _dc.DrawEllipse(new Ellipse(o, R, R), Paint(Shade(c, on ? 1.6f : 1.15f), 1), 1.5f);
        _dc.DrawLine(o - new Vector2(R * .5f, 0), o + new Vector2(R * .5f, 0), Paint(Shade(c, 1.6f), 1), 2);
        _dc.DrawLine(o - new Vector2(0, R * .5f), o + new Vector2(0, R * .5f), Paint(Shade(c, 1.6f), 1), 2);
    }

    void NodeAt(Row r, int index, int side)
    {
        if (!_nodes.TryGetValue(NodeKey(r, side), out var b)) return;
        var p = _l.Rail(r.V, side); bool lit = Lit(r, side); float open = Open(r);
        if (lit) Glow(NodeKey(r, side).Item2, p.P, 30, .7f);
        float half = Half(r, side), alpha = Min(1, open * 1.5f) * Dim(r); var key = NodeKey(r, side);
        if (Palette.Skin == SkinKind.Gears && _wheels.TryGetValue((key.Item2, key.Item3), out var wheel)) Turned(wheel, p.P, _big[side].GetValueOrDefault(index), half, alpha);
        Sprite(b, p.P, half, alpha);
    }

    void Orbit(Row row, bool front)
    {
        int s = row.Section, dir = s % 2 == 0 ? 1 : -1, f = front ? 1 : 0; bool on = Lit(s);
        float t = _l.Time, tilt = _l.Tilt(s), y = _l.Y(row.V), dim = Dim(row), a = (front ? 1 : .45f) * dim, light = on ? 1.25f : .85f, speed = on ? 1 : .55f;
        var c = Palette.Section(s);
        // Наклон орбиты – сдвиг точек по вертикали вслед за шириной.
        var shear = new Matrix3x2(1, tilt / _rx, 0, 1, _l.CenterX, y);
        _dc.PrimitiveBlend = PrimitiveBlend.Add;
        _dc.Transform = shear * _base;
        _dc1.DrawGeometryRealization(_rims[f], Paint(c, a * (on ? .26f : .13f)));
        _dc1.DrawGeometryRealization(_rims[2 + f], Paint(c, a * .4f));
        _dc1.DrawGeometryRealization(_rims[4 + f], Paint(Shade(c, 1.35f * light), a));
        using (var dash = Dash([26, 9, 5, 9], 2.2f, -t * 22 * dir * speed)) _dc.DrawGeometry(_arcs[2 + f], Paint(Shade(c, .95f * light), a * .75f), 2.2f, dash);
        using (var dash = Dash([1.5f, 6], 4, t * 14 * dir * speed)) _dc.DrawGeometry(_arcs[4 + f], Paint(Shade(c, 1.2f * light), a * .6f), 4, dash);
        _dc.Transform = _base;
        // Огоньков столько, сколько направлений.
        int n = Math.Clamp(_l.Board.Sections[s].Topics.Count, 1, 12);
        for (int j = 0; j < n; j++)
        {
            float v = dir * t * .4f + j * 2 * PI / n;
            for (int i = 13; i >= 0; i--)
            {
                float u = v - dir * i * .045f;
                if (Cos(u) >= 0 != front) continue;
                var p = new Vector2(_l.CenterX + Sin(u) * _rx * 1.13f, y + Cos(u) * Ry * 1.13f + Sin(u) * tilt * 1.13f);
                Sprite(_glow[s + 1], p, i == 0 ? 15 : 6.5f * (1 - i / 16f), a * (i == 0 ? 1 : .6f * (1 - i / 14f)));
            }
        }
        _dc.PrimitiveBlend = PrimitiveBlend.SourceOver;
        if (!front || !_plates.TryGetValue((_l.PlateText(s), s, on), out var plate)) return;
        _dc.Transform = shear * _base;
        _dc.DrawBitmap(plate, new Rect(-PlateW / 2, Ry - PlateH / 2, PlateW, PlateH), _fade * (.6f + .4f * dim), InterpolationMode.Linear, null, null);
        _dc.Transform = _base;
    }

    /// Нитка записей, вытянутая из открытого направления.
    void Thread()
    {
        foreach (var r in _l.Rows)
        {
            if (r.Topic < 0) continue;
            float e = _l.Reveal(r.Section, r.Topic);
            if (e < .02f || _l.Edge(r) <= 0) continue;
            var t = TopicOf(r); int n = t.Items.Count, color = Palette.TopicIndex(t.Color); var c = Palette.All[color];
            Vector2? prev = null; float stemY = 0; int seen = 0;
            for (int i = 0; i < n; i++) { var y = _l.EntryBead(i, n).Y; if (y > DnaLayout.Top + 24 && y < _l.Height - 24) { stemY += y; seen++; } }
            if (seen == 0) continue;
            stemY /= seen;
            Vector2 a = _l.Rail(r.V, 0).P, b = _l.Rail(r.V, 1).P, from = (a.X - b.X) * _l.Side > 0 ? a : b, to = new(_l.CenterX + _l.Side * (_l.Radius + 90), stemY);
            from.X += _l.Side * 13;
            var last = from;
            for (int i = 1; i <= 16; i++)
            {
                float u = i / 16f * e, w = 1 - u, bend = _l.Side * 26;
                var p = w * w * w * from + 3 * w * w * u * (from + new Vector2(bend, 0)) + 3 * w * u * u * (to - new Vector2(bend, 0)) + u * u * u * to;
                _dc.DrawLine(last, p, Paint(Shade(c, 1.1f), e), 2); last = p;
            }
            for (int i = 0; i < n; i++)
            {
                float k = Math.Clamp(e * 1.35f - .35f * i / n, 0, 1);
                Vector2 q0 = Bead(r, Math.Min(i, 11), Math.Min(n, 12)), q1 = _l.EntryBead(i, n), p = q0 + (q1 - q0) * k - new Vector2(0, Sin(k * PI) * 14);
                if (q1.Y < DnaLayout.Top + 24 || q1.Y > _l.Height - 24) { prev = null; continue; }
                if (prev is { } was) _dc.DrawLine(was, p, Paint(Shade(c, .8f), e), 1.4f);
                prev = p;
            }
            for (int i = 0; i < n; i++)
            {
                var item = t.Items[i]; float k = Math.Clamp(e * 1.35f - .35f * i / n, 0, 1);
                Vector2 q0 = Bead(r, Math.Min(i, 11), Math.Min(n, 12)), q1 = _l.EntryBead(i, n), p = q0 + (q1 - q0) * k - new Vector2(0, Sin(k * PI) * 14);
                if (q1.Y < DnaLayout.Top + 24 || q1.Y > _l.Height - 24) continue;
                bool hot = Hot(item.Id);
                Glow(color, p, hot ? 24 : 18, hot ? 1 : item.Glow * .8f);
                Sprite(_beads[color], p, hot ? 11 : 9, .4f + .6f * item.Glow);
                if (item.Today) _dc.DrawEllipse(new Ellipse(p, 13, 13), Paint(Shade(c, 1.6f), e), 1.4f);
            }
        }
    }

    bool Hot(string id) => _l.Input.Nav.Entry == id || _l.Input.Hover is { Kind: HitKind.Entry } h && h.Entry == id;

    void Tags()
    {
        foreach (var l in _l.Topics)
        {
            var r = _l.Rows.First(r => r.Section == l.Section && r.Topic == l.Topic); var t = TopicOf(r); bool on = Lit(r);
            var c = Palette.Topic(t.Color); float y = l.Box.Y + l.Box.H / 2, alpha = Math.Clamp((r.Open - .6f) / .4f, 0, 1) * _l.Edge(r);
            if (_l.Input.Nav.Topic != null && !on) alpha *= .6f;
            _fade = alpha;
            Vector2 a = _l.Rail(r.V, 0).P, b = _l.Rail(r.V, 1).P, near = (a.X - b.X) * _l.Side < 0 ? a : b;
            float edge = _l.Side > 0 ? l.Box.Right : l.Box.X;
            _dc.DrawLine(new(edge, y), near - new Vector2(_l.Side * 14, 0), Paint(c, on ? .9f : .4f), 1);
            Pill(l.Box, 13, c, on ? 1 : .5f, .88f);
            Sign(t.Icon, new(l.Box.X + 17, y), 16, Shade(c, 1.25f));
            _text.Draw(_dc, l.Text, true, new(l.Box.X + 31, y), Paint(on ? Shade(c, 1.45f) : Palette.Ink, 1));
        }
        _fade = 1;
        foreach (var l in _l.Entries)
        {
            var t = _l.Board.Sections[l.Section].Topics[l.Topic]; var item = t.Items[l.Item]; bool hot = Hot(item.Id); var c = Palette.Topic(t.Color);
            _fade = Math.Clamp((_l.Reveal(l.Section, l.Topic) - .6f) / .4f, 0, 1);
            if (_l.Input.Drag?.Entry == item.Id) _fade *= .3f;
            Pill(l.Box, 7, c, hot ? 1 : 0, hot ? .94f : .78f);
            _text.Draw(_dc, l.Text, false, new(l.Box.X + 8, l.Box.Y + l.Box.H / 2), Paint(hot ? Shade(c, 1.6f) : Palette.Ink * (.66f + .34f * item.Glow), 1));
        }
        _fade = 1;
        Note(_l.Input, _l.CenterX, _l.Height, DnaLayout.NoteHeight);
        if (_l.Plus is { } add)
        {
            var row = _l.Rows.First(r => r.Section == add.Section && r.Plus); bool on = _l.Input.Hover?.Kind == HitKind.NewTopic;
            var c = Palette.Section(add.Section); float y = add.Box.Y + add.Box.H / 2, x = add.Box.X + 17;
            _fade = Math.Clamp((row.Open - .6f) / .4f, 0, 1) * _l.Edge(row) * (_l.Input.Nav.Topic != null && !on && _l.Input.Drag is null ? .7f : 1);
            Pill(add.Box, 13, c, on ? 1 : .5f, .88f);
            _dc.DrawLine(new(x - 5, y), new(x + 5, y), Paint(Shade(c, 1.4f), 1), 1.8f); _dc.DrawLine(new(x, y - 5), new(x, y + 5), Paint(Shade(c, 1.4f), 1), 1.8f);
            _text.Draw(_dc, add.Text, true, new(add.Box.X + 31, y), Paint(on ? Shade(c, 1.6f) : Palette.Ink, 1));
            _fade = 1;
        }
        if (_l.Message is not { } m) return;
        Pill(m.Box, 13, Palette.Section(m.Section), .5f, .88f);
        _text.Draw(_dc, m.Text, false, new(m.Box.X + 14, m.Box.Y + m.Box.H / 2), Paint(Palette.Ink, 1));
    }

    public override void Dispose()
    {
        foreach (var r in _rims) r.Dispose();
        foreach (var a in _arcs) a.Dispose();
        _dc1.Dispose();
        Clear(_plates); Clear(_nodes); Clear(_wheels); _round.Dispose();
        _cubes.Dispose(); _haze.Dispose();
        base.Dispose();
    }
}
