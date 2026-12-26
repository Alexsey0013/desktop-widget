using System.IO;
using Widget.Core.State;

namespace Widget.App;

static class Program
{
    static string? Arg(string[] a, string name) => a.FirstOrDefault(x => x.StartsWith($"--{name}="))?[(name.Length + 3)..];

    [STAThread]
    static int Main(string[] args)
    {
        if (Arg(args, "hear") is { } model) return Hearing.Listener.Run(model, args.Contains("--cpu"));
        var data = Path.GetFullPath(Arg(args, "data") ?? Path.Combine(AppContext.BaseDirectory, "data"));
        // Одна программа на одну папку данных: вторая портила бы темы и копии. Проверкам со своей папкой не мешает.
        using var one = new Mutex(true, "DnaWidget-" + data.ToLowerInvariant().Replace('\\', '/'), out var first);
        if (!first) return 1;
        try { new WidgetApp(args, data, name => Arg(args, name)).Run(); return 0; }
        catch (Exception e) { ErrorLog.Write(data, "виджет", e.ToString()); return 2; }
    }
}
