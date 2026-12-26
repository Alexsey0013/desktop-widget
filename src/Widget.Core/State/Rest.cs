namespace Widget.Core.State;

/// Покой: виджет видно, но его давно не трогают. Тогда он рисуется реже (решение от 2026-12-26).
/// <param name="after">Через сколько секунд без мыши и перемен наступает покой.</param>
public sealed class Rest(double after)
{
    public const double Usual = 60, Frames = 10;
    double _touched;

    /// Мышь над фигурой, нажатие, новая запись. Можно звать из любого потока.
    public void Touch(double now) => Volatile.Write(ref _touched, now);
    public bool Now(double now) => now - Volatile.Read(ref _touched) >= after;
}
