using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct2D1;
using Vortice.Mathematics;
using Widget.App.Graphics;
using Widget.App.Looks;
using Widget.Core.Layout;
using Widget.Core.Model;
using Widget.Core.State;

// Tree shaders <папка с tree.hlsl>        – собрать шейдеры заранее
// Tree mouse <Widget.App.exe> <пробные данные> <папка снимков>  – проверка настоящей мышью, сначала предупредить владельца
// Tree bench                            – сколько видеокарта тратит на кадр ДНК и древа
// Tree parts [calm]                     – то же по частям древа; calm – с паузами, как в программе: карта не разгоняется
// Tree shots <папка> [масштаб] [имя]      – снимки древа на придуманных записях, без окна на экране
if (args[0] == "shaders")
{
    foreach (var (entry, kind) in new[] { ("leafv", "vs"), ("fibrev", "vs"), ("glowv", "vs"), ("ringv", "vs"), ("leafp", "ps"), ("fibrep", "ps"), ("fibreold", "ps"), ("glowp", "ps"), ("coverv", "vs"), ("coverp", "ps"), ("ringp", "ps") })
        File.WriteAllBytes(Path.Combine(args[1], $"tree-{entry}.cso"), Compile(File.ReadAllBytes(Path.Combine(args[1], "tree.hlsl")), entry, kind + (entry == "fibrep" ? "_5_0" : "_4_0")));
    return 0;
}
// Tree bare <снимок.png> [масштаб] [секунды поворота]  – одно дерево без табличек, чтобы сравнить с картинкой-образцом
if (args[0] == "mouse") return MouseCheck.Run(args[1], args[2], args[3]);
var thread = new Thread(args[0] == "bench" ? Bench : args[0] == "parts" ? Parts : args[0] == "bare" ? Bare : Shots); thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
return 0;

