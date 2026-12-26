using System.Numerics;
using Widget.Core.Model;
using static System.MathF;

namespace Widget.Core.Layout;

/// Место темы: ряд снизу вверх, сторона и группа волокон, которая сейчас смотрит туда.
public readonly record struct TreeSlot(int Row, int Side, int Group);

/// Расстановка древа: где стоят подписи, куда повёрнуто дерево и на что нажимают.
public sealed class TreeLayout(Func<string, float> measure) : ILook
{
    public const float FigureWidth = 720, HalfWidth = 740, MinHeight = 560, MaxHeight = 690, NoteHeight = 20;
    public const float TagHeight = 26, PlateHeight = 28, EntryStep = 30, ToolRadius = 17, SunRadius = 26, StarSize = 104;
    const float TagMax = 180, NearTrunk = 34, InnerMin = 236, ListMin = 240, ListMax = 330, Wide = 1.65f, Tall = 3.2f;
    /// Наклон взгляда сверху и расстояние до глаза, те же числа в tree.hlsl.
    public const float Pitch = .13f, Eye = 5, Pivot = .55f;
    static readonly float[] CrownRows = [.62f, .90f, 1.18f, 1.46f], RootRows = [-.33f, -.55f, -.77f], CloudRows = [.78f, 1.0f, 1.27f, 1.52f];
    /// С каких рядов начинать, когда тем мало.
    static readonly int[] CrownFirst = [1, 2, 0, 3], RootFirst = [0, 1, 2];
    static readonly LookSize Sizes = new(FigureWidth, HalfWidth, MinHeight, MaxHeight, NoteHeight);

    readonly TextFit _fit = new(measure);
    readonly Dictionary<string, float> _open = [];
    LookInput _in = new(Board.Empty, State.Navigation.Closed, null, new(800, 800, MaxHeight));
    float _shift, _yaw, _turn = 1, _entryPos, _entryTo, _rowTo, _list = ListMax;
    string _key = "";

    public float Time { get; private set; }
    public float Height { get; private set; } = MaxHeight;
    /// Единица дерева в единицах Windows.
    public float S { get; private set; } = MaxHeight / Tall;
    public float CenterX => HalfWidth + _shift;
    public float Ground => Height - .9f * S;
    public int Side { get; private set; } = 1;
    public float Yaw => _yaw + Sway * .06f * Sin(Time * .5f);
    /// Оборот за две минуты.
    const float Speed = 2 * PI / 120;
    /// Покачивание сменяет вращение и уступает ему постепенно, поэтому дерево не дёргается.
    float Sway { get { float w = Clamp(1 - _turn, 0, 1); return w * w * (3 - 2 * w); } }
    /// Где начинается столбец записей, считая от ствола.
    public float Inner => Max(1.2f * S, InnerMin);
    public Board Board => _in.Board;
    public LookInput Input => _in;
    public List<Label> Plates { get; } = [];
    public List<Label> Topics { get; } = [];
    public List<Label> Entries { get; } = [];
    public Dictionary<int, TreeSlot> Slots { get; } = [];
    public Label? Message { get; private set; }
    public Label? Plus { get; private set; }
    /// Есть ли темы выше и ниже видимых.
    public bool MoreUp { get; private set; }
    public bool MoreDown { get; private set; }
    /// Солнце – над серединой кроны.
    public Vector2 Sun => At(0, 2.06f);
    public Vector2 Tool(int which) => At(0, which == 0 ? .47f : .25f);
    public IReadOnlyList<Hit> Hits { get; private set; } = [];
    public LookSize Size => Sizes;
    public Hit WakePlace => new(HitKind.Wake, new(30, 0, FigureWidth - 60, Height)) { Round = true };
    public (float X, int Side) CardPlace => (CenterX + Side * Inner, Side);

    Vector2 At(float x, float y) => new(CenterX + x * S, Ground - y * S);
    static float Ease(float from, float to, float k) => Abs(to - from) < .004f ? to : from + (to - from) * k;
    static float Clamp(float v, float a, float b) => Max(a, Min(b, v));
    float OpenOf(string key) => _open.GetValueOrDefault(key);
    public float OpenOf(int section) => OpenOf(Board.Sections[section].Id);
    public float Reveal(int section, int topic) => OpenOf(Board.Sections[section].Id + "|" + Board.Sections[section].Topics[topic].Name);
    public bool IsOpen(int section, int topic) => Board.Sections[section].Id == _in.Nav.Section && Board.Sections[section].Topics[topic].Name == _in.Nav.Topic;
    /// Номер открытого раздела или −1.
    public int Current { get; private set; } = -1;
    static bool Rooted(Section s) => s.Id == "skills";

