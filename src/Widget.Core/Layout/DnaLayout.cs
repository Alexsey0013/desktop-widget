using System.Numerics;
using Widget.Core.Model;
using static System.MathF;

namespace Widget.Core.Layout;

public readonly record struct RailPoint(Vector2 P, float Z, float Scale, float Angle);
/// Ряд спирали: пустой верхний, орбита раздела, перекладина направления или «плюс» под ними.
public sealed record Row(int Section, int Topic, float Height, float V, float Open)
{
    public const int New = -2;
    public bool Orbit => Section >= 0 && Topic == -1;
    public bool Plus => Topic == New;
}
public sealed record Label(string Text, Box Box, int Section, int Topic, int Item);

/// Расстановка ДНК: где что стоит. Рисованием не занимается, поэтому проверяется тестами.
public sealed class DnaLayout(Func<string, float> measure) : ILook
{
    public const float HalfWidth = 800, Width = HalfWidth * 2, MinHeight = 520, MaxHeight = 690;
    /// Закрытая фигура вместе с орбитами.
    public const float FigureWidth = 320;
    public const float Ry = 17, Band = 13, TagHeight = 26, EntryStep = 30, Half = 24;
    const float Pad = 34, Under = 1.75f, MinGap = 38, MaxGap = 60, TagMax = 190, EntryMax = 330;

    readonly Dictionary<string, float> _open = [];
    LookInput _in = new(Board.Empty, State.Navigation.Closed, null, new(800, 800, MaxHeight));
    float _pos, _to, _spin, _shift, _entryPos, _entryTo, _reveal;
    Row? _facing;
    string _key = "";

    public float Time { get; private set; }
    public float Height { get; private set; } = MaxHeight;
    public float Radius { get; private set; } = 89;
    /// Полоска под фигурой для пометки режима.
    public const float NoteHeight = 20;
    /// Полоска над фигурой, где светит солнце. Height – нижний край фигуры, считая с этой полоской.
    public const float Top = 30, SunRadius = 26, StarSize = 104;
    public Vector2 Sun => new(CenterX, 46);
    /// Кубики на верхней ступеньке: настройки и вид списком. Она вращается вместе с фигурой.
    public const float ToolRadius = 17;
    public Vector2 Tool(int side) => Rail(First, side).P;
    public float Span => Height - Top;
    public float Middle => Top + Span / 2;
    public float Rx => Radius * 1.42f;
    public float Gap { get; private set; } = 55;
    public float CenterX => HalfWidth + _shift;
    public int Side { get; private set; } = 1;
    public List<Row> Rows { get; private set; } = [];
    public Board Board => _in.Board;
    public LookInput Input => _in;
    public List<Label> Topics { get; } = [];
    public List<Label> Entries { get; } = [];
    public Label? Message { get; private set; }
    public Label? Plus { get; private set; }
    public IReadOnlyList<Hit> Hits { get; private set; } = [];
    static readonly LookSize Sizes = new(FigureWidth, HalfWidth, MinHeight, MaxHeight, NoteHeight);
    public LookSize Size => Sizes;
    public Hit WakePlace => new(HitKind.Wake, new(20, Top - 10, FigureWidth - 40, Height - Top));
    Hit? ILook.HitAt(IReadOnlyList<Hit> hits, float x, float y) => HitTest(hits, x, y);
    Hit? ILook.DropPlace(IReadOnlyList<Hit> hits, float x, float y, string section) => DropAt(hits, x, y, section);
    public (float X, int Side) CardPlace => (CenterX + Side * (Rx * 1.13f + 16), Side);
    /// Верхняя ступенька. Спираль длиннее экрана прокручивается под ней, а сама она всегда стоит под солнцем.
    public float First => Rows[0].V;
    /// Начало спирали, от него же отсчитывается поворот.
    public const float Start = Step / 2;
    const float Step = 1.1f;
    public float Last => Rows[^1].V;

