using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace Widget.App.Hearing;

/// Отдельный короткий запуск этой же программы: берёт звук из stdin, отдаёт текст и закрывается.
/// Так модель занимает память и видеокарту только на время диктовки, а её сбой не роняет виджет.
static class Listener
{
    public static int Run(string model, bool cpu)
    {
        using var output = Console.OpenStandardOutput(); using var errors = Console.OpenStandardError();
        try
        {
            RuntimeOptions.RuntimeLibraryOrder = cpu ? [RuntimeLibrary.Cpu] : [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu];
            using var factory = WhisperFactory.FromPath(model);
            using var processor = factory.CreateBuilder().WithLanguage("ru").WithThreads(Math.Clamp(Environment.ProcessorCount / 2, 1, 4)).Build();
            using var input = Console.OpenStandardInput(); var m = new MemoryStream(); input.CopyTo(m);
            var pcm = MemoryMarshal.Cast<byte, short>(m.GetBuffer().AsSpan(0, (int)m.Length & ~1)); if (pcm.Length == 0) return 0;
            // Короче секунды модель не принимает: добавляем тишину.
            var sound = new float[Math.Max(pcm.Length, 17600)]; for (int i = 0; i < pcm.Length; i++) sound[i] = pcm[i] / 32768f;
            var text = new StringBuilder();
            Task.Run(async () => { await foreach (var s in processor.ProcessAsync(sound)) text.Append(s.Text); }).GetAwaiter().GetResult();
            output.Write(Encoding.UTF8.GetBytes(text.ToString()));
            errors.Write(Encoding.UTF8.GetBytes("движок: " + RuntimeOptions.LoadedLibrary));
            return 0;
        }
        catch (Exception e) { errors.Write(Encoding.UTF8.GetBytes(e.ToString())); return 3; }
    }
}
