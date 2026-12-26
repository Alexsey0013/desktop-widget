using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Widget.App.Looks.Sphere;

// Собирает sphere.hlsl в sphere.bin и снимает сферу без окна. Запуск: Sphere <папка с sphere.hlsl> [картинка.png] [точек в радиусе] [время]
var dir = args[0]; string[] names = ["ring_vs", "ring_ps", "line_vs", "line_ps", "axis_vs", "axis_ps", "shard_vs", "shard_ps", "flat_vs", "flat_ps",
    "haze_vs", "haze_ps", "full_vs", "pick_ps", "blurx_ps", "blury_ps", "add_ps", "copy_ps", "heart_vs", "heart_ps", "gem_vs", "gem_ps", "glyph_vs", "glyph_ps"];
var src = File.ReadAllBytes(Path.Combine(dir, "sphere.hlsl")); var code = new Dictionary<string, byte[]>(); var clock = Stopwatch.StartNew();
foreach (var n in names) code[n] = Compile(n, n.EndsWith("vs") ? "vs_4_0" : "ps_4_0");
using (var w = new BinaryWriter(File.Create(Path.Combine(dir, "sphere.bin")))) foreach (var (n, b) in code) { w.Write(n); w.Write(b.Length); w.Write(b); }
Console.WriteLine($"sphere: {clock.ElapsedMilliseconds} ms, {code.Values.Sum(c => c.Length)} bytes");
if (args.Length < 2) return;

float unit = args.Length > 2 ? float.Parse(args[2]) : 225, time = args.Length > 3 ? float.Parse(args[3]) : 12;
D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device? d).CheckError();
var dc = d!.ImmediateContext; using var scene = new SphereScene(d, unit, n => code[n]);
int W = scene.Width, H = scene.Height; var sheet = new byte[W * 2 * H * 4];
// Слева тёмные обои «Коллайдер», справа светлые: свет и цвета должны читаться и там.
Shot(0, false, (34, 22, 14)); Shot(1, args.Contains("gold"), args.Contains("gold") ? (34, 22, 14) : (205, 185, 160));
var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(W * 2, H, 96, 96, PixelFormats.Bgra32, null, sheet, W * 8)));
using (var f = File.Create(args[1])) png.Save(f);

void Shot(int side, bool gold, (int B, int G, int R) wall)
{
    SceneRing[] rings =
    [
        new(.10f, 1.18f, .86f, .072f, new(1, .42f, .10f), 0), new(1.02f, -.66f, .94f, .080f, new(.16f, .38f, 1), 0), new(.60f, -1.08f, .78f, .064f, new(.42f, .88f, 1), 0),
        new(1.42f, .05f, .70f, .052f, new(.10f, .95f, .62f), 0), new(1.02f, .62f, 1.02f, .092f, new(.80f, .24f, 1), 0),
    ];
    using var c = d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)W, (uint)H, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
    void Wait() { dc.CopyResource(c, scene.Texture); dc.Map(c, 0, MapMode.Read); dc.Unmap(c, 0); }
    for (int i = 0; i < 5; i++) scene.Render(time, rings, gold); Wait();
    var sw = Stopwatch.StartNew(); for (int i = 0; i < 200; i++) scene.Render(time + i / 30f, rings, gold); double sent = sw.Elapsed.TotalMilliseconds; Wait();
    Console.WriteLine($"{W}x{H}, сглаживание {scene.Samples}: кадр {sw.Elapsed.TotalMilliseconds / 200:F2} мс, из них процессор {sent / 200:F3} мс");
    scene.Render(time, rings, gold); dc.CopyResource(c, scene.Texture);
    var m = dc.Map(c, 0, MapMode.Read); var row = new byte[W * 4]; int[] back = [wall.B, wall.G, wall.R];
    for (int y = 0; y < H; y++)
    {
        Marshal.Copy(m.DataPointer + (nint)(y * m.RowPitch), row, 0, row.Length);
        for (int x = 0; x < W; x++)
        {
            int i = (y * W * 2 + side * W + x) * 4, a = 255 - row[x * 4 + 3];
            for (int q = 0; q < 3; q++) sheet[i + q] = (byte)Math.Min(255, row[x * 4 + q] + back[q] * a / 255);
            sheet[i + 3] = 255;
        }
    }
    dc.Unmap(c, 0);
}

byte[] Compile(string entry, string profile)
{
    int hr = D3DCompile(src, src.Length, null, 0, 0, entry, profile, 1 << 15, 0, out var made, out var errors);
    if (hr < 0) throw new InvalidOperationException(entry + ": " + (errors == 0 ? hr.ToString("X") : System.Text.Encoding.UTF8.GetString(Bytes(errors))));
    return Bytes(made);
}

// ID3DBlob: после трёх методов IUnknown идут GetBufferPointer и GetBufferSize.
static unsafe byte[] Bytes(nint blob)
{
    var t = *(nint**)blob; var p = ((delegate* unmanaged[Stdcall]<nint, nint>)t[3])(blob); var n = ((delegate* unmanaged[Stdcall]<nint, nint>)t[4])(blob);
    var r = new byte[n]; Marshal.Copy(p, r, 0, (int)n); Marshal.Release(blob); return r;
}

[DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
static extern int D3DCompile(byte[] src, nint size, string? name, nint defines, nint include, string entry, string profile, uint flags1, uint flags2, out nint code, out nint errors);
