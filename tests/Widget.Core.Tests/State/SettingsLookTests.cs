using Widget.Core.Layout;
using Widget.Core.State;

namespace Widget.Core.Tests.State;

public sealed class SettingsLookTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("widget-look-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void У_каждого_облика_своя_расцветка_и_она_переживает_перезапуск()
    {
        var file = Path.Combine(_dir, "settings.json"); var s = new Settings { Skin = SkinKind.Gears };
        Assert.Null(s.SkinOf(LookKind.Tree)); s.SetSkin(LookKind.Tree, SkinKind.Organism); s.Look = LookKind.Tree; JsonStore.Save(file, s);
        var again = JsonStore.Load<Settings>(file);
        Assert.Equal((LookKind.Tree, SkinKind.Gears, (SkinKind?)SkinKind.Organism), (again.Look, again.SkinOf(LookKind.Dna)!.Value, again.SkinOf(LookKind.Tree)));
    }

    [Fact]
    public void Прежние_настройки_без_облика_открываются_как_ДНК()
    {
        var file = Path.Combine(_dir, "settings.json"); File.WriteAllText(file, """{ "Skin": "Gears", "Size": 115 }""");
        var s = JsonStore.Load<Settings>(file); Assert.Equal((LookKind.Dna, SkinKind.Gears, 115), (s.Look, s.Skin, s.Size)); Assert.Empty(s.Skins);
    }

    [Fact]
    public void Облик_сам_отвечает_за_нажатия_и_размер()
    {
        ILook l = new DnaLayout(t => t.Length * 8); for (int i = 0; i < 40; i++) l.Advance(new(Widget.Core.Model.Board.Empty, Navigation.Closed, null, new(960, 960, 660)), .05f);
        Assert.Equal(DnaLayout.FigureWidth, l.Size.FigureWidth); Assert.Equal(HitKind.Wake, l.WakePlace.Kind); Assert.InRange(l.WakePlace.Box.Right, 1, l.Size.FigureWidth);
        foreach (var h in l.Hits) { float x = h.Box.X + h.Box.W / 2, y = h.Box.Y + h.Box.H / 2; Assert.Equal(DnaLayout.HitTest(l.Hits, x, y), l.HitAt(l.Hits, x, y)); Assert.Equal(DnaLayout.DropAt(l.Hits, x, y, "want"), l.DropPlace(l.Hits, x, y, "want")); }
    }

    [Fact]
    public void Круглое_место_не_ловит_нажатия_в_углах()
    {
        var h = new Hit(HitKind.Wake, new(10, 20, 100, 60)); Assert.True(h.Covers(12, 22)); h = h with { Round = true };
        Assert.False(h.Covers(12, 22)); Assert.True(h.Covers(60, 50)); Assert.True(h.Covers(11, 50)); Assert.False(h.Covers(60, 81));
    }
}
