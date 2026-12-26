using System.Numerics;
using Widget.Core.Layout;
using Widget.Core.Model;
using Widget.Core.State;

namespace Widget.Core.Tests.Layout;

/// Сочетания из contracts/look.md и правила из specs/002-tree-look/contracts/tree-layout.md.
public class TreeLayoutTests
{
    // Bahnschrift 14 в среднем 7,4 на знак. Берём с запасом.
    static float Measure(string s) => s.Length * 7.8f;

    static Board Make(int topics, int perTopic, bool wide) => new([.. Board.Names.Select((n, s) => new Section(n.Id, n.Name,
        [.. Enumerable.Range(0, perTopic == 0 ? 0 : topics).Select(t => new Topic(wide ? $"Очень длинное направление номер {t}" : $"Т{t}", "none", t % 6,
            [.. Enumerable.Range(0, perTopic).Select(i => new Item($"{s}-{t}-{i}", wide ? $"Запись с очень длинным названием, которое никуда не влезает, номер {i}" : $"З{i}", 1, false))]))], null))]);

    static TreeLayout Settle(LookInput input)
    {
        var l = new TreeLayout(Measure);
        for (int i = 0; i < 200 && (l.Advance(input, .1f) || i < 3); i++) { }
        return l;
    }

    static readonly HitKind[] Round = [HitKind.Sun, HitKind.Gear, HitKind.List];

    /// Экран в единицах виджета: масштаб Windows и размер из настроек вместе, как считает Placement.
    public static TheoryData<int, int> Screens()
    {
        var seen = new HashSet<(int, int)>();
        foreach (var (w, h) in new[] { (1280, 720), (1280, 1024), (1920, 1080), (2560, 1440), (3840, 2160) })
            foreach (var z in new[] { 1, 1.25, 1.5, 2, 2.5 })
                foreach (var size in new[] { .6, 1, 1.5 })
                {
                    if (w / z < 1024 || h / z < 576) continue;
                    double scale = z * size, work = h - 48 * z, height = Math.Clamp(work / scale, TreeLayout.MinHeight + 20, TreeLayout.MaxHeight + 20);
                    scale *= Math.Min(1, Math.Min(w / (TreeLayout.FigureWidth * scale), work / (height * scale)));
                    seen.Add(((int)(w / scale), (int)(height - 20)));
                }
        var d = new TheoryData<int, int>(); foreach (var (w, h) in seen) d.Add(w, h);
        return d;
    }

    [Theory, MemberData(nameof(Screens))]
    public void Подписи_не_накладываются_и_всё_на_экране(int w, int h)
    {
        const float half = TreeLayout.FigureWidth / 2;
        foreach (var home in new[] { half, w / 2f, w - half }.Distinct())
            foreach (var topics in new[] { 1, 2, 5, 8, 30 })
                foreach (var per in new[] { 0, 1, 10, 100 })
                    foreach (var wide in new[] { false, true })
                    {
                        var b = Make(topics, per, wide); var states = new List<Navigation> { Navigation.Closed };
                        foreach (var s in new[] { b.Sections[0], b.Sections[4] })
                        {
                            states.Add(new(s.Id));
                            foreach (var t in s.Topics.Where((_, i) => i == 0 || i == s.Topics.Count - 1)) states.Add(new(s.Id, t.Name));
                        }
                        foreach (var nav in states) Check(Settle(new(b, nav, null, new(home, w - home, h), CanWrite: true)), nav, w, home, per, $"{w}×{h} место {home} тем {topics} записей {per} {nav}");
                    }
    }