void Shots()
{
    Directory.CreateDirectory(args[1]); float scale = args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 1; string only = args.Length > 3 ? args[3] : "";
    string[] titles = ["Проверить копии", "Собрать новый стенд для съёмки", "Очень длинное название записи, которое не помещается в столбец целиком", "Короткая", "Идея для ролика", "Сравнить два способа", "Записать звук", "Обновить список"];
    Topic Theme(string n, string icon, int color, int count) => new(n, icon, color, [.. Enumerable.Range(0, count).Select(i => new Item($"{n}{i}", titles[i % titles.Length], MathF.Max(.3f, 1 - i * .11f), i == 0))]);
    var board = new Board([
        new("plans", "Планы", [Theme("Игры и 3D", "game", 4, 3), Theme("Приложения", "phone", 1, 2), Theme("Видео", "video", 0, 9), Theme("Компьютер", "monitor", 2, 1)], null),
        new("want", "Хочу попробовать", [Theme("Игры и 3D", "game", 4, 12), Theme("Приложения", "phone", 1, 2), Theme("Видео", "video", 0, 4), Theme("Музыка", "music", 3, 5), Theme("Компьютер", "monitor", 2, 1), Theme("Книги", "book", 5, 6), Theme("Поездки", "plane", 1, 2), Theme("Дом и всякое другое", "home", 3, 4), Theme("Спорт", "sport", 0, 2), Theme("Без темы", "none", 2, 1)], null),
        new("notes", "Заметки", [], null), new("inbox", "Входящие", [Theme("Без темы", "inbox", 2, 3)], null),
        new("skills", "Скиллы", [Theme("Видео", "video", 0, 7), Theme("Работают везде", "globe", 5, 3), Theme("Программы", "code", 1, 9)], null)]);
    using var host = new HwndSource(new HwndSourceParameters("tree") { Width = 10, Height = 10, WindowStyle = 0, PositionX = -5000 });
    using var text = new TextFactory();
    void Shot(string name, SkinKind skin, Navigation nav, float spin = 0, bool light = false, Hit? hover = null, bool asleep = false, float left = 1150, float right = 770, StarKind star = StarKind.Sun, Drag? drag = null)
    {
        if (only != "" && !name.Contains(only)) return;
        Palette.Use(skin); var info = LookRegistry.Find(LookKind.Tree); var look = info.Layout(text.Measure); float z = asleep ? scale * .32f : scale;
        var input = new LookInput(board, Navigation.Closed, hover, new(left, right, 690), "Пробный режим", true, drag, star, Asleep: asleep);
        look.Advance(input, .03f); for (float t = 0; t < spin; t += .1f) look.Advance(input, .1f);
        input = input with { Nav = nav }; for (int i = 0; i < 150; i++) look.Advance(input, 1 / 30f);
        int w = (int)((asleep ? TreeLayout.FigureWidth : 2 * TreeLayout.HalfWidth) * z), h = (int)(710 * z);
        using var surface = new GpuSurface(host.Handle, w, h, z); var clock = Stopwatch.StartNew();
        using var painter = info.Painter(surface, look, text); double made = clock.Elapsed.TotalMilliseconds; var dc = surface.Context;
        BitmapProperties1 Kind(BitmapOptions o) => new(new Vortice.DCommon.PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96 * z, 96 * z, o);
        using var target = dc.CreateBitmap(new SizeI(w, h), Kind(BitmapOptions.Target)); using var read = dc.CreateBitmap(new SizeI(w, h), Kind(BitmapOptions.CpuRead | BitmapOptions.CannotDraw));
        void Frame() { painter.Prepare(); dc.Target = target; dc.BeginDraw(); dc.Clear(new Color4(0, 0, 0, 0)); painter.Draw(); dc.EndDraw().CheckError(); dc.Target = null; }
        Frame(); Frame(); read.CopyFromBitmap(target); var warm = read.Map(MapOptions.Read); read.Unmap();
        // Время процессора на кадр: сама картинка считается на видеокарте.
        var cpu = Process.GetCurrentProcess().TotalProcessorTime; clock.Restart(); const int N = 60;
        for (int i = 0; i < N; i++) { look.Advance(input, 1 / 30f); Frame(); }
        read.CopyFromBitmap(target); var m = read.Map(MapOptions.Read);
        Console.WriteLine($"{name}: подготовка {made:F0} мс, кадр {clock.Elapsed.TotalMilliseconds / N:F2} мс, процессор {(Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / N:F2} мс, {w}×{h}");
        var sheet = new byte[w * h * 4]; var row = new byte[w * 4];
        for (int y = 0; y < h; y++)
        {
            Marshal.Copy(m.Bits + (nint)(y * m.Pitch), row, 0, row.Length);
            for (int x = 0; x < w; x++) { int i = (y * w + x) * 4, a = 255 - row[x * 4 + 3]; for (int q = 0; q < 3; q++) sheet[i + q] = (byte)Math.Min(255, row[x * 4 + q] + (light ? 245 : 26 + q * 2) * a / 255); sheet[i + 3] = 255; }
        }
        read.Unmap();
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, sheet, w * 4))); using var f = File.Create(Path.Combine(args[1], name + ".png")); png.Save(f);
    }
    Shot("1-closed", SkinKind.Neuro, Navigation.Closed); Shot("2-turned", SkinKind.Neuro, Navigation.Closed, 9);
    Shot("3-section", SkinKind.Neuro, new("want")); Shot("4-topic", SkinKind.Neuro, new("want", "Игры и 3D"));
    Shot("5-skills", SkinKind.Chip, new("skills", "Видео")); Shot("6-amber", SkinKind.Amber, new("plans", "Видео"), 14, left: 500, right: 1420, star: StarKind.BlackHole);
    Shot("7-light", SkinKind.Neuro, new("plans"), light: true); Shot("8-asleep", SkinKind.Neuro, Navigation.Closed, asleep: true);
    Shot("10-drag", SkinKind.Neuro, new("want", "Видео"), hover: new(HitKind.NewTopic, default, "want"), drag: new("Видео1", "Собрать новый стенд для съёмки", 1, 700, 110));
    foreach (var (name, skin) in LookRegistry.Find(LookKind.Tree).Skins) { Shot("skin-" + skin, skin, new("want")); Shot("skin-closed-" + skin, skin, Navigation.Closed); }
    Shot("9-empty", SkinKind.Chip, new("notes"), hover: new(HitKind.Gear, default));
}