    static float Ease(float from, float to, float k) => Abs(to - from) < .004f ? to : from + (to - from) * k;
    static float Clamp(float v, float a, float b) => Max(a, Min(b, v));
    float OpenOf(string key) => _open.GetValueOrDefault(key);

    public bool Advance(LookInput input, float seconds)
    {
        _in = input;
        Time = Clock.Next(Time, seconds);
        float k = 1 - Exp(-Min(seconds, .1f) * 9), moved = 0;
        float Go(float from, float to) { var v = Ease(from, to, k); moved += Abs(to - v); return v; }

        Height = Clamp(input.Space.Height, MinHeight, MaxHeight);
        Radius = Min(90, Span * .135f);
        var nav = input.Nav;
        foreach (var s in Board.Sections)
        {
            _open[s.Id] = Go(OpenOf(s.Id), s.Id == nav.Section ? 1 : 0);
            foreach (var t in s.Topics) _open[s.Id + "|" + t.Name] = Go(OpenOf(s.Id + "|" + t.Name), s.Id == nav.Section && t.Name == nav.Topic ? 1 : 0);
        }
        Rows = BuildRows(s => OpenOf(s.Id));
        float total = Rows.Sum(r => r.Height), area = Span - 2 * Pad, view;
        Gap = Clamp(area / total, MinGap, MaxGap);
        view = area / Gap;

        // Цель прокрутки считается по конечным размерам, чтобы открытое сразу ехало куда надо.
        var end = BuildRows(s => s.Id == nav.Section ? 1 : 0);
        float endTotal = end.Sum(r => r.Height), endView = area / Clamp(area / endTotal, MinGap, MaxGap);
        var key = nav.Section + "|" + nav.Topic;
        if (key != _key)
        {
            _key = key; _entryPos = _entryTo = 0;
            if (end.FirstOrDefault(r => r.Orbit && Board.Sections[r.Section].Id == nav.Section) is { } orbit)
            {
                var last = end.Last(r => r.Section == orbit.Section);
                _to = Min((orbit.V - Under + last.V + 1) / 2, orbit.V - Under + endView / 2);
                if (end.FirstOrDefault(r => r.Topic >= 0 && r.Section == orbit.Section && Board.Sections[r.Section].Topics[r.Topic].Name == nav.Topic) is { } open)
                    _to = Clamp(_to, open.V + 1.2f - endView / 2, open.V - Under + endView / 2);
            }
        }
        _to = endTotal <= endView + .05f ? endTotal / 2 : Clamp(_to, endView / 2, endTotal - endView / 2);
        _pos = _pos == 0 ? _to : Go(_pos, _to);
        Rows[0] = Rows[0] with { V = Max(Start, _pos - view / 2 + Start) };

        // Фигура отъезжает от края экрана, чтобы подписям хватило места.
        Side = input.Space.Right >= input.Space.Left ? 1 : -1;
        bool section = nav.Section != null, topic = nav.Topic != null;
        float tags = section ? Rx * 1.13f + 20 + TagMax : Rx * 1.18f + 6, list = topic ? Radius + 100 + EntryMax : section ? Rx * 1.13f + 40 : Rx * 1.18f + 6;
        float needLeft = Side > 0 ? tags : list, needRight = Side > 0 ? list : tags;
        float low = needLeft - input.Space.Left, high = input.Space.Right - needRight;
        _shift = Go(_shift, Clamp(low > high ? (low + high) / 2 : Clamp(0, low, high), -HalfWidth + needLeft, HalfWidth - needRight));

        // Открытое направление поворачивается лицом.
        _facing = nav.Topic is null ? null : Rows.FirstOrDefault(r => r.Topic >= 0 && IsOpen(r.Section, r.Topic));
        if (_facing is { } facing)
        {
            float g = -.5f * facing.V;
            while (g < -PI / 2) g += PI;
            _spin = Go(_spin, g);
        }
        else _spin += seconds * .1f;
        _spin = IEEERemainder(_spin, 2 * PI);
        _entryPos = Go(_entryPos, _entryTo);
        _reveal = Go(_reveal, topic ? 1 : 0);
        Place();
        return moved > .02f;
    }

