using System.Numerics;
using Widget.Core.Model;
using static System.MathF;

namespace Widget.Core.Layout;

/// Кольцо раздела: наклоны, поворот вокруг своей оси, радиус и полуширина в радиусах сферы, подсветка и приглушение.
public readonly record struct SphereRing(int Section, float TiltX, float TiltY, float Turn, float Radius, float Half, float Lit, float Dim);
/// Медальон раздела со знаком.
public readonly record struct Medal(int Section, Vector2 P, bool On, float Dim);
/// Кристалл темы или «плюс» (Topic = SphereLayout.New). Half – половина высоты.
public readonly record struct Gem(int Topic, Vector2 P, float Half, float Lit, bool Open);
/// Осколок – запись открытой темы.
public readonly record struct Shard(int Item, Vector2 P, float Half, float Alpha, bool Hot);

/// Расстановка сферы: кольца – разделы, кристаллы на кольце – темы, осколки вокруг открытого кристалла – записи.
/// Рисованием не занимается, поэтому проверяется тестами.
public sealed class SphereLayout(Func<string, float> measure) : ILook
{
    public const float HalfWidth = 800, FigureWidth = 560, MinHeight = 520, MaxHeight = 690, NoteHeight = 20;
    /// Сколько радиусов сферы от её середины до верхней и нижней точки фигуры.
    public const float Above = 1.31f, Below = 1.615f;
    public const float SunRadius = 26, StarSize = 104, SunY = 46, MedalRadius = 15, ToolRadius = 17, TagHeight = 26;
    public const int New = -2;
    const float TagMax = 190, EntryMax = 330, Step = 28, WideStep = 64, EntryStep = 30;
    static readonly LookSize Sizes = new(FigureWidth, HalfWidth, MinHeight, MaxHeight, NoteHeight);

    /// Наклоны и место медальона на кольце. Места подобраны перебором: не сталкиваются при любом порядке колец по величине.
    static readonly Dictionary<string, (Vector2 Tilt, float At)> Places = new()
    {
        ["plans"] = (new(.10f, 1.18f), 3.927f), ["want"] = (new(1.02f, -.66f), 5.76f), ["notes"] = (new(.60f, -1.08f), 1.571f),
        ["inbox"] = (new(1.42f, .05f), 3.011f), ["skills"] = (new(1.02f, .62f), 1.702f),
    };
    static (Vector2 Tilt, float At) Place(string id, int i) => Places.GetValueOrDefault(id, (new(.8f, .3f * i), i));

    sealed class Slot { public Vector2 P; public float Half; public int Column; public bool Seen; }
    readonly TextFit _fit = new(measure);
    readonly Dictionary<string, float> _open = [], _lit = [];
    readonly Dictionary<string, (float Radius, float Half)> _sizes = [];
    readonly Dictionary<int, Slot> _slots = [];
    LookInput _in = new(Board.Empty, State.Navigation.Closed, null, new(800, 800, MaxHeight));
    List<Hit> _ringHits = []; (float, float, float, int) _ringKey;
    string? _shown, _topic, _key; bool _stale = true;
    float _shift, _reveal, _entryPos, _entryTo, _topicTo, _core = 1;

