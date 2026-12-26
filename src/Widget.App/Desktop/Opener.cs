using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;

namespace Widget.App.Desktop;

/// Открывает файл или ссылку и следит, чтобы окно было видно.
/// Блокнот добавляет вкладку в уже открытое окно и оставляет его позади – кажется, что ничего не случилось.
static class Opener
{
    /// Текст открывается программой по умолчанию. Остальное только показываем в папке: во входящих может лежать что угодно.
    public static void File(string file, Action<string> say)
    {
        if (!System.IO.File.Exists(file)) { say("Файла уже нет: " + Path.GetFileName(file)); return; }
        if (Path.GetExtension(file).ToLowerInvariant() is not (".md" or ".txt")) { InFolder(file, say); return; }
        if (!Run(new(file) { UseShellExecute = true })) { InFolder(file, say); return; }
        say("Открываю " + Path.GetFileName(file) + "…");
        Watch(Path.GetFileName(file), () => say("Открыто: " + Path.GetFileName(file)), () => InFolder(file, say));
    }

    public static void Link(string link, Action<string> say)
    {
        if (Uri.TryCreate(link, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && Run(new(u!.AbsoluteUri) { UseShellExecute = true })) say("Ссылка открыта в браузере");
        else say("Ссылка не открылась");
    }

    static void InFolder(string file, Action<string> say) =>
        say(Run(new("explorer.exe", $"/select,\"{file}\"")) ? "Показал файл в папке" : "Файл не открылся");

    static bool Run(ProcessStartInfo start)
    {
        Native.AllowSetForegroundWindow(-1);   // разрешаем открытой программе выйти вперёд
        try { Process.Start(start)?.Dispose(); return true; }
        catch (Exception e) when (e is Win32Exception or IOException) { return false; }
    }

    /// До 4 секунд ждёт окно с именем файла в заголовке и выводит его вперёд.
    static void Watch(string name, Action shown, Action lost)
    {
        int n = 0; var bare = Path.GetFileNameWithoutExtension(name);
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        t.Tick += (_, _) =>
        {
            nint h = Find(name); if (h == 0 && n > 5) h = Find(bare);
            if (h != 0)
            {
                t.Stop();
                if (Native.IsIconic(h)) Native.ShowWindow(h, 9);
                Native.SetForegroundWindow(h); shown();
                return;
            }
            if (++n < 20) return;
            t.Stop();
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var pid);
            if (pid == Environment.ProcessId) lost(); else shown();
        };
        t.Start();
    }

    static nint Find(string title)
    {
        nint found = 0; var buffer = new char[512];
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h)) return true;
            Native.GetWindowThreadProcessId(h, out var pid);
            if (pid == Environment.ProcessId || !new string(buffer, 0, Native.GetWindowTextW(h, buffer, buffer.Length)).Contains(title, StringComparison.OrdinalIgnoreCase)) return true;
            found = h; return false;
        }, 0);
        return found;
    }
}