    List<Row> BuildRows(Func<Section, float> open)
    {
        var rows = new List<Row>(); float v = 0;
        void Add(int s, int t, float h, float z) { rows.Add(new(s, t, h, v + h / 2, z)); v += h; }
        Add(-1, -1, Step, 0);
        for (int s = 0; s < Board.Sections.Count; s++)
        {
            float z = open(Board.Sections[s]);
            Add(s, -1, 1.25f, z);
            for (int t = 0; t < Board.Sections[s].Topics.Count; t++) Add(s, t, .42f + .62f * z, z);
            if (z > 0 && _in.CanWrite && Board.Sections[s] is { Id: not "skills", Error: null }) Add(s, Row.New, 1.04f * z, z);
        }
        return rows;
    }

    public void Scroll(float steps, bool overEntries)
    {
        if (overEntries) _entryTo += steps; else _to += steps * 1.2f;
    }

    public float Y(float v) => Middle + (v - _pos) * Gap;
    /// Плавное исчезновение под верхней ступенькой, если спираль под неё уехала, и у нижнего края.
    public float Edge(Row r)
    {
        if (r.Section < 0) return 1;
        float y = Y(r.V), above = Clamp((y - Y(First) - 20) / 20, 0, 1), away = Clamp(First - Start, 0, 1);
        return Min(1 - away * (1 - above), Low(y));
    }
    /// То же для самих ниток: они доходят до ступеньки.
    public float EdgeAt(float v) => v < First ? 0 : Low(Y(v));
    float Low(float y) => Clamp((Height - 14 - y) / 20, 0, 1);

    public RailPoint Rail(float v, int side)
    {
        // Верхняя ступенька поворачивается вместе со всеми: закреплённая, она скручивала бы спираль под собой.
        float a = .5f * (v - Start) - 1.29f + .1f * Sin(Time * .6f) + _spin + .25f * _reveal + (side == 1 ? 2.58f : 0);
        float z = Cos(a), f = 3.8f / (3.8f - z);
        return new(new(CenterX + Sin(a) * Radius * f, Y(v) + z * 5), z, f, a);
    }

    public Row RowAt(float v) => Rows.FirstOrDefault(r => v <= (r.Section < 0 ? Step : r.V + r.Height / 2)) ?? Rows[^1];
    public float Tilt(int section) => (section % 2 == 0 ? 1 : -1) * (8 + 3 * Sin(Time * .45f + section * 1.7f));
    public bool IsOpen(int section, int topic) => Board.Sections[section].Id == _in.Nav.Section && Board.Sections[section].Topics[topic].Name == _in.Nav.Topic;
    /// 0…1: насколько нитка записей вытянута из фигуры.
    public float Reveal(int section, int topic) => OpenOf(Board.Sections[section].Id + "|" + Board.Sections[section].Topics[topic].Name);

    public string PlateText(int s) => $"{Board.Sections[s].Name}  {(Board.Sections[s] is { Error: not null, Count: 0 } ? "!" : Board.Sections[s].Count)}";

    /// Подпись таблички: прямоугольник с запасом на наклон и изгиб орбиты.
    public Box PlateBox(Row r)
    {
        float half = Wide(PlateText(r.Section)) * 15 / 14 / 2, y = Y(r.V) + Ry;
        float bend = Ry * (1 - Cos(half / Rx)), tilt = 11 * half / Rx;
        return new(CenterX - half, y - 9 - bend - tilt, half * 2, 18 + bend + 2 * tilt);
    }

    readonly TextFit _fit = new(measure);
    float Wide(string text) => _fit.Wide(text);
    public string Cut(string text, float max) => _fit.Cut(text, max);

