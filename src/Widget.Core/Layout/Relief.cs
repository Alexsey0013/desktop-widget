using System.Numerics;

namespace Widget.Core.Layout;

/// Форма кристалла по линиям значка: для каждой точки – расстояние до края тела (внутри меньше нуля) и до ближайшей линии.
/// Тело – это сами линии, ставшие толстыми, и всё, что они обводят. Расстояния в половинах сетки значка.
public static class Relief
{
    /// Точек в стороне картинки; сколько половин сетки она захватывает от середины; полуширина линии.
    public const int Size = 128;
    public const float Reach = 1.2f, Line = 1.55f / 12;
    /// Почти сошедшийся контур (окошко камеры, горлышко колбы) считается замкнутым.
    const float Gap = 3.6f;

    /// lines – линии на сетке 24×24, whole – заливать и разомкнутые контуры. Ответ: пары чисел построчно.
    public static float[] Build(Vector2[][] lines, bool whole = false)
    {
        var to = new float[Size * Size * 2]; var solid = lines.Select(l => l.Length > 2 && (whole || (l[0] - l[^1]).Length() < Gap)).ToArray();
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var p = (new Vector2(x + .5f, y + .5f) / Size * 2 - Vector2.One) * Reach * 12 + new Vector2(12); float near = float.MaxValue, body = float.MaxValue;
                for (int k = 0; k < lines.Length; k++)
                {
                    var l = lines[k]; float d = float.MaxValue; bool inside = false;
                    for (int i = 0; i + 1 < l.Length; i++) d = Math.Min(d, Away(p, l[i], l[i + 1]));
                    near = Math.Min(near, d); if (!solid[k]) continue;
                    if (l[0] != l[^1]) d = Math.Min(d, Away(p, l[^1], l[0]));
                    for (int i = 0, j = l.Length - 1; i < l.Length; j = i++)
                        if (l[i].Y > p.Y != l[j].Y > p.Y && p.X < (l[j].X - l[i].X) * (p.Y - l[i].Y) / (l[j].Y - l[i].Y) + l[i].X) inside = !inside;
                    body = Math.Min(body, inside ? -d : d);
                }
                float line = near / 12; int at = (y * Size + x) * 2;
                (to[at], to[at + 1]) = (Math.Min(line - Line, body / 12 - Line), line);
            }
        return to;
    }

    static float Away(Vector2 p, Vector2 a, Vector2 b)
    {
        var e = b - a; float n = e.LengthSquared(), t = n == 0 ? 0 : Math.Clamp(Vector2.Dot(p - a, e) / n, 0, 1); return (p - a - e * t).Length();
    }
}
