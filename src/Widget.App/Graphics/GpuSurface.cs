using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using FeatureLevel = Vortice.Direct3D.FeatureLevel;
using AlphaMode = Vortice.DXGI.AlphaMode;
using PixelFormat = Vortice.DCommon.PixelFormat;

namespace Widget.App.Graphics;

/// Картинка, которую рисует видеокарта и сразу показывает Windows, без возврата в память.
sealed class GpuSurface : IDisposable
{
    readonly ID3D11Device _d3d;
    readonly IDXGISwapChain1 _chain;
    readonly IDCompositionDevice _comp;
    readonly IDCompositionTarget _target;
    readonly IDCompositionVisual _visual;
    readonly ID2D1Factory1 _factory;
    readonly ID2D1Device _d2d;
    ID2D1Bitmap1? _buffer;

    public ID2D1DeviceContext Context { get; }
    public ID2D1Factory1 Factory => _factory;
    public ID3D11Device Device => _d3d;
    /// Видеокарты нет, рисует процессор: показываем неподвижную фигуру.
    public bool Software { get; }
    public float Scale { get; private set; }

    public GpuSurface(nint hwnd, int width, int height, float scale, bool forceSoftware = false)
    {
        FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0];
        ID3D11Device? d3d = null;
        // Без лишних потоков драйвера: при запуске ДНК 155 МБ вместо 230, процессор тот же.
        if (!forceSoftware) D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Hardware, DeviceCreationFlags.BgraSupport | DeviceCreationFlags.PreventInternalThreadingOptimizations, levels, out d3d);
        if (d3d is null)
        {
            Software = true;
            D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Warp, DeviceCreationFlags.BgraSupport, levels, out d3d).CheckError();
        }
        _d3d = d3d!;
        try
        {
            using var dxgi = _d3d.QueryInterface<IDXGIDevice>();
            using var adapter = dxgi.GetAdapter();
            using var factory = adapter.GetParent<IDXGIFactory2>();
            _chain = factory.CreateSwapChainForComposition(_d3d, new SwapChainDescription1((uint)width, (uint)height,
                swapEffect: SwapEffect.FlipSequential, alphaMode: AlphaMode.Premultiplied));
            _factory = D2D1.D2D1CreateFactory<ID2D1Factory1>();
            _d2d = _factory.CreateDevice(dxgi);
            Context = _d2d.CreateDeviceContext(DeviceContextOptions.None);
            _comp = DComp.DCompositionCreateDevice<IDCompositionDevice>(dxgi);
            _comp.CreateTargetForHwnd(hwnd, true, out _target).CheckError();
            _visual = _comp.CreateVisual();
            _visual.SetContent(_chain);
            _target.SetRoot(_visual);
            _comp.Commit();
            Attach(scale);
        }
        // Не создалось что-то дальше – отдаём уже созданное: виджет будет пробовать снова, и память бы росла.
        catch { _buffer?.Dispose(); Context?.Dispose(); _d2d?.Dispose(); _factory?.Dispose(); _visual?.Dispose(); _target?.Dispose(); _comp?.Dispose(); _chain?.Dispose(); _d3d.Dispose(); throw; }
    }

    void Attach(float scale)
    {
        Scale = scale;
        using var surface = _chain.GetBuffer<IDXGISurface>(0);
        _buffer = Context.CreateBitmapFromDxgiSurface(surface, new BitmapProperties1(
            new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96 * scale, 96 * scale,
            BitmapOptions.Target | BitmapOptions.CannotDraw));
        Context.SetDpi(96 * scale, 96 * scale);
        Context.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;
    }

    public void Resize(int width, int height, float scale)
    {
        Context.Target = null;
        _buffer?.Dispose();
        _chain.ResizeBuffers(0, (uint)width, (uint)height, Format.Unknown, SwapChainFlags.None).CheckError();
        Attach(scale);
    }

    /// Рисует кадр. false – видеоустройство потеряно, всё нужно создать заново.
    public bool Draw(Action<ID2D1DeviceContext> paint)
    {
        Context.Target = _buffer;
        Context.BeginDraw();
        Context.Clear(new Vortice.Mathematics.Color4(0, 0, 0, 0));
        paint(Context);
        if (Context.EndDraw().Failure) return false;
        return _chain.Present(1, PresentFlags.None).Success;
    }

    /// Отдаёт временную память драйвера. Вызывается, когда рисовать пока не нужно.
    public void Trim()
    {
        Context.Target = null;
        _d2d.ClearResources(0);
        _d3d.ImmediateContext.ClearState();
        _d3d.ImmediateContext.Flush();
        using var dxgi = _d3d.QueryInterfaceOrNull<IDXGIDevice3>();
        dxgi?.Trim();
    }

    public void Dispose()
    {
        Context.Target = null;
        _buffer?.Dispose(); Context.Dispose(); _d2d.Dispose(); _factory.Dispose();
        _visual.Dispose(); _target.Dispose(); _comp.Dispose(); _chain.Dispose(); _d3d.Dispose();
    }
}