void Bare()
{
    float F(int i, float or) => args.Length > i ? float.Parse(args[i], System.Globalization.CultureInfo.InvariantCulture) : or;
    using var host = new HwndSource(new HwndSourceParameters("tree") { Width = 10, Height = 10, WindowStyle = 0, PositionX = -5000 });
    using var text = new TextFactory(); float z = F(2, 1); Palette.Use(SkinKind.Neuro);
    var look = (TreeLayout)LookRegistry.Find(LookKind.Tree).Layout(text.Measure); var input = new LookInput(Board.Empty, Navigation.Closed, null, new(960, 960, 690), CanWrite: true);
    for (float t = 0; t < F(3, 0) + .05f; t += .1f) look.Advance(input, .1f);
    int w = (int)(TreeLayout.FigureWidth * z), h = (int)(TreeLayout.MaxHeight * z); using var surface = new GpuSurface(host.Handle, w, h, z); var dc = surface.Context;
    using var scene = new Widget.App.Looks.Tree.TreeScene(surface, TreeLayout.FigureWidth, TreeLayout.MaxHeight);
    var (main, leaf, hot) = Widget.App.Looks.Tree.TreeRenderer.Colors();
    scene.Render(look, z, main, leaf, hot, Palette.Hull, [.. Enumerable.Repeat(new Vector4(main, 0), TreeShape.Groups + 1)]);
    using var read = dc.CreateBitmap(new SizeI((int)scene.Picture.PixelSize.Width, (int)scene.Picture.PixelSize.Height), new BitmapProperties1(new Vortice.DCommon.PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96 * z, 96 * z, BitmapOptions.CpuRead | BitmapOptions.CannotDraw));
    read.CopyFromBitmap(scene.Picture); var m = read.Map(MapOptions.Read); (w, h) = ((int)read.PixelSize.Width, (int)read.PixelSize.Height); var sheet = new byte[w * h * 4];
    for (int y = 0; y < h; y++) Marshal.Copy(m.Bits + (nint)(y * m.Pitch), sheet, y * w * 4, w * 4);
    for (int i = 0; i < sheet.Length; i += 4) { int a = 255 - sheet[i + 3]; sheet[i] = (byte)Math.Min(255, sheet[i] + 22 * a / 255); sheet[i + 1] = (byte)Math.Min(255, sheet[i + 1] + 12 * a / 255); sheet[i + 2] = (byte)Math.Min(255, sheet[i + 2] + 8 * a / 255); sheet[i + 3] = 255; }
    read.Unmap(); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, sheet, w * 4))); using var f = File.Create(args[1]); png.Save(f);
    Console.WriteLine($"{w} {h} {look.Ground * z} {look.S * z}");
}

void Parts()
{
    using var host = new HwndSource(new HwndSourceParameters("tree") { Width = 10, Height = 10, WindowStyle = 0, PositionX = -5000 });
    using var text = new TextFactory(); const float Z = 1; Palette.Use(SkinKind.Neuro);
    var look = (TreeLayout)LookRegistry.Find(LookKind.Tree).Layout(text.Measure); var input = new LookInput(Board.Empty, Navigation.Closed, null, new(960, 960, 690), CanWrite: true);
    using var surface = new GpuSurface(host.Handle, (int)(1480 * Z), (int)(710 * Z), Z); var gpu = surface.Device.ImmediateContext;
    using var scene = new Widget.App.Looks.Tree.TreeScene(surface, TreeLayout.FigureWidth, TreeLayout.MaxHeight); var (main, leaf, hot) = Widget.App.Looks.Tree.TreeRenderer.Colors();
    Vector4[] groups = [.. Enumerable.Repeat(new Vector4(main, 0), TreeShape.Groups + 1)];
    using var span = surface.Device.CreateQuery(Vortice.Direct3D11.QueryType.TimestampDisjoint); var marks = Enumerable.Range(0, 8).Select(_ => surface.Device.CreateQuery(Vortice.Direct3D11.QueryType.Timestamp)).ToArray();
    List<string> names = []; var all = new Dictionary<string, List<double>>(); int at = 0;
    scene.Passed = n => { names.Add(n); gpu.End(marks[at++]); };
    for (int i = 0; i < (args.Contains("calm") ? 300 : 400); i++)
    {
        if (args.Contains("calm")) Thread.Sleep(33);
        look.Advance(input, 1 / 30f); names.Clear(); at = 1; gpu.Begin(span); gpu.End(marks[0]);
        scene.Render(look, Z, main, leaf, hot, Palette.Hull, groups); gpu.End(span);
        T Wait<T>(Vortice.Direct3D11.ID3D11Query q) where T : unmanaged { T v; while (!gpu.GetData(q, out v)) Thread.Sleep(0); return v; }
        var d = Wait<Vortice.Direct3D11.QueryDataTimestampDisjoint>(span); var t = marks.Take(at).Select(Wait<ulong>).ToArray(); if (d.Disjoint) continue;
        for (int k = 1; k < at; k++) { if (!all.TryGetValue(names[k - 1], out var l)) all[names[k - 1]] = l = []; l.Add((t[k] - t[k - 1]) * 1000.0 / d.Frequency); }
    }
    foreach (var (n, l) in all) { l.Sort(); Console.WriteLine($"{n}: {l[l.Count / 2]:F3} ms"); }
    Console.WriteLine($"пятен света {TreeShape.Fibres.Count(f => f.To > 1.5f)}, отрезков {TreeShape.Fibres.Count()}, листьев {TreeShape.Leaves.Count()}");
    foreach (var m in marks) m.Dispose();
}