    static void Check(TreeLayout l, Navigation nav, int w, float home, int per, string where)
    {
        var labels = l.Labels().ToList(); var round = l.Hits.Where(h => Round.Contains(h.Kind)).ToList();
        Assert.Equal(5, l.Plates.Count);
        for (int i = 0; i < labels.Count; i++)
        {
            var box = labels[i].Box; float x = box.X - TreeLayout.HalfWidth + home;
            if (x < -1 || x + box.W > w + 1 || box.Y < 0 || box.Bottom > l.Height || box.X < 0 || box.Right > 2 * TreeLayout.HalfWidth) Assert.Fail($"за экраном: {labels[i]} {where}");
            foreach (var r in round) if (box.Overlaps(r.Box)) Assert.Fail($"{r.Kind} под подписью {labels[i]} {where}");
            for (int j = i + 1; j < labels.Count; j++) if (box.Overlaps(labels[j].Box)) Assert.Fail($"{labels[i]} и {labels[j]} {where}");
        }
        if (nav.Topic is null) return;
        Assert.Contains(l.Topics, t => l.IsOpen(t.Section, t.Topic));
        Assert.True(l.Entries.Count >= Math.Min(per, 10), $"видно записей {l.Entries.Count} {where}");
    }

    [Fact]
    public void Прокруткой_можно_дойти_до_каждой_записи_и_темы()
    {
        var b = Make(30, 100, true);
        foreach (var id in new[] { "plans", "skills" })
        {
            var seen = new HashSet<string>(); var topics = new HashSet<string>();
            var input = new LookInput(b, new(id, b.Sections[0].Topics[3].Name), null, new(960, 960, 640)); var l = Settle(input);
            for (int i = 0; i < 40; i++)
            {
                foreach (var h in l.Hits.Where(h => h.Kind == HitKind.Entry)) seen.Add(h.Entry!);
                l.Scroll(5, true); for (int j = 0; j < 40; j++) l.Advance(input, .03f);
            }
            Assert.Equal(100, seen.Count);
            input = input with { Nav = new(id) }; l = Settle(input); Assert.True(l.MoreDown && !l.MoreUp);
            for (int i = 0; i < 40; i++) { foreach (var t in l.Topics) topics.Add(b.Sections[0].Topics[t.Topic].Name); l.Scroll(1, false); l.Advance(input, .03f); }
            Assert.Equal(30, topics.Count); Assert.True(l.MoreUp && !l.MoreDown);
        }
    }

    [Fact]
    public void Подпись_отвечает_за_себя_и_листва_за_свою_тему()
    {
        foreach (var n in new[] { 1, 2, 3, 5, 8 })
            foreach (var id in new[] { "want", "skills" })
            {
                var b = Make(n, 3, false); var l = Settle(new(b, new(id), null, new(960, 960, 640), CanWrite: true));
                foreach (var p in l.Plates) Assert.Equal(b.Sections[p.Section].Id, Hit(l, p)?.Section);
                foreach (var t in l.Topics) Assert.Equal(b.Sections[0].Topics[t.Topic].Name, Hit(l, t)?.Topic);
                foreach (var h in l.Hits.Where(h => h.Kind == HitKind.Topic && h.Plate is null))
                {
                    // Дальний от ствола край облака: табличек там нет.
                    float x = h.Box.X + h.Box.W / 2 < l.CenterX ? h.Box.X + 6 : h.Box.Right - 6, y = h.Box.Y + h.Box.H / 2;
                    Assert.Equal(h.Topic, l.HitAt(l.Hits, x, y)?.Topic); Assert.Equal(h.Topic, l.DropPlace(l.Hits, x, y, id)?.Topic);
                }
            }
        static Hit? Hit(TreeLayout l, Label a) => l.HitAt(l.Hits, a.Box.X + a.Box.W / 2, a.Box.Y + a.Box.H / 2);
    }

