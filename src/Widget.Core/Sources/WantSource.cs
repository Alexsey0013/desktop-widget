using Widget.Core.Model;

namespace Widget.Core.Sources;

/// Таблица под заголовком «Хочу попробовать» или своим из настроек.
public sealed class WantSource(string file, string heading = WantFormat.Usual) : Source("want")
{
    protected override string Name => Path.GetFileName(file);
    public override string Stamp() => StampOf(file);

    protected override (List<Entry>, string?) Parse()
    {
        if (WantFormat.Read(Text.Read(file), heading) is not { } found) return ([], $"{Name}: нет раздела «{heading}»");
        var list = new List<Entry>();
        foreach (var row in found.Tables.SelectMany(t => t.Rows))
        {
            var c = WantFormat.Cells(row.Raw);
            if (c.Count == 0 || c[0].Length == 0) continue;
            var text = string.Join('\n', c.Skip(1).Take(Math.Max(1, c.Count - 2)).Select(Text.Clean));
            list.Add(new(Id, Text.Clean(c[0]), text, Text.Link(c[^1]) is { Length: > 0 } l ? l : Text.Link(row.Raw), Text.Date(row.Raw), file)
            {
                Raw = row.Raw, Fields = c.Count == 3 ? [.. c] : null,
            });
        }
        return (list, null);
    }
}