void Bench()
{
    using var host = new HwndSource(new HwndSourceParameters("tree") { Width = 10, Height = 10, WindowStyle = 0, PositionX = -5000 });
    using var text = new TextFactory(); var input = new LookInput(Board.Empty, Navigation.Closed, null, new(960, 960, 690), CanWrite: true);
    // Облики вперемежку: частота карты гуляет, сравнивать можно только соседние числа.
    foreach (var kind in new[] { LookKind.Dna, LookKind.Tree, LookKind.Dna, LookKind.Tree })
    {
        var info = LookRegistry.Find(kind); Palette.Use(info.Skins[0].Skin); var look = info.Layout(text.Measure); const float Z = 1.25f; int w = (int)(1480 * Z), h = (int)(710 * Z);
        using var surface = new GpuSurface(host.Handle, w, h, Z); using var painter = info.Painter(surface, look, text); var dc = surface.Context; var gpu = surface.Device.ImmediateContext;
        using var target = dc.CreateBitmap(new SizeI(w, h), new BitmapProperties1(new Vortice.DCommon.PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96 * Z, 96 * Z, BitmapOptions.Target));
        Vortice.Direct3D11.ID3D11Query Ask(Vortice.Direct3D11.QueryType t) => surface.Device.CreateQuery(t);
        using var span = Ask(Vortice.Direct3D11.QueryType.TimestampDisjoint); using var t0 = Ask(Vortice.Direct3D11.QueryType.Timestamp); using var t1 = Ask(Vortice.Direct3D11.QueryType.Timestamp); using var t2 = Ask(Vortice.Direct3D11.QueryType.Timestamp);
        List<double> shape = [], flat = [];
        for (int i = 0; i < 300; i++)
        {
            look.Advance(input, 1 / 30f); gpu.Begin(span); gpu.End(t0); painter.Prepare(); gpu.End(t1);
            dc.Target = target; dc.BeginDraw(); dc.Clear(new Color4(0, 0, 0, 0)); painter.Draw(); dc.EndDraw().CheckError(); dc.Target = null; gpu.End(t2); gpu.End(span);
            T Wait<T>(Vortice.Direct3D11.ID3D11Query q) where T : unmanaged { T v; while (!gpu.GetData(q, out v)) Thread.Sleep(0); return v; }
            var d = Wait<Vortice.Direct3D11.QueryDataTimestampDisjoint>(span); ulong a = Wait<ulong>(t0), b = Wait<ulong>(t1), c = Wait<ulong>(t2);
            if (!d.Disjoint) { shape.Add((b - a) * 1000.0 / d.Frequency); flat.Add((c - b) * 1000.0 / d.Frequency); }
        }
        shape.Sort(); flat.Sort(); Console.WriteLine($"{kind}: Prepare {shape[shape.Count / 2]:F3} ms, Draw {flat[flat.Count / 2]:F3} ms");
    }
}

static byte[] Compile(byte[] src, string entry, string profile)
{
    int hr = D3DCompile(src, src.Length, null, 0, 0, entry, profile, 1 << 15, 0, out var code, out var errors);
    if (hr < 0) throw new InvalidOperationException(entry + ": " + (errors == 0 ? hr.ToString("X") : System.Text.Encoding.UTF8.GetString(Bytes(errors))));
    return Bytes(code);
}
// ID3DBlob: после трёх методов IUnknown идут GetBufferPointer и GetBufferSize.
static unsafe byte[] Bytes(nint blob)
{
    var t = *(nint**)blob; var p = ((delegate* unmanaged[Stdcall]<nint, nint>)t[3])(blob); var n = ((delegate* unmanaged[Stdcall]<nint, nint>)t[4])(blob);
    var r = new byte[n]; Marshal.Copy(p, r, 0, (int)n); Marshal.Release(blob); return r;
}
[DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
static extern int D3DCompile(byte[] src, nint size, string? name, nint defines, nint include, string entry, string profile, uint flags1, uint flags2, out nint code, out nint errors);
