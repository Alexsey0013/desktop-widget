using Widget.Core.Model;

namespace Widget.Core.State;

/// Темы записей и день первой встречи. Живёт у виджета, файлы базы не трогает.
public sealed class TopicStore
{
    public sealed record Mark(DateOnly First, DateOnly? Gone = null);

    readonly string _dir;
    readonly Dictionary<string, string> _topics;
    readonly Dictionary<string, Mark> _seen;
    readonly Dictionary<string, string[]> _rules;
    /// Постоянные места и цвета тем: раздел → темы сверху вниз.
    readonly Dictionary<string, List<Place>> _places;
    /// Значки по названию темы: подобранные и выбранные вручную.
    readonly Dictionary<string, string> _icons;
    public sealed record Place(string Name, int Color);
    /// Темы, созданные без записей: раздел → названия. С первой записью тема становится обычной и отсюда уходит.
    readonly Dictionary<string, List<string>> _empty;

    TopicStore(string dir)
    {
        _dir = dir;
        _topics = JsonStore.Load<Dictionary<string, string>>(Path.Combine(dir, "topics.json"));
        // Пустые значения в файлах отбрасываем, а не падаем на них.
        _seen = JsonStore.Load<Dictionary<string, Mark>>(Path.Combine(dir, "seen.json")).Where(p => p.Value != null).ToDictionary();
        _rules = JsonStore.Load<Dictionary<string, string[]>>(Path.Combine(dir, "topic-rules.json")).ToDictionary(p => p.Key, p => (p.Value ?? []).Where(x => x != null).ToArray());
        _places = JsonStore.Load<Dictionary<string, List<Place>>>(Path.Combine(dir, "topic-places.json")).ToDictionary(p => p.Key, p => (p.Value ?? []).Where(x => x is { Name: not null }).ToList());
        _icons = JsonStore.Load<Dictionary<string, string>>(Path.Combine(dir, "topic-icons.json"));
        _empty = JsonStore.Load<Dictionary<string, List<string>>>(Path.Combine(dir, "topic-empty.json")).ToDictionary(p => p.Key, p => (p.Value ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList());
    }

    public static TopicStore Load(string dir) => new(dir);

    // Файлы читает один поток, а карточку заполняет другой.
    readonly Lock _gate = new();

    public string TopicOf(Entry e) { lock (_gate) return Topic(e); }

    string Topic(Entry e) =>
        e.Skill?.Place ?? _topics.GetValueOrDefault(e.Id)
        ?? _rules.FirstOrDefault(r => r.Value.Any(p => e.Title.StartsWith(p, StringComparison.OrdinalIgnoreCase))).Key ?? Entry.NoTopic;

    public DateOnly? FirstSeen(Entry e) { lock (_gate) return _seen.GetValueOrDefault(e.Id)?.First; }

    public void SetTopic(Entry e, string topic) { lock (_gate) { _topics[e.Id] = topic; Save(); } }

    /// Заводит тему без записей.
    public void AddEmpty(string section, string topic)
    {
        lock (_gate)
        {
            if (topic == Entry.NoTopic || _empty.GetValueOrDefault(section)?.Contains(topic) == true) return;
            _empty[section] = [.. _empty.GetValueOrDefault(section) ?? [], topic]; KeepEmpty();
        }
    }

    public void DropEmpty(string section, string topic) { lock (_gate) if (_empty.GetValueOrDefault(section)?.Remove(topic) == true) KeepEmpty(); }

    /// Пустые темы раздела. filled – темы, где записи уже есть: они больше не пустые.
    public IReadOnlyList<string> Empty(string section, IReadOnlyCollection<string> filled)
    {
        lock (_gate)
        {
            if (_empty.GetValueOrDefault(section) is not { } list) return [];
            if (list.RemoveAll(filled.Contains) > 0) KeepEmpty();
            return [.. list];
        }
    }

    void KeepEmpty()
    {
        try { JsonStore.Save(Path.Combine(_dir, "topic-empty.json"), _empty); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Write(_dir, "topic-empty.json", e.Message); }
    }

    /// Места и цвета тем раздела. Перенос записи порядок не меняет: иначе темы прыгали бы прямо под мышью.
    /// Новая тема встаёт наверх и берёт свободный цвет. Опустевшая помнит место, пока не появится новая.
    public IReadOnlyList<Place> Places(string section, IReadOnlyList<string> names, IReadOnlyDictionary<string, int> own)
    {
        using var _ = _gate.EnterScope();
        var list = _places.GetValueOrDefault(section) ?? [];
        var fresh = names.Where(n => list.All(p => p.Name != n)).ToList();
        if (fresh.Count == 0) return [.. list];
        list = [.. list.Where(p => names.Contains(p.Name))];
        for (int i = 0; i < fresh.Count; i++)
        {
            var free = Enumerable.Range(0, 6).Where(c => !names.Any(n => own.TryGetValue(n, out var k) && k == c) && list.All(p => p.Color != c)).ToList();
            list.Insert(i, new(fresh[i], own.TryGetValue(fresh[i], out var mine) ? mine : free.Count > 0 ? free[0] : list.Count % 6));
        }
        Keep(section, list);
        return [.. list];
    }

    /// В тему записали новую мысль – она поднимается наверх раздела.
    public void Rise(string section, string topic)
    {
        using var _ = _gate.EnterScope();
        if (_places.GetValueOrDefault(section) is not { } list || list.FindIndex(p => p.Name == topic) is var at && at < 1) return;
        Keep(section, [list[at], .. list.Where((_, i) => i != at)]);
    }

    void Keep(string section, List<Place> list)
    {
        _places[section] = list;
        try { JsonStore.Save(Path.Combine(_dir, "topic-places.json"), _places); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Write(_dir, "topic-places.json", e.Message); }
    }

    public string? IconOf(string topic) { lock (_gate) return _icons.GetValueOrDefault(topic) is { } i && TopicIcons.Has(i) ? i : null; }

    /// Значок темы. Первый раз подбирается сам и запоминается, чтобы потом не меняться.
    public string Icon(string topic, IReadOnlyCollection<string> used)
    {
        if (IconOf(topic) is { } ready) return ready;
        var icon = TopicIcons.Pick(topic, used); SetIcon(topic, icon); return icon;
    }

    public void SetIcon(string topic, string icon)
    {
        lock (_gate)
        {
            _icons[topic] = icon;
            try { JsonStore.Save(Path.Combine(_dir, "topic-icons.json"), _icons); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Write(_dir, "topic-icons.json", e.Message); }
        }
    }

    /// Запоминает новые записи. Если исчезла одна и появилась одна, это та же запись после правки.
    public void Sync(SectionData s, DateOnly today)
    {
        using var _ = _gate.EnterScope();
        var now = s.Entries.ToDictionary(e => e.Id);
        // Прочитано не всё – пропавшими записи не считаем, но новые запоминаем: один плохой файл не мешает остальным.
        var gone = s.Error != null ? [] : _seen.Where(p => p.Key.StartsWith(s.Id + ":") && p.Value.Gone is null && !now.ContainsKey(p.Key)).Select(p => p.Key).ToList();
        var back = now.Keys.Where(id => _seen.TryGetValue(id, out var m) && m.Gone != null).ToList();
        var fresh = s.Entries.Where(e => !_seen.ContainsKey(e.Id)).ToList();
        var old = _seen.Where(p => p.Value.Gone is { } g && g.AddDays(90) < today).Select(p => p.Key).ToList();
        if (gone.Count + back.Count + fresh.Count + old.Count == 0) return;

        foreach (var id in back) _seen[id] = _seen[id] with { Gone = null };
        foreach (var e in fresh) _seen[e.Id] = new(today);
        if (gone.Count == 1 && fresh.Count == 1)
        {
            _seen[fresh[0].Id] = new(_seen[gone[0]].First);
            if (_topics.TryGetValue(gone[0], out var topic) && !_topics.ContainsKey(fresh[0].Id)) _topics[fresh[0].Id] = topic;
        }
        foreach (var id in gone) _seen[id] = _seen[id] with { Gone = today };
        foreach (var id in old.Except(back)) { _seen.Remove(id); _topics.Remove(id); }
        Save();
    }

    void Save()
    {
        try
        {
            JsonStore.Save(Path.Combine(_dir, "topics.json"), _topics);
            JsonStore.Save(Path.Combine(_dir, "seen.json"), _seen);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Write(_dir, "topics.json", e.Message); }
    }
}
