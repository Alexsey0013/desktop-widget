using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Widget.App.Graphics;
using Widget.Core.Layout;
using Blend = Vortice.Direct3D11.Blend;
using BlendDescription = Vortice.Direct3D11.BlendDescription;
using FillMode = Vortice.Direct3D11.FillMode;
using InputElementDescription = Vortice.Direct3D11.InputElementDescription;

namespace Widget.App.Looks.Tree;

/// Объёмное дерево: рисует видеокарта по tree.hlsl в свою картинку. Процессор передаёт только поворот, время и цвета веток.
sealed class TreeScene : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] readonly record struct FibreData(Vector4 A, Vector4 B, Vector4 T, Vector4 G, Vector4 H, Vector4 S0, Vector4 S1);
    [StructLayout(LayoutKind.Sequential)] readonly record struct LeafData(Vector4 P, Vector4 L, Vector2 N);

    readonly ID3D11DeviceContext _dc;
    readonly List<IDisposable> _own = [];
    readonly ID3D11VertexShader _leafV, _fibreV, _glowV, _ringV, _coverV;
    readonly ID3D11PixelShader _leafP, _fibreP, _glowP, _ringP, _coverP;
    readonly ID3D11DepthStencilView _softDepth;
    readonly ID3D11InputLayout _leafIn, _fibreIn;
    readonly ID3D11Buffer _leaves, _corners, _quad, _thick, _fibres, _glow, _values;
    readonly ID3D11Texture2D _smooth, _texture;
    readonly ID3D11RenderTargetView _view;
    // Свечение рисуется отдельно, в половину размера.
    readonly ID3D11RenderTargetView _softView, _final;
    readonly ID3D11ShaderResourceView _soft;
    readonly ID3D11SamplerState _linear;
    readonly ID3D11DepthStencilView _depth;
    readonly ID3D11BlendState _add;
    readonly ID3D11DepthStencilState _solid, _behind, _free;
    readonly ID3D11RasterizerState _both;
    readonly Vector4[] _data = new Vector4[22];
    readonly int _w, _h; readonly uint _leafCount, _fibreCount, _glowCount, _thickCount;

    public ID2D1Bitmap1 Picture { get; }
    /// Для замеров (tools/Tree parts): вызывается после каждой части рисования.
    public Action<string>? Passed { get; set; }

    T Own<T>(T x) where T : IDisposable { _own.Add(x); return x; }

    public TreeScene(GpuSurface surface, float width, float height)
    {
        var d = surface.Device; _dc = d.ImmediateContext;
        (_w, _h) = ((int)MathF.Ceiling(width * surface.Scale), (int)MathF.Ceiling(height * surface.Scale));
        // На крупном масштабе точки мелкие: половины проб хватает, а память вдвое меньше.
        uint samples = surface.Scale > 1.5f ? 2u : 4u;
        while (samples > 1 && d.CheckMultisampleQualityLevels(Format.B8G8R8A8_UNorm, samples) == 0) samples /= 2;

        byte[] leaf = Code("leafv"), fibre = Code("fibrev");
        _leafV = Own(d.CreateVertexShader(leaf)); _fibreV = Own(d.CreateVertexShader(fibre)); _glowV = Own(d.CreateVertexShader(Code("glowv"))); _ringV = Own(d.CreateVertexShader(Code("ringv")));
        _leafP = Own(d.CreatePixelShader(Code("leafp"))); _fibreP = Own(d.CreatePixelShader(Code(d.FeatureLevel >= Vortice.Direct3D.FeatureLevel.Level_11_0 ? "fibrep" : "fibreold"))); _glowP = Own(d.CreatePixelShader(Code("glowp"))); _ringP = Own(d.CreatePixelShader(Code("ringp")));
        _coverV = Own(d.CreateVertexShader(Code("coverv"))); _coverP = Own(d.CreatePixelShader(Code("coverp")));
        InputElementDescription Each(string name, uint at) => new(name, 0, Format.R32G32B32A32_Float, at, 0, InputClassification.PerInstanceData, 1);
        _leafIn = Own(d.CreateInputLayout([Each("P", 0), Each("L", 16), new("N", 0, Format.R32G32_Float, 32, 0, InputClassification.PerInstanceData, 1)], leaf));
        _fibreIn = Own(d.CreateInputLayout([Each("A", 0), Each("B", 16), Each("T", 32), Each("G", 48), Each("H", 64), Each("S", 80), Each("R", 96)], fibre));

        LeafData[] leaves = [.. TreeShape.Leaves.Select(l => new LeafData(new(l.P, l.Size), new(l.Turn, l.Tilt, l.Tone, l.Group), Tint(l.P)))];
        FibreData[] fibres = [.. TreeShape.Fibres.Select(f => new FibreData(new(f.A, f.WideA), new(f.B, f.WideB), new(f.From, f.To, f.Tone, f.Phase), new(f.Group, f.AlongA.X, f.AlongA.Y, f.AlongA.Z), new(f.AlongB, f.Lines), new(f.SideA, f.WayA), new(f.SideB, f.WayB)))];
        _leafCount = (uint)leaves.Length;
        var solid = fibres.Where(f => f.T.Y < 1.5f).ToArray(); _fibreCount = (uint)solid.Length;
        // Свечение прячется за стволом и ветвями; тонкие нитки его всё равно не закрывают.
        var thick = solid.Where(f => MathF.Max(f.A.W, f.B.W) > .010f).ToArray(); _thickCount = (uint)thick.Length; _thick = Own(d.CreateBuffer(thick, BindFlags.VertexBuffer));
        FibreData[] glow = fibres; _glowCount = (uint)glow.Length;
        _glow = Own(d.CreateBuffer(glow, BindFlags.VertexBuffer)); _quad = Own(d.CreateBuffer(new ushort[] { 0, 1, 2, 2, 1, 3 }, BindFlags.IndexBuffer)); _corners = Own(d.CreateBuffer(new ushort[] { 0, 2, 4, 6, 10, 8 }, BindFlags.IndexBuffer));
        _leaves = Own(d.CreateBuffer(leaves, BindFlags.VertexBuffer)); _fibres = Own(d.CreateBuffer(solid, BindFlags.VertexBuffer));
        _values = Own(d.CreateBuffer(new BufferDescription((uint)(_data.Length * 16), BindFlags.ConstantBuffer)));

        _smooth = Own(d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)_w, (uint)_h, 1, 1, BindFlags.RenderTarget, sampleCount: samples)));
        _view = Own(d.CreateRenderTargetView(_smooth));
        var deep = Own(d.CreateTexture2D(new Texture2DDescription(Format.D24_UNorm_S8_UInt, (uint)_w, (uint)_h, 1, 1, BindFlags.DepthStencil, sampleCount: samples)));
        _depth = Own(d.CreateDepthStencilView(deep));
        _texture = Own(d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)_w, (uint)_h, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)));
        _linear = Own(d.CreateSamplerState(new SamplerDescription(Vortice.Direct3D11.Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp)));
        var soft = Own(d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)(_w + 1) / 2, (uint)(_h + 1) / 2, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)));
        _soft = Own(d.CreateShaderResourceView(soft)); _softView = Own(d.CreateRenderTargetView(soft)); _final = Own(d.CreateRenderTargetView(_texture));
        _softDepth = Own(d.CreateDepthStencilView(Own(d.CreateTexture2D(new Texture2DDescription(Format.D24_UNorm_S8_UInt, (uint)(_w + 1) / 2, (uint)(_h + 1) / 2, 1, 1, BindFlags.DepthStencil)))));
        _add = Own(d.CreateBlendState(new BlendDescription(Blend.One, Blend.One, Blend.One, Blend.InverseSourceAlpha)));
        _solid = Own(d.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.All, ComparisonFunction.LessEqual)));
        _behind = Own(d.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual)));
        _free = Own(d.CreateDepthStencilState(new DepthStencilDescription(false, DepthWriteMask.Zero, ComparisonFunction.Always)));
        _both = Own(d.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { MultisampleEnable = true, DepthClipEnable = true }));

        using var dxgi = _texture.QueryInterface<IDXGISurface>();
        Picture = surface.Context.CreateBitmapFromDxgiSurface(dxgi, new BitmapProperties1(
            new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96 * surface.Scale, 96 * surface.Scale, BitmapOptions.None));
    }

    /// Вызывается до начала кадра Direct2D. groups – цвет и состояние каждой ветки и корня, последняя – ствол.
    public void Render(TreeLayout l, float scale, Vector3 main, Vector3 foliage, Vector3 hot, Vector3 hull, ReadOnlySpan<Vector4> groups)
    {
        float w = _w / scale, h = _h / scale, yaw = l.Yaw;
        _data[0] = new(MathF.Cos(yaw), MathF.Sin(yaw), MathF.Cos(TreeLayout.Pitch), MathF.Sin(TreeLayout.Pitch));
        _data[1] = new(TreeLayout.FigureWidth / 2 / w, l.Ground / h, l.S / w, l.S / h);
        _data[2] = new(l.Time, l.S * scale, TreeLayout.Eye, TreeLayout.Pivot);
        (_data[3], _data[4], _data[5], _data[6]) = (new(main, 1), new(foliage, 1), new(hot, 1), new(hull, 1));
        groups.CopyTo(_data.AsSpan(7));
        _dc.UpdateSubresource(_data, _values);

        _dc.ClearRenderTargetView(_view, new Color4(0, 0, 0, 0)); _dc.ClearDepthStencilView(_depth, DepthStencilClearFlags.Depth, 1, 0);
        _dc.OMSetRenderTargets(_view, _depth); _dc.RSSetState(_both); _dc.RSSetViewport(new Viewport(0, 0, _w, _h));
        _dc.IASetPrimitiveTopology(PrimitiveTopology.TriangleList); _dc.GSSetShader(null);
        _dc.VSSetConstantBuffer(0, _values); _dc.PSSetConstantBuffer(0, _values);

        _dc.OMSetBlendState(null); _dc.OMSetDepthStencilState(_solid);
        _dc.IASetInputLayout(_fibreIn); _dc.IASetVertexBuffer(0, _fibres, 112); _dc.VSSetShader(_fibreV); _dc.PSSetShader(_fibreP); _dc.IASetIndexBuffer(_quad, Format.R16_UInt, 0); _dc.DrawIndexedInstanced(6, _fibreCount, 0, 0, 0); Passed?.Invoke("ствол, ветви, корни");
        _dc.IASetInputLayout(_leafIn); _dc.IASetVertexBuffer(0, _leaves, 40); _dc.VSSetShader(_leafV); _dc.PSSetShader(_leafP); _dc.IASetIndexBuffer(_corners, Format.R16_UInt, 0); _dc.DrawIndexedInstanced(6, _leafCount, 0, 0, 0); Passed?.Invoke("листва");
        // Круги складываются с тем, что под ними, и прячутся за корнями.
        _dc.OMSetBlendState(_add); _dc.OMSetDepthStencilState(_behind);
        _dc.IASetInputLayout(null); _dc.VSSetShader(_ringV); _dc.PSSetShader(_ringP); _dc.Draw(2400, 0); Passed?.Invoke("круги");

        _dc.OMSetRenderTargets((ID3D11RenderTargetView?)null!); _dc.OMSetBlendState(null); _dc.OMSetDepthStencilState(null); _dc.RSSetState(null);
        _dc.ResolveSubresource(_texture, 0, _smooth, 0, Format.B8G8R8A8_UNorm); Passed?.Invoke("сглаживание краёв");
        // Свечение: сначала вчерне глубина толстых ветвей, потом ореолы, потом всё это поверх готового дерева.
        _dc.ClearRenderTargetView(_softView, new Color4(0, 0, 0, 0)); _dc.ClearDepthStencilView(_softDepth, DepthStencilClearFlags.Depth, 1, 0); _dc.OMSetRenderTargets(_softView, _softDepth); _dc.OMSetBlendState(_add); _dc.OMSetDepthStencilState(_solid); _dc.RSSetState(_both);
        _dc.RSSetViewport(new Viewport(0, 0, _w / 2f, _h / 2f));
        _dc.IASetInputLayout(_fibreIn); _dc.IASetVertexBuffer(0, _thick, 112); _dc.VSSetShader(_fibreV); _dc.PSSetShader(null); _dc.IASetIndexBuffer(_quad, Format.R16_UInt, 0); _dc.DrawIndexedInstanced(6, _thickCount, 0, 0, 0); Passed?.Invoke("глубина для свечения");
        _dc.OMSetDepthStencilState(_behind); Glow();
        _dc.OMSetRenderTargets(_final); _dc.OMSetDepthStencilState(_free); _dc.RSSetViewport(new Viewport(0, 0, _w, _h)); _dc.PSSetShaderResource(0, _soft); _dc.PSSetSampler(0, _linear);
        _dc.IASetInputLayout(null); _dc.VSSetShader(_coverV); _dc.PSSetShader(_coverP); _dc.Draw(3, 0); Passed?.Invoke("наложение свечения");
        _dc.PSSetShaderResource(0, null!); _dc.OMSetRenderTargets((ID3D11RenderTargetView?)null!); _dc.OMSetBlendState(null); _dc.OMSetDepthStencilState(null); _dc.RSSetState(null);
    }

    void Glow()
    {
        _dc.IASetInputLayout(_fibreIn); _dc.IASetVertexBuffer(0, _glow, 112); _dc.VSSetShader(_glowV); _dc.PSSetShader(_glowP);
        _dc.IASetIndexBuffer(_quad, Format.R16_UInt, 0); _dc.DrawIndexedInstanced(6, _glowCount, 0, 0, 0); Passed?.Invoke("свечение");
    }

    /// Узор листвы: где крона отливает цветом ствола и где купы светлее. Те же формулы, что hash и noise в tree.hlsl.
    static Vector2 Tint(Vector3 p)
    {
        static float F(float v) => v - MathF.Floor(v);
        static float Hash(float x, float y) { x = F(x * .1031f); y = F(y * .1030f); float d = x * (y + 33.33f) + y * (x + 33.33f); x += d; y += d; return F((x + y) * x); }
        static float Noise(float x, float y)
        {
            float a = MathF.Floor(x), b = MathF.Floor(y), u = x - a, v = y - b; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
            return float.Lerp(float.Lerp(Hash(a, b), Hash(a + 1, b), u), float.Lerp(Hash(a, b + 1), Hash(a + 1, b + 1), u), v);
        }
        float t = Math.Clamp((Noise(p.X * 2.7f + p.Y * 3.1f + 5, p.Z * 2.7f + p.Y * 3.1f + 5) - .62f) / .16f, 0, 1);
        return new(t * t * (3 - 2 * t), Noise(p.X * 5.1f + p.Y * 6.3f, p.Z * 5.1f + p.Y * 6.3f));
    }

    static byte[] Code(string kind)
    {
        using var s = typeof(TreeScene).Assembly.GetManifestResourceStream($"tree-{kind}.cso")!; var m = new MemoryStream(); s.CopyTo(m); return m.ToArray();
    }

    public void Dispose() { Picture.Dispose(); for (int i = _own.Count - 1; i >= 0; i--) _own[i].Dispose(); }
}
