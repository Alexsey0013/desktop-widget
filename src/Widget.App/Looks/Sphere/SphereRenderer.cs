using System.IO;
using System.Numerics;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Widget.App.Graphics;
using Widget.Core.Layout;
using Widget.Core.Model;
using Box = Widget.Core.Layout.Box;

namespace Widget.App.Looks.Sphere;

/// Рисует сферу по готовой расстановке: объёмную часть готовит SphereScene, поверх ложится плоская – знаки, подписи, числа.
sealed class SphereRenderer : Painter
{
    const float MedalSize = 52, CoreW = 260, CoreH = 130;
    static readonly Dictionary<string, string> Signs = new() { ["plans"] = "calendar", ["want"] = "star", ["notes"] = "book", ["inbox"] = "inbox", ["skills"] = "bolt" };
    readonly SphereLayout _l;
    readonly SphereScene _scene;
    readonly GpuSurface _surface;
    readonly float[] _words = new float[5]; string _named = "";
    readonly ID2D1Bitmap1 _picture;
    readonly float _unit;
    int _frame; float _before;
    readonly SceneRing[] _rings = new SceneRing[5];
    readonly List<SceneGem> _gems = [];
    readonly Dictionary<string, int> _shapes = [];
    readonly Dictionary<(int Section, bool On), ID2D1Bitmap1> _medals = [];
    readonly Dictionary<(string Number, string Word), ID2D1Bitmap1> _cores = [];
    LookInput? _seen;
    /// Знаки и подписи одной картинкой, пока ничего не едет.
    ID2D1Bitmap1? _flat; float _from, _to;

    public SphereRenderer(GpuSurface surface, SphereLayout layout, TextFactory text) : base(surface, text, SphereLayout.StarSize)
    {
        (_l, _unit) = (layout, layout.Unit);
        _surface = surface; var code = Programs();
        _scene = new(surface.Device, _unit * surface.Scale, n => code[n]);
        using var dxgi = _scene.Texture.QueryInterface<IDXGISurface>();
        _picture = surface.Context.CreateBitmapFromDxgiSurface(dxgi, new BitmapProperties1(
            new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96 * surface.Scale, 96 * surface.Scale, BitmapOptions.None));
    }

    /// Программы собраны заранее инструментом tools/Sphere: имя, длина, код – подряд.
    static Dictionary<string, byte[]> Programs()
    {
        using var r = new BinaryReader(typeof(SphereRenderer).Assembly.GetManifestResourceStream("sphere.bin")!);
        var all = new Dictionary<string, byte[]>();
        while (r.BaseStream.Position < r.BaseStream.Length) { var name = r.ReadString(); all[name] = r.ReadBytes(r.ReadInt32()); }
        return all;
    }

    Section? Open => _l.Shown < 0 ? null : _l.Board.Sections[_l.Shown];
    int ColorOf(int topic) => topic == SphereLayout.New ? _l.Shown + 1 : Palette.TopicIndex(Open!.Topics[topic].Color);
    /// Открытая тема, чьи осколки сейчас видны.
    Topic? Now => Open?.Topics.FirstOrDefault(t => t.Name == _l.Input.Nav.Topic);

    (string, string) Core()
    {
        if (_l.Input.Nav.Section is { } id && _l.Board.Sections.FirstOrDefault(s => s.Id == id) is { } s) return (s.Count.ToString(), s.Name);
        return (_l.Board.Sections.Where(s => s.Id != "skills").Sum(s => s.Count).ToString(), "");
    }

