using Widget.Core.Layout;
using Widget.Core.State;

namespace Widget.Core.Tests.State;

public sealed class SettingsTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("widget-test-").FullName;
    string At => Path.Combine(_dir, "settings.json");
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Каждая_настройка_переживает_перезапуск()
    {
        JsonStore.Save(At, new Settings { Plans = "п", Skin = SkinKind.Dodecahedron, Star = StarKind.BlackHole, Size = 115, Keys = "Ctrl+Alt+Q", Calm = true, SlowDown = false, Asleep = true, Skills = [new("Дом", "с")] });
        var s = JsonStore.Load<Settings>(At);
        Assert.Equal(("п", SkinKind.Dodecahedron, StarKind.BlackHole, 115, "Ctrl+Alt+Q", true, false, true, "Дом"), (s.Plans, s.Skin, s.Star, s.Size, s.Keys, s.Calm, s.SlowDown, s.Asleep, s.Skills[0].Name));
    }

    [Fact]
    public void Старый_файл_без_новых_настроек_открывается_с_обычными()
    {
        File.WriteAllText(At, """{"Plans":"п","Star":"BlackHole"}""");
        var s = JsonStore.Load<Settings>(At);
        Assert.Equal(("п", StarKind.BlackHole, SkinKind.Crystal, 100, true, false), (s.Plans, s.Star, s.Skin, s.Size, s.SlowDown, s.Asleep));
    }

    [Fact]
    public void Убранный_вид_не_теряет_остальные_настройки()
    {
        File.WriteAllText(At, """{"Plans":"п","Skin":"Brass","Keys":"Ctrl+Alt+Q"}""");
        var s = JsonStore.Load<Settings>(At);
        Assert.Equal(("п", SkinKind.Crystal, "Ctrl+Alt+Q"), (s.Plans, s.Skin, s.Keys));
        Assert.Empty(Directory.GetFiles(_dir, "*.bad-*"));
    }

    [Theory]
    [InlineData("{ это не настройки")]
    [InlineData("""{"Star":"Такой нет"}""")]
    public void Повреждённый_файл_откладывается_а_не_теряется(string text)
    {
        File.WriteAllText(At, text);
        Assert.Equal(100, JsonStore.Load<Settings>(At).Size);
        Assert.Equal(text, File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "settings.json.bad-*"))));
    }

    [Theory] [InlineData(5, 60)] [InlineData(900, 150)] [InlineData(85, 85)]
    public void Размер_не_выходит_за_разумное(int asked, int got) => Assert.Equal(got, new Settings { Size = asked }.Size);

    [Theory]
    [InlineData("Ctrl+Alt+Пробел")] [InlineData("Ctrl+Shift+Пробел")] [InlineData("Ctrl+Alt+Shift+7")] [InlineData("Alt+F3")] [InlineData("Ctrl+F11")]
    public void Сочетание_читается_и_пишется_одинаково(string text) => Assert.Equal(text, KeyCombo.Parse(text)!.ToString());

    [Theory]
    [InlineData("")] [InlineData(null)] [InlineData("Ctrl+C")] [InlineData("Shift+A")] [InlineData("Ctrl+Alt")] [InlineData("Ctrl+Alt+F12")] [InlineData("Ctrl+Alt+A+B")] [InlineData("ерунда")]
    public void Опасное_или_непонятное_сочетание_не_берём(string? text) => Assert.Null(KeyCombo.Parse(text));

    [Fact]
    public void Обычные_сочетания_годятся() => Assert.All(KeyCombo.Usual, k => Assert.Equal(k, KeyCombo.Parse(k.ToString())));
}
