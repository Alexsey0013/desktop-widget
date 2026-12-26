using Widget.Core.Layout;
using Widget.Core.Model;
using Widget.Core.State;

namespace Widget.Core.Tests.Layout;

/// Все сочетания из contracts/look.md: ни одна пара подписей не пересекается, открытое видно, на запись можно нажать.
public class DnaLayoutTests
{
    // Bahnschrift 14 в среднем 7,4 на знак. Берём с запасом.
    static float Measure(string s) => s.Length * 7.8f;

    static Board Make(int topics, int perTopic, bool wide) => new([.. Board.Names.Select((n, s) => new Section(n.Id, n.Name,
        [.. Enumerable.Range(0, perTopic == 0 ? 0 : topics).Select(t => new Topic(wide ? $"Очень длинное направление номер {t}" : $"Т{t}", "none", t % 6,
            [.. Enumerable.Range(0, perTopic).Select(i => new Item($"{s}-{t}-{i}", wide ? $"Запись с очень длинным названием, которое никуда не влезает, номер {i}" : $"З{i}", 1, false))]))], null))]);

    static DnaLayout Settle(LookInput input)
    {
        var l = new DnaLayout(Measure);
        for (int i = 0; i < 200 && (l.Advance(input, .1f) || i < 3); i++) { }
        return l;
    }

    public static TheoryData<int, int, int> Screens()
    {
        var d = new TheoryData<int, int, int>();
        foreach (var (w, h) in new[] { (1280, 720), (1280, 1024), (1920, 1080), (2560, 1440), (3840, 2160) })
            foreach (var z in new[] { 100, 125, 150, 200, 250 })
                if (w * 100 / z >= 1024 && h * 100 / z >= 576) d.Add(w * 100 / z, h * 100 / z - 48, z);
        return d;
    }

