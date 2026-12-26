using System.Text;
using Widget.Core.Model;
using Widget.Core.Sources;

namespace Widget.Core.Tests.Sources;

/// Чтение по contracts/files.md. Все файлы придуманные, во временной папке.
public sealed class SourcesTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("widget-test-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    string File_(string name, string text, bool bom = false)
    {
        var p = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text, new UTF8Encoding(bom));
        return p;
    }

    const string Plans = """
        # Идеи
        Вступление.

        - [ ] **Полить цветы** (владелец, 2026-11-02). Два раза в неделю
          и опрыскать
        - [x] Уже сделано
        - [ ] Купить лампу (из [[2026-10-05_Свет_в_комнате]])

        Связано с: [[INDEX]]
        """;

    [Theory]
    [InlineData("\n", false), InlineData("\r\n", false), InlineData("\n", true), InlineData("\r\n", true)]
    public void Планы_читаются_при_любых_переводах_строк(string eol, bool bom)
    {
        var s = new PlansSource(File_("i.md", Plans.ReplaceLineEndings(eol), bom)).Read();
        Assert.Null(s.Error);
        Assert.Equal(["Полить цветы", "Купить лампу"], s.Entries.Select(e => e.Title));
        Assert.Equal("Полить цветы (владелец, 2026-11-02). Два раза в неделю\nи опрыскать", s.Entries[0].Text);
        Assert.Equal(new DateOnly(2026, 11, 2), s.Entries[0].Date);
        Assert.Equal(new DateOnly(2026, 10, 5), s.Entries[1].Date);
    }

    [Fact]
    public void Пустой_файл_планов_это_ноль_записей_без_ошибки()
    {
        var s = new PlansSource(File_("i.md", "")).Read();
        Assert.Null(s.Error); Assert.Empty(s.Entries);
    }

    [Fact]
    public void Нет_файла_раздел_говорит_причину()
    {
        var s = new PlansSource(Path.Combine(_dir, "нет.md")).Read();
        Assert.Contains("не найден", s.Error); Assert.Empty(s.Entries);
    }

    [Fact]
    public void Занятый_другой_программой_файл_не_роняет_виджет()
    {
        var p = File_("i.md", Plans);
        using (new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.NotNull(new PlansSource(p).Read().Error);
        Assert.Null(new PlansSource(p).Read().Error);
    }

    [Fact]
    public void Чтение_не_мешает_другим_сохранять()
    {
        var p = File_("i.md", Plans);
        using var other = new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        Assert.Equal(2, new PlansSource(p).Read().Entries.Count);
    }

    const string Want = """
        ## Другое
        | А | Б | В |
        |---|---|---|
        | чужая | строка | нет |

        ## Хочу попробовать (не ставил)

        | Плагин | Для чего | Ссылка |
        |:---|---|---:|
        | Рисовалка | для **картинок**: кисти \| слои | https://example.com/a , https://example.com/b |
        | Без ссылки | просто так | |

        ### Подраздел
        | Плагин | Для чего | Ссылка |
        |---|---|---|
        | Ещё одна | внутри | https://example.com/c |

        ## Дальше
        | чужая | строка | нет |
        """;

    [Fact]
    public void Таблица_читается_только_из_своего_раздела()
    {
        var s = new WantSource(File_("p.md", Want)).Read();
        Assert.Null(s.Error);
        Assert.Equal(["Рисовалка", "Без ссылки", "Ещё одна"], s.Entries.Select(e => e.Title));
        Assert.Equal("для картинок: кисти | слои", s.Entries[0].Text);
        Assert.Equal("https://example.com/a", s.Entries[0].Link);
        Assert.Equal("", s.Entries[1].Link);
    }

    [Fact]
    public void Раздел_переименовали_виджет_объясняет() =>
        Assert.Contains("Хочу попробовать", new WantSource(File_("p.md", "# Плагины\n")).Read().Error);

    [Fact]
    public void Входящие_без_README_архива_и_скрытых()
    {
        var d = Path.Combine(_dir, "in");
        File_("in/README.txt", "памятка"); File_("in/_архив/старое.md", "старое"); File_("in/.obsidian", "x");
        File_("in/2026-12-01_10-20-30_мысль.md", "# Позвонить другу. Вечером\n\nтекст");
        File_("in/фото.png", "\0\0");
        var s = new InboxSource(d).Read();
        Assert.Equal(["Позвонить другу", "фото.png"], s.Entries.Select(e => e.Title).Order());
        Assert.Equal(new DateOnly(2026, 12, 1), s.Entries.Single(e => e.Title.StartsWith("Поз")).Date);
    }

    [Theory]
    [InlineData("description: Делает дело. Используй, когда просят «сделай»")]
    [InlineData("description: \"Делает дело. Используй, когда просят «сделай»\"")]
    [InlineData("description: >-\n  Делает дело.\n  Используй, когда просят «сделай»")]
    [InlineData("description: |\n  Делает дело.\n  Используй, когда просят «сделай»")]
    public void Скилл_читается_при_любой_записи_описания(string description)
    {
        File_("sk/delo/SKILL.md", $"---\nname: delo\n{description}\n---\n# Дело\n## Шаг 1\n```\n## не шаг\n```\n## Журнал правок\n## Шаг 2\n");
        File_("sk/delo/scripts/a.py", ""); File_("sk/delo/scripts/b.py", ""); File_("sk/пусто/readme.md", "");
        var s = new SkillsSource([new("Везде", Path.Combine(_dir, "sk"))], new Dictionary<string, string> { ["delo"] = "Русское имя" }).Read();
        var e = Assert.Single(s.Entries);
        Assert.Equal("Русское имя", e.Title); Assert.Equal("Везде", e.Skill!.Place);
        Assert.Equal("Делает дело.", e.Skill.Purpose);
        Assert.StartsWith("Когда просят «сделай»", e.Skill.When);
        Assert.Equal(["Шаг 1", "Шаг 2"], e.Skill.Steps);
        Assert.Equal(["SKILL.md", "scripts: 2"], e.Skill.Files);
    }

    [Fact]
    public void Скилл_без_русского_имени_показывает_своё()
    {
        File_("sk/abc/SKILL.md", "без шапки");
        Assert.Equal("abc", Assert.Single(new SkillsSource([new("Везде", Path.Combine(_dir, "sk"))], new Dictionary<string, string>()).Read().Entries).Title);
    }

    [Fact]
    public void Одна_папка_скиллов_пропала_остальные_видны()
    {
        File_("sk/abc/SKILL.md", "x");
        var s = new SkillsSource([new("Нет", Path.Combine(_dir, "нет")), new("Есть", Path.Combine(_dir, "sk"))], new Dictionary<string, string>()).Read();
        Assert.Single(s.Entries); Assert.NotNull(s.Error);
    }

    [Fact]
    public void Чтение_не_меняет_ни_байта()
    {
        var p = File_("i.md", Plans); var w = File_("p.md", Want);
        var before = (File.ReadAllBytes(p), File.GetLastWriteTimeUtc(p), File.ReadAllBytes(w), File.GetLastWriteTimeUtc(w));
        new PlansSource(p).Read(); new WantSource(w).Read();
        Assert.Equal(before.Item1, File.ReadAllBytes(p)); Assert.Equal(before.Item2, File.GetLastWriteTimeUtc(p));
        Assert.Equal(before.Item3, File.ReadAllBytes(w)); Assert.Equal(before.Item4, File.GetLastWriteTimeUtc(w));
    }

    [Fact]
    public void Отпечаток_при_правке_рядом_не_меняется_а_одинаковые_тексты_различаются()
    {
        var a = new PlansSource(File_("a.md", "- [ ] Один\n- [ ] Два\n- [ ]  Два \n")).Read().Entries;
        var b = new PlansSource(File_("b.md", "- [ ] Ноль\n- [ ] Один\n- [ ] Два\n")).Read().Entries;
        Assert.Equal(3, a.Select(e => e.Id).Distinct().Count());
        Assert.Equal(a[0].Id, b[1].Id); Assert.Equal(a[1].Id, b[2].Id);
    }
}
