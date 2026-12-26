using Widget.Core.Layout;
using Widget.Core.Model;
using Widget.Core.State;

namespace Widget.Core.Tests.Layout;

/// Те же сочетания, что у ДНК, и то, что есть только у сферы: медальоны, кольца под мышью, просветы между ними.
public class SphereLayoutTests
{
    static float Measure(string s) => s.Length * 7.8f;

    static Board Make(int topics, int perTopic, bool wide) => new([.. Board.Names.Select((n, s) => new Section(n.Id, n.Name,
        [.. Enumerable.Range(0, perTopic == 0 ? 0 : topics).Select(t => new Topic(wide ? $"Очень длинное направление номер {t}" : $"Т{t}", "none", t % 6,
            [.. Enumerable.Range(0, perTopic).Select(i => new Item($"{s}-{t}-{i}", wide ? $"Запись с очень длинным названием, которое никуда не влезает, номер {i}" : $"З{i}", 1, false))]))], null))]);

    static SphereLayout Settle(LookInput input, SphereLayout? l = null)
    {
        l ??= new SphereLayout(Measure);
        for (int i = 0; i < 200 && (l.Advance(input, .1f) || i < 3); i++) { }
        return l;
    }

    static (float X, float Y) Mid(Hit h) => (h.Box.X + h.Box.W / 2, h.Box.Y + h.Box.H / 2);
    static bool Near(Box b, System.Numerics.Vector2 p, float r)
    {
        float dx = p.X - Math.Clamp(p.X, b.X, b.Right), dy = p.Y - Math.Clamp(p.Y, b.Y, b.Bottom); return dx * dx + dy * dy < r * r;
    }

