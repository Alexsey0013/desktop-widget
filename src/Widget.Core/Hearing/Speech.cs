using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Widget.Core.Hearing;

/// Правила диктовки: что считать тишиной и что модель дописала от себя.
public static partial class Speech
{
    public const int Rate = 16000;
    /// Дольше не пишем: забытый микрофон не должен слушать вечно.
    public const int MaxSeconds = 300;

    /// Громкость куска записи от 0 до 1.
    public static float Level(ReadOnlySpan<byte> pcm)
    {
        var s = MemoryMarshal.Cast<byte, short>(pcm); if (s.Length == 0) return 0;
        double sum = 0; foreach (var x in s) sum += (double)x * x;
        return (float)(Math.Sqrt(sum / s.Length) / 32768);
    }

    /// На тишине модель выдумывает слова, поэтому тишину ей не отдаём: нужно хотя бы 0,2 секунды голоса.
    public static bool Silent(ReadOnlySpan<byte> pcm)
    {
        const int step = Rate / 10 * 2; int loud = 0;
        for (int i = 0; i + step <= pcm.Length; i += step) if (Level(pcm.Slice(i, step)) > .006f) loud++;
        return loud < 2;
    }

    /// Убирает пометки вроде [музыка] и титры, которые модель запомнила из чужих видео.
    public static string Clean(string text)
    {
        text = Notes().Replace(text, " "); text = Titles().Replace(text, " ");
        return Spaces().Replace(text, " ").Trim();
    }

    [GeneratedRegex(@"\[[^\]]*\]|\*[^*\n]{1,40}\*")] private static partial Regex Notes();
    [GeneratedRegex(@"(?:(?<=^|[.!?…]\s*)(?:Продолжение следует|Спасибо за просмотр|Субтитры (?:сделал|создавал|подогнал|делал)[^.!?]*|Редактор субтитров[^!?]*)[.!?…]*\s*)+$", RegexOptions.IgnoreCase)] private static partial Regex Titles();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
}