    /// Точка дерева на экране и её глубина: меньше – ближе к зрителю.
    public (Vector2 P, float Depth) Project(Vector3 p)
    {
        float c = Cos(Yaw), s = Sin(Yaw), x = p.X * c + p.Z * s, z = p.Z * c - p.X * s, y = p.Y - Pivot;
        float up = y * Cos(Pitch) + z * Sin(Pitch), depth = z * Cos(Pitch) - y * Sin(Pitch), f = Eye / (Eye + depth);
        return (At(x * f, up * f + Pivot), depth);
    }

    public bool Advance(LookInput input, float seconds)
    {
        _in = input; Time = Clock.Next(Time, seconds);
        float dt = Min(seconds, .1f), k = 1 - Exp(-dt * 9), moved = 0;
        float Go(float from, float to, float by) { var v = Ease(from, to, by); moved += Abs(to - v); return v; }

        var (nav, room) = (input.Nav, input.Space.Left + input.Space.Right);
        Height = Clamp(input.Space.Height, MinHeight, MaxHeight);
        S = Max(120, Min(Height / Tall, Min((room - ListMin) / (Wide + 1.2f), (room - ListMin - InnerMin) / Wide)));
        _list = Clamp(room - Wide * S - Inner, ListMin, ListMax);
        Current = -1;
        for (int i = 0; i < Board.Sections.Count; i++)
        {
            var s = Board.Sections[i]; if (s.Id == nav.Section) Current = i;
            _open[s.Id] = Go(OpenOf(s.Id), s.Id == nav.Section ? 1 : 0, k);
            foreach (var t in s.Topics) _open[s.Id + "|" + t.Name] = Go(OpenOf(s.Id + "|" + t.Name), s.Id == nav.Section && t.Name == nav.Topic ? 1 : 0, k);
        }

        // Список открывается со стороны своей ветки: чётные темы слева, нечётные справа. Дерево отъезжает от края, если списку не хватает места.
        if (Current >= 0 && nav.Topic != null && Board.Sections[Current].Topics.ToList().FindIndex(t => t.Name == nav.Topic) is >= 0 and var open) Side = SideOf(open);
        float far = Wide * S, near = nav.Topic != null ? Inner + _list : far, left = Side > 0 ? far : near, right = Side > 0 ? near : far;
        float low = left - input.Space.Left, high = input.Space.Right - right;
        _shift = Go(_shift, Clamp(low > high ? (low + high) / 2 : Clamp(0, low, high), left - HalfWidth, HalfWidth - right), k);

        // Закрытое дерево вращается. Раздел открыт – доворачивается ветками к табличкам: пары веток стоят напротив,
        // поэтому хватает четверти оборота.
        if (Current >= 0) _yaw = Go(_yaw, Round(_yaw / PI) * PI, 1 - Exp(-dt * 4)); else _yaw = IEEERemainder(_yaw + seconds * Speed * _turn, 2 * PI);
        // Трогается и останавливается плавно, а не рывком.
        _turn += ((Current >= 0 ? 0 : 1) - _turn) * (1 - Exp(-dt * (Current >= 0 ? 4 : .8f)));

        if (_key != nav.Section + "|" + nav.Topic)
        {
            if (!_key.StartsWith(nav.Section + "|")) _rowTo = 0;
            _key = nav.Section + "|" + nav.Topic; _entryPos = _entryTo = 0;
            if (Current >= 0 && nav.Topic != null)
            {
                var s = Board.Sections[Current]; int at = s.Topics.ToList().FindIndex(t => t.Name == nav.Topic) / 2, rows = Rooted(s) ? 3 : 4;
                if (at >= 0) _rowTo = Clamp(_rowTo, at - rows + 1, at);
            }
        }
        _entryPos = Go(_entryPos, _entryTo, k);
        Place();
        return moved > .02f;
    }

    public void Scroll(float steps, bool overEntries) { if (overEntries) _entryTo += steps; else _rowTo += steps; }

    public string PlateText(int s) => $"{Board.Sections[s].Name}  {(Board.Sections[s] is { Error: not null, Count: 0 } ? "!" : Board.Sections[s].Count)}";
    public string Cut(string text, float max) => _fit.Cut(text, max);

