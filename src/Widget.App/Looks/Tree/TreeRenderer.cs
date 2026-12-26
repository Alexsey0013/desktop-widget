using System.Numerics;
using Vortice.Direct2D1;
using Vortice.Mathematics;
using Widget.App.Graphics;
using Widget.Core.Layout;
using Widget.Core.Model;
using static System.MathF;

namespace Widget.App.Looks.Tree;

/// Рисует древо: дымка, объёмное дерево и поверх него подписи, огоньки, список записей и значки.
sealed class TreeRenderer : Painter
{
    readonly TreeLayout _l;
    readonly TreeScene _scene;
    readonly ID2D1RadialGradientBrush _haze;
    readonly float _scale;
    readonly Vector4[] _groups = new Vector4[TreeShape.Groups + 1];
    readonly Vector3 _main, _foliage, _hot;

    /// Цвета расцветки: нити, листва и самые яркие огни.
    public static (Vector3 Main, Vector3 Foliage, Vector3 Hot) Colors() => Palette.Skin switch
    {
        SkinKind.Chip => (Palette.All[0], new Vector3(.247f, .553f, 1), new Vector3(1, .941f, .761f)),
        SkinKind.Amber => (Palette.All[0], new Vector3(.561f, .788f, 1), new Vector3(1, .886f, .769f)),
        SkinKind.Sakura => (Palette.All[0], new Vector3(1, .62f, .80f), new Vector3(1, .93f, .96f)),
        SkinKind.Autumn => (Palette.All[0], new Vector3(1, .58f, .12f), new Vector3(1, .90f, .55f)),
        SkinKind.Forest => (Palette.All[0], new Vector3(.24f, .84f, .40f), new Vector3(.90f, 1, .66f)),
        SkinKind.Frost => (Palette.All[0], new Vector3(.72f, .92f, 1), new Vector3(.96f, 1, 1)),
        SkinKind.Aurora => (Palette.All[0], new Vector3(.12f, .92f, .68f), new Vector3(.80f, 1, .90f)),
        _ => (Palette.All[0], new Vector3(.247f, .608f, 1), new Vector3(.725f, .945f, 1)),
    };

    public TreeRenderer(GpuSurface surface, TreeLayout layout, TextFactory text) : base(surface, text, TreeLayout.StarSize)
    {
        (_l, _scale) = (layout, surface.Scale);
        (_main, _foliage, _hot) = Colors();
        using (var stops = _dc.CreateGradientStopCollection([
            new GradientStop(0, new Color4(Palette.Hull, .5f)), new GradientStop(.35f, new Color4(Palette.Hull, .38f)), new GradientStop(.7f, new Color4(Palette.Hull, .12f)), new GradientStop(1, new Color4(Palette.Hull, 0))]))
            _haze = _dc.CreateRadialGradientBrush(new RadialGradientBrushProperties(new(0, 0), new(0, 0), 1, 1), stops);
        _scene = new(surface, TreeLayout.FigureWidth, TreeLayout.MaxHeight);
    }

    LookInput In => _l.Input;
    Topic TopicOf(int at) => _l.Board.Sections[_l.Current].Topics[at];
    bool Lit(int topic) => _l.IsOpen(_l.Current, topic) || In.Hover is { Kind: HitKind.Topic } h && h.Section == _l.Board.Sections[_l.Current].Id && h.Topic == TopicOf(topic).Name;

    public override void Prepare()
    {
        PrepareStar(In, _l.Time);
        // Раздел открыт – его ветки светятся цветом своих тем, остальное дерево тускнеет.
        float open = _l.Current < 0 ? 0 : _l.OpenOf(_l.Current); bool topic = In.Nav.Topic != null;
        for (int g = 0; g < _groups.Length; g++) _groups[g] = new(_main, g == TreeShape.Groups ? 0 : -open * .75f);
        foreach (var (at, slot) in _l.Slots) _groups[slot.Group] = new(Palette.Topic(TopicOf(at).Color), Lit(at) ? open : topic ? -.6f * open : .5f * open);
        _scene.Render(_l, _scale, _main, _foliage, _hot, Palette.Hull, _groups);
    }

    void Haze(Vector2 at, float rx, float ry)
    {
        _haze.Transform = Matrix3x2.CreateScale(rx, ry) * Matrix3x2.CreateTranslation(at);
        _dc.FillEllipse(new Ellipse(at, rx, ry), _haze);
    }