    void Place()
    {
        Topics.Clear(); Entries.Clear(); Message = null; Plus = null;
        var hits = new List<Hit>();
        float inner = Rx * 1.13f + 20, back = -Side;
        for (int i = 0; i < Rows.Count; i++)
        {
            var r = Rows[i];
            if (r.Section < 0 || Edge(r) <= .25f) continue;
            var s = Board.Sections[r.Section];
            if (r.Orbit)
            {
                hits.Add(new(HitKind.Section, new(CenterX - Rx * 1.13f, Y(r.V) - Ry - 20, Rx * 2.26f, 2 * Ry + 44), s.Id) { Round = true, Plate = PlateBox(r) });
                if (r.Open > .6f && (s.Error ?? (s.Count == 0 ? "Пока пусто" : null)) is { } say && s.Topics.Count == 0)
                {
                    var t = Cut(say, TagMax + 60); float w = Wide(t) + 28;
                    Message = new(t, Tag(back, inner, w, Y(r.V) + 4), r.Section, -1, -1);
                }
                continue;
            }
            if (r.Open <= .6f) continue;
            // Место нажатия – весь ряд вместе с дальним кубиком: он вращается и выходит за радиус. Соседние ряды смыкаются,
            // иначе нажатие между ними означало бы «шаг назад».
            float far = CenterX - back * (Radius * 1.08f + 24);
            Hit Whole(HitKind kind, Box b, string? name) => new(kind, back < 0 ? new(b.X, Y(r.V) - Half, far - b.X, 2 * Half) : new(far, Y(r.V) - Half, b.Right - far, 2 * Half), s.Id, name);
            if (r.Plus)
            {
                const string add = "Новая тема"; var p = Tag(back, inner, Wide(add) + 40, Y(r.V));
                Plus = new(add, p, r.Section, Row.New, -1);
                hits.Add(Whole(HitKind.NewTopic, p, null));
                continue;
            }
            var topic = s.Topics[r.Topic]; var count = $"  {topic.Items.Count}";
            var text = Cut(topic.Name, TagMax - 44 - Wide(count)) + count;
            var box = Tag(back, inner, Wide(text) + 40, Y(r.V));
            Topics.Add(new(text, box, r.Section, r.Topic, -1));
            hits.Add(Whole(HitKind.Topic, box, topic.Name));
            if (IsOpen(r.Section, r.Topic)) PlaceEntries(r, topic, s.Id, hits);
        }
        // Нажатие на саму спираль – шаг назад.
        hits.Add(new(HitKind.Body, new(CenterX - Radius - 14, Top + 14, 2 * Radius + 28, Span - 28)));
        if (_in.CanWrite) hits.Add(new(HitKind.Sun, new(Sun.X - SunRadius, Sun.Y - SunRadius, 2 * SunRadius, 2 * SunRadius)) { Round = true });
        // Ближний кубик заслоняет дальний: дальнему остаётся только видимая часть.
        int near = Rail(First, 0).Z >= Rail(First, 1).Z ? 0 : 1; Vector2 n = Tool(near), f = Tool(1 - near); const float R = ToolRadius;
        float left = f.X < n.X ? f.X - R : Max(f.X - R, n.X + R), right = f.X < n.X ? Min(f.X + R, n.X - R) : f.X + R;
        hits.Add(new(near == 0 ? HitKind.Gear : HitKind.List, new(n.X - R, n.Y - R, 2 * R, 2 * R)));
        if (right - left > 3) hits.Add(new(near == 0 ? HitKind.List : HitKind.Gear, new(left, f.Y - R, right - left, 2 * R)));
        hits.Sort((a, b) => b.Kind.CompareTo(a.Kind));
        Hits = hits;
    }

    Box Tag(float side, float inner, float w, float y) =>
        new(side > 0 ? CenterX + inner : CenterX - inner - w, y - TagHeight / 2, w, TagHeight);

