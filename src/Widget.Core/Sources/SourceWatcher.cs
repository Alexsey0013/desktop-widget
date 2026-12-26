using Widget.Core.Model;
using Widget.Core.State;

namespace Widget.Core.Sources;

/// Раз в 4 секунды сверяет, не изменились ли файлы, и перечитывает только изменившиеся.
/// Уведомления Windows не используются: они теряются, а сверка дешёвая и укладывается в обещанные 5 секунд.
public sealed class SourceWatcher(IReadOnlyList<ISource> sources, TopicStore store, string dataDir)
{
    readonly Dictionary<string, (string Stamp, SectionData Data)> _known = [];
    DateOnly _day;

    /// Темы сменились, а файлы нет: в следующий раз состояние соберётся заново.
    public void Touch() => _day = default;

    /// Новое состояние или null, если ничего не изменилось.
    public (Board Board, Dictionary<string, Entry> Entries)? Check(DateOnly today)
    {
        bool changed = today != _day;
        _day = today;
        foreach (var s in sources)
        {
            var stamp = s.Stamp(); var known = _known.TryGetValue(s.Id, out var old);
            if (known && old.Stamp == stamp && old.Data.Error is null) continue;
            var data = s.Read();
            if (known && old.Data.Error == data.Error && old.Stamp == stamp && data.Entries.Select(e => e.Id).SequenceEqual(old.Data.Entries.Select(e => e.Id))) continue;
            if (data.Error != null && (!known || old.Data.Error != data.Error)) ErrorLog.Write(dataDir, s.Id, data.Error);
            // Файл на миг занят или сохраняется – держим прежние записи и показываем причину.
            if (data.Error != null && data.Entries.Count == 0 && known && old.Data.Entries.Count > 0 && data.Error.Contains("занят")) continue;
            store.Sync(data, today);
            _known[s.Id] = (stamp, data);
            changed = true;
        }
        if (!changed) return null;
        var all = _known.Values.Select(k => k.Data).ToList();
        return (Board.Build(all, store, today), all.SelectMany(d => d.Entries).ToDictionary(e => e.Id));
    }
}
