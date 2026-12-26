using System.Numerics;
using static System.MathF;

namespace Widget.App.Looks.Dna;

/// Выпуклый многогранник: грани как направления и вершины единичной сферы.
sealed class Gem
{
    public readonly (Vector3 Normal, Vector3[] Points)[] Faces;

    Gem(Vector3[] normals, Vector3[] points) => Faces = [.. normals.Select(n =>
    {
        // Вершины грани – самые дальние вдоль её направления, по кругу.
        float far = points.Max(p => Vector3.Dot(p, n));
        var u = Vector3.Normalize(Vector3.Cross(n, Abs(n.Y) < .9f ? Vector3.UnitY : Vector3.UnitX)); var v = Vector3.Cross(n, u);
        return (n, points.Where(p => Vector3.Dot(p, n) > far - .001f).OrderBy(p => Atan2(Vector3.Dot(p, v), Vector3.Dot(p, u))).ToArray());
    })];

    public static readonly Gem Octahedron = new(
        [.. from x in new[] { -1, 1 } from y in new[] { -1, 1 } from z in new[] { -1, 1 } select Vector3.Normalize(new(x, y, z))],
        [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ]);

    /// Стоит на пятиугольнике: при вращении вокруг оси повторяется каждые 72°.
    public static readonly Gem Dodecahedron = Twelve(v => v);
    /// Тот же, но пятиугольником к зрителю: на нём лежит знак темы.
    public static readonly Gem Facing = Twelve(v => new(v.X, -v.Z, v.Y));

    static Gem Twelve(Func<Vector3, Vector3> turn)
    {
        // Направления граней – вершины двадцатигранника, а вершины – середины его треугольников.
        var n = new List<Vector3> { Vector3.UnitY, -Vector3.UnitY }; float h = 1 / Sqrt(5);
        for (int i = 0; i < 5; i++)
            foreach (int s in new[] { 1, -1 }) { float a = PI * (.4f * i + (s > 0 ? .5f : .7f)); n.Add(new(2 * h * Cos(a), s * h, 2 * h * Sin(a))); }
        var p = new List<Vector3>();
        bool Near(int a, int b) => Vector3.Dot(n[a], n[b]) > .4f;
        for (int a = 0; a < 12; a++) for (int b = a + 1; b < 12; b++) for (int c = b + 1; c < 12; c++)
            if (Near(a, b) && Near(b, c) && Near(a, c)) p.Add(Vector3.Normalize(n[a] + n[b] + n[c]));
        return new([.. n.Select(turn)], [.. p.Select(turn)]);
    }
}
