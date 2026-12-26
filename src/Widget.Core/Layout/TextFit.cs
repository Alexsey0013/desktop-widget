namespace Widget.Core.Layout;

/// Ширина строк и сокращение длинных с многоточием. Общее для всех обликов.
public sealed class TextFit(Func<string, float> measure)
{
    const int Longest = 600;
    readonly Dictionary<(string, int), string> _cuts = [];
    readonly Dictionary<string, float> _widths = [];

    /// Ширина строки. Запоминается: тексты меняются редко, а кадров много.
    public float Wide(string text)
    {
        if (_widths.Count > 2000) _widths.Clear();
        return _widths.TryGetValue(text, out var w) ? w : _widths[text] = measure(text);
    }

    public string Cut(string text, float max)
    {
        // Измерять мегабайтную строку долго, а видно от неё всё равно начало.
        if (text.Length > Longest) text = text[..Longest] + "…";
        var key = (text, (int)max);
        if (_cuts.TryGetValue(key, out var ready)) return ready;
        if (_cuts.Count > 2000) _cuts.Clear();
        if (measure(text) <= max) return _cuts[key] = text;
        int low = 1, high = text.Length;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (measure(text[..mid] + "…") <= max) low = mid; else high = mid - 1;
        }
        return _cuts[key] = text[..low].TrimEnd() + "…";
    }
}
