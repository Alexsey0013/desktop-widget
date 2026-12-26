using System.Diagnostics;
using System.IO;
using System.Text;
using Widget.Core.Hearing;

namespace Widget.App.Hearing;

/// Диктовка на этом компьютере, без интернета. Модель загружается, пока человек говорит, и уходит из памяти сразу после ответа.
/// Всё, кроме Level, вызывается в потоке окна.
/// sample – звук из файла вместо сказанного, для проверок.
sealed class Dictation(string? sample)
{
    public enum Phase { Idle, Listening, Thinking }

    /// Файл модели речи. Меняется в настройках.
    public string Model { get; set; } = "";

    Microphone? _mic;
    Process? _ear;

    public Phase Now { get; private set; }
    /// Громкость от микрофона, приходит из его потока.
    public Action<float>? Level;

    /// Бросает IOException с понятным текстом.
    public void Start()
    {
        if (Now != Phase.Idle) return;
        if (Model == "") throw new IOException("не указана модель речи. Её выбирают в настройках, раздел «Голос»"); if (!File.Exists(Model)) throw new IOException("не найдена модель речи " + Model);
        _mic = new(x => Level?.Invoke(x));
        try
        {
            var i = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            i.ArgumentList.Add("--hear=" + Model);
            _ear = Process.Start(i)!; try { _ear.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
        }
        catch (Exception e) when (e is not IOException) { _mic.Dispose(); _mic = null; throw new IOException("распознавание не запустилось: " + e.Message); }
        Now = Phase.Listening;
    }

    /// Выключает микрофон и ждёт текст. Пустая строка – тишина или отмена.
    public async Task<string> Finish()
    {
        if (Now != Phase.Listening) return "";
        Now = Phase.Thinking; var ear = _ear!;
        try
        {
            var pcm = _mic!.Finish(); _mic = null; if (sample != null) pcm = File.ReadAllBytes(sample);
            if (Speech.Silent(pcm)) return "";
            var text = ear.StandardOutput.ReadToEndAsync(); var why = ear.StandardError.ReadToEndAsync();
            // Первый раз на новой видеокарте её драйвер готовится около полуминуты.
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            // Пока модель загружается, запись в канал стоит. В потоке окна поле бы замерло.
            await Task.Run(() => { ear.StandardInput.BaseStream.Write(pcm); ear.StandardInput.Close(); }).WaitAsync(limit.Token);
            await ear.WaitForExitAsync(limit.Token);
            if (ear.ExitCode != 0) { if (_ear != ear) return ""; throw new IOException("распознавание не удалось: " + (await why).Split('\n')[0].Trim()); }
            return Speech.Clean(await text);
        }
        catch (OperationCanceledException) { throw new IOException("распознавание не ответило за 2 минуты"); }
        catch (IOException) when (_ear != ear) { return ""; }
        finally { if (_ear == ear) { End(); Now = Phase.Idle; } else ear.Dispose(); }
    }

    public void Cancel()
    {
        _mic?.Dispose(); _mic = null; bool waiting = Now == Phase.Thinking; var ear = _ear; _ear = null; Now = Phase.Idle;
        if (ear is null) return;
        try { ear.Kill(); } catch (InvalidOperationException) { }
        if (!waiting) ear.Dispose();
    }

    void End()
    {
        var ear = _ear; _ear = null; if (ear is null) return;
        try { if (!ear.HasExited) ear.Kill(); } catch (InvalidOperationException) { }
        ear.Dispose();
    }
}