    public override void Draw()
    {
        _fade = 1; bool asleep = In.Asleep; float s = _l.S; var foot = new Vector2(_l.CenterX, _l.Ground);
        // Картинка дерева ложится точка в точку, иначе на ходу она размывалась бы.
        float left = Round((_l.CenterX - TreeLayout.FigureWidth / 2) * _scale) / _scale;
        _base = asleep ? Matrix3x2.CreateTranslation(-left, 0) : Matrix3x2.Identity;
        _dc.Transform = _base; _dc.PrimitiveBlend = PrimitiveBlend.SourceOver;
        Haze(foot - new Vector2(0, 1.12f * s), 1.62f * s, 1.02f * s); Haze(foot + new Vector2(0, .26f * s), 1.45f * s, .6f * s); Haze(foot - new Vector2(0, .25f * s), 1.1f * s, .5f * s);
        _dc.DrawBitmap(_scene.Picture, new Rect(left, 0, _scene.Picture.Size.Width, _scene.Picture.Size.Height), 1, InterpolationMode.Linear, null, null);
        if (asleep) Count(In, _l.Sun, foot - new Vector2(0, .95f * s));
        else
        {
            if (_l.Current >= 0) { Lines(); Shoot(); }
            Plates(); Tags(); Tools(); Sun(In, _l.Sun, 1); Note(In, _l.CenterX, _l.Height, TreeLayout.NoteHeight); Ghost(In, _l.Side, _l.Cut);
        }
        _dc.Transform = Matrix3x2.Identity;
    }

    /// Плавная дуга: выходит и приходит вбок, без углов. part – какая её доля уже выросла.
    void Arc(Vector2 from, Vector2 to, int side, float part, ID2D1Brush brush, float width)
    {
        float half = Math.Max(14, Abs(to.X - from.X) * .5f); Vector2 a = from + new Vector2(side * half, 0), b = to - new Vector2(side * half, 0), last = from;
        for (int i = 1; i <= 24; i++)
        {
            float u = i / 24f * part, w = 1 - u; var p = w * w * w * from + 3 * w * w * u * a + 3 * w * u * u * b + u * u * u * to;
            _dc.DrawLine(last, p, brush, width); last = p;
        }
    }

    /// Записи на концах веточек и линия от таблички к своей ветке.
    void Lines()
    {
        float open = _l.OpenOf(_l.Current);
        foreach (var l in _l.Topics)
        {
            var topic = TopicOf(l.Topic); var slot = _l.Slots[l.Topic]; var c = Palette.Topic(topic.Color); int color = Palette.TopicIndex(topic.Color); bool on = Lit(l.Topic), other = In.Nav.Topic != null && !on;
            var ends = TreeShape.Lights[slot.Group];
            for (int i = 0; i < Math.Min(topic.Items.Count, ends.Count); i++)
            {
                var (p, deep) = _l.Project(ends[(i + ends.Count / 2) % ends.Count]); float glow = topic.Items[i].Glow; _fade = open * (other ? .3f : 1) * (deep > .3f ? .55f : 1);
                Glow(color, p, on ? 17 : 12, .85f * glow); Sprite(_beads[color], p, on ? 6 : 4.5f, .4f + .6f * glow);
            }
            var end = _l.Project(TreeShape.Anchors[slot.Group]).P; float edge = slot.Side > 0 ? l.Box.Right : l.Box.X, y = l.Box.Y + l.Box.H / 2; _fade = open * (other ? .5f : 1);
            if ((end.X - edge) * slot.Side > 4) Arc(new(edge, y), end, slot.Side, 1, Paint(c, on ? .9f : .5f), 1.2f);
        }
        _fade = 1;
    }

    void Tag(Label l, string icon, Vector3 c, bool on, float line, float ink)
    {
        // Тускнеют только буквы: подложка остаётся плотной, иначе сквозь неё спорит листва.
        float y = l.Box.Y + l.Box.H / 2, keep = _fade; Pill(l.Box, 13, c, on ? 1 : line * ink, .92f); _fade *= ink;
        Sign(icon, new(l.Box.X + 18, y), 16, Shade(c, on ? 1.5f : 1.25f));
        _text.Draw(_dc, l.Text, true, new(l.Box.X + 31, y), Paint(on ? Shade(c, 1.5f) : Palette.Ink, 1)); _fade = keep;
    }

    static string IconOf(string section) => section switch { "plans" => "flag", "want" => "star", "notes" => "pencil", "inbox" => "inbox", _ => "bolt" };

    void Plates()
    {
        foreach (var l in _l.Plates)
        {
            var id = _l.Board.Sections[l.Section].Id; bool on = In.Nav.Section == id || In.Hover is { Kind: HitKind.Section } h && h.Section == id;
            Tag(l, IconOf(id), Palette.Section(l.Section), on, 0, In.Nav.Section is null || on ? 1 : .78f);
        }
    }

