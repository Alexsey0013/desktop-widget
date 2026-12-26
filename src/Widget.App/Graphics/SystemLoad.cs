using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Widget.App.Graphics;

/// Загрузка компьютера и самого виджета, в процентах.
sealed class SystemLoad : IDisposable
{
    readonly nint _query, _engines, _memory;
    readonly string _pid = $"pid_{Environment.ProcessId}_";
    readonly Process _me = Process.GetCurrentProcess();
    long _idle, _total;
    TimeSpan _own;

    public double OwnCpu { get; private set; }
    public double OtherCpu { get; private set; }
    public double OwnGpu { get; private set; }
    public double OtherGpu { get; private set; }
    public double OwnVideoMb { get; private set; }
    public double OwnMemoryMb { get; private set; }

    public SystemLoad()
    {
        if (PdhOpenQueryW(null, 0, out _query) == 0)
        {
            PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _engines);
            PdhAddEnglishCounterW(_query, @"\GPU Process Memory(*)\Dedicated Usage", 0, out _memory);
        }
        Read();
    }

    public void Read()
    {
        GetSystemTimes(out var idle, out var kernel, out var user);
        _me.Refresh();
        long total = kernel + user; var own = _me.TotalProcessorTime;
        double span = Math.Max(1, total - _total), mine = (own - _own).Ticks / span * 100;
        if (_total != 0)
        {
            OwnCpu = mine;
            OtherCpu = Math.Clamp(100 - (idle - _idle) / span * 100 - mine, 0, 100);
        }
        (_idle, _total, _own) = (idle, total, own);
        OwnMemoryMb = _me.PrivateMemorySize64 / 1048576.0;

        if (_query == 0 || PdhCollectQueryData(_query) != 0) return;
        double my = 0; var other = new Dictionary<string, double>();
        foreach (var (name, value) in Values(_engines))
        {
            if (name.StartsWith(_pid)) { my += value; continue; }
            var key = name[(name.IndexOf("_phys", StringComparison.Ordinal) is var i and >= 0 ? i : 0)..];
            other[key] = other.GetValueOrDefault(key) + value;
        }
        OwnGpu = my;
        OtherGpu = other.Count == 0 ? 0 : Math.Min(100, other.Values.Max());
        OwnVideoMb = Values(_memory).Where(v => v.Name.StartsWith(_pid)).Sum(v => v.Value) / 1048576;
    }

    static unsafe List<(string Name, double Value)> Values(nint counter)
    {
        var list = new List<(string, double)>();
        uint size = 0;
        PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out _, 0);
        if (size == 0) return list;
        var buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out var n, buf) == 0)
                for (int i = 0; i < n; i++)
                {
                    var item = buf + i * 24;       // имя (8), состояние (8 с выравниванием), число (8)
                    if (Marshal.ReadInt32(item + 8) is 0 or 1)
                        list.Add((Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) ?? "", *(double*)(item + 16)));
                }
        }
        finally { Marshal.FreeHGlobal(buf); }
        return list;
    }

    public void Dispose() { if (_query != 0) PdhCloseQuery(_query); }

    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhOpenQueryW(string? src, nint user, out nint q);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(nint q, string path, nint user, out nint c);
    [DllImport("pdh")] static extern uint PdhCollectQueryData(nint q);
    [DllImport("pdh")] static extern uint PdhCloseQuery(nint q);
    [DllImport("pdh", CharSet = CharSet.Unicode)]
    static extern uint PdhGetFormattedCounterArrayW(nint c, uint fmt, ref uint size, out uint count, nint buf);
}
