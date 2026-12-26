using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Widget.Core.Sources;

/// Общие правила чтения заметок.
static partial class Text
{
    /// Читает, не мешая другим программам читать, сохранять и переименовывать файл.
    public static string Read(string file, int max = 4_000_000)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (s.Length > max) throw new IOException("файл слишком большой");
        using var r = new StreamReader(s, new UTF8Encoding(false), true);
        return r.ReadToEnd();
    }

    public static string[] Lines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    /// Убирает разметку: жирный, код, вики-ссылки.
    public static string Clean(string s) => Marks().Replace(Wiki().Replace(s, m => m.Groups[2].Success ? m.Groups[2].Value : m.Groups[1].Value), "").Trim();

    /// Начало текста до точки, без служебных скобок «(имя, дата)», «(дата)» и «(из …)».
    public static string Title(string clean)
    {
        var line = clean.Split('\n')[0];
        var cut = End().Match(line);
        var t = Note().Replace(cut.Success ? line[..cut.Index] : line, "").Trim(' ', '.', ':');
        return t.Length == 0 ? line.Trim() : t;
    }

    public static string Link(string s) => Http().Match(s).Value.TrimEnd('.', ',', ';', ')');

    public static DateOnly? Date(string raw)
    {
        foreach (Match m in Brackets().Matches(raw).Reverse())
            if (Iso().Matches(m.Value) is { Count: > 0 } d && Parse(d[^1].Value) is { } day && !m.Value.Contains("[[")) return day;
        foreach (Match m in Wiki().Matches(raw))
            if (Leading(m.Groups[1].Value) is { } day) return day;
        return null;
    }

    public static DateOnly? Leading(string name) => name.Length >= 10 ? Parse(name[..10]) : null;
    static DateOnly? Parse(string s) => DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// Понятная причина вместо системного сообщения.
    public static string Why(Exception e) => e switch
    {
        FileNotFoundException or DirectoryNotFoundException => "не найден",
        UnauthorizedAccessException => "нет доступа",
        IOException { HResult: unchecked((int)0x80070020) } => "занят другой программой",
        _ => e.Message,
    };

    [GeneratedRegex(@"\[\[([^\[\]|]+)(?:\|([^\[\]]+))?\]\]")] private static partial Regex Wiki();
    [GeneratedRegex(@"\*\*|`")] private static partial Regex Marks();
    [GeneratedRegex(@"(?<=[\p{L}\p{Nd}»)""])[.:!?](?=\s|$)")] private static partial Regex End();
    [GeneratedRegex(@"\s*\((?:(?:\p{L}[^(),]{0,40}, ?)?20\d\d-\d\d-\d\d\)|(?:владелец|из)\b[^)]{0,300}\))")] private static partial Regex Note();
    [GeneratedRegex(@"https?://[^\s|<>""»]+")] private static partial Regex Http();
    [GeneratedRegex(@"\([^()]*\)")] private static partial Regex Brackets();
    [GeneratedRegex(@"\b20\d\d-\d\d-\d\d")] private static partial Regex Iso();
}