    /// Сторона темы не зависит от прокрутки, поэтому открытый список не перескакивает.
    static int SideOf(int topic) => topic % 2 == 0 ? -1 : 1;

    static Box Around(Vector2 c, float w, float h) => new(c.X - w / 2, c.Y - h / 2, w, h);
    static Box Grow(Box b, float by) => new(b.X - by, b.Y - by, b.W + 2 * by, b.H + 2 * by);

    /// Подпись раздела: слева «Планы» и «Хочу попробовать», справа «Входящие» и «Заметки», внизу «Скиллы».
    Box PlateAt(int section)
    {
        var id = Board.Sections[section].Id; float w = _fit.Wide(PlateText(section)) + 42;
        if (id == "skills") return Around(At(0, -.13f), w, PlateHeight);
        int side = id is "plans" or "want" ? -1 : 1; bool upper = id is "want" or "inbox";
        float x = upper ? NearTrunk + w / 2 : Clamp(.8f * S, 24 + w / 2, Max(24 + w / 2, Inner - 6 - w / 2));
        return Around(At(0, upper ? .335f : .12f) + new Vector2(side * x, 0), w, PlateHeight);
    }

    void Place()
    {
        Plates.Clear(); Topics.Clear(); Entries.Clear(); Slots.Clear(); Message = null; Plus = null; MoreUp = MoreDown = false;
        var hits = new List<Hit>();
        for (int i = 0; i < Board.Sections.Count; i++)
        {
            var b = PlateAt(i); Plates.Add(new(PlateText(i), b, i, -1, -1));
            hits.Add(new(HitKind.Section, Grow(b, 3), Board.Sections[i].Id) { Plate = b });
        }
        if (Current >= 0) PlaceTopics(Board.Sections[Current], hits);
        foreach (var (low, high, half) in TreeShape.Silhouette)
        {
            Vector2 a = At(-half, high), b = At(half, low);
            hits.Add(new(HitKind.Body, new(a.X, a.Y, b.X - a.X, b.Y - a.Y)));
        }
        Hit Circle(HitKind kind, Vector2 c, float r) => new(kind, Around(c, 2 * r, 2 * r)) { Round = true };
        if (_in.CanWrite) hits.Add(Circle(HitKind.Sun, Sun, SunRadius));
        hits.Add(Circle(HitKind.Gear, Tool(0), ToolRadius + 2)); hits.Add(Circle(HitKind.List, Tool(1), ToolRadius + 2));
        Hits = hits;
    }

    void PlaceTopics(Section s, List<Hit> hits)
    {
        bool roots = Rooted(s), ready = OpenOf(s.Id) > .6f; var rows = roots ? RootRows : CrownRows; int n = s.Topics.Count, total = (n + 1) / 2;
        _rowTo = Clamp(_rowTo, 0, Max(0, total - rows.Length)); int skip = (int)Round(_rowTo);
        if (!ready) return;
        if (n == 0) { var t = Cut(s.Error ?? "Пока пусто", 1.9f * S - 28); Message = new(t, Around(At(0, roots ? -.5f : .9f), _fit.Wide(t) + 28, TagHeight), Current, -1, -1); }
        MoreUp = skip > 0; MoreDown = total - skip > rows.Length;

        // Мало тем – занимаем средние ряды. Порядок на экране всегда сверху вниз, слева направо.
        var first = roots ? RootFirst : CrownFirst; int shown = Math.Min(n - skip * 2, rows.Length * 2);
        var used = first.Take((shown + 1) / 2).OrderByDescending(r => rows[r]).ToList();
        bool turned = (int)Round(_yaw / PI) % 2 != 0;
        for (int i = 0; i < shown; i++)
        {
            int at = skip * 2 + i; int row = used[i / 2], side = SideOf(at); var topic = s.Topics[at]; var count = $"  {topic.Items.Count}";
            var text = Cut(topic.Name, TagMax - 40 - _fit.Wide(count)) + count; float w = _fit.Wide(text) + 40;
            var tag = Around(At(0, rows[row]) + new Vector2(side * Max(.62f * S, NearTrunk + w / 2), 0), w, TagHeight);
            Topics.Add(new(text, tag, Current, at, -1));
            Slots[at] = new(row, side, (roots ? TreeShape.Boughs : 0) + row * 2 + (side > 0 != turned ? 0 : 1));
            hits.Add(new(HitKind.Topic, Grow(tag, 4), s.Id, topic.Name) { Plate = tag });
            // Листва своей ветки тоже отвечает за тему.
            hits.Add(roots ? new(HitKind.Topic, Around(At(side * .62f, rows[row]), .9f * S, .2f * S), s.Id, topic.Name)
                : new(HitKind.Topic, Around(At(side * new[] { .95f, .95f, .78f, .5f }[row], CloudRows[row]), new[] { .9f, .95f, .95f, .8f }[row] * S, .36f * S), s.Id, topic.Name) { Round = true });
            if (IsOpen(Current, at)) PlaceEntries(topic, s.Id, At(0, rows[row]).Y, hits);
        }
        if (_in.CanWrite && !roots && s.Error is null)
        {
            const string add = "Новая тема"; var b = Around(At(0, 1.72f), _fit.Wide(add) + 40, TagHeight);
            Plus = new(add, b, Current, Row.New, -1); hits.Add(new(HitKind.NewTopic, Grow(b, 5), s.Id) { Plate = b });
        }
    }

