using Widget.Core.Model;

namespace Widget.Core.Sources;

/// Невыполненные пункты списка вместе с продолжением с отступом.
public sealed class PlansSource(string file) : Source("plans")
{
    protected override string Name => Path.GetFileName(file);
    public override string Stamp() => StampOf(file);

    protected override (List<Entry>, string?) Parse() =>
        ([.. PlansFormat.Read(Text.Read(file)).Where(b => b.Open).Select(b =>
        {
            var body = PlansFormat.Body(b.Block.Raw);
            var raw = string.Join('\n', Text.Lines(body).Select(l => l.Trim()).Where(l => l.Length > 0));
            var text = Text.Clean(raw);
            return new Entry(Id, Text.Title(text), text, Text.Link(raw), Text.Date(raw), file) { Raw = b.Block.Raw, Fields = [body.ReplaceLineEndings("\n")] };
        }).Where(e => e.Text.Length > 0)], null);
}
