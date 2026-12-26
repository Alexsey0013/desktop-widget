namespace Widget.Core.State;

/// Время, имя файла, причина. Текста заметок здесь не бывает.
public static class ErrorLog
{
    static readonly Lock Gate = new();
    public static void Write(string dir, string what, string why)
    {
        lock (Gate)
            try
            {
                var f = Path.Combine(dir, "errors.log");
                Directory.CreateDirectory(dir);
                if (File.Exists(f) && new FileInfo(f).Length > 1_000_000) File.Move(f, f + ".old", true);
                File.AppendAllText(f, $"{DateTime.Now:s} {what}: {why}\n");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