    float EntryY(int i, int count, float open)
    {
        float fit = Height - 40, h = (count - 1) * EntryStep, mid = h <= fit ? Clamp(open, 20 + h / 2, Height - 20 - h / 2) : 20 + h / 2;
        return mid - h / 2 + (i - _entryPos) * EntryStep;
    }

    void PlaceEntries(Topic topic, string section, float open, List<Hit> hits)
    {
        int n = topic.Items.Count; _entryTo = Clamp(_entryTo, 0, Max(0, n - 1 - (Height - 40) / EntryStep));
        if (OpenOf(section + "|" + topic.Name) < .6f) return;
        for (int i = 0; i < n; i++)
        {
            float y = EntryY(i, n, open);
            if (y < 14 || y > Height - 14) continue;
            var text = Cut(topic.Items[i].Title, _list - 26 - 16); float w = _fit.Wide(text) + 16, x = CenterX + Side * (Inner + 26);
            var box = new Box(Side > 0 ? x : x - w, y - 12, w, 24);
            int t = Board.Sections[Current].Topics.ToList().IndexOf(topic);
            Entries.Add(new(text, box, Current, t, i));
            hits.Add(new(HitKind.Entry, Side > 0 ? new(box.X - 26, y - 15, w + 26, 30) : new(box.X, y - 15, w + 26, 30), section, topic.Name, topic.Items[i].Id));
        }
    }

    /// Огонёк записи на побеге, у начала её названия.
    public Vector2 Bead(Label entry) => new(CenterX + Side * (Inner + 13), entry.Box.Y + entry.Box.H / 2);

    /// Все видимые подписи: по ним тест ищет наложения.
    public IEnumerable<Label> Labels()
    {
        foreach (var l in Plates.Concat(Topics).Concat(Entries)) yield return l;
        if (Message != null) yield return Message;
        if (Plus != null) yield return Plus;
    }

    public Hit? HitAt(IReadOnlyList<Hit> hits, float x, float y)
    {
        // Название важнее листвы, листва своей ветки – важнее остального дерева.
        int Rank(Hit h) => h.Kind switch
        {
            HitKind.Body => 1,
            HitKind.Topic when h.Plate is null => 2,
            HitKind.Section => h.Plate!.Value.Contains(x, y) ? 5 : 3,
            HitKind.Topic or HitKind.NewTopic => h.Plate!.Value.Contains(x, y) ? 5 : 4,
            _ => 6,
        };
        static float Off(Hit h, float x, float y) { float dx = h.Box.X + h.Box.W / 2 - x, dy = h.Box.Y + h.Box.H / 2 - y; return dx * dx + dy * dy; }
        return hits.Where(h => h.Covers(x, y)).OrderByDescending(Rank).ThenBy(h => Off(h, x, y)).FirstOrDefault();
    }

    public Hit? DropPlace(IReadOnlyList<Hit> hits, float x, float y, string section)
    {
        var at = HitAt(hits, x, y);
        if (at is { Kind: HitKind.Section } || at is { Kind: HitKind.Topic or HitKind.NewTopic } && at.Section == section) return at;
        if (at is { Kind: not HitKind.Body }) return null;
        float Off(Box b) => Max(Max(b.X - x, x - b.Right), Max(b.Y - y, y - b.Bottom));
        return hits.Where(h => h.Kind is HitKind.Topic or HitKind.NewTopic && h.Section == section && h.Plate != null && Off(h.Plate.Value) <= 14).MinBy(h => Off(h.Plate!.Value));
    }
}
