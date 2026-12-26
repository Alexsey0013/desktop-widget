using System.Text.RegularExpressions;

namespace Widget.Core.Sources;

/// Строка внутри текста: начало, конец без перевода, начало следующей.
public readonly record struct Line(int Start, int End, int Next)
{
    public string Of(string text) => text[Start..End];
    public string Eol(string text) => text[End..Next];

    public static List<Line> Split(string text)
    {
        var list = new List<Line>(); int at = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;
        while (at < text.Length)
        {
            int end = text.IndexOfAny(['\r', '\n'], at);
            if (end < 0) end = text.Length;
            int next = end == text.Length ? end : text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? end + 2 : end + 1;
            list.Add(new(at, end, next)); at = next;
        }
        return list;
    }
}

/// Кусок файла с одной записью: чтение и запись находят её по одним правилам.
public sealed record Block(int Start, int End, string Raw);

public static partial class PlansFormat
{
    /// Все пункты списка вместе с продолжением. Open – невыполненные.
    public static List<(Block Block, bool Open)> Read(string text)
    {
        var found = new List<(Block, bool)>(); int start = -1, end = 0; bool todo = false;
        void Close() { if (start >= 0) found.Add((new(start, end, text[start..end].TrimEnd('\r', '\n')), todo)); start = -1; }
        foreach (var l in Line.Split(text))
        {
            var s = l.Of(text);
            if (Item().Match(s) is { Success: true } m) { Close(); start = l.Start; end = l.Next; todo = m.Groups[1].Value == " "; }
            else if (string.IsNullOrWhiteSpace(s)) continue;
            else if (start >= 0 && char.IsWhiteSpace(s[0])) end = l.Next;
            else Close();
        }
        Close();
        return found;
    }

    /// Текст пункта без «- [ ]». Отступы продолжения остаются.
    public static string Body(string raw) => Item().Replace(raw, "", 1);
    public static string Mark(string raw) => Item().Match(raw).Value;

    [GeneratedRegex(@"\A[-*+] \[([ xX])\](?:[ \t]+|(?=[\r\n]|\z))")] private static partial Regex Item();
}

public static partial class WantFormat
{
    public const string Usual = "Хочу попробовать";

    public sealed record Table(int Columns, List<Block> Rows, int End);

    /// Таблицы всех разделов с таким заголовком. null – раздела нет.
    public static (int Sections, List<Table> Tables)? Read(string text, string heading = Usual)
    {
        var lines = Line.Split(text); int sections = 0, level = 0; var tables = new List<Table>(); Table? open = null;
        for (int i = 0; i < lines.Count; i++)
        {
            var s = lines[i].Of(text);
            if (Head().Match(s) is { Success: true } h)
            {
                open = null;
                if (h.Groups[2].Value.StartsWith(heading, StringComparison.OrdinalIgnoreCase)) { sections++; level = h.Groups[1].Length; }
                else if (h.Groups[1].Length <= level) level = 0;
                continue;
            }
            if (level == 0) continue;
            if (!s.TrimStart().StartsWith('|')) { open = null; continue; }
            if (i + 1 < lines.Count && Rule().IsMatch(lines[i + 1].Of(text)))
            {
                tables.Add(open = new(Cells(s).Count, [], lines[i + 1].Next)); i++;
                continue;
            }
            if (open is null) tables.Add(open = new(0, [], lines[i].Next));
            open.Rows.Add(new(lines[i].Start, lines[i].Next, s));
            tables[^1] = open = open with { End = lines[i].Next };
        }
        return sections == 0 ? null : (sections, tables);
    }

    /// Ячейки как в файле, но без «\» перед чертой.
    public static List<string> Cells(string row)
    {
        var c = Bar().Split(row.Trim()).Select(x => x.Replace(@"\|", "|").Trim()).ToList();
        c.RemoveAt(0);
        if (c.Count > 0 && c[^1].Length == 0 && row.TrimEnd().EndsWith('|')) c.RemoveAt(c.Count - 1);
        return c;
    }

    public static string Row(IEnumerable<string> cells) => "| " + string.Join(" | ", cells.Select(c => c.Replace("|", @"\|"))) + " |";

    [GeneratedRegex(@"^(#{1,6})\s+(.*)$")] private static partial Regex Head();
    [GeneratedRegex(@"^\s*\|(\s*:?-{3,}:?\s*\|)+\s*$")] private static partial Regex Rule();
    [GeneratedRegex(@"(?<!\\)\|")] private static partial Regex Bar();
}
