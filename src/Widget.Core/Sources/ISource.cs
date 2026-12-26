using Widget.Core.Model;

namespace Widget.Core.Sources;

/// Раздел базы. Только читает.
public interface ISource
{
    string Id { get; }
    /// Меняется, когда меняются файлы. Чтобы не читать их каждый раз целиком.
    string Stamp();
    SectionData Read();
}

public abstract class Source(string id) : ISource
{
    public string Id => id;
    public abstract string Stamp();
    protected abstract (List<Entry> Entries, string? Error) Parse();

    public SectionData Read()
    {
        try { var (e, error) = Parse(); return new(id, Entry.WithIds(e), error); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(id, [], $"{Name}: {Text.Why(e)}"); }
    }

    protected abstract string Name { get; }

    protected static string StampOf(string file)
    {
        try { var f = new FileInfo(file); return f.Exists ? $"{f.LastWriteTimeUtc.Ticks}/{f.Length}" : "-"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "?"; }
    }
}