    public LookInput Input => _in;
    public Board Board => _in.Board;
    public float Time { get; private set; }
    /// Идёт раскрытие или подсветка: тогда рисуется каждый кадр.
    public bool Moving { get; private set; }
    public float Height { get; private set; } = MaxHeight;
    public float Unit => (Height - SunY - SunRadius - 6) / (Above + Below);
    public float CenterX => HalfWidth + _shift;
    public Vector2 Center => new(CenterX, SunY + SunRadius + 4 + Above * Unit);
    public Vector2 Sun => new(CenterX, SunY);
    /// Шарики на подвеске у нижнего конца оси: −1 – настройки, 1 – вид списком.
    public Vector2 Tool(int side) => Center + new Vector2(side * .30f, 1.17f) * Unit;
    public int Side { get; private set; } = 1;
    /// Насколько открыт какой-нибудь раздел и насколько – тема.
    public float Opened { get; private set; }
    public float Reveal => _reveal;
    /// Яркость ядра: при открытой теме гаснет.
    public float Core => _core;
    /// Раздел, чьи кристаллы сейчас видны, или −1.
    public int Shown => _shown is null ? -1 : Index(_shown);
    public IReadOnlyList<SphereRing> Rings { get; private set; } = [];
    public List<Medal> Medals { get; } = [];
    public List<Gem> Gems { get; } = [];
    public List<Shard> Shards { get; } = [];
    public List<Label> Topics { get; } = [];
    public List<Label> Entries { get; } = [];
    public Label? Plus { get; private set; }
    public Label? Message { get; private set; }
    /// Название открытой темы под её кристаллом.
    public Label? Title { get; private set; }
    /// Название и число раздела под мышью.
    public Label? Tip { get; private set; }
    /// Кристаллы стоят тесно: знак темы переезжает с кристалла в подпись.
    public bool Dense { get; private set; }
    public IReadOnlyList<Hit> Hits { get; private set; } = [];
    public LookSize Size => Sizes;
    float Inner => 1.15f * Unit + 16;
    public (float X, int Side) CardPlace => (CenterX + Side * Inner, Side);
    public Hit WakePlace => new(HitKind.Wake, new(FigureWidth / 2 - Unit, Center.Y - Unit, 2 * Unit, 2 * Unit)) { Round = true };
    public string Cut(string text, float max) => _fit.Cut(text, max);

    static float Clamp(float v, float a, float b) => Max(a, Min(b, v));
    int Index(string id) { for (int i = 0; i < Board.Sections.Count; i++) if (Board.Sections[i].Id == id) return i; return -1; }

    /// Точка ленты кольца: сдвиг от середины сферы в точках экрана и глубина. across – сдвиг поперёк ленты в радиусах. Та же формула, что в sphere.hlsl.
    public static (Vector2 P, float Z) On(Vector2 tilt, float radius, float angle, float unit, float across = 0)
    {
        float X = Cos(angle) * radius, Y = Sin(angle) * radius, y = Y * Cos(tilt.X) - across * Sin(tilt.X), z = Y * Sin(tilt.X) + across * Cos(tilt.X);
        float x = X * Cos(tilt.Y) + z * Sin(tilt.Y); z = z * Cos(tilt.Y) - X * Sin(tilt.Y); float w = (4 - z) / 4;
        return (new Vector2(x, -y) / w * unit, z);
    }

    static Vector2 Facing(int section) => new(.5f, section % 2 == 0 ? .2f : -.2f);