    [Fact]
    public void Бросок_в_тему_росток_чужой_раздел_и_мимо()
    {
        var b = Make(4, 3, false); var l = Settle(new(b, new("want", "Т1"), null, new(960, 960, 640), CanWrite: true));
        Hit? Drop(Box a, float dx = 0, float dy = 0) => l.DropPlace(l.Hits, a.X + a.W / 2 + dx, a.Y + a.H / 2 + dy, "want");
        foreach (var t in l.Topics) Assert.Equal(b.Sections[1].Topics[t.Topic].Name, Drop(t.Box)?.Topic);
        Assert.Equal(HitKind.NewTopic, Drop(l.Plus!.Box)!.Kind); Assert.Equal(HitKind.NewTopic, Drop(l.Plus.Box, 0, -22)!.Kind);
        foreach (var p in l.Plates) Assert.Equal((HitKind.Section, b.Sections[p.Section].Id), (Drop(p.Box)!.Kind, Drop(p.Box)!.Section));
        Assert.Null(Drop(l.Entries[0].Box)); Assert.Null(l.DropPlace(l.Hits, 5, 300, "want")); Assert.Null(l.DropPlace(l.Hits, l.Sun.X, l.Sun.Y, "want"));
        Assert.Null(Settle(new(b, new("skills"), null, new(960, 960, 640), CanWrite: true)).Plus);
        Assert.DoesNotContain(Settle(new(b, new("want"), null, new(960, 960, 640))).Hits, h => h.Kind is HitKind.Sun or HitKind.NewTopic);
    }

    [Fact]
    public void Пустоты_вокруг_дерева_пропускают_нажатия()
    {
        var l = Settle(new(Make(4, 3, false), Navigation.Closed, null, new(960, 960, 640), CanWrite: true));
        bool Free(float x, float y) => l.HitAt(l.Hits, l.CenterX + x * l.S, l.Ground - y * l.S) is null;
        Assert.True(Free(1.6f, 1.7f) && Free(1.5f, .25f) && Free(-1.5f, .25f) && Free(1.4f, -.7f) && Free(-1.4f, -.7f) && Free(1.68f, 1));
        Assert.False(Free(0, .06f)); Assert.False(Free(.6f, 1.2f)); Assert.False(Free(-1, .9f));
    }

    [Fact]
    public void Листья_не_выходят_за_окно_при_любом_повороте()
    {
        var input = new LookInput(Make(4, 3, false), Navigation.Closed, null, new(960, 960, 640)); var l = Settle(input); var turns = new HashSet<int>();
        for (int k = 0; k < 90; k++)
        {
            l.Advance(input, 1.4f); turns.Add((int)MathF.Round(l.Yaw * 2));
            foreach (var leaf in TreeShape.Leaves.Where((_, i) => i % 9 == 0))
            {
                var (p, _) = l.Project(leaf.P);
                Assert.InRange(p.X, l.CenterX - TreeLayout.FigureWidth / 2, l.CenterX + TreeLayout.FigureWidth / 2); Assert.InRange(p.Y, 0, l.Ground);
            }
        }
        foreach (var h in new[] { 560, 690 })
        {
            l = Settle(input = input with { Space = new(960, 960, h) });
            for (int k = 0; k < 90; k++)
            {
                l.Advance(input, 1.4f);
                foreach (var f in TreeShape.Fibres.Where(f => f.Group >= TreeShape.Boughs))
                    Assert.InRange(l.Project(f.B).P.Y + f.WideB * l.S, 0, l.Height);
            }
        }
        Assert.True(turns.Count > 11, "дерево не сделало полный оборот");
    }

    [Fact]
    public void Дерево_вращается_медленно_и_трогается_без_рывка()
    {
        var input = new LookInput(Make(4, 3, false), Navigation.Closed, null, new(960, 960, 690)); var l = Settle(input);
        float Step(LookInput now) { float was = l.Yaw; l.Advance(now, 1 / 30f); return MathF.Abs(MathF.IEEERemainder(l.Yaw - was, 2 * MathF.PI)); }
        Assert.InRange(Step(input) * 30, .045f, .06f);       // оборот примерно за две минуты
        for (int i = 0; i < 300; i++) Step(input with { Nav = new("plans") });
        float last = Step(input), most = 0;
        for (int i = 0; i < 300; i++) { float now = Step(input); most = MathF.Max(most, MathF.Abs(now - last)); last = now; }
        Assert.True(most < .0006f, $"скорость меняется рывком: {most}"); Assert.InRange(last * 30, .045f, .06f);
    }

