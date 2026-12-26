using System.Numerics;
using System.Windows.Media;
using Widget.Core.Model;

namespace Widget.App.Looks;

/// Знаки на сетке 24×24: каталог тем и служебные.
static class Icons
{
    static readonly Dictionary<string, string> Paths = new()
    {
        ["inbox"] = "M3 13l3-8h12l3 8v6H3zM3 13h5l1.5 3h5L16 13h5",
        ["list"] = "M9 6h11M9 12h11M9 18h11M4 6h1M4 12h1M4 18h1",
        ["none"] = "M12 7a5 5 0 1 0 0 10a5 5 0 1 0 0-10",
    };
    static readonly Dictionary<string, Vector2[][]> Ready = Paths.Concat(TopicIcons.All.Select(i => new KeyValuePair<string, string>(i.Id, i.Path))).ToDictionary(p => p.Key, p => Flat(p.Value));

    public static Vector2[][] Get(string name) => Ready.GetValueOrDefault(name) ?? Ready["none"];

    static Vector2[][] Flat(string path) => [.. Geometry.Parse(path).GetFlattenedPathGeometry(.05, ToleranceType.Absolute).Figures.Select(f =>
    {
        var p = new List<Vector2> { new((float)f.StartPoint.X, (float)f.StartPoint.Y) };
        foreach (var s in f.Segments)
            if (s is PolyLineSegment many) p.AddRange(many.Points.Select(x => new Vector2((float)x.X, (float)x.Y)));
            else if (s is LineSegment one) p.Add(new((float)one.Point.X, (float)one.Point.Y));
        if (f.IsClosed) p.Add(p[0]);
        return p.ToArray();
    }).Where(p => p.Length > 1)];
}