    public bool Advance(LookInput input, float seconds)
    {
        // Ничего не изменилось и не едет – места подписей и нажатий остаются прежними.
        bool same = ReferenceEquals(input, _in) && !Moving && !_stale; _stale = false;
        _in = input; Time = Clock.Next(Time, seconds); Height = Clamp(input.Space.Height, MinHeight, MaxHeight);
        float k = 1 - Exp(-Min(seconds, .1f) * 9), moved = 0;
        float Go(float from, float to, float fine = .004f) { var v = Abs(to - from) < fine ? to : from + (to - from) * k; moved += Abs(to - v) / fine * .004f; return v; }
        var nav = input.Nav; var s = Board.Sections; int n = s.Count, open = nav.Section is null ? -1 : Index(nav.Section);
        var topic = open < 0 ? null : s[open].Topics.FirstOrDefault(t => t.Name == nav.Topic);
        Side = input.Space.Right >= input.Space.Left ? 1 : -1;

        if (nav.Section + "|" + nav.Topic is var key && key != _key)
        {
            if (nav.Section != null && nav.Section != _shown) { _slots.Clear(); _topicTo = 0; _shown = nav.Section; }
            if (nav.Topic != null) { _entryPos = _entryTo = 0; if (_topic != nav.Topic) _reveal = 0; _topic = nav.Topic; }
            _key = key;
        }

        // Чем больше записей, тем кольцо больше и шире. Открытое – всегда внешнее.
        int most = Math.Max(1, n == 0 ? 1 : s.Max(x => x.Count)); var rings = new SphereRing[n]; Opened = 0;
        var order = Enumerable.Range(0, n).OrderBy(i => i == open ? 1 : 0).ThenBy(i => s[i].Count).ThenByDescending(i => i).ToList();
        for (int j = 0; j < n; j++)
        {
            int i = order[j]; var id = s[i].Id; var (tilt, _) = Place(id, i);
            float o = _open[id] = Go(_open.GetValueOrDefault(id), i == open ? 1 : 0), slow = Time * .22f + i * 1.7f; Opened = Max(Opened, o);
            bool hot = input.Hover is { Kind: HitKind.Section } h && h.Section == id;
            float lit = _lit[id] = Go(_lit.GetValueOrDefault(id), hot || i == open ? 1 : 0, .02f), radius = .70f + .08f * j, half = .045f + .045f * Sqrt(s[i].Count / (float)most);
            _sizes[id] = _sizes.TryGetValue(id, out var was) ? (Go(was.Radius, radius), Go(was.Half, half)) : (radius, half);
            float dim = topic != null ? i == open ? .5f : .28f : open >= 0 && i != open ? .42f : s[i].Count == 0 && i != open ? .6f : 1;
            dim = _open[id + "|dim"] = Go(_open.GetValueOrDefault(id + "|dim", 1), dim);
            // Покачивание меньше точности нажатия: форму окна из-за него пересобирать не надо.
            var t = Vector2.Lerp(tilt + new Vector2(Sin(slow), Cos(slow * .8f)) * .015f, Facing(i), o * o * (3 - 2 * o));
            rings[i] = new(i, t.X, t.Y, Time * (i % 2 == 0 ? .055f : -.045f), _sizes[id].Radius, _sizes[id].Half, lit, Max(dim, hot ? .8f : 0));
        }
        Rings = rings;
        _core = Go(_core, topic != null ? .10f : open >= 0 ? .55f : 1);
        _reveal = Go(_reveal, topic != null ? 1 : 0);

        // Подписям открытого нужно место по бокам: сфера отъезжает от края экрана ровно настолько.
        float total = input.Space.Left + input.Space.Right, tag = Clamp(total / 2 - Inner, 110, TagMax), entry = Clamp(total - 2 * Inner - tag, 200, EntryMax);
        float left = Inner + (topic != null && Side < 0 ? entry : tag), right = Inner + (topic != null && Side > 0 ? entry : tag);
        float low = left - input.Space.Left, high = input.Space.Right - right;
        _shift = Go(_shift, open < 0 ? 0 : Clamp(low > high ? (low + high) / 2 : Clamp(0, low, high), -HalfWidth + left, HalfWidth - right), .3f);

        if (!same || moved > 0) Set(open, topic, tag, entry, Go);
        Moving = moved > .02f;
        return Moving;
    }

    void Set(int open, Topic? topic, float tag, float entry, Func<float, float, float, float> go)
    {
        Medals.Clear(); Gems.Clear(); Shards.Clear(); Topics.Clear(); Entries.Clear(); Plus = Message = Title = Tip = null;
        var hits = new List<Hit>(); var s = Board.Sections; var c = Center; float u = Unit;
        if (_in.CanWrite) hits.Add(Circle(HitKind.Sun, Sun, SunRadius));
        hits.Add(Circle(HitKind.Gear, Tool(-1), ToolRadius)); hits.Add(Circle(HitKind.List, Tool(1), ToolRadius));

        // Закрытая сфера: медальоны на кольцах. Открытая: дуга наверху, чтобы кристаллы и подписи их не закрывали.
        float gather = Opened * Opened * (3 - 2 * Opened);
        for (int i = 0; i < s.Count; i++)
        {
            var (tilt, at) = Place(s[i].Id, i); float a = (i - (s.Count - 1) / 2f) * .36f;
            var p = c + Vector2.Lerp(On(tilt, _sizes[s[i].Id].Radius, at, u).P, new Vector2(Sin(a), -Cos(a)) * .80f * u, gather);
            Medals.Add(new(i, p, _lit[s[i].Id] > .5f, Opened > .5f && i != open ? .75f : 1));
            hits.Add(Circle(HitKind.Section, p, MedalRadius + 2, s[i].Id));
            if (_in.Hover is not { Kind: HitKind.Section } h || h.Section != s[i].Id) continue;
            var say = $"{s[i].Name}  {s[i].Count}" + (s[i].Error is { } e ? "  !  " + e : ""); say = Cut(say, 300); float w = _fit.Wide(say) + 24;
            float x = p.X < c.X ? p.X - MedalRadius - 8 - w : p.X + MedalRadius + 8;
            // Не помещается на экран с внешней стороны – встаёт с внутренней.
            if (x < HalfWidth - _in.Space.Left) x = p.X + MedalRadius + 8; else if (x + w > HalfWidth + _in.Space.Right) x = p.X - MedalRadius - 8 - w;
            Tip = new(say, gather > .5f ? new(p.X - w / 2, p.Y + MedalRadius + 6, w, TagHeight) : new(x, p.Y - TagHeight / 2, w, TagHeight), i, -1, -1);
        }

        int shown = Shown;
        if (shown >= 0 && (open == shown || Opened > .02f)) PlaceTopics(shown, open == shown, topic, tag, hits, go);
        else { _shown = null; _slots.Clear(); }
        if (topic != null) PlaceEntries(open, topic, entry, hits, go);

        if (open < 0) { hits.AddRange(RingHits()); hits.Add(Circle(HitKind.Body, c, .37f * u)); }
        else hits.Add(Circle(HitKind.Body, c, 1.06f * u));
        Hits = hits;
    }

