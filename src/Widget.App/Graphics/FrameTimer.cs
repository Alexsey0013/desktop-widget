using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Widget.App.Graphics;

/// Ровный ритм кадров без нагрузки на процессор и без изменения точности системных часов.
sealed class FrameTimer : IDisposable
{
    readonly nint _timer = CreateWaitableTimerExW(0, 0, 2, 0x1F0003);
    long _next;

    public void Wait(double ms)
    {
        long step = (long)(ms * Stopwatch.Frequency / 1000), now = Stopwatch.GetTimestamp();
        _next = _next + step < now ? now : _next + step;
        long left = -(_next - now) * 10_000_000 / Stopwatch.Frequency;
        if (left >= 0) return;
        if (_timer == 0) { Thread.Sleep((int)(-left / 10_000)); return; }
        SetWaitableTimer(_timer, ref left, 0, 0, 0, false);
        WaitForSingleObject(_timer, 1000);
    }

    public void Dispose() { if (_timer != 0) CloseHandle(_timer); }

    [DllImport("kernel32")] static extern nint CreateWaitableTimerExW(nint a, nint n, uint flags, uint access);
    [DllImport("kernel32")] static extern bool SetWaitableTimer(nint t, ref long due, int period, nint f, nint arg, bool resume);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(nint h, uint ms);
    [DllImport("kernel32")] static extern bool CloseHandle(nint h);
}
