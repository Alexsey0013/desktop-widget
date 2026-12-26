using Widget.Core.Model;
using Widget.Core.State;

namespace Widget.Core.Tests.State;

public class NavigationTests
{
    static Topic Tp(string n, params string[] ids) => new(n, "none", 0, [.. ids.Select(i => new Item(i, i, 1, false))]);
    static readonly Board B = new([
        new("plans", "Планы", [Tp("А", "1", "2"), Tp("Б", "3")], null), new("want", "Хочу", [Tp("В", "4")], null), new("inbox", "Входящие", [], null)]);

    [Fact]
    public void Открыто_только_одно_на_каждом_шаге()
    {
        var n = Navigation.Closed.ToSection(B, "plans"); Assert.Equal(new("plans"), n);
        n = n.ToTopic("plans", "А"); Assert.Equal(new("plans", "А"), n);
        n = n.ToEntry("1"); Assert.Equal(new("plans", "А", "1"), n);
        n = n.ToTopic("plans", "Б"); Assert.Equal(new("plans", "Б"), n);
        Assert.Equal("want", n.ToSection(B, "want").Section);
    }

    [Fact] public void Повторное_нажатие_закрывает_раздел() => Assert.Equal(Navigation.Closed, new Navigation("plans", "А").ToSection(B, "plans"));
    [Fact] public void Повторное_нажатие_закрывает_направление() => Assert.Equal(new("plans"), new Navigation("plans", "А").ToTopic("plans", "А"));

    [Fact]
    public void Единственное_направление_раскрывается_сразу_и_закрывается_одним_шагом()
    {
        var n = Navigation.Closed.ToSection(B, "want"); Assert.Equal(new("want", "В"), n);
        Assert.Equal(Navigation.Closed, n.Back(B));
    }

    [Fact]
    public void Назад_по_одному_шагу()
    {
        var n = new Navigation("plans", "А", "1");
        Assert.Equal(new("plans", "А"), n = n.Back(B)); Assert.Equal(new("plans"), n = n.Back(B));
        Assert.Equal(Navigation.Closed, n = n.Back(B)); Assert.Equal(Navigation.Closed, n.Back(B));
    }

    [Fact]
    public void Запись_исчезла_из_файла_остаётся_ближайший_открытый_шаг()
    {
        Assert.Equal(new("plans", "А"), new Navigation("plans", "А", "нет").Fit(B));
        Assert.Equal(new("plans"), new Navigation("plans", "Нет", "нет").Fit(B));
    }

    [Fact]
    public void Запись_сменила_тему_карточка_не_закрывается() =>
        Assert.Equal(new("plans", "Б", "3"), new Navigation("plans", "А", "3").Fit(B));
}