    public Vector2 EntryBead(int i, int count) => new(CenterX + Side * (Radius + 66 + 24 * Cos(Clamp((EntryY(i, count) - Middle) / Span, -.5f, .5f) * PI)), EntryY(i, count));

    float EntryY(int i, int count)
    {
        float fit = Span - 70, h = (count - 1) * EntryStep;
        float mid = h <= fit ? Clamp(_facing is null ? Middle : Y(_facing.V), Top + 35 + h / 2, Height - 35 - h / 2) : Top + 35 + h / 2;
        return mid - h / 2 + (i - _entryPos) * EntryStep;
    }

    void PlaceEntries(Row row, Topic topic, string section, List<Hit> hits)
    {
        int n = topic.Items.Count;
        _entryTo = Clamp(_entryTo, 0, Max(0, n - 1 - (Span - 70) / EntryStep));
        if (Reveal(row.Section, row.Topic) < .6f) return;
        for (int i = 0; i < n; i++)
        {
            float y = EntryY(i, n);
            if (y < Top + 34 || y > Height - 34) continue;
            float x = CenterX + Side * (Radius + 112);
            var text = Cut(topic.Items[i].Title, EntryMax - 40); float w = Wide(text) + 16;
            var box = new Box(Side > 0 ? x : x - w, y - 12, w, 24);
            Entries.Add(new(text, box, row.Section, row.Topic, i));
            float bead = EntryBead(i, n).X - Side * 13;
            hits.Add(new(HitKind.Entry, Side > 0 ? new(bead, y - 15, box.Right - bead, 30) : new(box.X, y - 15, bead - box.X, 30), section, topic.Name, topic.Items[i].Id));
        }
    }

    /// Все видимые подписи: по ним тест ищет наложения.
    public IEnumerable<Label> Labels()
    {
        foreach (var r in Rows.Where(r => r.Orbit && Edge(r) > .25f)) yield return new(PlateText(r.Section), PlateBox(r), r.Section, -1, -1);
        foreach (var l in Topics.Concat(Entries)) yield return l;
        if (Message != null) yield return Message;
        if (Plus != null) yield return Plus;
    }

    /// Куда упадёт запись раздела: тема или «плюс» под мышью, иначе ближайшие рядом, иначе орбита.
    public static Hit? DropAt(IReadOnlyList<Hit> hits, float x, float y, string section)
    {
        var at = HitTest(hits, x, y);
        var near = hits.Where(h => h.Kind is HitKind.Topic or HitKind.NewTopic && h.Section == section && x >= h.Box.X - 14 && x <= h.Box.Right + 14 && Off(h, y) <= Half + 2).MinBy(h => Off(h, y));
        // Бросить на название орбиты – убрать тему. У края названия побеждает соседняя тема.
        if (near != null && (Off(near, y) <= 20 || at is not { Kind: HitKind.Section } || at.Plate?.Contains(x, y) != true)) return near;
        return at is { Kind: HitKind.Section } ? at : null;
    }

    static float Off(Hit h, float y) => Abs(h.Box.Y + h.Box.H / 2 - y);

    public static Hit? HitTest(IReadOnlyList<Hit> hits, float x, float y)
    {
        // «Плюс» и темы равны: между ними решает расстояние. Название орбиты сильнее края соседней темы, но не её подписи.
        int Rank(Hit h) => h.Kind switch
        {
            HitKind.Topic or HitKind.NewTopic => Off(h, y) <= TagHeight / 2 ? 5 : 3,
            HitKind.Section => h.Plate?.Contains(x, y) == true ? 4 : 2,
            HitKind.Body => 1, _ => 6,
        };
        return hits.Where(h => h.Box.Contains(x, y)).OrderByDescending(Rank).ThenBy(h => Off(h, y)).FirstOrDefault();
    }
}