    static Hit Circle(HitKind kind, Vector2 p, float r, string? section = null, string? topic = null, string? entry = null) =>
        new(kind, new(p.X - r, p.Y - r, 2 * r, 2 * r), section, topic, entry) { Round = true };

    /// Лента кольца целиком, с бортами и кромками, – две цепочки кругов вдоль её краёв, ближние к смотрящему первыми. Пересчитывается, только когда меняются размеры.
    List<Hit> RingHits()
    {
        var s = Board.Sections; float sum = 0; for (int i = 0; i < s.Count; i++) sum += (_sizes[s[i].Id].Radius + 3 * _sizes[s[i].Id].Half) * (i + 1.37f);
        var key = (Unit, CenterX, sum, s.Count);
        if (key == _ringKey) return _ringHits;
        _ringKey = key; var all = new List<(float Z, Hit Hit)>();
        for (int i = 0; i < s.Count; i++)
        {
            // Середина толщины ленты; круги чуть выходят за борта, там стоят замки.
            float r = _sizes[s[i].Id].Radius - .025f, half = _sizes[s[i].Id].Half, reach = .6f * half * Unit + 4; int n = (int)(2 * PI * r * Unit / 12);
            for (int j = 0; j < n; j++)
                for (int side = -1; side <= 1; side += 2)
                {
                    var (p, z) = On(Place(s[i].Id, i).Tilt, r, 2 * PI * j / n, Unit, side * .55f * half);
                    all.Add((z, Circle(HitKind.Section, Center + p, reach * 4 / (4 - z), s[i].Id)));
                }
        }
        return _ringHits = [.. all.OrderByDescending(a => a.Z).Select(a => a.Hit)];
    }

    /// Край открытого кольца на этой высоте: там стоит кристалл.
    float Edge(int section, float dy, int side)
    {
        float best = 0, off = float.MaxValue; var tilt = Facing(section);
        for (int i = 0; i < 72; i++)
        {
            var p = On(tilt, 1.02f, 2 * PI * i / 72, Unit).P; if (p.X * side <= 0) continue;
            if (Abs(p.Y - dy) < off) (off, best) = (Abs(p.Y - dy), p.X);
        }
        return best;
    }

