using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Widget.Core.Layout;
using static System.MathF;

namespace Widget.App.Looks.Sphere;

/// Кристалл: место на экране от середины сферы и половина высоты в радиусах, глубина, цвет, яркость и номер формы из Shape; −1 – гранёный осколок.
readonly record struct SceneGem(Vector2 At, float Depth, float Half, Vector3 Color, float Lit, int Shape = -1);

/// Кольцо для видеокарты: два наклона, поворот вокруг своей оси, радиус и полуширина в радиусах сферы, цвет света и насколько оно разгорелось.
readonly record struct SceneRing(float TiltX, float TiltY, float Radius, float Half, Vector3 Color, float Lit, float Turn = 0, float Dim = 1, float Word = 0);

/// Объёмная сфера одной картинкой: кольца, ось, ядро, орбиты, луч, осколки. Всё считает видеокарта по sphere.hlsl,
/// процессор передаёт только наклоны и время. Кто кого заслоняет, решает буфер глубины.
sealed class SphereScene : IDisposable
{
    /// Края картинки в радиусах сферы от её середины.
    public const float HalfWidth = 1.36f, Top = 1.36f, Bottom = -1.62f;
    const int RingCount = 5, Turns = 96, Wires = 6, Shards = 11, Sparks = 46;
    public const int MostGems = 64;

    [StructLayout(LayoutKind.Sequential)] struct GpuRing { public Vector4 A, B, C; }
    [StructLayout(LayoutKind.Sequential)] struct Values { public Vector4 Frame, View; public GpuRing R0, R1, R2, R3, R4; public Vector4 Extra; public GpuGems Gems; }
    [StructLayout(LayoutKind.Sequential)] struct GpuGem { public Vector4 A, B, C; }
    [System.Runtime.CompilerServices.InlineArray(MostGems)] struct GpuGems { GpuGem _first; }

    readonly ID3D11DeviceContext _dc;
    readonly List<IDisposable> _own = [];
    readonly ID3D11VertexShader _ringVs, _lineVs, _axisVs, _shardVs, _flatVs, _hazeVs, _fullVs, _heartVs, _gemVs, _glyphVs;
    readonly ID3D11PixelShader _ringPs, _linePs, _axisPs, _shardPs, _flatPs, _hazePs, _pickPs, _blurX, _blurY, _addPs, _copyPs, _heartPs, _gemPs, _glyphPs;
    readonly ID3D11InputLayout _ringIn, _axisIn;
    readonly ID3D11Buffer _values, _ring, _axis, _shard, _gem;
    readonly int _ringN, _axisN, _shardN, _gemN;
    readonly ID3D11Texture2D _wide;
    readonly ID3D11RenderTargetView _view;
    readonly ID3D11DepthStencilView _deep;
    readonly ID3D11DepthStencilState _write, _test, _same;
    readonly ID3D11BlendState _blend;
    readonly ID3D11RenderTargetView _final, _smallA, _smallB, _hazeTo, _heartTo;
    readonly ID3D11ShaderResourceView _seen, _seenA, _seenB, _haze, _heart;
    readonly ID3D11SamplerState _soft, _wrap, _fine;
    readonly ID3D11ShaderResourceView _noise, _names, _shapes;
    readonly ID3D11Texture2D _namesAt, _shapesAt;
    public const int MostShapes = 48;
    /// Размер картинки с названиями: по строке на кольцо.
    public const int NamesW = 1024, NameH = 64;
    readonly int _smallW, _smallH, _heartW, _heartH;
    int _frame;
    readonly ID3D11RasterizerState _raster;
    readonly float _unit;

    public int Width { get; }
    public int Height { get; }
    public int Samples { get; }
    public ID3D11Texture2D Texture { get; }

