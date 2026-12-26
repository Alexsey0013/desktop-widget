using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Widget.App.Graphics;

static class Grain
{
    /// Кубик случайных чисел для star.hlsl. Числа те же, что раньше считала сама видеокарта.
    public static ID3D11ShaderResourceView Cube(ID3D11Device d)
    {
        const int n = 64; var g = new ushort[n * n * n];
        static float F(float x) => x - MathF.Floor(x);
        for (int z = 0; z < n; z++)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float a = F(x * .1031f), b = F(y * .1031f), c = F(z * .1031f), k = a * (b + 33.33f) + b * (c + 33.33f) + c * (a + 33.33f);
                    g[(z * n + y) * n + x] = (ushort)(F((a + b + 2 * k) * (c + k)) * 65535);
                }
        unsafe
        {
            fixed (ushort* p = g)
            {
                using var t = d.CreateTexture3D(new Texture3DDescription(Format.R16_UNorm, n, n, n, 1, BindFlags.ShaderResource, ResourceUsage.Immutable), new SubresourceData((nint)p, n * 2, n * n * 2));
                return d.CreateShaderResourceView(t);
            }
        }
    }
}
