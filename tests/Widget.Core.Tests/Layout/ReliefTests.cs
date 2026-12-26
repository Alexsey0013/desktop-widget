using System.Numerics;
using Widget.Core.Layout;

namespace Widget.Core.Tests.Layout;

public class ReliefTests
{
    static readonly Vector2[] Square = [new(4, 4), new(20, 4), new(20, 20), new(4, 20), new(4, 4)];

    /// Точка по сетке значка 24×24.
    static (float Body, float Line) At(float[] r, float x, float y)
    {
        int Cell(float v) => (int)(((v - 12) / 12 / Relief.Reach + 1) / 2 * Relief.Size); int i = (Cell(y) * Relief.Size + Cell(x)) * 2; return (r[i], r[i + 1]);
    }

    [Fact]
    public void Замкнутый_контур_становится_сплошным_а_открытый_остаётся_линией()
    {
        Assert.True(At(Relief.Build([Square]), 12, 12).Body < 0);
        Vector2[] angle = [new(4, 4), new(4, 20), new(20, 20)];
        Assert.True(At(Relief.Build([angle]), 8, 16).Body > 0); Assert.True(At(Relief.Build([angle], whole: true), 8, 16).Body < 0);
        Assert.True(At(Relief.Build([angle]), 4, 12).Body < 0);
    }

    [Fact]
    public void Расстояние_до_линии_верное_и_края_картинки_пусты()
    {
        var r = Relief.Build([Square]);
        Assert.Equal(8 / 12f, At(r, 12, 12).Line, .02f); Assert.Equal(0, At(r, 4, 12).Line, .02f);
        for (int i = 0; i < Relief.Size; i++) foreach (var at in new[] { i, i * Relief.Size, i * Relief.Size + Relief.Size - 1, (Relief.Size - 1) * Relief.Size + i }) Assert.True(r[at * 2] > 0);
    }
}