    public override void Prepare()
    {
        // В покое кадры редкие, и пропускать сферу через один уже нельзя: будет видно шаги.
        bool rare = _l.Time - _before > .06f; _before = _l.Time;
        PrepareStar(_l.Input, _l.Time);
        foreach (var m in _l.Medals) if (!_medals.ContainsKey((m.Section, m.On))) _medals[(m.Section, m.On)] = Bitmap(MedalSize, MedalSize, () => Medallion(m.Section, m.On));
        if (_cores.Count > 12) Clear(_cores);
        var core = Core(); if (!_l.Input.Asleep && !_cores.ContainsKey(core)) _cores[core] = Bitmap(CoreW, CoreH, () => Numbers(core.Item1, core.Item2));

        // В покое всё сдвигается меньше чем на точку за кадр: хватает каждого второго, видеокарте вдвое легче.
        bool same = ReferenceEquals(_seen, _l.Input); _seen = _l.Input;
        if (!same || _l.Moving || _l.Input.Asleep) { _flat?.Dispose(); _flat = null; }
        else if (_flat is null)
        {
            _flat = Bitmap(SphereLayout.HalfWidth * 2, _l.Height + SphereLayout.NoteHeight, Flat);
            float r = _l.Unit * 1.1f; var boxes = _l.Labels().Concat(_l.Tip is { } t ? [t] : []).Select(l => l.Box).ToList();
            _from = Math.Max(0, MathF.Floor(boxes.Select(b => b.X).Append(_l.CenterX - r).Min() - 4)); _to = Math.Min(SphereLayout.HalfWidth * 2, MathF.Ceiling(boxes.Select(b => b.Right).Append(_l.CenterX + r).Max() + 4));
        }
        int frame = _frame++; if (!_l.Moving && same && !rare && frame > 0 && frame % 2 == 0) return;
        int n = Math.Min(_rings.Length, _l.Rings.Count);
        Names(n);
        for (int i = 0; i < n; i++) { var r = _l.Rings[i]; _rings[i] = new(r.TiltX, r.TiltY, r.Radius, r.Half, Palette.Section(r.Section), r.Lit, r.Turn, r.Dim, _words[i]); }
        _gems.Clear(); float u = _l.Unit; var c = _l.Center;
        foreach (var g in _l.Gems) _gems.Add(new((g.P - c) / u, 1.25f, g.Half / u, Palette.All[ColorOf(g.Topic)], g.Topic == SphereLayout.New ? g.Lit * .6f : g.Lit, Shape(g.Topic == SphereLayout.New ? "plus" : Open!.Topics[g.Topic].Icon)));
        if (Now is { } now)
            foreach (var s in _l.Shards) { float glow = now.Items[s.Item].Glow; _gems.Add(new((s.P - c) / u, 1.3f, s.Half / u, Palette.Topic(now.Color) * (.45f + .55f * glow), s.Hot ? 1.3f : .55f * glow)); }
        _scene.Render(_l.Time, _rings.AsSpan(0, n), Palette.Skin == SkinKind.GoldGlass, 1, _l.Core, 1 - _l.Opened, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_gems));
    }

    /// Номер формы кристалла для значка. Форма считается один раз, при первом показе.
    int Shape(string icon)
    {
        if (_shapes.TryGetValue(icon, out int at)) return at;
        if (_shapes.Count == SphereScene.MostShapes) return 0;
        // У домика крыша и стены нарисованы разомкнутыми, но дом сплошной.
        _scene.Shape(at = _shapes.Count, Relief.Build(icon == "plus" ? [[new(12, 4.5f), new(12, 19.5f)], [new(4.5f, 12), new(19.5f, 12)]] : Icons.Get(icon), icon == "home"));
        return _shapes[icon] = at;
    }

    /// Названия разделов для колец. Рисуются один раз, пока не сменятся.
    void Names(int n)
    {
        var names = Enumerable.Range(0, n).Select(i => _l.Board.Sections[_l.Rings[i].Section].Name.ToUpperInvariant()).ToList(); var key = string.Join('|', names);
        if (key == _named) return;
        _named = key; float dpi = 96 * _surface.Scale; const int W = SphereScene.NamesW, H = SphereScene.NameH;
        using var t = _surface.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, W, H * 5, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
        using var dxgi = t.QueryInterface<IDXGISurface>();
        using var b = _dc.CreateBitmapFromDxgiSurface(dxgi, new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), dpi, dpi, BitmapOptions.Target));
        _dc.Target = b; _dc.BeginDraw(); _dc.Clear(new Color4(0, 0, 0, 0));
        for (int i = 0; i < n; i++)
        {
            // Поля по краям: иначе при уменьшении крайние буквы срезаются. Слишком длинное название сжимается.
            float size = H * .92f / 46, wide = _text.Word(names[i]) * size, fit = Math.Min(1, (W - 12) / wide); _words[i] = (wide * fit + 12) / H;
            _dc.Transform = Matrix3x2.CreateScale(size * fit, size) * Matrix3x2.CreateTranslation(6 + wide * fit / 2, (i + .5f) * H) * Matrix3x2.CreateScale(1 / _surface.Scale);
            _text.Big(_dc, names[i], false, default, Paint(Vector3.One, 1), 0);
        }
        _dc.EndDraw().CheckError(); _dc.Target = null; _dc.Transform = Matrix3x2.Identity;
        _scene.Names(t);
    }

    /// Тёмный диск в стальной оправе, светится только знак и тонкая кромка.
    void Medallion(int section, bool on)
    {
        var c = Palette.Section(section); Vector2 o = new(MedalSize / 2); const float R = SphereLayout.MedalRadius;
        Glow(section + 1, o, 25, on ? .85f : .34f);
        using (var stops = _dc.CreateGradientStopCollection([new GradientStop(0, new Color4(.34f, .40f, .50f, 1)), new GradientStop(.45f, new Color4(.10f, .12f, .17f, 1)), new GradientStop(1, new Color4(.03f, .035f, .055f, 1))]))
        using (var steel = _dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(o - new Vector2(R * .7f, R), o + new Vector2(R * .7f, R)), stops)) _dc.FillEllipse(new Ellipse(o, R, R), steel);
        _dc.FillEllipse(new Ellipse(o, R - 2.6f, R - 2.6f), Paint(new Vector3(.012f, .018f, .034f) + c * (on ? .12f : .03f), 1));
        _dc.DrawEllipse(new Ellipse(o, R - 2.6f, R - 2.6f), Paint(on ? Shade(c, 1.4f) : c, on ? 1 : .8f), 1.1f);
        Sign(Signs.GetValueOrDefault(_l.Board.Sections[section].Id, "none"), o, 15.5f, Shade(c, on ? 1.75f : 1.4f));
        if (_l.Board.Sections[section].Error != null) { var e = o + new Vector2(11, -11); _dc.FillEllipse(new Ellipse(e, 6, 6), Paint(new(.9f, .22f, .2f), 1)); _dc.DrawLine(e - new Vector2(0, 3.4f), e + new Vector2(0, .8f), Paint(Vector3.One, 1), 1.7f); _dc.FillEllipse(new Ellipse(e + new Vector2(0, 3), 1, 1), Paint(Vector3.One, 1)); }
    }

    /// Число в ядре и название под ним. Надписи TextFactory рассчитаны на спящую фигуру, здесь они втрое меньше.
    void Numbers(string number, string word)
    {
        void Put(string s, bool big, float y, float size)
        {
            _dc.Transform = Matrix3x2.CreateScale(size) * Matrix3x2.CreateTranslation(CoreW / 2, y);
            _text.Big(_dc, s, big, default, Paint(new(.02f, .015f, .06f), .30f), big ? 12 : 10); _text.Big(_dc, s, big, default, Paint(new(.02f, .015f, .06f), .45f), big ? 6 : 6);
            _text.Big(_dc, s, big, default, Paint(new(.96f, .97f, 1), 1), 0);
        }
        Put(number, true, word == "" ? CoreH / 2 : CoreH / 2 - 14, .38f); if (word != "") Put(word, false, CoreH / 2 + 24, .36f);
        _dc.Transform = Matrix3x2.Identity;
    }

    public override void Draw()
    {
        bool asleep = _l.Input.Asleep; _fade = 1; float k = _l.Unit; var c = _l.Center;
        _base = asleep ? Matrix3x2.CreateTranslation(SphereLayout.FigureWidth / 2 - _l.CenterX, 0) : Matrix3x2.Identity;
        _dc.Transform = _base; _dc.PrimitiveBlend = PrimitiveBlend.SourceOver;
        // Картинка посчитана для этой высоты окна; при другой растягивается, пока не создана новая.
        _dc.DrawBitmap(_picture, new Rect(c.X - SphereScene.HalfWidth * k, c.Y - SphereScene.Top * k, 2 * SphereScene.HalfWidth * k, (SphereScene.Top - SphereScene.Bottom) * k), 1, InterpolationMode.Linear, null, null);
        if (asleep) { Count(_l.Input, _l.Sun, c); _dc.Transform = Matrix3x2.Identity; return; }

        if (_flat != null)
        {
            // Только занятая полоса: прозрачные поля широкого окна видеокарта иначе смешивала бы зря.
            var part = new Rect(_from, 0, _to - _from, _l.Height + SphereLayout.NoteHeight);
            _dc.DrawBitmap(_flat, part, 1, InterpolationMode.NearestNeighbor, part, null);
        }
        else Flat();
        Sun(_l.Input, _l.Sun, _l.Side); Ghost(_l.Input, _l.Side, _l.Cut);
        _dc.Transform = Matrix3x2.Identity;
    }

    void Flat()
    {
        _fade = 1; _base = Matrix3x2.Identity; var c = _l.Center;
        float shown = 1 - _l.Reveal;
        if (shown > .02f && _cores.TryGetValue(Core(), out var core)) _dc.DrawBitmap(core, new Rect(c.X - CoreW / 2, c.Y - CoreH / 2, CoreW, CoreH), shown, InterpolationMode.Linear, null, null);
        foreach (var m in _l.Medals) if (_medals.TryGetValue((m.Section, m.On), out var b)) Sprite(b, m.P, MedalSize / 2, m.Dim);
        Tools(); Labels(); Entries();
        if (_l.Tip is { } tip) { var ink = Palette.Section(tip.Section); Pill(tip.Box, 13, ink, .8f, .93f); _text.Draw(_dc, tip.Text, true, new(tip.Box.X + 12, tip.Box.Y + tip.Box.H / 2), Paint(Shade(ink, 1.55f), 1)); }
        Note(_l.Input, c.X, _l.Height, SphereLayout.NoteHeight);
    }

    /// Два шарика на подвеске у нижнего конца оси.
    void Tools()
    {
        bool gold = Palette.Skin == SkinKind.GoldGlass; Vector3 wire = gold ? new(.85f, .62f, .3f) : new(.35f, .55f, .8f), rim = gold ? new(1, .78f, .42f) : new(.45f, .72f, 1);
        var hub = _l.Center + new Vector2(0, 1.10f * _l.Unit);
        for (int side = -1; side <= 1; side += 2)
        {
            var p = _l.Tool(side); bool on = _l.Input.Hover?.Kind == (side < 0 ? HitKind.Gear : HitKind.List); const float R = SphereLayout.ToolRadius - 2;
            var from = hub + new Vector2(side * .13f * _l.Unit, 0); var to = p - new Vector2(side * R, 0);
            _dc.DrawLine(from, to, Paint(new(.07f, .09f, .14f), 1), 4); _dc.DrawLine(from, to, Paint(wire, .8f), 1);
            if (on) Glow(0, p, 28, .5f);
            Sprite(_beads[0], p, R, 1); _dc.FillEllipse(new Ellipse(p, R - 1.5f, R - 1.5f), Paint(new(.02f, .035f, .07f), .82f));
            _dc.DrawEllipse(new Ellipse(p, R - 1, R - 1), Paint(rim, on ? 1 : .55f), 1.1f);
            Sign(side < 0 ? "gear" : "list", p, 16, on ? Vector3.One : new(.72f, .84f, .98f));
            if (on) Say(side < 0 ? "Настройки" : "Списком", p, side, 24, Palette.Ink, .6f);
        }
    }

    void Labels()
    {
        if (Open is not { } s) return;
        float fade = Math.Clamp((_l.Opened - .6f) / .4f, 0, 1), calm = _l.Input.Nav.Topic != null && _l.Input.Drag is null ? .72f : 1;
        foreach (var l in _l.Plus is { } add ? _l.Topics.Append(add) : _l.Topics)
        {
            var g = _l.Gems.FirstOrDefault(g => g.Topic == l.Topic); bool on = g.Lit > .5f && !g.Open, plus = l.Topic == SphereLayout.New; var c = Palette.All[ColorOf(l.Topic)];
            float y = l.Box.Y + l.Box.H / 2, side = l.Box.X > _l.CenterX ? 1 : -1; _fade = fade * (on ? 1 : calm);
            _dc.DrawLine(new(g.P.X + side * g.Half * .4f, g.P.Y), new(side > 0 ? l.Box.X : l.Box.Right, y), Paint(c, on ? .9f : .45f), 1);
            Pill(l.Box, 13, c, on ? 1 : .45f, .88f);
            float x = l.Box.X + 12;
            if (plus) { x += 5; _dc.DrawLine(new(x - 5, y), new(x + 5, y), Paint(Shade(c, 1.4f), 1), 1.8f); _dc.DrawLine(new(x, y - 5), new(x, y + 5), Paint(Shade(c, 1.4f), 1), 1.8f); x += 12; }
            else if (_l.Dense) { Sign(s.Topics[l.Topic].Icon, new(x + 5, y), 16, Shade(c, 1.25f)); x += 18; }
            _text.Draw(_dc, l.Text, true, new(x, y), Paint(on ? Shade(c, 1.5f) : Palette.Ink, 1));
        }
        _fade = 1;
        if (_l.Message is { } m) { _fade = fade; Pill(m.Box, 13, Palette.Section(m.Section), .5f, .9f); _text.Draw(_dc, m.Text, false, new(m.Box.X + 14, m.Box.Y + m.Box.H / 2), Paint(Palette.Ink, 1)); _fade = 1; }
    }

    void Entries()
    {
        if (Now is not { } t) return;
        var c = Palette.Topic(t.Color); float fade = Math.Clamp((_l.Reveal - .6f) / .4f, 0, 1);
        foreach (var s in _l.Shards)
        {
            var item = t.Items[s.Item]; _fade = s.Alpha;
            if (s.Hot) Glow(Palette.TopicIndex(t.Color), s.P, 24, .8f);
            if (item.Today) _dc.DrawEllipse(new Ellipse(s.P, 12, 12), Paint(Shade(c, 1.6f), 1), 1.3f);
        }
        foreach (var l in _l.Entries)
        {
            var item = t.Items[l.Item]; var s = _l.Shards.First(s => s.Item == l.Item); float y = l.Box.Y + l.Box.H / 2, edge = _l.Side > 0 ? l.Box.X : l.Box.Right;
            _fade = fade * (_l.Input.Drag?.Entry == item.Id ? .3f : 1);
            // Сначала от осколка наискось до края сферы, потом ровно к подписи.
            var bend = new Vector2(edge - _l.Side * 14, y); var line = Paint(c, s.Hot ? .9f : .24f);
            _dc.DrawLine(s.P + new Vector2(_l.Side * 7, 0), bend, line, 1); _dc.DrawLine(bend, new(edge, y), line, 1);
            Pill(l.Box, 7, c, s.Hot ? 1 : 0, s.Hot ? .94f : .78f);
            _text.Draw(_dc, l.Text, false, new(l.Box.X + 8, y), Paint(s.Hot ? Shade(c, 1.6f) : Palette.Ink * (.66f + .34f * item.Glow), 1));
        }
        _fade = fade;
        if (_l.Title is { } name) { Pill(name.Box, 13, c, .8f, .92f); _text.Draw(_dc, name.Text, true, new(name.Box.X + 12, name.Box.Y + name.Box.H / 2), Paint(Shade(c, 1.5f), 1)); }
        _fade = 1;
    }

    public override void Dispose() { Clear(_medals); Clear(_cores); _flat?.Dispose(); _picture.Dispose(); _scene.Dispose(); base.Dispose(); }
}