    [Fact]
    public void Открытый_раздел_ставит_ветку_со_стороны_таблички_и_успокаивает_дерево()
    {
        for (int start = 0; start < 12; start++)
        {
            var b = Make(8, 3, false); var closed = new LookInput(b, Navigation.Closed, null, new(960, 960, 640)); var l = Settle(closed);
            for (int k = 0; k < start * 35; k++) l.Advance(closed, .1f);
            foreach (var id in new[] { "plans", "skills" })
            {
                var open = closed with { Nav = new(id) }; int n = 0; while (l.Advance(open, 1 / 30f)) Assert.True(++n < 150);
                float size = l.S;
                foreach (var t in l.Topics)
                {
                    var slot = l.Slots[t.Topic]; var (p, _) = l.Project(TreeShape.Anchors[slot.Group]);
                    Assert.True((p.X - l.CenterX) * slot.Side > .25f * l.S, $"{id} ветка {slot} стоит в {p.X - l.CenterX}");
                }
                for (int k = 0; k < 60; k++) l.Advance(open with { Nav = new(id, "Т1") }, 1 / 30f);
                Assert.Equal(size, l.S);
            }
        }
    }

    [Fact]
    public void Записи_открываются_со_стороны_своей_ветки()
    {
        foreach (var n in new[] { 1, 3, 4, 7, 8, 30 })
            foreach (var id in new[] { "plans", "skills" })
                foreach (var home in new[] { 360, 960, 1560 })
                {
                    var b = Make(n, 4, false);
                    for (int t = 0; t < n; t++)
                    {
                        var l = Settle(new(b, new(id, $"Т{t}"), null, new(home, 1920 - home, 690))); var slot = l.Slots[t]; var tag = l.Topics.First(x => x.Topic == t).Box;
                        Assert.Equal(slot.Side, l.Side); Assert.Equal(slot.Side, MathF.Sign(tag.X + tag.W / 2 - l.CenterX));
                        Assert.All(l.Entries, e => Assert.Equal(slot.Side, MathF.Sign(e.Box.X + e.Box.W / 2 - l.CenterX)));
                        Assert.Equal((l.CenterX, true), (l.Sun.X, l.Sun.Y - TreeLayout.SunRadius > 0));
                    }
                }
    }

    [Fact]
    public void Линии_дерева_без_острых_углов()
    {
        var f = TreeShape.Fibres; int joints = 0; double worst = 0; var where = "";
        for (int i = 1; i < f.Count; i++)
        {
            if (f[i].A != f[i - 1].B || f[i].A == f[i].B || f[i - 1].A == f[i - 1].B || f[i].Tone < 0) continue;
            joints++; var was = worst; worst = Math.Max(worst, Math.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(f[i].B - f[i].A), Vector3.Normalize(f[i - 1].B - f[i - 1].A)), -1, 1)) * 180 / Math.PI);
            Assert.Equal(f[i - 1].AlongB, f[i].AlongA); if (worst > was) where = $"{f[i].A} группа {f[i].Group}";
        }
        Assert.True(joints > 3000 && worst < 32, $"стыков {joints}, самый крутой поворот {worst:F0}° у {where}");
    }

    [Fact]
    public void Ошибка_и_пустой_раздел_подписаны()
    {
        var b = new Board([new("plans", "Планы", [], "Идеи.md: не найден"), new("want", "Хочу", [], null), new("notes", "Заметки", [], null), new("inbox", "Входящие", [], null), new("skills", "Скиллы", [], null)]);
        Assert.StartsWith("Идеи.md", Settle(new(b, new("plans"), null, new(800, 800, 640))).Message!.Text);
        foreach (var id in new[] { "want", "skills" }) Assert.Equal("Пока пусто", Settle(new(b, new(id), null, new(800, 800, 640))).Message!.Text);
    }
}
