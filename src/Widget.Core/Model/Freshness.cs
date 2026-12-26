namespace Widget.Core.Model;

/// Яркость по возрасту: сегодня 1, через полгода и дальше 0,3.
public static class Freshness
{
    public const double Skill = .8;
    public static double Glow(DateOnly day, DateOnly today)
    {
        double days = Math.Clamp(today.DayNumber - day.DayNumber, 0, 180);
        return 1 - .7 * Math.Log2(1 + days / 6) / Math.Log2(31);
    }
}
