using Widget.Core.Layout;
using Widget.Core.Model;
using Widget.Core.Sources;
using Widget.Core.State;
using Widget.Core.Writing;

namespace Widget.Core.Tests;

/// То, что нашли краш-тесты 2026-12-26.
public sealed class CrashTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("widget-crash-").FullName;
    string At(string name) => Path.Combine(_dir, name);
    public CrashTests() => JsonStore.Pause = TimeSpan.FromMilliseconds(5);
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Фигура_не_замирает_через_месяц_работы()
    {
        ILook[] looks = [new DnaLayout(s => s.Length * 7), new TreeLayout(s => s.Length * 7), new SphereLayout(s => s.Length * 7)];
        var input = new LookInput(Board.Empty, Navigation.Closed, null, new(800, 800, 690));
        foreach (var l in looks)
        {
            float Now() => (float)l.GetType().GetProperty("Time")!.GetValue(l)!;
            for (int i = 0; i < 30 * 24; i++) l.Advance(input, 3600);
            float went = 0, was = Now();
            for (int i = 0; i < 300; i++) { l.Advance(input, 1 / 30f); went += (Now() - was + Clock.Round) % Clock.Round; was = Now(); }
            Assert.InRange(went, 9.9f, 10.1f);
        }
    }

    [Fact]
    public void Занятый_файл_виджет_не_затирает_пустым()
    {
        var f = At("topics.json"); JsonStore.Save(f, new Dictionary<string, string> { ["a"] = "Тема" }); var was = File.ReadAllBytes(f);
        using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Assert.Empty(JsonStore.Load<Dictionary<string, string>>(f));
        Assert.Throws<IOException>(() => JsonStore.Save(f, new Dictionary<string, string>()));
        Assert.Equal(was, File.ReadAllBytes(f));
        Assert.Single(JsonStore.Load<Dictionary<string, string>>(f)); JsonStore.Save(f, new Dictionary<string, string>());
    }

    [Fact]
    public void Файл_занятый_на_миг_дочитывается()
    {
        var f = At("topics.json"); JsonStore.Save(f, new Dictionary<string, string> { ["a"] = "Тема" });
        var hold = new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None); JsonStore.Pause = TimeSpan.FromMilliseconds(250);
        // Свой поток, а не общая очередь: на занятом сервере она отпускала бы файл слишком поздно.
        var free = new Thread(() => { Thread.Sleep(120); hold.Dispose(); }); free.Start();
        Assert.Single(JsonStore.Load<Dictionary<string, string>>(f)); free.Join();
    }

    [Theory]
    [InlineData("""{"Voice":null,"Plans":null,"Keys":null,"Snapshot":null,"Skins":null,"Skills":null}""")]
    [InlineData("""{"Skills":[null,{"Name":null,"Path":null}]}""")]
    public void Пустые_значения_в_настройках_не_мешают_запуску(string text)
    {
        File.WriteAllText(At("settings.json"), text); var s = JsonStore.Load<Settings>(At("settings.json")); s.Guard(_dir);
        Assert.Equal("", s.Voice); Assert.Empty(s.Skills); Assert.Null(s.SkinOf(LookKind.Tree));
        foreach (var x in s.Sources(s.Paths(_dir), new Dictionary<string, string>())) x.Read();
    }

    [Theory]
    [InlineData("topic-places.json", """{"plans":[null]}""")]
    [InlineData("topic-empty.json", """{"plans":[null,""],"want":null}""")]
    [InlineData("seen.json", """{"plans:1":null}""")]
    [InlineData("topic-rules.json", """{"x":[null],"y":null}""")]
    public void Пустые_значения_в_темах_не_роняют_виджет(string name, string text)
    {
        File.WriteAllText(At(name), text); var s = TopicStore.Load(_dir); var e = Entry.WithIds([new Entry("plans", "x", "x", "", null, "f")]);
        s.Sync(new("plans", e, null), new(2026, 1, 1)); s.SetTopic(e[0], "Новая");
        Assert.Equal("Новая", Board.Build([new("plans", e, null)], s, new(2026, 1, 1)).Sections[0].Topics[0].Name);
    }

    [Theory]
    [InlineData("[")]
    [InlineData("[[a")]
    [InlineData("(из ")]
    public void Странная_заметка_не_подвешивает_чтение(string piece)
    {
        File.WriteAllText(At("a.md"), string.Concat(Enumerable.Repeat(piece, 400_000 / piece.Length)));
        var w = System.Diagnostics.Stopwatch.StartNew(); Assert.Single(new InboxSource(_dir).Read().Entries);
        Assert.True(w.Elapsed < TimeSpan.FromSeconds(5), $"{w.ElapsedMilliseconds} мс");
    }

    [Fact]
    public void Большой_файл_не_мешает_запомнить_новую_запись()
    {
        File.WriteAllBytes(At("big.md"), new byte[600_000]); File.WriteAllText(At("новая.md"), "Новая");
        var data = new InboxSource(_dir).Read(); var store = TopicStore.Load(At("state")); store.Sync(data, new(2026, 1, 1));
        Assert.NotNull(data.Error); Assert.All(data.Entries, e => Assert.NotNull(store.FirstSeen(e)));
        store.Sync(new("inbox", [], "папка: нет доступа"), new(2026, 1, 2));   // не прочиталось – записи не считаются пропавшими
        Assert.DoesNotContain(JsonStore.Load<Dictionary<string, TopicStore.Mark>>(At("state/seen.json")), p => p.Value.Gone != null);
    }

    [Fact]
    public void Изменённая_заметка_перечитывается()
    {
        var f = At("a.md"); File.WriteAllText(f, "Было"); File.WriteAllText(At("b.md"), "Рядом"); var s = new InboxSource(_dir); s.Read();
        File.WriteAllText(f, "Стало другое"); File.Delete(At("b.md"));
        Assert.Equal("Стало другое", Assert.Single(s.Read().Entries).Title);
    }

    [Fact]
    public void Прерванная_запись_возвращает_файл_на_место()
    {
        var f = At("План.md"); var id = new string('a', 32); File.WriteAllText($"{f}.{id}.tmp.old", "- [ ] цел\n"); File.WriteAllText($"{f}.{id}.tmp", "- [ ] новое\n"); File.WriteAllText(At("План.md.txt"), "чужой");
        new SafeFileWriter(At("bak")).Recover(f);
        Assert.Equal("- [ ] цел\n", File.ReadAllText(f)); Assert.Equal(2, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public void Лишнее_после_прерванной_записи_убирается_а_прежнее_уходит_в_копии()
    {
        Directory.CreateDirectory(At("in")); var f = At("in/мысль.md"); var id = new string('b', 32); File.WriteAllText(f, "новое"); File.WriteAllText($"{f}.{id}.tmp.old", "прежнее");
        new NoteWriter("", "", At("in"), "", new(At("bak"))).Recover();
        Assert.Equal("новое", File.ReadAllText(Assert.Single(Directory.GetFiles(At("in")))));
        Assert.Equal("прежнее", File.ReadAllText(Assert.Single(Directory.GetFiles(At("bak"), "*", SearchOption.AllDirectories))));
    }

    [Fact]
    public void Половинка_эмодзи_в_правке_не_ошибка()
    {
        var f = At("План.md"); File.WriteAllText(f, "- [ ] план\n"); var e = new PlansSource(f).Read().Entries[0];
        new NoteWriter(f, "", "", "", new(At("bak"))).Edit(e, ["план \uDE00 дальше"]);
        Assert.Equal("- [ ] план \uFFFD дальше\n", File.ReadAllText(f));
    }

    [Fact]
    public void Строка_из_невидимых_знаков_в_правке_не_ошибка()
    {
        var f = At("План.md"); File.WriteAllText(f, "- [ ] план\n"); var e = new PlansSource(f).Read().Entries[0]; var w = new NoteWriter(f, "", "", "", new(At("bak")));
        Assert.Throws<WriteRefused>(() => w.Edit(e, ["\0"])); w.Edit(e, ["план\n\0\nдальше"]);
        Assert.Equal("- [ ] план\n  дальше\n", File.ReadAllText(f));
    }

    [Fact]
    public void Очень_длинное_название_измеряется_коротким()
    {
        int longest = 0; var fit = new TextFit(s => { longest = Math.Max(longest, s.Length); return s.Length * 7; });
        Assert.EndsWith("…", fit.Cut(new string('ы', 400_000), 300)); Assert.InRange(longest, 1, 700);
    }
}
