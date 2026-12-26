namespace Widget.Core.State;

/// Сочетание клавиш для всей Windows. Mod и Key – как их понимает RegisterHotKey.
public sealed record KeyCombo(uint Mod, uint Key)
{
    const uint Alt = 1, Ctrl = 2, Shift = 4;
    /// Что пробуем, пока человек не выбрал своё: первое бывает занято другой программой.
    public static readonly IReadOnlyList<KeyCombo> Usual = [new(Ctrl | Alt, 0x20), new(Ctrl | Shift, 0x20), new(Ctrl | Alt, 'Z')];

    public static string? NameOf(uint key) => key switch
    {
        0x20 => "Пробел",
        (>= 'A' and <= 'Z') or (>= '0' and <= '9') => ((char)key).ToString(),
        >= 0x70 and <= 0x7A => "F" + (key - 0x6F),      // F12 Windows держит для себя
        _ => null,
    };

    /// Почему такое сочетание не годится. null – годится.
    public string? Problem
    {
        get
        {
            if (NameOf(Key) is null) return "Нужна буква, цифра, пробел или F1–F11";
            if ((Mod & (Alt | Ctrl)) == 0) return "Добавь Ctrl или Alt";
            // Ctrl+C и похожие перестали бы работать во всех программах.
            return Key < 0x70 && (Mod is Alt or Ctrl) ? "Нужны две клавиши из Ctrl, Alt и Shift, иначе сломаются обычные Ctrl+C и другие" : null;
        }
    }

    public override string ToString() => string.Concat((Mod & Ctrl) != 0 ? "Ctrl+" : "", (Mod & Alt) != 0 ? "Alt+" : "", (Mod & Shift) != 0 ? "Shift+" : "", NameOf(Key) ?? "?");

    public static KeyCombo? Parse(string? text)
    {
        uint mod = 0, key = 0;
        foreach (var p in (text ?? "").Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            switch (p.ToLowerInvariant())
            {
                case "ctrl": mod |= Ctrl; break;
                case "alt": mod |= Alt; break;
                case "shift": mod |= Shift; break;
                default:
                    if (key != 0) return null;
                    key = Enumerable.Range(0x20, 0x60).Select(k => (uint)k).FirstOrDefault(k => string.Equals(NameOf(k), p, StringComparison.OrdinalIgnoreCase));
                    break;
            }
        var c = new KeyCombo(mod, key); return c.Problem is null ? c : null;
    }
}
