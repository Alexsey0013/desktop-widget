using Widget.Core.State;

namespace Widget.Core.Tests.State;

public class RestTests
{
    [Fact] public void Первую_минуту_покоя_нет() => Assert.False(new Rest(60).Now(59.9));

    [Fact] public void Через_минуту_наступает_покой() => Assert.True(new Rest(60).Now(60));

    [Fact]
    public void Мышь_прерывает_покой_и_отсчёт_начинается_заново()
    {
        var r = new Rest(60);
        Assert.True(r.Now(100));
        r.Touch(100);
        Assert.False(r.Now(159));
        Assert.True(r.Now(160));
    }

    [Fact] public void Для_замеров_покой_можно_отключить() => Assert.False(new Rest(double.PositiveInfinity).Now(1e9));
}
