using System.Text;
using Widget.Core.Model;
using Widget.Core.Sources;
using Widget.Core.State;
using Widget.Core.Writing;

namespace Widget.Core.Tests.Writing;

/// Запись, правка, удаление и отмена по contracts/files.md. Все файлы придуманные, во временной папке.
public sealed class WritingTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("widget-test-").FullName;
    readonly string _plans, _want, _inbox, _notes;
    readonly SafeFileWriter _files;
    readonly NoteWriter _w;
    static readonly DateTime Now = new(2026, 12, 25, 14, 30, 5);

    const string Plans = "# Идеи\n\n- [ ] **Полить цветы** (владелец, 2026-11-02). Дважды\n  и опрыскать\n- [x] Сделано\n- [ ] Купить лампу\n\nСвязано с: [[INDEX]]\n";
    const string Want = "# Плагины\n\n## Установленные\n\n| Плагин | Для чего | Ссылка |\n|---|---|---|\n| Один | раз | https://a.example/1 |\n\n## Хочу попробовать (список)\n\n| Что | Для чего | Ссылка |\n|---|---|---|\n| Лепка | из \\| глины | https://a.example/2 |\n| Лодка | плавать |  |\n\nХвост.\n";

    public WritingTests()
    {
        _plans = Path.Combine(_dir, "Идеи.md"); _want = Path.Combine(_dir, "Плагины.md"); _inbox = Path.Combine(_dir, "in"); _notes = Path.Combine(_dir, "notes"); Directory.CreateDirectory(_notes);
        Directory.CreateDirectory(_inbox);
        Put(_plans, Plans); Put(_want, Want);
        _files = new(Path.Combine(_dir, "backups")) { Pause = TimeSpan.FromMilliseconds(5) };
        _w = new(_plans, _want, _inbox, _notes, _files, author: "владелец");
    }

    public void Dispose() => Directory.Delete(_dir, true);

    static void Put(string file, string text, bool bom = false) => File.WriteAllText(file, text, new UTF8Encoding(bom));
    static string Get(string file) => Encoding.UTF8.GetString(File.ReadAllBytes(file));
    string PathOf(string section) => section == "plans" ? _plans : _want;
    string TextOf(string section) => section == "plans" ? Plans : Want;
    List<Entry> Read(string section) => [.. (section switch { "plans" => (ISource)new PlansSource(_plans), "want" => new WantSource(_want), "notes" => new InboxSource(_notes, "notes"), _ => new InboxSource(_inbox) }).Read().Entries];
    int Backups() => Directory.Exists(Path.Combine(_dir, "backups")) ? Directory.GetFiles(Path.Combine(_dir, "backups"), "*", SearchOption.AllDirectories).Length : 0;
    void NoTrash() => Assert.Empty(Directory.GetFiles(_dir, "*.tmp*", SearchOption.AllDirectories));

    [Theory]
    [InlineData("plans", "\n", false), InlineData("plans", "\r\n", false), InlineData("plans", "\n", true), InlineData("plans", "\r\n", true)]
    [InlineData("want", "\n", false), InlineData("want", "\r\n", false), InlineData("want", "\n", true), InlineData("want", "\r\n", true)]
    public void Добавляется_одна_строка_и_отмена_возвращает_файл_до_байта(string section, string eol, bool bom)
    {
        var file = PathOf(section); Put(file, TextOf(section).ReplaceLineEndings(eol), bom); var before = File.ReadAllBytes(file); int count = Read(section).Count;
        var s = _w.Add("Проверка", section, Now);
        Assert.Equal((section, null), (s.Section, s.Note));
        var row = section == "plans" ? "- [ ] Проверка (владелец, 2026-12-25)" : "| Проверка |  |  |";
        Assert.Equal(Encoding.UTF8.GetString(before), Get(file).Replace(row + eol, ""));
        Assert.Equal(count + 1, Read(section).Count);
        Assert.Equal(row, Read(section)[^1].Raw);
        Assert.Equal(before, File.ReadAllBytes(Directory.GetFiles(Path.Combine(_dir, "backups"), "*", SearchOption.AllDirectories).Single()));
        _w.Undo(s);
        Assert.Equal(before, File.ReadAllBytes(file));
        NoTrash();
    }

    [Theory, InlineData("plans"), InlineData("want")]
    public void Файл_без_перевода_строки_в_конце(string section)
    {
        var file = PathOf(section); var text = section == "plans" ? "- [ ] Одно" : Want[..Want.IndexOf("\n\nХвост", StringComparison.Ordinal)];
        Put(file, text);
        var s = _w.Add("Проверка", section, Now);
        Assert.StartsWith(text + "\n", Get(file)); Assert.Equal("Проверка", Read(section)[^1].Title);
        _w.Undo(s); Assert.Equal(text, Get(file));
        s = _w.Add("Проверка", section, Now); var with = Get(file); File.AppendAllText(file, "\n\nчужое");
        _w.Undo(s); Assert.Equal(text + "\n\nчужое", Get(file)); Assert.NotEqual(with, Get(file));
    }

    public static TheoryData<string> Thoughts => ["просто", "a | b || c", "строка\nвторая\r\nтретья", "«кавычки» \"и\" 'ещё' `код` **ж**", "эмодзи 🧬👩‍💻", "https://x.example/a?b=1|2", "Имя\nдля дела https://x.example/z.", "- [ ] хитрая", "\\| уже с чертой \\", "таб\tи\u0001знак", "| --- | --- | --- |"];

    [Theory, MemberData(nameof(Thoughts))]
    public void Любая_мысль_читается_обратно_и_не_ломает_соседей(string thought)
    {
        foreach (var section in new[] { "plans", "want", "inbox", "notes" })
        {
            var old = Read(section).Select(e => e.Id).ToList();
            var s = _w.Add(thought, section, Now);
            Assert.Equal(section, s.Section);
            var now = Read(section);
            Assert.Equal(old, now.Select(e => e.Id).Where(old.Contains));
            Assert.Equal(old.Count + 1, now.Count);
            Assert.Single(now, e => e.Raw == s.Raw);
            _w.Undo(s);
            Assert.Equal(old, Read(section).Select(e => e.Id));
        }
        Assert.Equal((Plans, Want), (Get(_plans), Get(_want)));
    }

    [Fact]
    public void Мысль_для_таблицы_раскладывается_по_колонкам()
    {
        var s = _w.Add("Лампа\nсветить https://x.example/lamp на стол", "want", Now);
        Assert.Equal("| Лампа | светить на стол | https://x.example/lamp |", s.Raw);
        Assert.Equal("| https://x.example/ |  | https://x.example/ |", _w.Add("https://x.example/", "want", Now).Raw);
    }

    [Theory]
    [InlineData("plans", ""), InlineData("plans", "# Идеи\nпусто\n")]
    [InlineData("want", ""), InlineData("want", "## Хочу попробовать\n\nпусто\n"), InlineData("want", "## Хочу попробовать\n\n| А | Б |\n|---|---|\n| 1 | 2 |\n")]
    [InlineData("want", "## Хочу попробовать\n\n| А | Б | В |\n|---|---|---|\n\n## Хочу попробовать\n\n| А | Б | В |\n|---|---|---|\n")]
    public void Место_не_найдено_значит_во_входящие(string section, string text)
    {
        Put(PathOf(section), text);
        var s = _w.Add("Мысль", section, Now);
        Assert.Equal("inbox", s.Section); Assert.NotNull(s.Note);
        Assert.Equal("Мысль\n", Get(s.File)); Assert.Equal(text, Get(PathOf(section))); NoTrash(); Assert.Equal(0, Backups());
    }

    [Fact]
    public void Не_utf8_и_пропавший_файл_значит_во_входящие()
    {
        byte[] ansi = [0x2D, 0x20, 0x5B, 0x20, 0x5D, 0x20, 0xCF, 0xF0, 0xE8]; File.WriteAllBytes(_plans, ansi);
        Assert.Equal("inbox", _w.Add("Раз", "plans", Now).Section); Assert.Equal(ansi, File.ReadAllBytes(_plans));
        File.Delete(_want);
        Assert.Equal("inbox", _w.Add("Два", "want", Now).Section); Assert.False(File.Exists(_want));
    }

    [Fact]
    public void Занятый_файл_и_только_чтение_значит_во_входящие()
    {
        using (new FileStream(_plans, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Assert.Equal("inbox", _w.Add("Раз", "plans", Now).Section);
        // Читать дают, заменить нет: так держат файл некоторые редакторы.
        using (new FileStream(_plans, FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.Equal("inbox", _w.Add("Два", "plans", Now).Section);
        File.SetAttributes(_plans, FileAttributes.ReadOnly);
        try { Assert.Equal("inbox", _w.Add("Три", "plans", Now).Section); } finally { File.SetAttributes(_plans, FileAttributes.Normal); }
        Assert.Equal(Plans, Get(_plans)); Assert.Equal(3, Read("inbox").Count); NoTrash();
    }

    [Fact]
    public void Ничего_не_доступно_значит_отказ_а_не_потеря()
    {
        Directory.Delete(_inbox); File.Delete(_plans);
        Assert.Throws<WriteRefused>(() => _w.Add("Мысль", "plans", Now)); Assert.Throws<WriteRefused>(() => _w.Add("Мысль", "inbox", Now));
        Assert.Throws<WriteRefused>(() => _w.Add("Мысль", "skills", Now)); Assert.Throws<WriteRefused>(() => _w.Add(" \n ", "inbox", Now));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Чужая_правка_в_миг_записи_не_теряется(bool atSwap)
    {
        int n = 0; Action other = () => { if (n++ == 0) File.AppendAllText(_plans, "чужое\n"); };
        if (atSwap) _files.BeforeSwap = other; else _files.BeforeCheck = other;
        Assert.Equal("plans", _w.Add("Моё", "plans", Now).Section);
        Assert.Equal(Plans.Replace("лампу\n", "лампу\n- [ ] Моё (владелец, 2026-12-25)\n") + "чужое\n", Get(_plans)); NoTrash();
    }

    [Fact]
    public void Файл_меняется_без_остановки_значит_во_входящие()
    {
        int n = 0; _files.BeforeCheck = () => File.AppendAllText(_plans, $"чужое {n++}\n");
        Assert.Equal("inbox", _w.Add("Моё", "plans", Now).Section);
        Assert.Equal(Plans + "чужое 0\nчужое 1\nчужое 2\n", Get(_plans));
    }

    [Theory, InlineData("plans"), InlineData("want")]
    public void Отмена_после_чужой_правки_убирает_только_своё(string section)
    {
        var file = PathOf(section); var s = _w.Add("Моё", section, Now);
        Put(file, "сверху\n" + Get(file) + "снизу\n"); _w.Undo(s);
        Assert.Equal("сверху\n" + TextOf(section) + "снизу\n", Get(file));
        s = _w.Add("Моё", section, Now); Put(file, Get(file).Replace("Моё", "Моё, но поправленное")); var now = Get(file);
        Assert.Throws<WriteRefused>(() => _w.Undo(s)); Assert.Equal(now, Get(file));
    }

    [Fact]
    public void Отмена_двух_одинаковых_возвращает_как_было()
    {
        _w.Add("Моё", "plans", Now); var one = Get(_plans); var s = _w.Add("Моё", "plans", Now);
        _w.Undo(s); Assert.Equal(one, Get(_plans));
        s = _w.Add("Моё", "plans", Now); File.AppendAllText(_plans, "чужое\n"); var now = Get(_plans);
        Assert.Throws<WriteRefused>(() => _w.Undo(s)); Assert.Equal(now, Get(_plans));
    }

    [Fact]
    public void Входящие_не_перезаписывают_чужое()
    {
        var a = _w.Add("Одно: и/то*же?", "inbox", Now); var b = _w.Add("Одно: и/то*же?", "inbox", Now);
        Assert.Equal(["2026-12-25_14-30-05_Одно итоже.md", "2026-12-25_14-30-05_Одно итоже_2.md"], new[] { a, b }.Select(x => Path.GetFileName(x.File)));
        File.AppendAllText(b.File, "дописал"); Assert.Throws<WriteRefused>(() => _w.Undo(b)); Assert.True(File.Exists(b.File));
        _w.Undo(a); Assert.False(File.Exists(a.File));
        Assert.True(Path.GetFileName(_w.Add(new string('д', 39) + "🧬 и ещё много слов", "inbox", Now).File).Length < 70);
    }

    [Fact]
    public void Правка_плана_меняет_только_его()
    {
        var e = Read("plans")[0];
        Assert.Equal("**Полить цветы** (владелец, 2026-11-02). Дважды\n  и опрыскать", e.Fields![0]);
        var s = _w.Edit(e, ["**Полить сад** (владелец, 2026-11-02)\nновая строка\n\n    с отступом"]);
        Assert.Equal(Plans.Replace(e.Raw, "- [ ] **Полить сад** (владелец, 2026-11-02)\n  новая строка\n    с отступом"), Get(_plans));
        Assert.Equal(s.Raw, Read("plans")[0].Raw);
        _w.Undo(s); Assert.Equal(Plans, Get(_plans));
        Assert.Equal(Plans, Get(_w.Edit(e, e.Fields!).File)); // открыл и сохранил, ничего не меняя
        Assert.Throws<WriteRefused>(() => _w.Edit(e, [" "]));
    }

    [Fact]
    public void Готовый_план_получает_галочку_и_уходит_с_фигуры()
    {
        var e = Read("plans")[0]; var s = _w.Done(e);
        Assert.Equal(Plans.Replace("- [ ] **Полить", "- [x] **Полить"), Get(_plans)); Assert.Equal(["Купить лампу"], Read("plans").Select(x => x.Title));
        _w.Undo(s); Assert.Equal(Plans, Get(_plans));
        Assert.Throws<WriteRefused>(() => _w.Done(Read("want")[0]));
    }

    [Fact]
    public void Правка_строки_таблицы_меняет_только_её()
    {
        var e = Read("want")[0]; Assert.Equal(["Лепка", "из | глины", "https://a.example/2"], e.Fields!);
        var s = _w.Edit(e, ["Лепка", "из | теста\nи песка", "https://a.example/3"]);
        Assert.Equal(Want.Replace("| Лепка | из \\| глины | https://a.example/2 |", "| Лепка | из \\| теста и песка | https://a.example/3 |"), Get(_want));
        _w.Undo(s); Assert.Equal(Want, Get(_want));
    }

    [Theory, InlineData("\n", false), InlineData("\r\n", true)]
    public void Правка_и_удаление_входящего(string eol, bool bom)
    {
        var f = Path.Combine(_inbox, "мысль.md"); Put(f, $"# Имя{eol}{eol}текст{eol}", bom); var was = File.ReadAllBytes(f); var e = Read("inbox").Single();
        var s = _w.Edit(e, ["# Имя\n\nдругой"]); Assert.Equal($"{(bom ? "\uFEFF" : "")}# Имя{eol}{eol}другой{eol}", Get(f)); Assert.Equal(s.Raw, Read("inbox").Single().Raw);
        _w.Undo(s); Assert.Equal(was, File.ReadAllBytes(f));
        s = _w.Delete(e); Assert.False(File.Exists(f)); _w.Undo(s); Assert.Equal(was, File.ReadAllBytes(f));
        var note = _w.Add("Заметка", "notes", Now); var n = Read("notes").Single(); _w.Undo(_w.Edit(n, ["Другая"])); _w.Undo(_w.Delete(n)); Assert.Equal(n.Raw, Read("notes").Single().Raw);
        Directory.Delete(_notes, true); Assert.Equal("inbox", _w.Add("Заметка", "notes", Now).Section); Assert.Equal("notes", note.Section); File.Delete(Directory.GetFiles(_inbox, "*Заметка*").Single());
        File.AppendAllText(f, "чужое"); Assert.Throws<WriteRefused>(() => _w.Delete(e)); Assert.Throws<WriteRefused>(() => _w.Edit(e, ["x"])); Assert.True(File.Exists(f));
    }

    [Theory, InlineData("plans"), InlineData("want")]
    public void Удаление_и_возврат_каждой_записи(string section)
    {
        var file = PathOf(section);
        foreach (var e in Read(section))
        {
            var s = _w.Delete(e); Assert.DoesNotContain(Read(section), x => x.Id == e.Id); Assert.Equal(TextOf(section).Length - e.Raw.Length - 1, Get(file).Length);
            _w.Undo(s); Assert.Equal(TextOf(section), Get(file));
            s = _w.Delete(e); File.AppendAllText(file, "чужое\n"); _w.Undo(s); Assert.Equal(TextOf(section) + "чужое\n", Get(file)); Put(file, TextOf(section));
        }
    }

    [Fact]
    public void Правка_изменённой_или_повторной_записи_отклоняется()
    {
        var e = Read("plans")[1]; Put(_plans, Plans.Replace("Купить лампу", "Купить две лампы"));
        Assert.Throws<WriteRefused>(() => _w.Edit(e, ["x"])); Assert.Throws<WriteRefused>(() => _w.Delete(e));
        var twice = Plans.Replace("- [ ] Купить лампу\n", "- [ ] Купить лампу\n- [ ] Купить лампу\n"); Put(_plans, twice);
        Assert.Throws<WriteRefused>(() => _w.Delete(e)); Assert.Equal(twice, Get(_plans)); Assert.Equal(0, Backups());
    }

    [Fact]
    public void Двести_записей_подряд()
    {
        var saved = Enumerable.Range(0, 200).Select(i => (Thought: $"Мысль {i} | 🧬", Saved: _w.Add($"Мысль {i} | 🧬", i % 5 == 0 ? "inbox" : i % 2 == 0 ? "plans" : "want", Now.AddSeconds(i)))).ToList();
        Assert.All(saved, s => Assert.Null(s.Saved.Note));
        var all = Read("plans").Concat(Read("want")).Concat(Read("inbox")).Select(e => e.Title).ToHashSet();
        Assert.All(saved, s => Assert.Contains(s.Thought, all));
        var mine = saved.Select(s => s.Saved.Raw).ToHashSet();
        Assert.Equal((Plans, Want), (string.Concat(Get(_plans).Split('\n').Where(l => !mine.Contains(l)).Select(l => l + "\n"))[..^1], string.Concat(Get(_want).Split('\n').Where(l => !mine.Contains(l)).Select(l => l + "\n"))[..^1]));
        Assert.Equal(60, Backups()); NoTrash();
        foreach (var s in Enumerable.Reverse(saved)) _w.Undo(s.Saved);
        Assert.Equal((Plans, Want), (Get(_plans), Get(_want))); Assert.Empty(Read("inbox"));
    }

    [Fact]
    public void Пробный_режим_и_проверочный_запуск_пишут_в_копии()
    {
        File.WriteAllText(Path.Combine(_inbox, "a.md"), "а"); var data = Path.Combine(_dir, "data");
        var set = new Settings { Plans = _plans, Want = _want, Inbox = _inbox };
        Assert.False(set.Paths(data).CanWrite); Assert.False(Directory.Exists(data));
        foreach (var mode in new[] { WriteMode.Trial, WriteMode.Real })
        {
            set.Mode = mode; set.Guard(data); var p = set.Paths(data); Assert.True(p.CanWrite); Assert.NotNull(p.Copied);
            Assert.All([p.Plans, p.Want, p.Inbox, p.Notes], x => Assert.StartsWith(data, x));
            var w = new NoteWriter(p.Plans, p.Want, p.Inbox, p.Notes, _files);
            foreach (var s in new[] { "plans", "want", "inbox", "notes" }) Assert.Equal(s, w.Add("Проба", s, Now).Section);
        }
        Assert.Equal((Plans, Want, 1), (Get(_plans), Get(_want), Directory.GetFiles(_inbox).Length));
        Assert.Contains("Проба", Get(set.Paths(data).Plans)); // повторное открытие копии не затирает
        Sandbox.PutAside(Settings.SandboxDir(data), Now);
        Assert.Equal(Plans, Get(set.Paths(data).Plans)); Assert.Single(Directory.GetDirectories(data, "sandbox-*"));
    }

    [Fact]
    public void Настоящий_режим_пишет_в_сами_файлы_и_отмена_возвращает_всё()
    {
        var data = Path.Combine(_dir, "data"); var set = new Settings { Plans = _plans, Want = _want, Inbox = _inbox, Notes = _notes, Mode = WriteMode.Real }; set.Guard(_dir); Assert.Equal(WriteMode.Real, set.Mode); set.Guard(null);
        var p = set.Paths(data); Assert.Equal(new(_plans, _want, _inbox, _notes, true, null), p); Assert.False(Directory.Exists(data));
        var before = Snapshot(); var w = new NoteWriter(p.Plans, p.Want, p.Inbox, p.Notes, _files); var done = All.Select(x => w.Add("Проба", x, Now)).ToList();
        Assert.Contains("Проба", Get(_plans)); Assert.Contains("Проба", Get(_want)); Assert.Single(Directory.GetFiles(_notes)); Assert.Single(Directory.GetFiles(_inbox));
        done.ForEach(w.Undo); Assert.Equal(before, Snapshot());
    }

    static readonly string[] All = ["plans", "want", "inbox", "notes"];
    public static IEnumerable<object[]> Ways() => from a in All from b in All where a != b from eol in new[] { "\n", "\r\n" } select new object[] { a, b, eol };

    Dictionary<string, string> Snapshot() => new[] { _plans, _want }.Concat(Directory.GetFiles(_inbox)).Concat(Directory.GetFiles(_notes)).ToDictionary(f => f, f => Convert.ToHexString(File.ReadAllBytes(f)));

    [Theory, MemberData(nameof(Ways))]
    public void Перенос_в_другой_раздел_и_отмена_до_байта(string from, string to, string eol)
    {
        Put(_plans, Plans.ReplaceLineEndings(eol)); Put(_want, Want.ReplaceLineEndings(eol));
        Put(Path.Combine(_inbox, "2026-11-20_входящее.md"), $"# Сходить в музей{eol}{eol}взять | билет https://m.example/7{eol}"); Put(Path.Combine(_notes, "2026-11-21_заметка.txt"), $"Размеры полки{eol}60 на 20{eol}");
        var before = Snapshot(); var e = Read(from)[0]; int here = Read(from).Count, there = Read(to).Count;
        var s = _w.Move(e, to, Now);
        Assert.Equal((here - 1, there + 1), (Read(from).Count, Read(to).Count));
        var moved = Assert.Single(Read(to), x => x.Raw == s.Raw && x.File == s.File);
        // Ни одно слово не потерялось, и соседние записи прежние.
        var words = string.Join(' ', e.Fields!).Split([' ', '\n', '#', '*'], StringSplitOptions.RemoveEmptyEntries);
        var now = string.Join(' ', moved.Fields!); Assert.All(words, w => Assert.Contains(w, now));
        if (e.Date is { } day && to != "want") Assert.Equal(day, moved.Date);
        Assert.DoesNotContain(Read(from), x => x.Raw == e.Raw);
        _w.Undo(s);
        Assert.Equal(before, Snapshot()); NoTrash();
    }

    [Theory, InlineData("want"), InlineData("notes")]
    public void Перенос_изменённой_записи_ничего_не_трогает(string to)
    {
        var e = Read("plans")[0]; Put(_plans, Plans.Replace("Дважды", "Трижды")); var before = Snapshot();
        Assert.Throws<WriteRefused>(() => _w.Move(e, to, Now));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Перенос_некуда_или_нельзя_оставляет_запись()
    {
        var e = Read("plans")[0]; Put(_want, "# Без таблицы\n"); Directory.Delete(_notes, true); Directory.CreateDirectory(_inbox); Put(Path.Combine(_inbox, "фото.png"), "x");
        foreach (var to in new[] { "want", "notes", "skills", "plans" }) Assert.Throws<WriteRefused>(() => _w.Move(e, to, Now));
        Assert.Throws<WriteRefused>(() => _w.Move(Read("inbox").First(x => x.Fields is null), "plans", Now));
        Assert.Equal(Plans, Get(_plans)); Assert.Single(Directory.GetFiles(_inbox));
    }

    [Fact]
    public void Отмена_переноса_после_чужой_правки_не_теряет_запись()
    {
        var e = Read("plans")[0]; var s = _w.Move(e, "notes", Now); File.AppendAllText(s.File, "дописано");
        Assert.Contains("осталась и на новом", Assert.Throws<WriteRefused>(() => _w.Undo(s)).Message);
        Assert.Equal(Plans, Get(_plans)); Assert.Contains("дописано", Get(s.File));
    }
}