    [Theory, MemberData(nameof(DnaLayoutTests.Screens), MemberType = typeof(DnaLayoutTests))]
    public void Подписи_не_накладываются_и_всё_на_экране(int w, int h, int scale)
    {
        Assert.True(scale > 0); float edge = SphereLayout.FigureWidth / 2;
        var cases = from home in new[] { edge, w / 2f, w - edge } from topics in new[] { 1, 5, 30 } from per in new[] { 0, 1, 10, 100 } from wide in new[] { false, true } select (home, topics, per, wide);
        Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = 4 }, c =>
        {
            var (home, topics, per, wide) = c;
            var b = Make(topics, per, wide); var space = new Space(home, w - home, h);
            foreach (var s in new[] { b.Sections[0], b.Sections[3] })
                foreach (var nav in (Navigation[])[new(s.Id), .. s.Topics.Where((_, i) => i == 0 || i == s.Topics.Count - 1).Select(t => new Navigation(s.Id, t.Name))])
                {
                    var l = Settle(new(b, nav, null, space, CanWrite: true)); var labels = l.Labels().ToList();
                    string where = $"{w}×{h} место {home} тем {topics} записей {per} {nav}";
                    for (int i = 0; i < labels.Count; i++)
                    {
                        var box = labels[i].Box; float x = box.X - SphereLayout.HalfWidth + home;
                        if (x < -1 || x + box.W > w + 1 || box.Y < 0 || box.Bottom > l.Height) Assert.Fail($"за экраном: {labels[i]} {where}");
                        if (Near(box, l.Sun, SphereLayout.SunRadius) || Near(box, l.Tool(-1), SphereLayout.ToolRadius) || Near(box, l.Tool(1), SphereLayout.ToolRadius)) Assert.Fail($"на кнопке: {labels[i]} {where}");
                        if (l.Medals.Any(m => Near(box, m.P, SphereLayout.MedalRadius))) Assert.Fail($"на медальоне: {labels[i]} {where}");
                        for (int j = i + 1; j < labels.Count; j++) if (box.Overlaps(labels[j].Box)) Assert.Fail($"{labels[i]} и {labels[j]} {where}");
                    }
                    foreach (var g in l.Gems.Where(g => !g.Open)) if (l.Medals.Any(m => (m.P - g.P).Length() < SphereLayout.MedalRadius + g.Half * .5f)) Assert.Fail($"кристалл на медальоне: {g} {where}");
                    if (l.Title is { } title) foreach (var g in l.Gems.Where(g => !g.Open)) if (Near(title.Box, g.P, g.Half * .5f)) Assert.Fail($"кристалл под названием темы: {g} {where}");
                    Assert.True(l.Topics.Count >= Math.Min(per == 0 ? 0 : topics - (nav.Topic is null ? 0 : 1), nav.Topic is null ? 16 : 7), $"видно тем {l.Topics.Count} {where}");
                    if (nav.Topic is null) continue;
                    Assert.Contains(l.Hits, x => x.Kind == HitKind.Topic && x.Topic == nav.Topic);
                    Assert.True(l.Entries.Count >= Math.Min(per, 10), $"видно записей {l.Entries.Count} {where}");
                }
        });
    }

    [Fact]
    public void Прокруткой_можно_дойти_до_каждой_записи_и_каждой_темы()
    {
        var b = Make(30, 100, true); HashSet<string> seen = [], topics = [], beside = [];
        void Walk(Navigation nav, bool entries, Action<SphereLayout> look)
        {
            var input = new LookInput(b, nav, null, new(960, 960, 520), CanWrite: true); var l = Settle(input);
            for (int i = 0; i < 40; i++) { look(l); l.Scroll(entries ? 5 : 1, entries); for (int j = 0; j < 40; j++) l.Advance(input, .03f); }
        }
        var open = b.Sections[0].Topics[3].Name;
        Walk(new("plans", open), true, l => { foreach (var h in l.Hits.Where(h => h.Kind == HitKind.Entry && !h.Round)) seen.Add(h.Entry!); });
        Walk(new("plans"), false, l => { foreach (var h in l.Hits.Where(h => h.Kind == HitKind.Topic)) topics.Add(h.Topic!); });
        Walk(new("plans", open), false, l => { foreach (var h in l.Hits.Where(h => h.Kind == HitKind.Topic)) beside.Add(h.Topic!); });
        Assert.Equal((100, 30, 30), (seen.Count, topics.Count, beside.Count));
    }

    [Fact]
    public void Ошибка_и_пустой_раздел_подписаны()
    {
        var b = new Board([new("plans", "Планы", [], "Идеи.md: не найден"), new("want", "Хочу", [], null)]);
        Assert.StartsWith("Идеи.md", Settle(new(b, new("plans"), null, new(800, 800, 660))).Message!.Text);
        Assert.Equal("Пока пусто", Settle(new(b, new("want"), null, new(800, 800, 660))).Message!.Text);
        Assert.Contains("не найден", Settle(new(b, Navigation.Closed, new(HitKind.Section, default, "plans"), new(800, 800, 660))).Tip!.Text);
    }

    [Fact]
    public void Движение_успокаивается()
    {
        var l = new SphereLayout(Measure); var i = new LookInput(Make(5, 10, false), new("plans", "Т1"), null, new(280, 1640, 660)); int n = 0;
        while (l.Advance(i, 1 / 30f)) Assert.True(++n < 120);
        i = i with { Nav = Navigation.Closed }; n = 0; while (l.Advance(i, 1 / 30f)) Assert.True(++n < 120);
        Assert.Empty(l.Gems); Assert.Empty(l.Shards);
    }

    [Fact]
    public void Закрытая_сфера_медальоны_не_сталкиваются_при_любом_порядке_колец()
    {
        // Все перестановки чисел записей: от них зависит, какое кольцо больше.
        foreach (var order in Permute([1, 4, 9, 16, 30]))
            foreach (var height in new[] { 520f, 690 })
            {
                var b = new Board([.. Board.Names.Select((n, s) => new Section(n.Id, n.Name, [new("Т", "none", 0, [.. Enumerable.Range(0, order[s]).Select(i => new Item($"{s}-{i}", "З", 1, false))])], null))]);
                var l = Settle(new(b, Navigation.Closed, null, new(900, 900, height), CanWrite: true));
                for (int i = 0; i < 5; i++)
                {
                    Assert.True((l.Medals[i].P - l.Tool(-1)).Length() > 36 && (l.Medals[i].P - l.Tool(1)).Length() > 36 && (l.Medals[i].P - l.Sun).Length() > 45);
                    for (int j = 0; j < i; j++) Assert.True((l.Medals[i].P - l.Medals[j].P).Length() > 60);
                    // Медальон важнее чужого кольца, которое проходит под ним.
                    Assert.Equal(b.Sections[i].Id, ((ILook)l).HitAt(l.Hits, l.Medals[i].P.X, l.Medals[i].P.Y)!.Section);
                }
            }
    }

    static IEnumerable<int[]> Permute(int[] a) => a.Length == 1 ? [a] : a.SelectMany((x, i) => Permute([.. a[..i], .. a[(i + 1)..]]).Select(r => (int[])[x, .. r]));

    [Fact]
    public void Закрытая_сфера_пропускает_щелчки_между_кольцами_и_стоит_под_мышью_на_месте()
    {
        var input = new LookInput(Make(3, 4, false), Navigation.Closed, null, new(900, 900, 690), CanWrite: true); var l = Settle(input); ILook look = l;
        var c = l.Center; float u = l.Unit; int free = 0, all = 0; var ids = new HashSet<string>();
        for (float x = -u; x <= u; x += 6) for (float y = -u; y <= u; y += 6)
            if (x * x + y * y < u * u) { all++; var h = look.HitAt(l.Hits, c.X + x, c.Y + y); if (h is null) free++; else if (h.Section != null) ids.Add(h.Section); }
        Assert.True(free > all * .15, $"свободно {free} из {all}"); Assert.Equal(5, ids.Count);
        foreach (var x in new[] { -1.1f, 1.1f }) Assert.Null(look.HitAt(l.Hits, c.X + x * u, c.Y - .8f * u));
        // Форма окна не меняется, пока сфера покачивается: иначе её пересобирали бы каждый кадр.
        var before = l.Hits.Select(h => h.Box).ToList(); for (int i = 0; i < 300; i++) l.Advance(input, 1 / 30f);
        Assert.Equal(before, l.Hits.Select(h => h.Box));
    }

    [Theory] [InlineData(520)] [InlineData(690)]
    public void Кольцо_нажимается_по_всей_ленте_с_бортами_и_кромками(float height)
    {
        // Разделы разной величины: лента бывает и узкой, и широкой.
        var b = new Board([.. Board.Names.Select((n, s) => new Section(n.Id, n.Name, [new("Т", "none", 0, [.. Enumerable.Range(0, 1 + s * s * 2).Select(i => new Item($"{s}-{i}", "З", 1, false))])], null))]);
        var l = Settle(new(b, Navigation.Closed, null, new(900, 900, height), CanWrite: true)); ILook look = l; int own = 0, all = 0;
        var points = (from r in l.Rings from j in Enumerable.Range(0, 360) from across in new[] { -1f, -.6f, -.3f, 0, .3f, .6f, 1 } from deep in new[] { 0, -.057f }
                      let at = SphereLayout.On(new(r.TiltX, r.TiltY), r.Radius + deep, j * MathF.PI / 180, l.Unit, across * r.Half) select (r.Section, P: at.P + l.Center, at.Z)).ToList();
        // Что ближе всего к смотрящему в каждой клеточке 4×4: это кольцо и видно.
        (int, int) Cell(System.Numerics.Vector2 p) => ((int)(p.X / 4), (int)(p.Y / 4));
        var front = points.GroupBy(p => Cell(p.P)).ToDictionary(g => g.Key, g => g.MaxBy(p => p.Z));
        foreach (var p in points)
        {
            var h = look.HitAt(l.Hits, p.P.X, p.P.Y); Assert.True(h is not null, $"{b.Sections[p.Section].Id} не нажимается в {p.P}");
            if (h!.Kind != HitKind.Section || l.Medals.Any(m => (m.P - p.P).Length() < 20) || front[Cell(p.P)].Section != p.Section) continue;
            all++; if (h.Section == b.Sections[p.Section].Id) own++;
        }
        Assert.True(own > all * .85, $"своё кольцо {own} из {all}");
    }

    [Fact]
    public void Запись_падает_в_ту_тему_над_которой_её_отпустили()
    {
        var b = Make(5, 3, false);
        foreach (var nav in new Navigation[] { new("want"), new("want", "Т1") })
        {
            var l = Settle(new(b, nav, null, new(280, 1640, 700), CanWrite: true)); ILook look = l;
            foreach (var t in l.Topics)
            {
                var g = l.Gems.First(g => g.Topic == t.Topic);
                foreach (var (x, y) in new[] { (t.Box.X + 5, t.Box.Y + 13), (t.Box.Right - 5, t.Box.Y + 2), (g.P.X, g.P.Y) })
                    Assert.Equal((HitKind.Topic, b.Sections[1].Topics[t.Topic].Name), (look.DropPlace(l.Hits, x, y, "want")!.Kind, look.DropPlace(l.Hits, x, y, "want")!.Topic));
            }
            Assert.Equal(HitKind.NewTopic, look.DropPlace(l.Hits, l.Plus!.Box.X + 5, l.Plus.Box.Y + 5, "want")!.Kind);
            Assert.Equal((HitKind.Section, "plans"), (look.DropPlace(l.Hits, l.Medals[0].P.X, l.Medals[0].P.Y, "want")!.Kind, look.DropPlace(l.Hits, l.Medals[0].P.X, l.Medals[0].P.Y, "want")!.Section));
            Assert.Null(look.DropPlace(l.Hits, 5, 300, "want"));
            if (nav.Topic != null) { var e = l.Entries[0].Box; Assert.Null(look.DropPlace(l.Hits, e.X + e.W / 2, e.Y + 5, "want")); }
        }
        Assert.Null(Settle(new(b, new("skills"), null, new(800, 800, 700), CanWrite: true)).Plus);
    }

    [Fact]
    public void На_запись_можно_нажать_по_осколку_и_при_открытой_карточке()
    {
        var b = Make(4, 40, false); var nav = new Navigation("inbox", "Т2");
        foreach (var n in new[] { nav, nav with { Entry = "3-2-1" } })
        {
            var l = Settle(new(b, n, null, new(900, 900, 520), CanWrite: true)); ILook look = l;
            Assert.True(l.Shards.Count >= 10); Assert.Equal(n.Entry is null, l.Entries.Count > 0);
            foreach (var s in l.Shards) Assert.Equal($"3-2-{s.Item}", look.HitAt(l.Hits, s.P.X, s.P.Y)!.Entry);
            // Пустое место внутри – шаг назад, солнце и кнопки работают всегда.
            Assert.Equal(HitKind.Body, look.HitAt(l.Hits, l.CenterX, l.Center.Y + .58f * l.Unit)!.Kind);
            Assert.Equal((HitKind.Sun, HitKind.Gear, HitKind.List), (look.HitAt(l.Hits, l.Sun.X, l.Sun.Y)!.Kind, look.HitAt(l.Hits, l.Tool(-1).X, l.Tool(-1).Y)!.Kind, look.HitAt(l.Hits, l.Tool(1).X, l.Tool(1).Y)!.Kind));
        }
    }
}
