using Widget.Core.Layout;
using Widget.Core.Model;
using Widget.Core.Sources;
using Widget.Core.State;
using Widget.Core.Writing;

namespace Widget.Core.Tests.Model;

/// Свои названия разделов и чужая база.
public sealed class NamesTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("widget-names-").FullName;
    string At(string name) => Path.Combine(_dir, name);
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Своё_название_видно_и_переживает_перезапуск()
    {
        var s = new Settings(); s.Rename("inbox", "  Разобрать \n потом "); JsonStore.Save(At("settings.json"), s);
        s = JsonStore.Load<Settings>(At("settings.json")); var b = Board.Empty.Named(s.Names);
        Assert.Equal(["Планы", "Хочу попробовать", "Заметки", "Разобрать потом", "Скиллы"], b.Sections.Select(x => x.Name));
        Assert.Equal(Board.Empty.Sections.Select(x => x.Id), b.Sections.Select(x => x.Id));
        s.Rename("inbox", ""); Assert.Equal("Входящие", b.Named(s.Names).Sections[3].Name); Assert.Empty(s.Names);
    }

    [Fact]
    public void Плохие_названия_в_файле_не_мешают()
    {
        File.WriteAllText(At("settings.json"), """{"Names":{"plans":null,"нет":"x","want":"Очень-очень длинное название","notes":"ааааааааааааааааааа😀"},"WantHeading":null}""");
        var s = JsonStore.Load<Settings>(At("settings.json"));
        Assert.Equal(["want", "notes"], s.Names.Keys); Assert.Equal("Очень-очень длинное", s.Names["want"]); Assert.Equal(new string('а', 19), s.Names["notes"]);
        Assert.Equal("Хочу попробовать", s.WantHeading);
        File.WriteAllText(At("settings.json"), """{"Names":null}"""); Assert.Empty(JsonStore.Load<Settings>(At("settings.json")).Names);
    }

    [Fact]
    public void Таблица_под_чужим_заголовком_читается_и_пишется()
    {
        var f = At("tools.md"); File.WriteAllText(f, "# Tools\n\n## Wishlist\n\n| Name | What | Link |\n|---|---|---|\n| Krita | рисование | https://krita.org |\n\n## Other\n");
        var s = new Settings { Want = f, WantHeading = "Wishlist", Mode = WriteMode.Real }; var source = s.Sources(s.Paths(_dir), new Dictionary<string, string>())[1];
        var e = Assert.Single(source.Read().Entries); Assert.Equal("Krita", e.Title);
        var w = new NoteWriter("", f, "", "", new(At("bak")), s.WantHeading);
        Assert.Null(w.Add("Godot", "want", new(2026, 12, 26)).Note); w.Edit(e, ["Krita 5", "рисование", "https://krita.org"]);
        Assert.Equal(["Krita 5", "Godot"], source.Read().Entries.Select(x => x.Title));
        Assert.Contains("Хочу попробовать", new WantSource(f).Read().Error);
    }

    [Fact]
    public void Подпись_к_плану_своя_или_только_дата()
    {
        var f = At("План.md"); File.WriteAllText(f, "- [ ] старый (владелец, 2026-01-02)\n"); var day = new DateTime(2026, 12, 26);
        new NoteWriter(f, "", "", "", new(At("bak"))).Add("без имени", "plans", day);
        new NoteWriter(f, "", "", "", new(At("bak")), author: "Маша К.").Add("с именем", "plans", day);
        Assert.EndsWith("- [ ] без имени (2026-12-26)\n- [ ] с именем (Маша К., 2026-12-26)\n", File.ReadAllText(f));
        var e = new PlansSource(f).Read().Entries; Assert.Equal(["старый", "без имени", "с именем"], e.Select(x => x.Title)); Assert.Equal(new DateOnly(2026, 12, 26), e[2].Date);
        Assert.Equal("Маша", new Settings { Author = " (Маша),\n" }.Author); Assert.Equal("", new Settings { Author = null! }.Author);
    }

    [Fact]
    public void Пример_базы_читается_без_ошибок_и_не_трогает_чужое()
    {
        Directory.CreateDirectory(At("база")); File.WriteAllText(At("база/моё.md"), "моё"); var today = new DateOnly(2026, 12, 26);
        var s = new Settings(); Assert.True(s.Blank); var at = Example.Create(At("база"), today); Example.Use(s, at); Assert.False(s.Blank);
        Assert.Equal(At("база") + " 2", at); Assert.Equal("моё", File.ReadAllText(Assert.Single(Directory.GetFiles(At("база")))));
        var store = TopicStore.Load(At("data")); var all = s.Sources(s.Paths(At("data")), new Dictionary<string, string>()).Select(x => x.Read()).ToList();
        foreach (var d in all) { Assert.Null(d.Error); Example.Sort(d.Entries, store); }
        Assert.Equal([5, 4, 2, 1, 2], all.Select(d => d.Entries.Count));
        var b = Board.Build(all, store, today); foreach (var x in b.Sections.Take(3)) Assert.DoesNotContain(x.Topics, t => t.Name == Entry.NoTopic);
        var w = new NoteWriter(s.Plans, s.Want, s.Inbox, s.Notes, new(At("bak"))); foreach (var x in new[] { "plans", "want", "notes", "inbox" }) Assert.Null(w.Add("Проба", x, new(2026, 12, 26)).Note);
    }

    /// Самые длинные названия во всех обликах: таблички не накладываются и не уходят за экран.
    [Theory] [InlineData(960, 960, 660)] [InlineData(320, 1600, 660)] [InlineData(1600, 320, 660)] [InlineData(640, 640, 540)]
    public void Длинные_названия_помещаются(float left, float right, float height)
    {
        // Bahnschrift 14: в среднем 7,4 на знак, берём с запасом.
        static float Measure(string s) => s.Length * 7.8f;
        var own = Board.Names.ToDictionary(n => n.Id, n => new string('Ш', Board.MaxName));
        var b = new Board([.. Board.Names.Select(n => new Section(n.Id, n.Name, [new("Тема", "none", 0, [new("1", "Запись", 1, false)])], null))]).Named(own);
        foreach (var nav in b.Sections.Select(s => new Navigation(s.Id)).Prepend(Navigation.Closed))
        {
            var input = new LookInput(b, nav, null, new(left, right, height), CanWrite: true);
            var tree = new TreeLayout(Measure); var dna = new DnaLayout(Measure); var sphere = new SphereLayout(Measure);
            for (int i = 0; i < 200; i++) foreach (var l in new ILook[] { tree, dna, sphere }) l.Advance(input, .1f);
            for (int i = 0; i < 5; i++)
            {
                var p = tree.Plates[i].Box; float x = p.X - TreeLayout.HalfWidth + left;
                Assert.True(x >= -1 && x + p.W <= left + right + 1, $"древо, за экраном: {nav} {i} {p}");
                for (int j = 0; j < i; j++) Assert.False(p.Overlaps(tree.Plates[j].Box), $"древо, внахлёст: {nav} {i} {j}");
            }
            Assert.All(dna.Rows.Where(r => r.Section >= 0 && r.Orbit), r => Assert.True(dna.PlateBox(r).W <= 2 * dna.Rx + 40, $"ДНК, табличка шире картинки: {dna.PlateBox(r).W}"));
        }
    }
}
