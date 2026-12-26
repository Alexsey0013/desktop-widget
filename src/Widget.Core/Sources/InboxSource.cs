using Widget.Core.Model;

namespace Widget.Core.Sources;

/// Файлы прямо в папке: входящие и заметки.
public sealed class InboxSource(string folder, string id = "inbox") : Source(id)
{
    protected override string Name => Path.GetFileName(folder);

    IEnumerable<FileInfo> Files() => Files(folder);

    public static IEnumerable<FileInfo> Files(string folder) => new DirectoryInfo(folder).EnumerateFiles().Where(f =>
        !f.Name.Equals("README.txt", StringComparison.OrdinalIgnoreCase) && f.Name[0] != '.' && (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0);

    public override string Stamp()
    {
        try { return string.Join('|', Files().Select(f => $"{f.Name}/{f.LastWriteTimeUtc.Ticks}/{f.Length}")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "?"; }
    }

    protected override (List<Entry>, string?) Parse()
    {
        var list = new List<Entry>(); string? error = null; var next = new Dictionary<string, (long, long, Entry, string?)>();
        foreach (var f in Files().OrderByDescending(f => f.Name))
        {
            long time = f.LastWriteTimeUtc.Ticks, size = f.Length;
            var (entry, why) = _read.TryGetValue(f.Name, out var was) && was.Time == time && was.Size == size && was.Why is null or Big ? (was.Entry, was.Why) : One(f);
            next[f.Name] = (time, size, entry, why); list.Add(entry); if (why != null) error = $"{f.Name}: {why}";
        }
        _read = next;
        return (list, error);
    }

    /// Прочитанные файлы: изменился один – остальные заново не читаем.
    Dictionary<string, (long Time, long Size, Entry Entry, string? Why)> _read = [];
    const string Big = "файл слишком большой";

    (Entry, string?) One(FileInfo f)
    {
        string? error = null;
        var date = Text.Leading(f.Name) ?? DateOnly.FromDateTime(f.LastWriteTime);
        string title = f.Name, text = "", link = ""; string? whole = null;
        if (f.Extension.ToLowerInvariant() is ".md" or ".txt")
            try
            {
                var raw = Text.Read(f.FullName, 500_000);
                whole = raw; text = Text.Clean(raw); link = Text.Link(raw);
                var first = Text.Lines(text).Select(l => l.TrimStart('#', '-', ' ')).FirstOrDefault(l => l.Length > 0);
                title = first is null ? Path.GetFileNameWithoutExtension(f.Name) : Text.Title(first);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { error = Text.Why(e); }
        return (new(Id, title, text, link, date, f.FullName) { Raw = whole ?? "", Fields = whole is null ? null : [whole.ReplaceLineEndings("\n").TrimEnd('\n')] }, error);
    }
}
