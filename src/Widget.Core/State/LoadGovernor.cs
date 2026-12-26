namespace Widget.Core.State;

public enum Pace { Full, Slow, Still }

/// Замедляет анимацию, когда компьютер занят делом.
public sealed class LoadGovernor
{
    static readonly TimeSpan Rise = TimeSpan.FromSeconds(5), Window = TimeSpan.FromSeconds(8), Calm = TimeSpan.FromSeconds(10);
    readonly Queue<(double Load, TimeSpan Time)> _recent = [];
    TimeSpan _span, _below90, _below60;
    Pace _pace = Pace.Full;

    public bool Enabled { get; set; } = true;
    public Pace Pace => Enabled ? _pace : Pace.Full;

    /// <param name="load">Загрузка в процентах без самого виджета: большее из процессора и видеокарты.</param>
    public void Report(double load, TimeSpan elapsed)
    {
        // Замедляемся по среднему за 8 секунд: при сборке ролика нагрузка скачет, и подряд она высокой не бывает.
        _recent.Enqueue((load, elapsed));
        _span += elapsed;
        while (_span - _recent.Peek().Time >= Window) _span -= _recent.Dequeue().Time;
        var average = _span > Rise ? _recent.Sum(r => r.Load * r.Time.TotalSeconds) / _span.TotalSeconds : 0;

        _below90 = load <= 90 ? _below90 + elapsed : TimeSpan.Zero;
        _below60 = load < 60 ? _below60 + elapsed : TimeSpan.Zero;

        if (average > 90) _pace = Pace.Still;
        else if (average > 70 && _pace == Pace.Full) _pace = Pace.Slow;
        else if (_below60 > Calm) _pace = Pace.Full;
        else if (_pace == Pace.Still && load >= 60 && _below90 > Calm) _pace = Pace.Slow;
    }
}
