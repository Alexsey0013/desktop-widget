using System.Text.Encodings.Web;
using System.Text.Json;

namespace Widget.Core.State;

/// Файлы самого виджета. Повреждённый файл откладывается в сторону, а не мешает запуску.
public static class JsonStore
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// Файлы, которые есть, но прочитать их не вышло. Поверх них не пишем: стёрли бы настройки или темы пустыми.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Unread = new(StringComparer.OrdinalIgnoreCase);
    const int Tries = 20;
    public static TimeSpan Pause { get; set; } = TimeSpan.FromMilliseconds(100);

    public static T Load<T>(string file) where T : new()
    {
        var key = Path.GetFullPath(file); Unread.TryRemove(key, out _);
        for (int n = 1; ; n++)
            try { return File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllText(file), Options) ?? new() : new(); }
            catch (JsonException)
            {
                try { File.Move(file, $"{file}.bad-{DateTime.Now:yyyyMMdd-HHmmss}", true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Unread[key] = true; }
                return new();
            }
            // Файл на миг занят, например антивирусом: ждём до двух секунд.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (n == Tries) { Unread[key] = true; return new(); }
                Thread.Sleep(Pause);
            }
    }

    public static void Save<T>(string file, T value) => Put(file, Pack(value));

    /// Состояние одной строкой. Снимается там, где его меняют, а на диск её может записать другой поток.
    public static string Pack<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static void Put(string file, string text)
    {
        if (Unread.ContainsKey(Path.GetFullPath(file))) throw new IOException("файл не удалось прочитать, поэтому поверх него не пишу. Перезапусти виджет");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var next = file + ".new";
        // Сначала на диск, потом замена: при отключении света останется либо старый файл, либо новый.
        using (var s = new FileStream(next, FileMode.Create, FileAccess.Write)) { s.Write(System.Text.Encoding.UTF8.GetBytes(text)); s.Flush(true); }
        File.Move(next, file, true);
    }
}
