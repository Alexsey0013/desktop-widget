using Widget.Core.State;

namespace Widget.Core.Model;

/// То, что получает облик: названия, числа, яркость. Файлов и дат он не знает.
public sealed record Item(string Id, string Title, float Glow, bool Today);
public sealed record Topic(string Name, string Icon, int Color, IReadOnlyList<Item> Items);
public sealed record Section(string Id, string Name, IReadOnlyList<Topic> Topics, string? Error)
{
    public int Count => Topics.Sum(t => t.Items.Count);
}

public sealed record Board(IReadOnlyList<Section> Sections)
{
    public static readonly (string Id, string Name)[] Names =
        [("plans", "Планы"), ("want", "Хочу попробовать"), ("notes", "Заметки"), ("inbox", "Входящие"), ("skills", "Скиллы")];
    public static readonly Board Empty = new([.. Names.Select(n => new Section(n.Id, n.Name, [], null))]);

    /// Самое длинное название раздела: больше не помещается на табличку ДНК.
    public const int MaxName = 20;
    /// Своё название из настроек, а без него обычное. На файлы и записи оно не влияет: раздел опознаётся по Id.
    public static string NameOf(string id, IReadOnlyDictionary<string, string> own) => own.TryGetValue(id, out var name) ? name : Names.First(n => n.Id == id).Name;
    public Board Named(IReadOnlyDictionary<string, string> own) => new([.. Sections.Select(s => s with { Name = NameOf(s.Id, own) })]);

    static readonly Dictionary<string, (string Icon, int Color, int Order)> Known = new()
    {
        ["Игры и 3D"] = ("game", 4, 0), ["Приложения"] = ("phone", 1, 1), ["Видео"] = ("video", 0, 2), ["ИИ и память"] = ("chip", 3, 3),
        ["Компьютер"] = ("monitor", 2, 4), ["Работают везде"] = ("globe", 5, 5), ["Программы"] = ("code", 1, 6),
    };

    public static Board Build(IEnumerable<SectionData> data, TopicStore store, DateOnly today) => new([.. Names.Select(n =>
    {
        var s = data.FirstOrDefault(d => d.Id == n.Id) ?? new(n.Id, [], null);
        var groups = s.Entries.GroupBy(store.TopicOf).Select(g => (Key: g.Key, Entries: g.ToList())).ToList();
        if (n.Id != "skills") groups.AddRange(store.Empty(n.Id, [.. groups.Select(g => g.Key)]).Select(t => (t, new List<Entry>())));
        var names = groups.Select(g => g.Key).Where(t => t != Entry.NoTopic).OrderBy(t => Known.TryGetValue(t, out var k) ? k.Order : 50).ToList();
        // Скиллы раскладывает не человек, у них порядок всегда один.
        var places = n.Id == "skills" ? [.. names.Select((t, i) => new TopicStore.Place(t, Known.TryGetValue(t, out var k) ? k.Color : i % 6))]
            : store.Places(n.Id, names, Known.ToDictionary(k => k.Key, k => k.Value.Color)).ToList();
        // Значки, уже занятые в разделе: новой теме достанется другой.
        var used = groups.Select(g => store.IconOf(g.Key) ?? (Known.TryGetValue(g.Key, out var k) ? k.Icon : "")).ToHashSet();
        string Own(string topic) { var icon = store.Icon(topic, used); used.Add(icon); return icon; }
        var topics = groups.Select(g => (Group: g, Index: places.FindIndex(p => p.Name == g.Key)))
            .OrderBy(g => g.Group.Key == Entry.NoTopic ? int.MaxValue : g.Index)
            .Select(g =>
            {
                var look = Known.TryGetValue(g.Group.Key, out var k) ? (store.IconOf(g.Group.Key) ?? k.Icon, k.Color)
                    : g.Group.Key == Entry.NoTopic ? (n.Id == "inbox" ? "inbox" : "none", 2) : (Own(g.Group.Key), places[g.Index].Color);
                return new Topic(g.Group.Key, look.Item1, look.Item2, [.. g.Group.Entries.Select(e =>
                {
                    var day = e.Date ?? store.FirstSeen(e) ?? today;
                    return new Item(e.Id, e.Title, (float)(e.Skill is null ? Freshness.Glow(day, today) : Freshness.Skill), e.Skill is null && day >= today);
                })]);
            });
        return new Section(n.Id, n.Name, [.. topics], s.Error);
    })]);
}