    void PlaceTopics(int section, bool on, Topic? opened, float tag, List<Hit> hits, Func<float, float, float, float> go)
    {
        var s = Board.Sections[section]; float u = Unit, area = (opened is null ? 1.6f : 1.25f) * u;   // ниже стоит название открытой темы, кристаллы под него не заходят
        int per = (int)(area / Step) + 1; bool ready = on && Opened > .6f;
        var list = Enumerable.Range(0, s.Topics.Count).Where(i => s.Topics[i] != opened).ToList();
        if (_in.CanWrite && s is { Id: not "skills", Error: null }) list.Add(New);
        // Открыт раздел – темы по обе стороны, сверху вниз, сначала левая. Открыта тема – все на одной стороне, на другой записи.
        int columns = opened is null ? 2 : 1, seen = Math.Min(list.Count, per * columns);
        _topicTo = Clamp(_topicTo, 0, list.Count - seen); int first = (int)Round(_topicTo), rows = Math.Max(1, (seen + columns - 1) / columns);
        float step = rows < 2 ? WideStep : Min(WideStep, area / (rows - 1)); Dense = step < 44;
        foreach (var slot in _slots.Values) slot.Seen = false;

        Slot At(int id, Vector2 target, float half, int column, float grow)
        {
            // Из столбика в столбик кристалл не летит через всю сферу, а вырастает на новом месте.
            if (!_slots.TryGetValue(id, out var at)) _slots[id] = at = new() { P = target, Column = column };
            else if (at.Column != column && at.Column != 0 && column != 0) (at.P, at.Column, at.Half) = (target, column, 0);
            at.Column = column; at.Seen = true;
            at.P = new(go(at.P.X, target.X, .3f), go(at.P.Y, target.Y, .3f)); at.Half = go(at.Half, half * grow, .3f); return at;
        }

        for (int j = 0; j < seen; j++)
        {
            int id = list[first + j], side = columns == 1 ? -Side : j < rows ? -1 : 1, row = side > 0 && columns == 2 ? j - rows : j, count = columns == 1 ? seen : side < 0 ? rows : seen - rows;
            float dy = (row - (count - 1) / 2f) * step - (opened is null ? 0 : .12f * u);
            bool hot = _in.Hover is { Kind: HitKind.Topic or HitKind.NewTopic } h && h.Section == s.Id && (id == New ? h.Kind == HitKind.NewTopic : h.Topic == s.Topics[id].Name);
            var at = At(id, new(Edge(section, dy, side), dy), Min(27, step * .56f) * (hot ? 1.12f : 1) * (opened is null ? 1 : .85f), side, on ? 1 : 0);
            Gems.Add(new(id, Center + at.P, at.Half, hot ? 1 : opened is null ? .35f : .12f, false));
            if (!ready) continue;
            var number = id == New ? "" : $"  {s.Topics[id].Items.Count}"; float pad = Dense || id == New ? 40 : 24;
            var text = id == New ? "Новая тема" : Cut(s.Topics[id].Name, tag - pad - 4 - _fit.Wide(number)) + number;
            float w = _fit.Wide(text) + pad, y = Center.Y + dy - TagHeight / 2, x = side > 0 ? CenterX + Inner : CenterX - Inner - w;
            var label = new Label(text, new(x, y, w, TagHeight), section, id, -1);
            if (id == New) Plus = label; else Topics.Add(label);
            // Нажимается вся строка вместе с кристаллом: соседние строки смыкаются.
            float near = CenterX + at.P.X - side * 16, tall = Min(step, 44);
            hits.Add(new(id == New ? HitKind.NewTopic : HitKind.Topic, side > 0 ? new(near, Center.Y + dy - tall / 2, x + w - near, tall) : new(x, Center.Y + dy - tall / 2, near - x, tall), s.Id, id == New ? null : s.Topics[id].Name));
        }
        if (opened != null)
        {
            int id = s.Topics.ToList().IndexOf(opened); var at = At(id, new(0, -.03f * u), .40f * u, 0, 1);
            Gems.Add(new(id, Center + at.P, at.Half, .55f, true));
            hits.Add(Circle(HitKind.Topic, Center + at.P, .30f * u, s.Id, opened.Name));
        }
        // Уехавшие за край списка сжимаются и исчезают.
        foreach (var (id, slot) in _slots.ToList())
        {
            if (slot.Seen) continue;
            slot.Half = go(slot.Half, 0, .3f); if (slot.Half < 1 || id >= s.Topics.Count) { _slots.Remove(id); continue; }
            Gems.Add(new(id, Center + slot.P, slot.Half, 0, false));
        }
        if (ready && s.Topics.Count == 0 && (s.Error ?? "Пока пусто") is var say) Message = Under(Cut(say, 1.6f * u), section, -1, 28);
    }

    Label Under(string text, int section, int topic, float pad) { float w = _fit.Wide(text) + pad; return new(text, new(CenterX - w / 2, Center.Y + .74f * Unit - TagHeight / 2, w, TagHeight), section, topic, -1); }

