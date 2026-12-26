using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

// Собирает star.hlsl заранее: на лету это несколько секунд, и виджет не показывался бы.
// Запуск: Star <папка с star.hlsl> [картинка.png]
var dir = args[0]; var clock = Stopwatch.StartNew();
var vs = Compile("vs", "vs_4_0"); var ps = Compile("ps", "ps_4_0");
File.WriteAllBytes(Path.Combine(dir, "star-vs.cso"), vs); File.WriteAllBytes(Path.Combine(dir, "star-ps.cso"), ps);
Console.WriteLine($"star: {clock.ElapsedMilliseconds} ms, {ps.Length} bytes");
if (args.Length < 2) return;
bool frames = args.Length > 2;   // третье слово – кадры чёрной дыры по секунде

D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device? d).CheckError();
var dc = d!.ImmediateContext;
var v = d.CreateVertexShader(vs); var p = d.CreatePixelShader(ps); var b = d.CreateBuffer(new BufferDescription(16, BindFlags.ConstantBuffer));
dc.PSSetShaderResource(0, Widget.App.Graphics.Grain.Cube(d)); dc.PSSetSampler(0, d.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Wrap, TextureAddressMode.Wrap, TextureAddressMode.Wrap)));
const int W = 1660, H = 940; var sheet = new byte[W * H * 4];
// Фон: слева тёмный, справа светлый. На светлых обоях светило тоже должно читаться.
for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int i = (y * W + x) * 4; bool light = x >= 1240; sheet[i] = (byte)(light ? 150 : 34); sheet[i + 1] = (byte)(light ? 175 : 26); sheet[i + 2] = (byte)(light ? 195 : 30); sheet[i + 3] = 255; }
if (frames) for (int k = 0; k < 8; k++) { Shot(400, k % 4 * 410, k / 4 * 410, 30 + k, 0, 1); Shot(104, k * 110, 830, 30 + k, 0, 1); }
else for (int kind = 0; kind < 2; kind++)
{
    int oy = kind * 470;
    Shot(460, 10, oy, 30, 0, kind); Shot(460, 480, oy, 3003, 1, kind);
    for (int k = 0; k < 2; k++) { Shot(104, 960, oy + 20 + k * 130, 30 + k * 4, 0, kind); Shot(130, 1080, oy + 10 + k * 150, 30 + k * 4, 0, kind); }
    Shot(400, 1250, oy + 30, 30, 0, kind);
}
var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, sheet, W * 4)));
using (var f = File.Create(args[1])) png.Save(f);

void Shot(int size, int ox, int oy, float time, float hot, float hole)
{
    using var t = d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)size, (uint)size, 1, 1, BindFlags.RenderTarget));
    using var r = d.CreateRenderTargetView(t);
    using var c = d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)size, (uint)size, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
    var values = new System.Numerics.Vector4(time, hot, hole, size / 2f); dc.UpdateSubresource(in values, b);
    dc.OMSetRenderTargets(r); dc.RSSetViewport(new Viewport(0, 0, size, size)); dc.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
    dc.VSSetShader(v); dc.PSSetShader(p); dc.PSSetConstantBuffer(0, b);
    var sw = Stopwatch.StartNew(); dc.Draw(3, 0); dc.CopyResource(c, t);
    var m = dc.Map(c, 0, MapMode.Read); if (size == 104) Console.WriteLine($"{(hole > 0 ? "hole" : "sun")} {size}px: {sw.Elapsed.TotalMilliseconds:F2} ms");
    for (int y = 0; y < size; y++)
    {
        var row = new byte[size * 4]; Marshal.Copy(m.DataPointer + (nint)(y * m.RowPitch), row, 0, row.Length);
        for (int x = 0; x < size; x++) { int i = ((oy + y) * W + ox + x) * 4; int a = 255 - row[x * 4 + 3]; for (int q = 0; q < 3; q++) sheet[i + q] = (byte)Math.Min(255, row[x * 4 + q] + sheet[i + q] * a / 255); }
    }
    dc.Unmap(c, 0);
}

byte[] Compile(string entry, string profile)
{
    var src = File.ReadAllBytes(Path.Combine(dir, "star.hlsl"));
    int hr = D3DCompile(src, src.Length, null, 0, 0, entry, profile, 1 << 15, 0, out var code, out var errors);
    if (hr < 0) throw new InvalidOperationException(errors == 0 ? hr.ToString("X") : System.Text.Encoding.UTF8.GetString(Bytes(errors)));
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