    void Tags()
    {
        if (_l.Current < 0) return;
        float show = Math.Clamp((_l.OpenOf(_l.Current) - .6f) / .4f, 0, 1);
        foreach (var l in _l.Topics)
        {
            bool on = Lit(l.Topic); _fade = show;
            Tag(l, TopicOf(l.Topic).Icon, Palette.Topic(TopicOf(l.Topic).Color), on, .55f, In.Nav.Topic != null && !on ? .72f : 1);
        }
        _fade = show;
        if (_l.Message is { } m) { Pill(m.Box, 13, Palette.Section(m.Section), .5f, .9f); _text.Draw(_dc, m.Text, false, new(m.Box.X + 14, m.Box.Y + 13), Paint(Palette.Ink, 1)); }
        if (_l.Plus is { } add)
        {
            // Росток: два листика на стебле над табличкой.
            var c = Palette.Section(add.Section); bool on = In.Hover?.Kind == HitKind.NewTopic; float x = add.Box.X + 17, y = add.Box.Y + 13;
            if (In.Nav.Topic != null && !on && In.Drag is null) _fade *= .75f;
            if (on) Glow(add.Section + 1, new(add.Box.X + add.Box.W / 2, y), 40, .6f);
            Pill(add.Box, 13, c, on ? 1 : .55f, .9f);
            _dc.DrawLine(new(x - 5, y), new(x + 5, y), Paint(Shade(c, 1.4f), 1), 1.8f); _dc.DrawLine(new(x, y - 5), new(x, y + 5), Paint(Shade(c, 1.4f), 1), 1.8f);
            _text.Draw(_dc, add.Text, true, new(add.Box.X + 31, y), Paint(on ? Shade(c, 1.6f) : Palette.Ink, 1));
        }
        // Есть ещё темы: стрелки посередине, крутить колёсиком.
        bool roots = _l.Board.Sections[_l.Current].Id == "skills";
        void Arrow(float at, int way)
        {
            var p = new Vector2(_l.CenterX, _l.Ground - at * _l.S + 2 * Sin(_l.Time * 3) * way); var brush = Paint(Shade(_main, 1.5f), .95f);
            _dc.DrawLine(p + new Vector2(-7, -4 * way), p + new Vector2(0, 4 * way), brush, 2.2f); _dc.DrawLine(p + new Vector2(7, -4 * way), p + new Vector2(0, 4 * way), brush, 2.2f);
        }
        if (_l.MoreUp) Arrow(roots ? -.25f : 1.58f, -1);
        if (_l.MoreDown) Arrow(roots ? -.87f : .66f, 1);
        _fade = 1;
    }

    /// Побег от открытой ветки к столбцу названий и огоньки на нём.
    void Shoot()
    {
        foreach (var l in _l.Topics)
        {
            float e = _l.Reveal(_l.Current, l.Topic); if (e < .02f) continue;
            var topic = TopicOf(l.Topic); int color = Palette.TopicIndex(topic.Color); var c = Palette.All[color]; var slot = _l.Slots[l.Topic]; int side = slot.Side; var from = _l.Project(TreeShape.Anchors[slot.Group]).P;
            var beads = _l.Entries.Where(x => x.Topic == l.Topic).Select(x => (Label: x, At: _l.Bead(x))).ToList();
            var to = beads.Count == 0 ? new Vector2(_l.CenterX + side * _l.Inner, from.Y) : new Vector2(beads[0].At.X, Math.Clamp(from.Y, beads[0].At.Y, beads[^1].At.Y));
            _fade = e; Arc(from, to, side, e, Paint(c, .25f), 6); Arc(from, to, side, e, Paint(Shade(c, 1.2f), 1), 2);
            if (beads.Count == 0) continue;
            _fade = Math.Clamp((e - .6f) / .4f, 0, 1);
            _dc.DrawLine(beads[0].At, beads[^1].At, Paint(Shade(c, .8f), 1), 1.4f);
            foreach (var (label, at) in beads)
            {
                var item = topic.Items[label.Item]; bool hot = In.Nav.Entry == item.Id || In.Hover is { Kind: HitKind.Entry } h && h.Entry == item.Id;
                float keep = _fade; if (In.Drag?.Entry == item.Id) _fade *= .3f;
                Glow(color, at, hot ? 24 : 18, hot ? 1 : item.Glow * .8f); Sprite(_beads[color], at, hot ? 10 : 8, .4f + .6f * item.Glow);
                if (item.Today) _dc.DrawEllipse(new Ellipse(at, 11.5f, 11.5f), Paint(Shade(c, 1.6f), 1), 1.4f);
                Pill(label.Box, 7, c, hot ? 1 : 0, hot ? .94f : .8f);
                _text.Draw(_dc, label.Text, false, new(label.Box.X + 8, label.Box.Y + label.Box.H / 2), Paint(hot ? Shade(c, 1.6f) : Palette.Ink * (.66f + .34f * item.Glow), 1));
                _fade = keep;
            }
        }
        _fade = 1;
    }

    /// «Настройки» и «Списком» на стволе.
    void Tools()
    {
        for (int i = 0; i < 2; i++)
        {
            var p = _l.Tool(i); bool on = In.Hover?.Kind == (i == 0 ? HitKind.Gear : HitKind.List); const float R = TreeLayout.ToolRadius;
            Glow(0, p, on ? 40 : 30, on ? .9f : .5f);
            _dc.FillEllipse(new Ellipse(p, R, R), Paint(Palette.Hull, .96f)); _dc.DrawEllipse(new Ellipse(p, R, R), Paint(Shade(_main, on ? 1.6f : 1.15f), 1), 1.5f);
            Sign(i == 0 ? "gear" : "list", p, 20, on ? Shade(_main, 1.8f) : Palette.Ink);
            if (on) Say(i == 0 ? "Настройки" : "Списком", p, 1, 24, Palette.Ink, .6f);
        }
    }

    public override void Dispose() { _scene.Dispose(); _haze.Dispose(); base.Dispose(); }
}
