using System.IO;
using System.Runtime.InteropServices;
using Widget.Core.Hearing;

namespace Widget.App.Hearing;

/// Запись с микрофона, выбранного в Windows. Звук остаётся в памяти, на диск не пишется.
sealed class Microphone : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Format { public ushort Tag, Channels; public uint Rate, Bytes; public ushort Block, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public nint Data; public uint Length, Recorded; public nint User; public uint Flags, Loops; public nint Next, Reserved; }

    [DllImport("winmm.dll")] static extern int waveInOpen(out nint h, uint device, in Format f, nint callback, nint instance, uint flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(nint h, nint header, int size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(nint h, nint header, int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(nint h, nint header, int size);
    [DllImport("winmm.dll")] static extern int waveInStart(nint h);
    [DllImport("winmm.dll")] static extern int waveInReset(nint h);
    [DllImport("winmm.dll")] static extern int waveInClose(nint h);

    const int Piece = Speech.Rate / 20 * 2, Count = 10;   // куски по 0,05 секунды
    const uint Mapper = 0xFFFFFFFF, OnEvent = 0x50000, Done = 1;
    static readonly int Size = Marshal.SizeOf<Header>();

    readonly AutoResetEvent _ready = new(false);
    readonly nint[] _headers = new nint[Count];
    readonly MemoryStream _sound = new();
    readonly Action<float> _level;
    readonly Thread _thread;
    readonly nint _h;
    volatile bool _stop;

    public Microphone(Action<float> level)
    {
        _level = level;
        var f = new Format { Tag = 1, Channels = 1, Rate = Speech.Rate, Bytes = Speech.Rate * 2, Block = 2, Bits = 16 };
        int e = waveInOpen(out _h, Mapper, f, _ready.SafeWaitHandle.DangerousGetHandle(), 0, OnEvent);
        if (e != 0) { _ready.Dispose(); throw new IOException(e is 2 or 6 ? "микрофон не найден" : "Windows не даёт микрофон: проверь, что программам разрешён доступ к нему"); }
        for (int i = 0; i < Count; i++)
        {
            var p = _headers[i] = Marshal.AllocHGlobal(Size + Piece);
            Marshal.StructureToPtr(new Header { Data = p + Size, Length = Piece }, p, false);
            waveInPrepareHeader(_h, p, Size); waveInAddBuffer(_h, p, Size);
        }
        _thread = new(Loop) { IsBackground = true, Name = "Микрофон" };
        _thread.Start(); waveInStart(_h);
    }

    void Loop()
    {
        var b = new byte[Piece]; int next = 0;
        while (true)
        {
            _ready.WaitOne(200); bool last = _stop;
            for (int n = 0; n < Count; n++)
            {
                var p = _headers[next]; var h = Marshal.PtrToStructure<Header>(p);
                if ((h.Flags & Done) == 0) break;
                if (h.Recorded > 0) { Marshal.Copy(h.Data, b, 0, (int)h.Recorded); _sound.Write(b, 0, (int)h.Recorded); if (!last) _level(Speech.Level(b.AsSpan(0, (int)h.Recorded))); }
                if (last) Marshal.WriteInt32(p, (int)Marshal.OffsetOf<Header>(nameof(Header.Flags)), (int)(h.Flags & ~Done)); else waveInAddBuffer(_h, p, Size);
                next = (next + 1) % Count;
            }
            if (last) return;
        }
    }

    /// Выключает микрофон и отдаёт записанное.
    public byte[] Finish() { Dispose(); return _sound.ToArray(); }

    public void Dispose()
    {
        if (_stop) return;
        waveInReset(_h); _stop = true; _ready.Set(); _thread.Join();
        foreach (var p in _headers) { waveInUnprepareHeader(_h, p, Size); Marshal.FreeHGlobal(p); }
        waveInClose(_h); _ready.Dispose();
    }
}