    /// unit – сколько точек экрана в радиусе сферы, code – собранная программа по имени.
    public SphereScene(ID3D11Device d, float unit, Func<string, byte[]> code)
    {
        (_dc, _unit) = (d.ImmediateContext, unit);
        Width = (int)Ceiling(2 * HalfWidth * unit); Height = (int)Ceiling((Top - Bottom) * unit);
        // На плотных экранах точки мельче, хватает двойного сглаживания: память важнее.
        Samples = Math.Max(Width, Height) > 1200 ? 2 : 4;
        while (Samples > 1 && d.CheckMultisampleQualityLevels(Format.B8G8R8A8_UNorm, (uint)Samples) == 0) Samples /= 2;

        T Own<T>(T x) where T : IDisposable { _own.Add(x); return x; }
        ID3D11VertexShader Vs(string n) => Own(d.CreateVertexShader(code(n)));
        ID3D11PixelShader Ps(string n) => Own(d.CreatePixelShader(code(n)));
        (_ringVs, _lineVs, _axisVs, _shardVs, _flatVs) = (Vs("ring_vs"), Vs("line_vs"), Vs("axis_vs"), Vs("shard_vs"), Vs("flat_vs"));
        (_ringPs, _linePs, _axisPs, _shardPs, _flatPs) = (Ps("ring_ps"), Ps("line_ps"), Ps("axis_ps"), Ps("shard_ps"), Ps("flat_ps"));
        (_hazeVs, _fullVs, _hazePs, _pickPs, _blurX, _blurY, _addPs) = (Vs("haze_vs"), Vs("full_vs"), Ps("haze_ps"), Ps("pick_ps"), Ps("blurx_ps"), Ps("blury_ps"), Ps("add_ps"));
        (_heartVs, _heartPs, _copyPs) = (Vs("heart_vs"), Ps("heart_ps"), Ps("copy_ps"));
        (_gemVs, _gemPs, _glyphVs, _glyphPs) = (Vs("gem_vs"), Ps("gem_ps"), Vs("glyph_vs"), Ps("glyph_ps"));
        _ringIn = Own(d.CreateInputLayout([new("A", 0, Format.R32G32B32A32_Float, 0, 0), new("B", 0, Format.R32G32B32_Float, 16, 0)], code("ring_vs")));
        _axisIn = Own(d.CreateInputLayout([new("A", 0, Format.R32G32B32_Float, 0, 0), new("B", 0, Format.R32G32_Float, 12, 0)], code("axis_vs")));
        _values = Own(d.CreateBuffer(new BufferDescription((uint)System.Runtime.CompilerServices.Unsafe.SizeOf<Values>(), BindFlags.ConstantBuffer)));
        ID3D11Buffer Mesh(float[] v) => Own(d.CreateBuffer(v, BindFlags.VertexBuffer, ResourceUsage.Immutable));
        var ring = RingMesh(); var axis = AxisMesh(); var shard = ShardMesh();
        (_ring, _ringN, _axis, _axisN, _shard, _shardN) = (Mesh(ring), ring.Length / 7, Mesh(axis), axis.Length / 5, Mesh(shard), shard.Length / 5);
        var gem = GemMesh(); (_gem, _gemN) = (Mesh(gem), gem.Length / 7);

        Texture = Own(d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)Width, (uint)Height, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource)));
        _wide = Samples == 1 ? Texture : Own(d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)Width, (uint)Height, 1, 1, BindFlags.RenderTarget, sampleCount: (uint)Samples)));
        _view = Own(d.CreateRenderTargetView(_wide));
        var deep = Own(d.CreateTexture2D(new Texture2DDescription(Format.D24_UNorm_S8_UInt, (uint)Width, (uint)Height, 1, 1, BindFlags.DepthStencil, sampleCount: (uint)Samples)));
        _deep = Own(d.CreateDepthStencilView(deep));
        // Сияние считается в четверть размера: оно мягкое, мелочи там не видны.
        (_smallW, _smallH) = ((Width + 3) / 4, (Height + 3) / 4);
        _final = Samples == 1 ? _view : Own(d.CreateRenderTargetView(Texture)); _seen = Own(d.CreateShaderResourceView(Texture));
        (ID3D11RenderTargetView, ID3D11ShaderResourceView) Small(int w, int h)
        {
            var t = Own(d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource)));
            return (Own(d.CreateRenderTargetView(t)), Own(d.CreateShaderResourceView(t)));
        }
        (_smallA, _seenA) = Small(_smallW, _smallH); (_smallB, _seenB) = Small(_smallW, _smallH); (_hazeTo, _haze) = Small(_smallW, _smallH);
        (_heartW, _heartH) = ((int)Ceiling(1.6f * unit), (int)Ceiling(1.24f * unit)); (_heartTo, _heart) = Small(_heartW, _heartH);
        _soft = Own(d.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp)));
        _wrap = Own(d.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Wrap, TextureAddressMode.Wrap, TextureAddressMode.Wrap)));
        _noise = Own(d.CreateShaderResourceView(Own(Noise(d))));
        _fine = Own(d.CreateSamplerState(new SamplerDescription(Filter.Anisotropic, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp, 0, 4)));
        _namesAt = Own(d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, NamesW, NameH * RingCount, 1, 0, BindFlags.RenderTarget | BindFlags.ShaderResource, miscFlags: ResourceOptionFlags.GenerateMips)));
        _names = Own(d.CreateShaderResourceView(_namesAt));
        _shapesAt = Own(d.CreateTexture2D(new Texture2DDescription(Format.R16G16_Float, Relief.Size, Relief.Size, MostShapes, 1, BindFlags.ShaderResource)));
        _shapes = Own(d.CreateShaderResourceView(_shapesAt));
        _write = Own(d.CreateDepthStencilState(DepthStencilDescription.Default));
        _test = Own(d.CreateDepthStencilState(DepthStencilDescription.DepthRead));
        _same = Own(d.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual)));
        _blend = Own(d.CreateBlendState(new BlendDescription(Blend.One, Blend.InverseSourceAlpha)));
        _raster = Own(d.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { MultisampleEnable = Samples > 1 }));
    }

    static unsafe ID3D11Texture3D Noise(ID3D11Device d)
    {
        const int n = 64; var b = new byte[n * n * n]; new Random(7).NextBytes(b);
        fixed (byte* p = b)
            return d.CreateTexture3D(new Texture3DDescription(Format.R8_UNorm, n, n, n, 1, BindFlags.ShaderResource, ResourceUsage.Immutable), new SubresourceData(p, n, n * n));
    }

    /// Новые названия на кольцах. from – картинка NamesW × NameH·5.
    public void Names(ID3D11Texture2D from) { _dc.CopySubresourceRegion(_namesAt, 0, 0, 0, 0, from, 0); _dc.GenerateMips(_names); }

    /// Форма кристалла номер at: пары расстояний из Relief.Build.
    public void Shape(int at, float[] relief) { var h = Array.ConvertAll(relief, v => (Half)v); _dc.UpdateSubresource(h, _shapesAt, (uint)at, Relief.Size * 4); }

    /// Рисует сферу в Texture. Кристаллы с формой значка идут в начале списка. fade – приглушение колец, heart – яркость ядра, spare – сколько осталось от украшений. Вызывается до начала кадра Direct2D.
    public void Render(float time, ReadOnlySpan<SceneRing> rings, bool gold, float fade = 1, float heart = 1, float spare = 1, ReadOnlySpan<SceneGem> gems = default)
    {
        var v = new Values { Frame = new(time, _unit, gold ? 1 : 0, fade), View = new(HalfWidth, (Top + Bottom) / 2, (Top - Bottom) / 2, heart), Extra = new(spare, 0, 0, 0) };
        int gemCount = Math.Min(MostGems, gems.Length), shaped = 0;
        for (int i = 0; i < gemCount; i++) { var g = gems[i]; v.Gems[i] = new() { A = new(g.At, g.Depth, g.Half), B = new(g.Color, g.Lit), C = new(g.Shape, 0, 0, 0) }; if (g.Shape >= 0) shaped = i + 1; }
        var to = MemoryMarshal.CreateSpan(ref v.R0, RingCount);
        for (int i = 0; i < Math.Min(RingCount, rings.Length); i++)
        {
            var r = rings[i]; to[i] = new() { A = new(r.TiltX, r.TiltY, r.Radius, r.Half), B = new(r.Color, r.Lit), C = new(r.Turn, i, r.Dim, r.Word) };
        }
        _dc.UpdateSubresource(in v, _values);
        _dc.GSSetShader(null); _dc.VSSetConstantBuffer(0, _values); _dc.PSSetConstantBuffer(0, _values); _dc.PSSetSampler(0, _soft); _dc.PSSetSampler(1, _wrap); _dc.PSSetShaderResource(1, _noise);
        _dc.PSSetSampler(2, _fine); _dc.PSSetShaderResource(2, _names); _dc.PSSetShaderResource(3, _shapes);
        _dc.IASetPrimitiveTopology(PrimitiveTopology.TriangleList); _dc.RSSetState(_raster); _dc.OMSetDepthStencilState(null);
        // Дымка мягкая и почти стоит: её картинка маленькая и обновляется изредка.
        if (_frame % 6 == 0) Side(_hazeTo, _smallW, _smallH, _hazeVs, _hazePs, 6);
        Side(_heartTo, _heartW, _heartH, _heartVs, _heartPs, 3);
        _frame++;
        _dc.ClearRenderTargetView(_view, new Color4(0, 0, 0, 0)); _dc.ClearDepthStencilView(_deep, DepthStencilClearFlags.Depth, 1, 0);
        _dc.OMSetRenderTargets(_view, _deep); _dc.OMSetBlendState(_blend); _dc.RSSetViewport(new Viewport(0, 0, Width, Height));

        _dc.OMSetDepthStencilState(_test); _dc.PSSetShaderResource(0, _haze); Flat(_fullVs, _copyPs, 3, 1); _dc.PSSetShaderResource(0, _heart);
        _dc.OMSetDepthStencilState(_write);
        // Сначала только глубина, потом цвет: письмена считаются один раз на точку, а не для каждого закрытого слоя.
        Mesh(_ringIn, _ringVs, null, _ring, 28, _ringN, RingCount);
        Mesh(_axisIn, _axisVs, null, _axis, 20, _axisN, 1);
        _dc.OMSetDepthStencilState(_same);
        Mesh(_ringIn, _ringVs, _ringPs, _ring, 28, _ringN, RingCount);
        Mesh(_axisIn, _axisVs, _axisPs, _axis, 20, _axisN, 1);
        _dc.OMSetDepthStencilState(_test);
        Flat(_flatVs, _flatPs, 6, 2 + Sparks);
        Flat(_lineVs, _linePs, 112 * 6, RingCount * 2 + Wires);
        Mesh(_axisIn, _shardVs, _shardPs, _shard, 20, _shardN, Shards);
        // Кристаллы – последними и с глубиной: они стоят перед кольцами и заслоняют друг друга.
        if (gemCount > 0) { _dc.OMSetDepthStencilState(_write); Mesh(_ringIn, _gemVs, _gemPs, _gem, 28, _gemN, gemCount); if (shaped > 0) Flat(_glyphVs, _glyphPs, 6, shaped); }

        _dc.OMSetRenderTargets((ID3D11RenderTargetView?)null!);
        if (Samples > 1) _dc.ResolveSubresource(Texture, 0, _wide, 0, Format.B8G8R8A8_UNorm);

        _dc.OMSetDepthStencilState(null); _dc.OMSetBlendState(null); _dc.RSSetViewport(new Viewport(0, 0, _smallW, _smallH));
        Pass(_smallA, _seen, _pickPs); Pass(_smallB, _seenA, _blurX); Pass(_smallA, _seenB, _blurY);
        _dc.OMSetBlendState(_blend); _dc.RSSetViewport(new Viewport(0, 0, Width, Height)); Pass(_final, _seenA, _addPs);
    }

    void Side(ID3D11RenderTargetView to, int w, int h, ID3D11VertexShader vs, ID3D11PixelShader ps, int n)
    {
        _dc.PSSetShaderResource(0, null!); _dc.OMSetRenderTargets(to); _dc.OMSetBlendState(null); _dc.RSSetViewport(new Viewport(0, 0, w, h)); Flat(vs, ps, n, 1);
    }

    void Pass(ID3D11RenderTargetView to, ID3D11ShaderResourceView from, ID3D11PixelShader ps)
    {
        _dc.OMSetRenderTargets(to); _dc.PSSetShaderResource(0, from); Flat(_fullVs, ps, 3, 1);
        _dc.PSSetShaderResource(0, null!); _dc.OMSetRenderTargets((ID3D11RenderTargetView?)null!);
    }

    void Mesh(ID3D11InputLayout how, ID3D11VertexShader vs, ID3D11PixelShader? ps, ID3D11Buffer b, uint stride, int n, int copies)
    {
        _dc.IASetInputLayout(how); _dc.IASetVertexBuffer(0, b, stride); _dc.VSSetShader(vs); _dc.PSSetShader(ps!); _dc.DrawInstanced((uint)n, (uint)copies, 0, 0);
    }

    void Flat(ID3D11VertexShader vs, ID3D11PixelShader ps, int n, int copies)
    {
        _dc.IASetInputLayout(null); _dc.VSSetShader(vs); _dc.PSSetShader(ps); _dc.DrawInstanced((uint)n, (uint)copies, 0, 0);
    }

    /// Лента с утопленным желобом снаружи и внутри и три массивных замка. Вершина: угол, радиус, ширина, вид, нормаль.
    static float[] RingMesh()
    {
        var m = new List<float>();
        Vector2[] band = [new(0, -.96f), new(0, -.76f), new(-.010f, -.69f), new(-.010f, .69f), new(0, .76f), new(0, .96f), new(-.007f, 1.03f), new(-.050f, 1.03f),
            new(-.057f, .96f), new(-.057f, .76f), new(-.049f, .69f), new(-.049f, -.69f), new(-.057f, -.76f), new(-.057f, -.96f), new(-.050f, -1.03f), new(-.007f, -1.03f)];
        Vector2[] block = [new(.018f, -.86f), new(.018f, .86f), new(.004f, 1.16f), new(-.056f, 1.16f), new(-.068f, .86f), new(-.068f, -.86f), new(-.056f, -1.16f), new(.004f, -1.16f)];
        void Add(float a, Vector2 p, float kind, float nr, float nz, float nt) => m.AddRange([a, p.X, p.Y, kind, nr, nz, nt]);
        void Sweep(Vector2[] shape, float from, float to, int steps, float kind)
        {
            for (int k = 0; k < shape.Length; k++)
            {
                Vector2 p = shape[k], q = shape[(k + 1) % shape.Length], e = q - p;   // нормаль наружу: (dШирина, −dРадиус)
                for (int i = 0; i < steps; i++)
                {
                    float a = from + (to - from) * i / steps, b = from + (to - from) * (i + 1) / steps;
                    foreach (var (at, s) in new[] { (a, p), (b, p), (a, q), (a, q), (b, p), (b, q) }) Add(at, s, kind, e.Y, -e.X, 0);
                }
            }
        }
        Sweep(band, 0, 2 * PI, Turns, 0);
        for (int c = 0; c < 3; c++)
        {
            float mid = 2 * PI * c / 3, half = .085f; Sweep(block, mid - half, mid + half, 5, 1);
            foreach (var end in new[] { -1, 1 })
                for (int k = 1; k + 1 < block.Length; k++) foreach (var s in new[] { block[0], block[k], block[k + 1] }) Add(mid + end * half, s, 1, 0, 0, end);
        }
        return [.. m];
    }

    /// Ось и два наконечника – тела вращения. Вершина: угол, радиус, высота, нормаль.
    static float[] AxisMesh()
    {
        var m = new List<float>(); const int around = 48;
        Vector2[] top = [new(.05f, .375f), new(.115f, .40f), new(.12f, .475f), new(.095f, .495f), new(.07f, .50f), new(.065f, .545f), new(.035f, .56f), new(.030f, .62f), new(.018f, .635f), new(.018f, 1.03f), new(.10f, 1.035f), new(.135f, 1.06f), new(.135f, 1.085f), new(.105f, 1.10f), new(.105f, 1.155f), new(.075f, 1.175f),
            new(.045f, 1.18f), new(.04f, 1.215f), new(.022f, 1.23f), new(.015f, 1.26f), new(.001f, 1.31f)];
        Vector2[] low = [new(.05f, .375f), new(.115f, .40f), new(.12f, .475f), new(.095f, .495f), new(.07f, .50f), new(.065f, .545f), new(.035f, .56f), new(.030f, .62f), new(.018f, .635f), new(.018f, 1.03f), new(.09f, 1.035f), new(.15f, 1.06f), new(.155f, 1.085f), new(.12f, 1.10f), new(.115f, 1.155f), new(.085f, 1.18f), new(.06f, 1.185f), new(.045f, 1.22f), new(.001f, 1.275f)];
        void Turned(Vector2[] p, int sign)
        {
            for (int k = 0; k + 1 < p.Length; k++)
            {
                var e = p[k + 1] - p[k]; float nr = e.Y, ny = -e.X * sign;
                for (int i = 0; i < around; i++)
                {
                    float a = 2 * PI * i / around, b = 2 * PI * (i + 1) / around;
                    foreach (var (at, s) in new[] { (a, p[k]), (b, p[k]), (a, p[k + 1]), (a, p[k + 1]), (b, p[k]), (b, p[k + 1]) }) m.AddRange([at, s.X, s.Y * sign, nr, ny]);
                }
            }
        }
        Turned(top, 1); Turned(low, -1);
        return [.. m];
    }

    /// Вытянутый восьмигранник. Вершина: место, номер грани и номер угла.
    static float[] ShardMesh()
    {
        var m = new List<float>();
        for (int f = 0; f < 8; f++)
        {
            int x = (f & 1) != 0 ? 1 : -1, y = (f & 2) != 0 ? 1 : -1, z = (f & 4) != 0 ? 1 : -1;
            m.AddRange([x, 0, 0, f, 0, 0, y, 0, f, 1, 0, 0, z, f, 2]);
        }
        return [.. m];
    }

    /// Шестигранная призма с двумя остриями. Вершина: место, край грани (−1…1), нормаль.
    static float[] GemMesh()
    {
        var m = new List<float>(); const float r = .56f, belt = .46f;
        for (int k = 0; k < 6; k++)
        {
            float a = k * PI / 3, b = a + PI / 3, mid = a + PI / 6, flat = r * Cos(PI / 6);
            Vector2 p = new(Cos(a) * r, Sin(a) * r), q = new(Cos(b) * r, Sin(b) * r);
            void Add(float x, float y, float z, float edge, float ny) => m.AddRange([x, y, z, edge, Cos(mid), ny, Sin(mid)]);
            foreach (var (s, y, e) in new[] { (p, -belt, -1f), (q, -belt, 1), (p, belt, -1), (p, belt, -1), (q, -belt, 1), (q, belt, 1) }) Add(s.X, y, s.Y, e, 0);
            float slope = flat / (1 - belt);
            foreach (var up in new[] { 1, -1 }) { Add(p.X, belt * up, p.Y, -1, slope * up); Add(q.X, belt * up, q.Y, 1, slope * up); Add(0, up, 0, 0, slope * up); }
        }
        return [.. m];
    }

    public void Dispose() { for (int i = _own.Count; i-- > 0;) _own[i].Dispose(); }
}
