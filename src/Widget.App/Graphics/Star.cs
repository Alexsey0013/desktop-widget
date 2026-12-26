using System.IO;
using System.Runtime.InteropServices;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Widget.App.Graphics;

/// Объёмное светило над фигурой: солнце или чёрная дыра. Считает видеокарта по star.hlsl, процессор не занят.
sealed class Star : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Values { public float Time, Hot, Hole, Pixels; }

    readonly ID3D11DeviceContext _dc;
    readonly ID3D11VertexShader _vs;
    readonly ID3D11PixelShader _ps;
    readonly ID3D11Buffer _values;
    readonly ID3D11Texture2D _texture;
    readonly ID3D11RenderTargetView _view;
    readonly ID3D11ShaderResourceView _grain;
    readonly ID3D11SamplerState _wrap;
    readonly int _size;
    float _hot, _last = -1;

    public ID2D1Bitmap1 Picture { get; }

    public Star(GpuSurface surface, float size)
    {
        var d = surface.Device; _dc = d.ImmediateContext;
        _size = (int)MathF.Ceiling(size * surface.Scale);
        _vs = d.CreateVertexShader(Code("vs")); _ps = d.CreatePixelShader(Code("ps"));
        _values = d.CreateBuffer(new BufferDescription(16, BindFlags.ConstantBuffer));
        _texture = d.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)_size, (uint)_size, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
        _view = d.CreateRenderTargetView(_texture);
        _grain = Grain.Cube(d); _wrap = d.CreateSamplerState(new SamplerDescription(Vortice.Direct3D11.Filter.MinMagMipLinear, TextureAddressMode.Wrap, TextureAddressMode.Wrap, TextureAddressMode.Wrap));
        using var dxgi = _texture.QueryInterface<IDXGISurface>();
        Picture = surface.Context.CreateBitmapFromDxgiSurface(dxgi, new BitmapProperties1(
            new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96 * surface.Scale, 96 * surface.Scale, BitmapOptions.None));
    }

    /// Вызывается до начала кадра Direct2D: устройство у них общее.
    public void Render(float time, bool hot, bool hole)
    {
        // Солнце меняется медленно: 15 раз в секунду глазу хватает, а видеокарте вдвое легче. Кольцо дыры летит, ему нужны все кадры.
        if (!hole && time >= _last && time - _last < .05f) return;
        _last = time;
        _hot += ((hot ? 1 : 0) - _hot) * .4f;
        var v = new Values { Time = time, Hot = _hot, Hole = hole ? 1 : 0, Pixels = _size / 2f };
        _dc.UpdateSubresource(in v, _values);
        _dc.OMSetRenderTargets(_view);
        _dc.OMSetBlendState(null); _dc.OMSetDepthStencilState(null); _dc.RSSetState(null); _dc.GSSetShader(null);
        _dc.RSSetViewport(new Viewport(0, 0, _size, _size));
        _dc.IASetInputLayout(null); _dc.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _dc.VSSetShader(_vs); _dc.PSSetShader(_ps); _dc.PSSetConstantBuffer(0, _values);
        _dc.PSSetShaderResource(0, _grain); _dc.PSSetSampler(0, _wrap);
        _dc.Draw(3, 0);
        _dc.OMSetRenderTargets((ID3D11RenderTargetView?)null!);
    }

    // Дефис в имени нужен: «.ps.» сборка принимает за язык пушту и выносит файл.
    // Собрано заранее инструментом tools/Star: на лету это несколько секунд.
    static byte[] Code(string kind)
    {
        using var s = typeof(Star).Assembly.GetManifestResourceStream($"star-{kind}.cso")!; var m = new MemoryStream(); s.CopyTo(m); return m.ToArray();
    }

    public void Dispose() { Picture.Dispose(); _grain.Dispose(); _wrap.Dispose(); _view.Dispose(); _texture.Dispose(); _values.Dispose(); _ps.Dispose(); _vs.Dispose(); }
}
