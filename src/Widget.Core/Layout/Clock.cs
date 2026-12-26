namespace Widget.Core.Layout;

/// Время анимации. Идёт по кругу: у растущего без конца числа кончается точность, и через две недели работы фигура замирала.
public static class Clock
{
    /// Все повороты и покачивания обликов укладываются в круг целое число раз, поэтому стык не виден.
    public const float Round = 2000 * MathF.PI;
    public static float Next(float time, float seconds) => (time + seconds) % Round;
}
