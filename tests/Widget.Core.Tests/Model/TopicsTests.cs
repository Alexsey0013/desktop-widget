using Widget.Core.Model;
using Widget.Core.State;

namespace Widget.Core.Tests.Model;

public sealed class TopicsTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("widget-test-").FullName;
    static readonly DateOnly Day1 = new(2026, 12, 1), Day2 = new(2026, 12, 20);
    public void Dispose() => Directory.Delete(_dir, true);

    static SectionData Plans(params string[] titles) =>
        new("plans", Entry.WithIds(titles.Select(t => new Entry("plans", t, t, "", null, "f.md"))), null);
    TopicStore Store() => TopicStore.Load(_dir);

    [Fact]
    public void Тема_берётся_из_правила_а_без_правила_Без_темы()
    {
        File.WriteAllText(Path.Combine(_dir, "topic-rules.json"), """{"Дом":["Полить"]}""");
        var s = Store(); var p = Plans("Полить цветы", "Другое"); s.Sync(p, Day1);
        Assert.Equal("Дом", s.TopicOf(p.Entries[0])); Assert.Equal(Entry.NoTopic, s.TopicOf(p.Entries[1]));
    }

    [Fact]
    public void Поправленная_запись_сохраняет_тему_и_день_даже_после_перезапуска()
    {
        var a = Plans("Один", "Два"); var s = Store(); s.Sync(a, Day1); s.SetTopic(a.Entries[0], "Дом");
        var b = Plans("Один, но подробнее", "Два"); s = Store(); s.Sync(b, Day2);
        Assert.Equal("Дом", s.TopicOf(b.Entries[0])); Assert.Equal(Day1, s.FirstSeen(b.Entries[0]));
    }

    [Fact]
    public void Две_замены_сразу_не_угадываем()
    {
        var a = Plans("Один", "Два"); var s = Store(); s.Sync(a, Day1); s.SetTopic(a.Entries[0], "Дом");
        var b = Plans("Три", "Четыре"); s.Sync(b, Day2);
        Assert.Equal(Entry.NoTopic, s.TopicOf(b.Entries[0])); Assert.Equal(Day2, s.FirstSeen(b.Entries[0]));
    }

    [Fact]
    public void Файл_пропал_и_вернулся_темы_на_месте()
    {
        var a = Plans("Один", "Два"); var s = Store(); s.Sync(a, Day1); s.SetTopic(a.Entries[0], "Дом");
        s.Sync(new("plans", [], "не найден"), Day2); s.Sync(Plans(), Day2); s.Sync(a, Day2);
        Assert.Equal("Дом", s.TopicOf(a.Entries[0])); Assert.Equal(Day1, s.FirstSeen(a.Entries[0]));
    }

    [Fact]
    public void Повреждённый_файл_тем_откладывается_в_сторону()
    {
        File.WriteAllText(Path.Combine(_dir, "topics.json"), "{ это не json");
        var s = Store(); s.Sync(Plans("Один"), Day1);
        Assert.Single(Directory.GetFiles(_dir, "topics.json.bad*"));
    }

    [Theory]
    [InlineData(0, 1.0), InlineData(-5, 1.0), InlineData(180, .3), InlineData(4000, .3)]
    public void Яркость_на_краях(int days, double glow) => Assert.Equal(glow, Freshness.Glow(Day1, Day1.AddDays(days)), 2);

    [Fact]
    public void Яркость_только_падает()
    {
        var g = Enumerable.Range(0, 200).Select(d => Freshness.Glow(Day1, Day1.AddDays(d))).ToList();
        Assert.True(g.Zip(g.Skip(1)).All(p => p.First >= p.Second)); Assert.InRange(g[30], .35, .85);
    }

    static Topic[] Seen(TopicStore s, SectionData d) => [.. Board.Build([d], s, Day2).Sections.First(x => x.Id == d.Id).Topics];

    [Fact]
    public void Пустая_тема_видна_и_переживает_перезапуск_а_убранная_пропадает()
    {
        var none = Plans(); var s = Store(); s.AddEmpty("plans", "Ремонт"); s.AddEmpty("plans", "Ремонт");
        s = Store(); var t = Assert.Single(Seen(s, none)); Assert.Equal("Ремонт", t.Name); Assert.Empty(t.Items); Assert.NotEqual("", t.Icon);
        Assert.Empty(Seen(s, new("notes", [], null)));
        s.DropEmpty("plans", "Ремонт"); Assert.Empty(Seen(Store(), none));
    }

    [Fact]
    public void Пустая_тема_с_первой_записью_становится_обычной_и_место_не_меняет()
    {
        var p = Plans("Один", "Два"); var s = Store(); s.SetTopic(p.Entries[0], "Дом"); Seen(s, p); s.AddEmpty("plans", "Ремонт");
        var was = Seen(s, p); Assert.Equal(["Ремонт", "Дом", Entry.NoTopic], was.Select(t => t.Name));
        s.SetTopic(p.Entries[1], "Ремонт"); var now = Seen(s, p);
        Assert.Equal(was[..2].Select(t => (t.Name, t.Color, t.Icon)), now.Select(t => (t.Name, t.Color, t.Icon))); Assert.Single(now[0].Items);
        // Записи ушли – тема уходит, как и любая другая.
        s.SetTopic(p.Entries[1], "Дом"); Assert.Equal(["Дом"], Seen(Store(), p).Select(t => t.Name));
    }

    [Fact]
    public void Пустая_тема_есть_и_в_разделе_без_файла()
    {
        var s = Store(); s.AddEmpty("want", "Игры"); s.AddEmpty("want", Entry.NoTopic);
        Assert.Equal(["Игры"], Board.Build([], s, Day1).Sections.First(x => x.Id == "want").Topics.Select(t => t.Name));
    }

    [Fact]
    public void Перенос_самой_свежей_записи_не_меняет_темы_местами_и_цвета()
    {
        var dir = Directory.CreateTempSubdirectory("dna").FullName;
        try
        {
            var today = new DateOnly(2026, 12, 25);
            Entry[] all = [.. Enumerable.Range(0, 5).Select(i => new Entry("notes", $"Запись {i}", "", "", today, "f") { Id = $"notes:{i}" })];
            var store = TopicStore.Load(dir);
            string[] at = ["Личное", "Личное", "1", "Тест1", "Тест1"];
            for (int i = 0; i < 5; i++) store.SetTopic(all[i], at[i]);
            (string, int)[] Look() => [.. Board.Build([new("notes", all, null)], store, today).Sections.First(s => s.Id == "notes").Topics.Select(t => (t.Name, t.Color))];
            var was = Look();
            Assert.Equal(["Личное", "1", "Тест1"], was.Select(t => t.Item1));
            Assert.Equal(3, was.Select(t => t.Item2).Distinct().Count());

            // Нулевая запись – самая свежая: раньше её тема всегда вставала первой.
            foreach (var to in (string[])["1", "Тест1", "Личное"]) { store.SetTopic(all[0], to); Assert.Equal(was, Look()); }
            // Новая тема встаёт наверх, у остальных порядок и цвета прежние.
            store.SetTopic(all[0], "Новая"); Assert.Equal(was, Look()[1..]); Assert.Equal("Новая", Look()[0].Item1);
            // Места переживают перезапуск, а опустевшая тема после отмены возвращается на своё.
            store = TopicStore.Load(dir); store.SetTopic(all[0], "Личное"); store.SetTopic(all[2], "Личное"); Assert.Equal(2, Look().Length);
            store.SetTopic(all[2], "1"); Assert.Equal(was, Look());
            // Новая мысль поднимает тему, цвет остаётся её.
            store.Rise("notes", "Тест1"); Assert.Equal([was[2], was[0], was[1]], Look());
            store.Rise("notes", "нет такой"); store.Rise("нет", "Тест1"); Assert.Equal([was[2], was[0], was[1]], Look());
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Каталог_значков_без_повторов_и_с_названиями()
    {
        Assert.Equal(36, TopicIcons.All.Count);
        Assert.Equal(36, TopicIcons.All.Select(i => i.Id).Distinct().Count()); Assert.Equal(36, TopicIcons.All.Select(i => i.Path).Distinct().Count());
        Assert.All(TopicIcons.All, i => Assert.False(string.IsNullOrWhiteSpace(i.Title)));
    }

    [Theory]
    [InlineData("Личное", "person")] [InlineData("Тестовое пространство", "flask")] [InlineData("Мои игры", "game")] [InlineData("ИИ", "chip")]
    [InlineData("Работа", "work")] [InlineData("Единый список", "star")] [InlineData("12", "star")] [InlineData("", "star")]
    public void Значок_подбирается_по_названию(string name, string icon) => Assert.Equal(icon, TopicIcons.Pick(name, []));

    [Fact]
    public void Значки_тем_разные_и_не_меняются_сами()
    {
        var p = Plans("а", "б", "в"); var s = Store(); string[] at = ["11", "22", "Приложения"];
        for (int i = 0; i < 3; i++) s.SetTopic(p.Entries[i], at[i]);
        Dictionary<string, string> Icons() => Board.Build([p], s, Day1).Sections[0].Topics.ToDictionary(t => t.Name, t => t.Icon);
        var was = Icons(); Assert.Equal(3, was.Values.Distinct().Count()); Assert.Equal("phone", was["Приложения"]);
        // Выбранный рукой значок остаётся после перезапуска, остальные не сдвигаются. Готовым темам его тоже можно сменить.
        s.SetIcon("11", "car"); s.SetIcon("Приложения", "cup"); s = Store();
        Assert.Equal(("car", was["22"], "cup"), (Icons()["11"], Icons()["22"], Icons()["Приложения"]));
        // Испорченное имя значка не ломает фигуру.
        s.SetIcon("22", "нет такого"); Assert.True(TopicIcons.Has(Icons()["22"]));
    }
}
