using System.Security.Cryptography;
using System.Text;

namespace Widget.Core.Model;

public sealed record SkillInfo(string Place, string Purpose, string When, IReadOnlyList<string> Steps, IReadOnlyList<string> Files);

/// Одна запись: мысль, находка или скилл. Id появляется в WithIds.
public sealed record Entry(string Section, string Title, string Text, string Link, DateOnly? Date, string File, SkillInfo? Skill = null)
{
    public const string NoTopic = "Без темы";
    public string Id { get; init; } = "";
    /// Как записано в файле, без последнего перевода строки. По нему запись находят перед правкой.
    public string Raw { get; init; } = "";
    /// Что можно поправить: у плана и входящего – текст, у таблицы – три ячейки. null – править нельзя.
    public IReadOnlyList<string>? Fields { get; init; }

    /// Отпечаток: раздел и текст без лишних пробелов. Одинаковые тексты получают номер.
    public static List<Entry> WithIds(IEnumerable<Entry> entries)
    {
        var seen = new Dictionary<string, int>();
        return [.. entries.Select(e =>
        {
            var text = string.Join(' ', $"{e.Title} {(e.Skill is null ? e.Text : e.File)}".Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var id = e.Section + ":" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
            var n = seen[id] = seen.GetValueOrDefault(id) + 1;
            return e with { Id = n == 1 ? id : $"{id}-{n}" };
        })];
    }
}

/// Прочитанный раздел. Ошибка не мешает показать то, что прочиталось.
public sealed record SectionData(string Id, IReadOnlyList<Entry> Entries, string? Error);