    void PlaceEntries(int section, Topic topic, float max, List<Hit> hits, Func<float, float, float, float> go)
    {
        var s = Board.Sections[section]; int t = s.Topics.ToList().IndexOf(topic), n = topic.Items.Count; float u = Unit;
        float top = SunY + 34, area = Height - 18 - top, middle = top + area / 2; int fits = (int)(area / EntryStep);
        _entryTo = Clamp(_entryTo, 0, Max(0, n - fits)); _entryPos = go(_entryPos, _entryTo, .01f);
        int rows = Math.Min(n, fits), from = n, to = -1; bool card = _in.Nav.Entry != null; string? over = null;
        float half = Min(.87f, Max(1, rows - 1) * .12f);
        for (int i = 0; i < n; i++)
        {
            float row = i - _entryPos; if (row < -.4f || row > fits - .6f) continue;
            from = Math.Min(from, i); to = i;
            var item = topic.Items[i]; bool hot = _in.Nav.Entry == item.Id || _in.Hover is { Kind: HitKind.Entry } h && h.Entry == item.Id; if (_in.Hover?.Entry == item.Id) over = item.Title;
            float a = rows < 2 ? 0 : (row / (rows - 1) * 2 - 1) * half, far = (i % 2 == 0 ? .58f : .71f) * u * _reveal;
            var p = Center + new Vector2(Side * Cos(a), Sin(a)) * far;
            Shards.Add(new(i, p, (hot ? 13 : 9.5f) * _reveal, _reveal, hot));
            if (_reveal < .6f) continue;
            hits.Add(Circle(HitKind.Entry, p, 9, s.Id, topic.Name, item.Id));
            if (card) continue;     // с этой стороны стоит карточка
            var text = Cut(item.Title, max - 20); float w = _fit.Wide(text) + 16, y = middle + (row - (rows - 1) / 2f) * EntryStep, x = Side > 0 ? CenterX + Inner : CenterX - Inner - w;
            Entries.Add(new(text, new(x, y - 12, w, 24), section, t, i));
            hits.Add(new(HitKind.Entry, new(x, y - EntryStep / 2, w, EntryStep), s.Id, topic.Name, item.Id));
        }
        if (_reveal < .6f) return;
        var part = to - from + 1 < n ? $"  {from + 1}–{to + 1} из {n}" : $"  {n}"; float room = 1.2f * u;
        Title = card && over != null ? Under(Cut(over, 1.6f * u), section, t, 24) : Under(Cut(topic.Name, room - _fit.Wide(part)) + part, section, t, 24);
    }

    public void Scroll(float steps, bool overEntries)
    {
        _stale = true;
        if (overEntries && _in.Nav.Topic != null) _entryTo += steps; else _topicTo += steps;
    }

    /// Все видимые подписи: по ним тест ищет наложения.
    public IEnumerable<Label> Labels() => new[] { Plus, Message, Title }.OfType<Label>().Concat(Topics).Concat(Entries);

    /// Список уже стоит по важности: кнопки, медальоны, темы, записи, ближние кольца, середина.
    public Hit? HitAt(IReadOnlyList<Hit> hits, float x, float y)
    {
        foreach (var h in hits)
        {
            if (!h.Covers(x, y)) continue;
            if (h.Kind != HitKind.Entry || !h.Round) return h;
            // Осколки стоят тесно: отвечает ближайший.
            return hits.Where(o => o.Kind == HitKind.Entry && o.Round && o.Covers(x, y)).MinBy(o => Off(o, x, y));
        }
        return null;
    }

    static float Off(Hit h, float x, float y) { float dx = h.Box.X + h.Box.W / 2 - x, dy = h.Box.Y + h.Box.H / 2 - y; return dx * dx + dy * dy; }

    /// Куда упадёт запись: тема, «плюс» или медальон под мышью, иначе ближайшая тема рядом.
    public Hit? DropPlace(IReadOnlyList<Hit> hits, float x, float y, string section)
    {
        if (HitAt(hits, x, y) is { Kind: HitKind.Section or HitKind.Topic or HitKind.NewTopic } at) return at;
        return hits.Where(h => h.Kind is HitKind.Topic or HitKind.NewTopic && h.Section == section && !h.Round
            && x >= h.Box.X - 14 && x <= h.Box.Right + 14 && y >= h.Box.Y - 10 && y <= h.Box.Bottom + 10).MinBy(h => Abs(h.Box.Y + h.Box.H / 2 - y));
    }
}
