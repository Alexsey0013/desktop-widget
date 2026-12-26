using System.Diagnostics;

namespace Widget.Core.State;

/// Раз в день сохраняет папку в её собственную историю git. Только на этом компьютере: никуда не отправляет.
/// Компьютер в назначенный час был выключен – снимок делается при следующем запуске.
public sealed class DailySnapshot(string folder, int hour, string stateFile)
{
    public sealed class State { public DateTime Last { get; set; } }
    public enum Result { NotYet, Clean, Saved, Busy, Failed }

    static readonly TimeSpan Retry = TimeSpan.FromMinutes(10), Limit = TimeSpan.FromSeconds(20);
    DateTime _last = JsonStore.Load<State>(stateFile).Last, _next;

    /// Последний наступивший час снимка.
    public static DateTime Slot(DateTime now, int hour) => now.Date.AddHours(hour) is var t && t <= now ? t : t.AddDays(-1);

    /// Причина нужна для журнала; у удачи она пустая.
    public (Result Result, string Why) Tick(DateTime now)
    {
        if (folder == "" || now < _next || _last >= Slot(now, hour)) return (Result.NotYet, "");
        _next = now + Retry;
        try
        {
            // Чужой или общий репозиторий выше по дереву не трогаем: история должна быть своя.
            var git = Path.Combine(folder, ".git");
            if (!Directory.Exists(git)) return (Result.Failed, "у папки нет своей истории git");
            // Кто-то работает с историей прямо сейчас: зайдём позже.
            if (new[] { "index.lock", "MERGE_HEAD", "REVERT_HEAD", "CHERRY_PICK_HEAD", "rebase-merge", "rebase-apply" }.Any(n => Path.Exists(Path.Combine(git, n)))) return (Result.Busy, "история занята другой программой");
            bool changed = Git("status", "--porcelain") != "";
            if (changed)
            {
                Git("add", "-A");
                Git("commit", "-q", "-m", $"снимок виджета за {Slot(now, hour):yyyy-MM-dd}");
            }
            _last = now; JsonStore.Save(stateFile, new State { Last = now });
            return (changed ? Result.Saved : Result.Clean, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception) { return (Result.Failed, e.Message.Split('\n')[0]); }
    }

    /// Полный путь к git из PATH. По одному имени Windows сначала искала бы в папке, откуда запущен виджет, а там может лежать чужой git.exe.
    static string Program() => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(d => d.Trim('"')).Where(Path.IsPathFullyQualified).Select(d => Path.Combine(d, "git.exe")).FirstOrDefault(File.Exists) ?? throw new InvalidOperationException("git не найден");

    string Git(params string[] args)
    {
        var info = new ProcessStartInfo(Program()) { WorkingDirectory = folder, CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        using var p = Process.Start(info)!;
        var said = p.StandardOutput.ReadToEndAsync(); var wrong = p.StandardError.ReadToEndAsync();
        // Прерванный git оставил бы замок, поэтому не убиваем его, а только перестаём ждать.
        if (!p.WaitForExit(Limit)) throw new InvalidOperationException($"git {args[0]} не ответил за {Limit.TotalSeconds} с");
        // В ответе git бывают имена файлов, а в них – начало заметки: в журнал идёт только код.
        if (p.ExitCode != 0) { _ = wrong.Result; throw new InvalidOperationException($"git {args[0]}: код {p.ExitCode}"); }
        return said.Result.Trim();
    }
}