    [Theory, MemberData(nameof(Screens))]
    public void Подписи_не_накладываются_и_всё_на_экране(int w, int h, int scale)
    {
        Assert.True(scale > 0);
        var cases = from home in new[] { 156f, w / 2f, w - 156f } from topics in new[] { 1, 5, 30 } from per in new[] { 0, 1, 10, 100 } from wide in new[] { false, true } select (home, topics, per, wide);
        Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = 4 }, c =>
        {
            var (home, topics, per, wide) = c;
            var b = Make(topics, per, wide); var space = new Space(home, w - home, h);
            var states = new List<Navigation> { Navigation.Closed };
            foreach (var s in new[] { b.Sections[0], b.Sections[3] })
            {
                states.Add(new(s.Id));
                foreach (var t in s.Topics.Where((_, i) => i == 0 || i == s.Topics.Count - 1)) states.Add(new(s.Id, t.Name));
            }
            foreach (var nav in states)
            {
                var l = Settle(new(b, nav, null, space, CanWrite: true)); var labels = l.Labels().ToList();
                string where = $"{w}×{h} место {home} направлений {topics} записей {per} {nav}";
                for (int i = 0; i < labels.Count; i++)
                {
                    var x = labels[i].Box.X - DnaLayout.HalfWidth + home;
                    if (labels[i].Box.Overlaps(l.Hits.First(h => h.Kind == HitKind.Sun).Box)) Assert.Fail($"под солнцем: {labels[i]} {where}");
                    if (x < -1 || x + labels[i].Box.W > w + 1) Assert.Fail($"за экраном: {labels[i]} {where}");
                    for (int j = i + 1; j < labels.Count; j++)
                        if (labels[i].Box.Overlaps(labels[j].Box)) Assert.Fail($"{labels[i]} и {labels[j]} {where}");
                }
                // Верхняя ступенька с настройками стоит под солнцем, что бы ни раскрыли.
                Assert.Contains(l.Hits, x => x.Kind == HitKind.Gear || x.Kind == HitKind.List);
                for (int side = 0; side < 2; side++)
                {
                    var tool = l.Tool(side); if (tool.Y - DnaLayout.ToolRadius < l.Sun.Y || l.First > DnaLayout.Start && tool.Y > DnaLayout.Top + 80) Assert.Fail($"ступенька не под солнцем: {tool} {where}");
                    foreach (var x2 in labels) if (x2.Box.Overlaps(new(tool.X - 14, tool.Y - 14, 28, 28))) Assert.Fail($"на ступеньке: {x2} {where}");
                }
                if (nav.Section != null) Assert.True(l.Hits.Any(x => x.Kind == HitKind.Section && x.Section == nav.Section) || nav.Topic != null, "раздел не виден " + where);
                if (nav.Topic != null)
                {
                    Assert.Contains(l.Hits, x => x.Kind == HitKind.Topic && x.Topic == nav.Topic);
                    Assert.True(l.Entries.Count >= Math.Min(per, 10), $"видно записей {l.Entries.Count} {where}");
                }
            }
        });
    }

    [Fact]
    public void Прокруткой_можно_дойти_до_каждой_записи_и_каждого_направления()
    {
        var b = Make(30, 100, true); var seen = new HashSet<string>(); var topics = new HashSet<string>();
        var input = new LookInput(b, new("plans", b.Sections[0].Topics[3].Name), null, new(960, 960, 660));
        var l = Settle(input);
        for (int i = 0; i < 40; i++)
        {
            foreach (var h in l.Hits.Where(h => h.Kind == HitKind.Entry)) seen.Add(h.Entry!);
            l.Scroll(5, true); for (int j = 0; j < 40; j++) l.Advance(input, .03f);
        }
        Assert.Equal(100, seen.Count);
        input = input with { Nav = new("plans") }; l = Settle(input);
        for (int i = 0; i < 40; i++)
        {
            foreach (var h in l.Hits.Where(h => h.Kind == HitKind.Topic)) topics.Add(h.Topic!);
            l.Scroll(1, false); for (int j = 0; j < 40; j++) l.Advance(input, .03f);
        }
        Assert.Equal(30, topics.Count);
    }

    [Fact]
    public void Ошибка_и_пустой_раздел_подписаны()
    {
        var b = new Board([new("plans", "Планы", [], "Идеи.md: не найден"), new("want", "Хочу", [], null), new("inbox", "Входящие", [], null), new("skills", "Скиллы", [], null)]);
        Assert.StartsWith("Идеи.md", Settle(new(b, new("plans"), null, new(800, 800, 660))).Message!.Text);
        Assert.Equal("Пока пусто", Settle(new(b, new("want"), null, new(800, 800, 660))).Message!.Text);
    }

    [Fact]
    public void Движение_успокаивается() 
    {
        var l = new DnaLayout(Measure); var i = new LookInput(Make(5, 10, false), new("plans", "Т1"), null, new(200, 1700, 660)); int n = 0;
        while (l.Advance(i, 1 / 30f)) Assert.True(++n < 120);
    }

    [Fact]
    public void Запись_падает_в_ту_тему_над_которой_её_отпустили()
    {
        var b = Make(5, 3, false); var l = Settle(new(b, new("want", "Т1"), null, new(200, 1700, 700), CanWrite: true));
        foreach (var t in l.Topics)
            foreach (var x in new[] { t.Box.X + 5, l.CenterX })
                foreach (var dy in new[] { -17f, 0, 17 })
                    Assert.Equal(b.Sections[1].Topics[t.Topic].Name, DnaLayout.DropAt(l.Hits, x, t.Box.Y + t.Box.H / 2 + dy, "want")?.Topic);
        Assert.Equal(HitKind.NewTopic, DnaLayout.DropAt(l.Hits, l.CenterX, l.Plus!.Box.Y + 13, "want")!.Kind);
        foreach (var dy in new[] { -4f, 30 }) Assert.Equal(HitKind.NewTopic, DnaLayout.HitTest(l.Hits, l.CenterX, l.Plus.Box.Y + dy)!.Kind);
        Assert.Null(Settle(new(b, new("skills"), null, new(800, 800, 700), CanWrite: true)).Plus);
        // Рядом с записями и в стороне – никуда.
        var e = l.Entries[0].Box; Assert.Null(DnaLayout.DropAt(l.Hits, e.X + e.W / 2, e.Y + 5, "want"));
        Assert.Null(DnaLayout.DropAt(l.Hits, 5, 300, "want"));
        // На чужой орбите видно, что раздел чужой, а солнце есть только там, где можно писать.
        var plate = l.PlateBox(l.Rows.First(r => r.Orbit && r.Section == 0)); var over = DnaLayout.DropAt(l.Hits, plate.X + plate.W / 2, plate.Y + plate.H / 2, "want");
        Assert.Equal((HitKind.Section, "plans"), (over!.Kind, over.Section));
        Assert.Equal(HitKind.Sun, DnaLayout.HitTest(l.Hits, l.Sun.X, l.Sun.Y)!.Kind);
        Assert.DoesNotContain(Settle(new(b, Navigation.Closed, null, new(800, 800, 700))).Hits, h => h.Kind == HitKind.Sun);
    }

    [Fact]
    public void Каждый_видимый_кубик_отвечает_за_свою_тему_при_любом_повороте()
    {
        foreach (var space in new[] { new Space(200, 1700, 690), new(1150, 130, 690), new(900, 900, 520) })
            foreach (var topic in new[] { null, "Т0", "Т2" })
            {
                var b = Make(3, 3, false); var l = new DnaLayout(Measure); var input = new LookInput(b, new("notes", topic), null, space, CanWrite: true);
                for (int k = 0; k < 90; k++) l.Advance(input, .1f);
                for (int k = 0; k < 700; k++)
                {
                    l.Advance(input, .1f);
                    foreach (var r in l.Rows.Where(r => r.Topic >= 0 && r.Open > .9f && l.Edge(r) > .25f))
                        for (int side = 0; side < 2; side++)
                            foreach (var dx in new[] { -17f, 0, 17 })
                                foreach (var dy in new[] { -10f, 0, 10 })
                                {
                                    var p = l.Rail(r.V, side); float x = p.P.X + dx * p.Scale, y = p.P.Y + dy * p.Scale; var name = b.Sections[r.Section].Topics[r.Topic].Name;
                                    var hit = DnaLayout.HitTest(l.Hits, x, y); var drop = DnaLayout.DropAt(l.Hits, x, y, "notes");
                                    if (hit?.Topic != name || drop?.Topic != name) Assert.Fail($"{space} {topic} {name} сторона {side} ({dx},{dy}) → {hit?.Kind} {hit?.Topic}, бросок {drop?.Kind} {drop?.Topic}");
                                }
                }
            }
    }

    [Fact]
    public void Нажатие_на_табличку_открывает_именно_её()
    {
        // Каждый раздел пуст или нет: у пустых орбиты стоят вплотную.
        int all = Board.Names.Length, checkedPlates = 0;
        for (int full = 0; full < 1 << all; full++)
        {
            var b = new Board([.. Make(4, 3, false).Sections.Select((s, i) => (full >> i & 1) == 1 ? s : s with { Topics = [] })]);
            foreach (var open in b.Sections.Select(s => (string?)s.Id).Append(null))
            {
                var l = new DnaLayout(Measure); var input = new LookInput(b, new(open), null, new(960, 960, 660));
                for (int k = 0; k < 90; k++) l.Advance(input, 1 / 30f);
                foreach (var r in l.Rows.Where(r => r.Section >= 0 && r.Orbit && l.Edge(r) > .25f))
                {
                    var p = l.PlateBox(r);
                    var hit = DnaLayout.HitTest(l.Hits, p.X + p.W / 2, p.Y + p.H / 2);
                    Assert.True(hit?.Section == b.Sections[r.Section].Id && hit.Kind == HitKind.Section, $"{full} {open}: {b.Sections[r.Section].Id} → {hit?.Kind} {hit?.Section}");
                    checkedPlates++;
                }
            }
        }
        Assert.True(checkedPlates > 500);
    }

    [Theory] [InlineData(1500, 320)] [InlineData(320, 1500)] [InlineData(800, 800)]
    public void Настройки_и_список_на_верхней_ступеньке(float left, float right)
    {
        var l = Settle(new(Make(3, 4, false), Navigation.Closed, null, new(left, right, 660), CanWrite: true));
        var input = new LookInput(Make(3, 4, false), Navigation.Closed, null, new(left, right, 660), CanWrite: true); int both = 0; const int Steps = 700;
        for (int k = 0; k < Steps; k++)
        {
            l.Advance(input, .1f); int near = l.Rail(l.First, 0).Z >= l.Rail(l.First, 1).Z ? 0 : 1;
            HitKind Kind(int side) => side == 0 ? HitKind.Gear : HitKind.List;
            Assert.Equal(Kind(near), DnaLayout.HitTest(l.Hits, l.Tool(near).X, l.Tool(near).Y)!.Kind);
            if (DnaLayout.HitTest(l.Hits, l.Tool(1 - near).X, l.Tool(1 - near).Y)!.Kind == Kind(1 - near)) both++;
            Assert.Equal(HitKind.Sun, DnaLayout.HitTest(l.Hits, l.Sun.X, l.Sun.Y)!.Kind);
        }
        Assert.True(both > Steps * .85, $"обе кнопки доступны {both} из {Steps}");
    }

    [Fact]
    public void Спираль_не_скручивается_и_не_прыгает_за_полный_оборот()
    {
        var l = new DnaLayout(Measure); var input = new LookInput(Make(3, 4, false), Navigation.Closed, null, new(960, 960, 660));
        for (int k = 0; k < 90; k++) l.Advance(input, 1 / 30f);
        var before = Enumerable.Range(0, 60).Select(i => l.Rail(l.First + i * .25f, 0).P).ToArray();
        for (int k = 0; k < 1500; k++)
        {
            l.Advance(input, .05f);
            Assert.Equal(.5f, l.Rail(l.First + 1, 0).Angle - l.Rail(l.First, 0).Angle, 3);
            for (int i = 0; i < 60; i++) { var p = l.Rail(l.First + i * .25f, 0).P; Assert.True((p - before[i]).Length() < 4, $"прыжок на {i}"); before[i] = p; }
        }
    }
}
