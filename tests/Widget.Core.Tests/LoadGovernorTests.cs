using Widget.Core.State;

namespace Widget.Core.Tests;

/// Правила замедления: research.md, раздел 5.
public class LoadGovernorTests
{
    static Pace Feed(LoadGovernor g, double load, double seconds)
    {
        for (double t = 0; t < seconds; t += 1) g.Report(load, TimeSpan.FromSeconds(1));
        return g.Pace;
    }

    [Fact] public void Спокойный_компьютер_полная_скорость() => Assert.Equal(Pace.Full, Feed(new(), 30, 60));

    [Fact] public void Короткий_всплеск_не_замедляет() => Assert.Equal(Pace.Full, Feed(new(), 95, 4));

    [Fact] public void Выше_70_дольше_5_секунд_замедляет() => Assert.Equal(Pace.Slow, Feed(new(), 80, 6));

    [Fact] public void Выше_90_дольше_5_секунд_останавливает() => Assert.Equal(Pace.Still, Feed(new(), 97, 6));

    [Fact]
    public void Возвращается_только_после_10_спокойных_секунд()
    {
        var g = new LoadGovernor();
        Feed(g, 97, 10);
        Assert.Equal(Pace.Still, Feed(g, 40, 9));
        Assert.Equal(Pace.Full, Feed(g, 40, 2));
    }

    [Fact]
    public void Между_60_и_70_ничего_не_меняется()
    {
        var g = new LoadGovernor();
        Feed(g, 80, 6);
        Assert.Equal(Pace.Slow, Feed(g, 65, 120));
    }

    [Fact]
    public void Из_остановки_в_замедление_если_нагрузка_спала_не_до_конца()
    {
        var g = new LoadGovernor();
        Feed(g, 97, 10);
        Assert.Equal(Pace.Slow, Feed(g, 80, 11));
    }

    [Fact]
    public void Выключенное_правило_не_замедляет()
    {
        var g = new LoadGovernor { Enabled = false };
        Assert.Equal(Pace.Full, Feed(g, 100, 60));
    }

    /// Настоящий замер при сборке ролика: нагрузка скачет, но в среднем высокая.
    [Fact]
    public void Slows_down_when_load_is_high_on_average()
    {
        var g = new LoadGovernor();
        foreach (var load in new double[] { 16, 83, 57, 94, 95, 76, 65, 78, 76, 89 }) g.Report(load, TimeSpan.FromSeconds(1));
        Assert.Equal(Pace.Slow, g.Pace);
    }
}
