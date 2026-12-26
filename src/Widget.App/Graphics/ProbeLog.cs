using System.Globalization;
using System.IO;

namespace Widget.App.Graphics;

/// Замеры пробного окна: одна строка в секунду. Заметок здесь нет.
sealed class ProbeLog(string file)
{
    readonly List<double> _frames = [], _work = [];
    readonly Lock _lock = new();

    public void Frame(double intervalMs, double workMs)
    {
        lock (_lock) { _frames.Add(intervalMs); _work.Add(workMs); }
    }

    public void Second(SystemLoad l, string state)
    {
        double[] f, w;
        lock (_lock) { f = [.. _frames.Order()]; w = [.. _work.Order()]; _frames.Clear(); _work.Clear(); }
        static double P95(double[] a) => a.Length == 0 ? 0 : a[(int)(a.Length * .95)];
        if (!File.Exists(file))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "время;состояние;кадров;p95 мс;работа p95 мс;процессор %;видеокарта %;память МБ;видеопамять МБ;прочие процессор %;прочие видеокарта %\n");
        }
        File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture,
            $"{DateTime.Now:HH:mm:ss};{state};{f.Length};{P95(f):F1};{P95(w):F2};{l.OwnCpu:F2};{l.OwnGpu:F2};{l.OwnMemoryMb:F0};{l.OwnVideoMb:F0};{l.OtherCpu:F0};{l.OtherGpu:F0}\n"));
    }
}
