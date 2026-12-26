using System.Security.Cryptography;
using System.Text;
using Widget.Core.Sources;

namespace Widget.Core.Writing;

/// Запись не сделана, файл не тронут. Текст – причина для человека.
public sealed class WriteRefused(string why) : Exception(why);

/// Замена куска текста: где, сколько символов убрать, что поставить.
public readonly record struct Cut(int At, int Length, string New);

/// Что сделано с файлом. Before и After – соседние строки, по ним удалённое возвращается на место.
public sealed record Change(string File, string Old, string New, string Before, string After, string Result);

/// Меняет готовый файл по порядку из contracts/files.md: копия, новая версия рядом, проверка, замена.
public sealed partial class SafeFileWriter(string backups)
{
    const int Keep = 30, Tries = 3;
    static readonly UTF8Encoding Strict = new(false, true);

    public TimeSpan Pause { get; init; } = TimeSpan.FromMilliseconds(150);
    /// Для тестов: миг перед последней сверкой и миг перед самой заменой.
    public Action? BeforeCheck, BeforeSwap;

    public static byte[] Bytes(string file)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var b = new byte[s.Length]; s.ReadExactly(b);
        return b;
    }

    public static string Decode(byte[] b)
    {
        try { return Strict.GetString(b); }
        catch (ArgumentException) { throw new WriteRefused("файл не в UTF-8"); }
    }

    public Change Apply(string file, Func<string, Cut> find)
    {
        Recover(file);
        string why = "";
        for (int n = 0; n < Tries; n++)
        {
            if (n > 0) Thread.Sleep(Pause);
            string next = $"{file}.{Guid.NewGuid():N}.tmp", aside = next + ".old"; string? copy = null; bool done = false;
            try
            {
                var old = Bytes(file); var text = Decode(old); var cut = find(text);
                var result = text[..cut.At] + cut.New + text[(cut.At + cut.Length)..]; var bytes = Strict.GetBytes(result);
                using (var s = new FileStream(next, FileMode.CreateNew, FileAccess.Write)) { s.Write(bytes); s.Flush(true); }
                if (!Bytes(next).AsSpan().SequenceEqual(bytes)) throw new IOException("новая версия записалась с ошибкой");
                // Без добавленного файл обязан совпасть с прежним до байта.
                if (!Strict.GetBytes(result[..cut.At] + text.Substring(cut.At, cut.Length) + result[(cut.At + cut.New.Length)..]).AsSpan().SequenceEqual(old)) throw new WriteRefused("проверка перед записью не сошлась");
                copy = Backup(file, old);
                BeforeCheck?.Invoke();
                if (!Bytes(file).AsSpan().SequenceEqual(old)) { why = "файл меняет другая программа"; continue; }
                BeforeSwap?.Invoke();
                File.Replace(next, file, aside, true);
                done = true;
                if (Bytes(aside) is var was && !was.AsSpan().SequenceEqual(old))
                {
                    // Кто-то успел сохранить файл между сверкой и заменой: возвращаем его правку и начинаем снова.
                    Backup(file, was);
                    File.Replace(aside, file, null, true);
                    why = "файл меняет другая программа"; continue;
                }
                var lines = Line.Split(text);
                return new(file, text.Substring(cut.At, cut.Length), cut.New,
                    lines.LastOrDefault(l => l.Next <= cut.At) is { Next: > 0 } b ? text[b.Start..b.Next] : "",
                    lines.FirstOrDefault(l => l.Start >= cut.At + cut.Length) is { Next: > 0 } a ? text[a.Start..a.Next] : "", result);
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException) { throw new WriteRefused(Text.Why(e)); }
            catch (IOException e) { why = Text.Why(e); }
            finally
            {
                if (!done && copy != null) Drop(copy);
                Drop(next); Drop(aside);
            }
        }
        throw new WriteRefused(why);
    }

    /// Программу или компьютер выключили посреди записи: возвращает файл на место и убирает за собой.
    /// Прежняя версия сначала ложится к копиям, поэтому не теряется ничего.
    public void Recover(string file)
    {
        try
        {
            if (Path.GetDirectoryName(Path.GetFullPath(file)) is not { } dir || !Directory.Exists(dir)) return;
            var mine = new DirectoryInfo(dir).GetFiles(Path.GetFileName(file) + ".*").Where(f => Left().Match(f.Name) is { Success: true } m && m.Index == Path.GetFileName(file).Length).OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            if (mine.Count == 0) return;
            if (!File.Exists(file) && mine.FirstOrDefault(f => f.Name.EndsWith(".old")) is { } old) { File.Move(old.FullName, file); mine.Remove(old); }
            if (!File.Exists(file)) return;
            foreach (var f in mine) { if (f.Name.EndsWith(".old")) Backup(file, Bytes(f.FullName)); Drop(f.FullName); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// То же для всех файлов папки.
    public void RecoverFolder(string folder)
    {
        if (!Directory.Exists(folder)) return;
        try { foreach (var f in Directory.GetFiles(folder, "*.tmp*").Select(f => Left().Match(Path.GetFileName(f)) is { Success: true } m ? f[..^m.Length] : null).OfType<string>().Distinct().ToList()) Recover(f); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\.[0-9a-f]{32}\.tmp(\.old)?\z")] private static partial System.Text.RegularExpressions.Regex Left();

    /// Возвращает как было. Если файл с тех пор правили, трогает только своё, а не найдя его – ничего.
    public void Undo(Change c) => Apply(c.File, text =>
    {
        if (text == c.Result)
        {
            int same = 0, max = c.Result.Length - c.New.Length;
            for (int at = c.Result.IndexOf(c.Before + c.New, StringComparison.Ordinal); at >= 0; at = c.Result.IndexOf(c.Before + c.New, at + 1, StringComparison.Ordinal))
            {
                int p = at + c.Before.Length;
                if (string.CompareOrdinal(c.Result, p + c.New.Length, c.After, 0, c.After.Length) == 0) { same++; max = p; }
                if (at + 1 >= c.Result.Length) break;
            }
            if (same == 1) return new(max, c.New.Length, c.Old);
        }
        var sought = c.New.Length > 0 ? c.New : c.Before + c.After; int found = -1, count = 0;
        for (int at = sought == "" ? -1 : text.IndexOf(sought, StringComparison.Ordinal); at >= 0; at = at + 1 < text.Length ? text.IndexOf(sought, at + 1, StringComparison.Ordinal) : -1)
        {
            int end = at + sought.Length;
            bool left = at == 0 || text[at - 1] is '\n' or '\r' or '\uFEFF' || sought[0] is '\n' or '\r';
            bool right = end == text.Length || sought[^1] is '\n' or '\r' || text[end] is '\n' or '\r';
            if (left && right) { found = at; count++; }
        }
        if (count != 1) throw new WriteRefused(count == 0 ? "запись с тех пор изменили" : "таких строк несколько, непонятно, какую убрать");
        return c.New.Length > 0 ? new(found, c.New.Length, c.Old) : new(found + c.Before.Length, 0, c.Old);
    });

    /// Копия файла, какой он был. Не удалась копия – не будет и записи.
    public string Backup(string file, byte[] content)
    {
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(file).ToLowerInvariant())))[..8];
        var dir = Path.Combine(backups, $"{Path.GetFileNameWithoutExtension(file)}-{key}");
        Directory.CreateDirectory(dir);
        string name; int n = 0;
        do name = Path.Combine(dir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}_{n++:00}{Path.GetExtension(file)}"); while (File.Exists(name));
        File.WriteAllBytes(name, content);
        foreach (var f in Directory.GetFiles(dir).Order(StringComparer.Ordinal).SkipLast(Keep)) Drop(f);
        return name;
    }

    static void Drop(string file)
    {
        try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
