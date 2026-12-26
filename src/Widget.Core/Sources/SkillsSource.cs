using System.Text.RegularExpressions;
using Widget.Core.Model;

namespace Widget.Core.Sources;

public sealed record SkillPlace(string Name, string Path);

/// Папки с файлом SKILL.md.
public sealed partial class SkillsSource(IReadOnlyList<SkillPlace> places, IReadOnlyDictionary<string, string> names) : Source("skills")
{
    protected override string Name => "Скиллы";

    /// Порядок – как в списке русских названий, незнакомые в конце.
    int Order(string file)
    {
        int i = names.Keys.ToList().IndexOf(Path.GetFileName(Path.GetDirectoryName(file)!));
        return i < 0 ? int.MaxValue : i;
    }

    static IEnumerable<string> Skills(string dir) => Directory.EnumerateDirectories(dir).Order().Select(d => Path.Combine(d, "SKILL.md")).Where(File.Exists);

    public override string Stamp() => string.Join('|', places.SelectMany(p =>
    {
        try { return Skills(p.Path).Select(f => $"{f}/{StampOf(f)}/{Directory.GetLastWriteTimeUtc(Path.GetDirectoryName(f)!).Ticks}").ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return [p.Path + "?"]; }
    }));

    protected override (List<Entry>, string?) Parse()
    {
        var list = new List<Entry>(); var errors = new List<string>();
        foreach (var p in places)
            try { foreach (var f in Skills(p.Path).OrderBy(Order)) list.Add(One(p, f)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { errors.Add($"{p.Name}: папка: {Text.Why(e)}"); }
        return (list, errors.Count == 0 ? null : string.Join("; ", errors));
    }

    Entry One(SkillPlace place, string file)
    {
        var dir = Path.GetDirectoryName(file)!; var id = Path.GetFileName(dir);
        string head = "", body = "";
        try { (head, body) = Split(Text.Read(file)); } catch (IOException) { }
        var about = Field(head, "description");
        int use = about.IndexOf("Используй", StringComparison.Ordinal);
        var when = use < 0 ? "" : about[(use + 9)..].TrimStart(' ', ',', ':');
        if (when.Length > 0) when = char.ToUpper(when[0]) + when[1..];
        bool code = false; var steps = new List<string>();
        foreach (var l in Text.Lines(body))
        {
            if (l.StartsWith("```")) code = !code;
            else if (!code && l.StartsWith("## ") && !l.StartsWith("## Журнал")) steps.Add(Text.Clean(l[3..]));
        }
        var files = Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true })
            .Take(5000).Select(f => Path.GetRelativePath(dir, f).Split(Path.DirectorySeparatorChar)).ToList();
        var shown = files.Where(f => f.Length == 1).Select(f => f[0]).OrderBy(f => f != "SKILL.md").ThenBy(f => f)
            .Concat(files.Where(f => f.Length > 1).GroupBy(f => f[0]).OrderBy(g => g.Key).Select(g => $"{g.Key}: {g.Count()}"));
        return new(Id, names.GetValueOrDefault(id, id), about, "", null, file,
            new(place.Name, (use < 0 ? about : about[..use]).Trim(), when, steps, [.. shown]));
    }

    static (string Head, string Body) Split(string text)
    {
        var m = Front().Match(text.ReplaceLineEndings("\n"));
        return m.Success ? (m.Groups[1].Value, m.Groups[2].Value) : ("", text);
    }

    /// Обычная строка, строка в кавычках или многострочная запись.
    static string Field(string head, string key)
    {
        var lines = head.Split('\n');
        int i = Array.FindIndex(lines, l => l.StartsWith(key + ":"));
        if (i < 0) return "";
        var v = lines[i][(key.Length + 1)..].Trim();
        var rest = string.Join(' ', lines.Skip(i + 1).TakeWhile(l => l.Length == 0 || char.IsWhiteSpace(l[0])).Select(l => l.Trim()).Where(l => l.Length > 0));
        v = v is "|" or ">" or "|-" or ">-" or "|+" or ">+" ? rest : $"{v} {rest}".Trim();
        if (v.Length > 1 && v[0] == '"' && v[^1] == '"') v = v[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
        else if (v.Length > 1 && v[0] == '\'' && v[^1] == '\'') v = v[1..^1].Replace("''", "'");
        return Text.Clean(v);
    }

    [GeneratedRegex(@"\A---\n(.*?)\n---\n?(.*)\z", RegexOptions.Singleline)] private static partial Regex Front();
}
