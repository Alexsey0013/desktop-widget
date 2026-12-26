using System.Diagnostics;
using Widget.Core.State;
using static Widget.Core.State.DailySnapshot;

namespace Widget.Core.Tests.State;

/// Снимок базы в конце дня. Репозитории придуманные, во временной папке.
public sealed class DailySnapshotTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("widget-snap-").FullName, _base, _state;
    static readonly DateTime Day = new(2026, 12, 25);

    public DailySnapshotTests()
    {
        _base = Path.Combine(_dir, "База"); _state = Path.Combine(_dir, "snapshot.json"); Directory.CreateDirectory(_base);
        Git("init", "-q"); Git("config", "user.name", "t"); Git("config", "user.email", "t@localhost"); Git("config", "commit.gpgsign", "false");
        Put("а.md", "раз"); Git("add", "-A"); Git("commit", "-q", "-m", "первый");
    }

    public void Dispose()
    {
        foreach (var f in Directory.GetFiles(_dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(_dir, true);
    }

    void Put(string name, string text) => File.WriteAllText(Path.Combine(_base, name), text);
    int Count() => int.Parse(Git("rev-list", "--count", "HEAD"));
    DailySnapshot New() => new(_base, 23, _state);

    string Git(params string[] args)
    {
        var i = new ProcessStartInfo("git") { WorkingDirectory = _base, CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
        foreach (var a in args) i.ArgumentList.Add(a);
        using var p = Process.Start(i)!; var s = p.StandardOutput.ReadToEnd(); p.WaitForExit(); Assert.Equal(0, p.ExitCode); return s.Trim();
    }

    [Fact]
    public void Снимок_раз_в_день_после_назначенного_часа_и_только_если_есть_что_сохранять()
    {
        JsonStore.Save(_state, new DailySnapshot.State { Last = Day.AddHours(-1) });
        var s = New(); Put("Новая заметка.md", "два");
        Assert.Equal(Result.NotYet, s.Tick(Day.AddHours(22.9)).Result); Assert.Equal(1, Count());
        Assert.Equal(Result.Saved, s.Tick(Day.AddHours(23)).Result); Assert.Equal(2, Count()); Assert.Equal("", Git("status", "--porcelain"));
        Assert.Equal("снимок виджета за 2026-12-25", Git("log", "-1", "--format=%s"));
        Put("а.md", "три");
        Assert.Equal(Result.NotYet, s.Tick(Day.AddHours(23.5)).Result); Assert.Equal(Result.NotYet, New().Tick(Day.AddHours(30)).Result);
        Assert.Equal(Result.Saved, New().Tick(Day.AddDays(1).AddHours(23.1)).Result);
        Assert.Equal(Result.Clean, New().Tick(Day.AddDays(2).AddHours(23.1)).Result); Assert.Equal(3, Count());
    }

    [Fact]
    public void Пропущенный_вечер_догоняется_утром()
    {
        JsonStore.Save(_state, new DailySnapshot.State { Last = Day.AddHours(-1) }); Put("а.md", "два");
        Assert.Equal(Result.Saved, New().Tick(Day.AddDays(1).AddHours(9)).Result);
        Assert.Equal("снимок виджета за 2026-12-25", Git("log", "-1", "--format=%s"));
        Put("а.md", "три"); Assert.Equal(Result.Saved, New().Tick(Day.AddDays(1).AddHours(23)).Result);
    }

    [Fact]
    public void Занятая_история_и_чужая_папка_не_трогаются()
    {
        Put("а.md", "два"); var held = Path.Combine(_base, ".git", "index.lock"); File.WriteAllText(held, ""); var s = New(); var at = Day.AddHours(23);
        Assert.Equal(Result.Busy, s.Tick(at).Result); File.Delete(held);
        Assert.Equal(Result.NotYet, s.Tick(at.AddMinutes(5)).Result); Assert.Equal(Result.Saved, s.Tick(at.AddMinutes(11)).Result);
        var inner = Path.Combine(_base, "внутри"); Directory.CreateDirectory(inner); File.WriteAllText(Path.Combine(inner, "б.md"), "б");
        Assert.Equal(Result.Failed, new DailySnapshot(inner, 23, _state + "2").Tick(at).Result); Assert.Equal(2, Count());
        Assert.Equal(Result.NotYet, new DailySnapshot("", 23, _state + "3").Tick(at).Result);
    }
}
