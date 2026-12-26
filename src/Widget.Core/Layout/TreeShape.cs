using System.Numerics;
using static System.MathF;

namespace Widget.Core.Layout;

/// Лист: место, размер, поворот вокруг ствола, наклон, оттенок 0…1 и ветка.
public readonly record struct Leaf(Vector3 P, float Size, float Turn, float Tilt, float Tone, int Group);
/// Кусочек волокна от A до B. Along – доля пути от корней к концу, по ней бегут огоньки. A = B – шарик, а с To = 2 – мягкое пятно света.
/// AlongA и AlongB – направление линии в концах: у соседних кусочков оно общее, поэтому стыков не видно.
/// Lines больше нуля – толстая ветвь, круглая в поперечнике: столько линий коры видеокарта рисует по её окружности.
/// Side – от какой стороны считать окружность, Way – путь от начала ветви: по ним кора поворачивается вместе с деревом.
public readonly record struct Fibre(Vector3 A, Vector3 B, float WideA, float WideB, float From, float To, float Tone, float Phase, int Group, Vector3 AlongA, Vector3 AlongB,
    int Lines = 0, Vector3 SideA = default, Vector3 SideB = default, float WayA = 0, float WayB = 0);

/// Объёмная форма дерева. Единица – S из TreeLayout, ноль – где ствол входит в землю, y вверх, z от зрителя.
/// Она одна и та же при каждом запуске и не зависит от записей.
public static class TreeShape
{
    /// Ветки 0…7, корни 8…13. Чётные справа, нечётные напротив; первые пары нижние. Ствол – группа −1.
    public const int Boughs = 8, Roots = 6, Groups = Boughs + Roots;
    static readonly float[] Down = [88, 74, 52, 28], Around = [-35, 35, -20, 20], Wide = [50, 50, 60, 80];
    /// На какой высоте ветка отходит от ствола.
    static readonly float[] Rise = [.52f, .56f, .72f, .92f];
    static readonly int[] Tips = [10, 10, 9, 7];
    static readonly (float R, float Y, float Around)[] Deep = [(1.15f, -.27f, -30), (.95f, -.47f, 25), (.52f, -.67f, -8)];
    const float Deg = PI / 180;
    /// Пометка ствола: он виден от самой земли, остальные ветви проступают прядь за прядью.
    const float Whole = .005f;

    public static IReadOnlyList<Leaf> Leaves { get; }
    public static IReadOnlyList<Fibre> Fibres { get; }
    /// Огонёк ветки или корня: к нему идёт линия от таблички.
    public static IReadOnlyList<Vector3> Anchors { get; }
    /// Концы веточек каждой группы: на них горят записи.
    public static IReadOnlyList<Vector3>[] Lights { get; }
    /// Силуэт полосами по высоте: низ полосы, верх и половина ширины. По нему ловятся нажатия.
    public static IReadOnlyList<(float Low, float High, float Half)> Silhouette { get; }

    static Vector3 Dome(float down, float around, float far) =>
        new(Sin(down) * Cos(around) * 1.2f * far, .78f + .8f * Cos(down) * far, Sin(down) * Sin(around) * 1.2f * far);

    static TreeShape()
    {
        uint seed = 4177; float R() => (seed = (uint)(seed * 16807UL % 2147483647UL)) / 2147483647f; float N() => R() + R() - 1;
        var leaves = new List<Leaf>(); var fibres = new List<Fibre>(); var anchors = new Vector3[Groups]; List<Vector3>[] lights = [.. Enumerable.Range(0, Groups).Select(_ => new List<Vector3>())];

        // Гладкая дуга через точки: равные отрезки и сглаживание, острых изломов не остаётся.
        Vector3[] Curve(Vector3[] p, float step, int soft)
        {
            var fine = new List<Vector3>();
            for (int i = 0; i + 1 < p.Length; i++)
                for (int k = 0; k < 8; k++) fine.Add(CatmullRom(p[Math.Max(0, i - 1)], p[i], p[i + 1], p[Math.Min(p.Length - 1, i + 2)], k / 8f));
            fine.Add(p[^1]);
            var way = new float[fine.Count]; for (int i = 1; i < way.Length; i++) way[i] = way[i - 1] + Vector3.Distance(fine[i - 1], fine[i]);
            int n = Math.Max(5, (int)Ceiling(way[^1] / step)); var q = new Vector3[n + 1];
            for (int i = 0, at = 0; i <= n; i++)
            {
                float d = way[^1] * i / n; while (at < fine.Count - 2 && way[at + 1] < d) at++;
                q[i] = Vector3.Lerp(fine[at], fine[at + 1], Clamp01((d - way[at]) / Max(1e-6f, way[at + 1] - way[at])));
            }
            return Soften(q, soft);
        }
        static Vector3[] Soften(Vector3[] q, int passes)
        {
            for (int pass = 0; pass < passes; pass++)
            {
                var was = q[0];
                for (int i = 1; i < q.Length - 1; i++) { var now = q[i]; q[i] = now * .5f + (was + q[i + 1]) * .25f; was = now; }
            }
            return q;
        }
        // Мягкое пятно света: облако листвы или сияние сердцевины. Рисуется только в проходе свечения.
        void Mist(Vector3 at, float size, float tone, int group) => fibres.Add(new(at, at, size, 0, 1, 2, tone, R(), group, default, default));
        Vector3 Along(Vector3[] q, int i) => Vector3.Normalize(q[Math.Min(q.Length - 1, i + 1)] - q[Math.Max(0, i - 1)]);
        void Strand(Vector3[] q, Func<float, float> wide, int group, float tone, float from, float to)
        {
            float phase = R(); int n = q.Length - 1;
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n, b = (i + 1) / (float)n;
                fibres.Add(new(q[i], q[i + 1], wide(a), wide(b), from + (to - from) * a, from + (to - from) * b, tone, phase, group, Along(q, i), Along(q, i + 1)));
            }
        }
        // Волокна лежат полосами: розовые и голубые вперемежку, как жилы в коре.
        float Tone(float turn, float shift) => R() > .98f ? .97f : Clamp01(.5f + .55f * Sin(turn * 2 + shift) + N() * .3f) * .88f;
        // Ветвь, ствол или корень – цельное круглое тело. Линии коры и цвет считает видеокарта, bright – светлая сердцевина.
        void Limb(Vector3[] spine, Func<float, float> thick, int group, float bright = 0, float from = 0, float to = 1)
        {
            int n = spine.Length - 1, lines = Math.Max(5, (int)Round(2 * PI * thick(.25f) / .0085f)); float phase = R(), way = 0;
            var side = Vector3.Cross(Along(spine, 0), Vector3.UnitZ); if (side.Length() < .1f) side = Vector3.UnitX;
            Vector3 Turn(int i) { var t = Along(spine, i); return Vector3.Normalize(side - t * Vector3.Dot(side, t)); }
            side = Turn(0);
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n, b = (i + 1) / (float)n, step = Vector3.Distance(spine[i], spine[i + 1]); var was = side; side = Turn(i + 1);
                fibres.Add(new(spine[i], spine[i + 1], thick(a), thick(b), from + (to - from) * a, from + (to - from) * b, bright, phase, group, Along(spine, i), Along(spine, i + 1), lines, was, side, way, way += step));
            }
        }
        Vector3 Out(float around, float d, float y) => new(Cos(around) * d, y, Sin(around) * d);

        // Живая ветвь или корень петляет: общая дуга от start к end, а поперёк неё волны разной длины. К концу волны короче и мельче.
        Vector3[] Wind(Vector3 start, Vector3 over, Vector3 end, float sway, float waves, float lift)
        {
            int n = (int)(waves * 5) + 4; var p = new Vector3[n + 1]; float a = R() * 6, b = R() * 6; var flat = end - start; flat.Y = 0;
            var side = flat.Length() < .05f ? Vector3.UnitX : Vector3.Normalize(new(-flat.Z, 0, flat.X));
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n, w = 1 - u, calm = Min(1, u * 3.5f), t = 2 * PI * waves * Pow(u, 1.12f);
                p[i] = w * w * start + 2 * w * u * over + u * u * end
                    + side * (sway * calm * (Sin(t + a) + .45f * Sin(t * .53f + b))) + new Vector3(0, lift * calm * Sin(t * .9f + b), 0);
            }
            return Curve(p, .036f, 9);
        }
        // Ответвление выходит из ветви вперёд и в сторону, поэтому развилка плавная.
        Vector3[] Fork(Vector3[] root, float where, float away, float length, float drop, float sway)
        {
            int at = (int)(root.Length * where); var start = root[at]; var along = Along(root, at); var flat = new Vector3(along.X, 0, along.Z);
            // У крутого спуска своего направления вбок почти нет: берём направление от ствола.
            if (flat.Length() < .35f) flat = new(start.X, 0, start.Z);
            flat = Vector3.Normalize(flat); float c = Cos(away), d = Sin(away); var to = new Vector3(flat.X * c - flat.Z * d, 0, flat.X * d + flat.Z * c);
            return Wind(start, start + along * length * .4f, start + to * length + new Vector3(0, drop, 0), sway, length * 2.3f, sway * .8f);
        }
        // Облачко мелкой листвы: гуще у края, край рваный.
        void Cloud(Vector3 mid, int count, int group)
        {
            for (int i = 0; i < count; i++)
            {
                float r = Pow(R(), .5f) * (.17f + .07f * R()), h = R() * 2 * PI, z = R() * 2 - 1, w = Sqrt(1 - z * z);
                var at = mid + new Vector3(Cos(h) * w * r * 1.25f, z * r * .70f, Sin(h) * w * r * 1.25f);
                var leaf = new Leaf(at, (.013f + .014f * R()) * 1.17f, R() * 2 * PI, (R() - .5f) * 2.2f, R(), group);
                // Три листа из десяти пропущены, остальные крупнее на ту же площадь: крона та же, а карте легче.
                if (i % 10 < 7) leaves.Add(leaf);
            }
        }

        // Ствол: перехвачен посередине, книзу расходится, кверху раскрывается ветвями.
        // Под землёй он не кончается, а сходит на нет в стержневой корень.
        Limb(Curve([new(0, -.42f, 0), new(-.01f, -.16f, 0), new(.02f, .10f, 0), new(-.02f, .30f, .01f), new(.012f, .48f, 0), new(.01f, .82f, 0)], .036f, 2),
            t => { float y = -.42f + 1.24f * t; return (.014f + (.084f + .040f * Exp(-Max(0, y - .02f) * 7)) * Smooth((y + .40f) / .46f) - .03f * Clamp01((y - .3f) * 3)) * Sqrt(Clamp01((1 - t) * 2.8f)); }, -1, Whole, 0, .4f);
        // Светлая сердцевина уходит вверх сквозь крону и там делится.
        var core = Curve([new(0, .40f, 0), new(.035f, .74f, .02f), new(-.05f, .96f, -.01f), new(.04f, 1.16f, .02f), new(-.02f, 1.32f, 0)], .045f, 3);
        Limb(core, t => .058f * Pow(1 - t, .5f) + .005f, -1, 1, .4f, 1);
        for (int k = 0; k < 4; k++)
        {
            float a = k * PI / 2 + .6f; var start = core[(int)(core.Length * (.45f + k * .1f))];
            Limb(Wind(start, start + Out(a, .10f, .06f), Out(a + .2f, .30f, start.Y + .26f), .035f, 1.2f, .02f), t => .026f * Pow(1 - t, .7f) + .003f, -1, 1, .6f, 1);
        }
        Mist(new(0, .62f, 0), .34f, .97f, -1); Mist(new(0, .98f, 0), .42f, .97f, -1); Mist(new(0, .10f, 0), .34f, 0, -1);

        for (int g = 0; g < Boughs; g++)
        {
            int row = g / 2; float down = Down[row] * Deg, around = (Around[row] + (g % 2) * 180) * Deg;
            var goal = Dome(down, around, .86f); float far = goal.Flat(), low = Rise[row];
            // Толстая ветвь выгибается вверх, потом вьётся к своему месту в кроне.
            // Она начинается у самой земли и поднимается, вплетаясь в ствол: отдельного места, где ветвь приставлена, нет.
            var free = Wind(Out(around + .1f, .070f, low - .02f), Out(around, far * .36f, low + .14f + .5f * Max(0, goal.Y - low)), goal, .068f, 1.3f + .3f * R(), .045f);
            var bough = Curve([Out(around + 1.5f, .050f, .06f), Out(around + 1.0f, .052f, .20f), Out(around + .5f, .056f, low * .5f + .14f), .. free], .036f, 9);
            float rise = 1 - (free.Length - 1f) / (bough.Length - 1f);
            anchors[g] = bough[^1];
            Limb(bough, t => t < rise ? .030f + .036f * Smooth(t / rise) : .060f * Pow(1 - (t - rise) / (1 - rise), .62f) + .006f, g, 0, 0, .8f);
            for (int t = 0; t < Tips[row]; t++)
            {
                // Концы веток раскиданы по куполу равномерно: чётная сетка с дрожью, а не случайная куча.
                float u = (t + .5f) / Tips[row] * 2 - 1, v = (t * .618f % 1) * 2 - 1;
                var tip = t == 0 ? anchors[g] : Dome(Min(104 * Deg, Abs(down + (v * 19 + N() * 5) * Deg)), around + (u * Wide[row] + N() * 6) * Deg, .74f + .32f * R());
                if (t > 0)
                {
                    int low_ = (int)(bough.Length * (rise + .12f)), at = low_ + (int)((bough.Length - low_) * .72f * R());
                    // Веточка растёт вперёд по ветке: назад ей пришлось бы круто разворачиваться.
                    while (at > low_ && Vector3.Dot(Along(bough, at), Vector3.Normalize(tip - bough[at])) < .55f) at--;
                    var start = bough[at]; float way = Vector3.Distance(start, tip);
                    var twig = Wind(start, start + Along(bough, at) * way * .45f, tip, .02f + way * .07f, .7f + way * 1.3f, .015f + way * .05f); tip = twig[^1];
                    Limb(twig, q => (.014f + .024f * Min(1, way)) * Pow(1 - q, .9f) + .0025f, g, 0, .6f, 1);
                    for (int k = 0; k < 2; k++) Strand(Fork(twig, .4f + .25f * k, (k == 0 ? 1 : -1) * (.5f + .4f * R()), .16f + .14f * R(), .05f * R(), .02f), q => .0062f - .004f * q, g, Tone(k, t), .8f, 1);
                }
                lights[g].Add(tip); Mist(tip, .30f, .7f, g);
                // Внутри кроны тоже листва: без неё за ветвями видны пустоты.
                if (t % 2 == 0) Cloud(Vector3.Lerp(new(0, .82f, 0), tip, .42f + .22f * R()), 170, g);
                Cloud(tip, 300, g);
            }
        }
        // Толстые корни отходят от ствола высоко, провисают дугой, петляют по земле и раздваиваются.
        for (int i = 0; i < 18; i++)
        {
            float a = (i + N() * .3f) * 2 * PI / 18, far = .60f + .54f * R(), hand = i % 2 == 0 ? 1 : -1;
            var root = Wind(Out(a - .55f, .062f, .26f + .22f * R()), Out(a - .15f, .17f, -.01f), Out(a + hand * .22f, far, -.02f), .074f, 1.7f + .5f * R(), .036f);
            Limb(root, t => (.026f + .014f * (i % 3 == 0 ? 1 : 0)) * Pow(1 - t, .75f) + .0025f, -1, 0, .35f, 0);
            for (int k = 0; k < 2; k++)
                Limb(Fork(root, .40f + .22f * k, hand * (k == 0 ? -.75f : .7f), .36f + .18f * R(), -.02f, .036f), t => .013f * Pow(1 - t, .7f) + .002f, -1, 0, .2f, 0);
            for (int k = 0; k < 3; k++) Strand(Fork(root, .3f + .2f * k, (k % 2 == 0 ? 1 : -1) * (.5f + .5f * R()), .26f + .22f * R(), -.03f, .05f), t => .0040f - .0024f * t, -1, Tone(k, i), .2f, 0);
        }
        // Тонкие плети свисают со ствола и расходятся по земле.
        for (int i = 0; i < 16; i++)
        {
            float a = i * 2.4f, far = .24f + .34f * R(), high = .40f + .22f * R();
            Strand(Wind(Out(a, .08f, high), Out(a + .2f, .20f + far * .5f, high * .75f), Out(a + .5f, far, -.02f), .035f, 1.6f, .02f), t => .0034f - .0014f * t, -1, Tone(i, 1), .4f, 0);
        }
        // Под землёй: в каждом пучке пять корней от ствола и шесть усиков, которые отходят от них. Средний потолще, с огоньком.
        for (int g = 0; g < Roots; g++)
        {
            var (far, y, turn) = Deep[g / 2]; float around = (turn + (g % 2) * 180) * Deg; var own = new List<Vector3[]>();
            for (int j = 0; j < 5; j++)
            {
                bool main = j == 2; float a = around + (j - 2) * .34f, r = far * (main ? 1 : .62f + .36f * R()), low = y + (main ? 0 : N() * (g < 2 ? .09f : .03f));
                var end = Out(a, r, low); var q = Wind(Out(a - .4f, .05f, .02f), Out(a + N() * .2f, r * .30f, low * .75f), end, .064f, 1.4f + r * .9f, .046f); own.Add(q); end = q[^1];
                Limb(q, main ? t => .015f * Pow(1 - t, .8f) + .0025f : t => .009f * Pow(1 - t, .8f) + .0018f, Boughs + g, 0, .35f, 0);
                if (main) { fibres.Add(new(end, end, .020f, 0, 1, 1, R(), 0, Boughs + g, default, default)); anchors[Boughs + g] = end; }
                lights[Boughs + g].Add(end);
            }
            for (int j = 0; j < 12; j++)
            {
                var q = Fork(own[j % 5], .34f + .4f * R(), (j % 2 == 0 ? 1 : -1) * (.5f + .5f * R()), .22f + .2f * R(), -.03f - .07f * R(), .036f);
                Strand(q, t => .0036f - .0020f * t, Boughs + g, Tone(j, g), .2f, 0); lights[Boughs + g].Add(q[^1]);
            }
        }
        // Стержневой корень уходит прямо вниз, но тоже не по линейке.
        var tap = Wind(new(0, .02f, 0), new(.03f, -.35f, 0), new(-.01f, -.74f, 0), .026f, 1.6f, 0);
        Limb(tap, t => .026f * Pow(1 - t, .7f) + .002f, -1, 0, .35f, 0);
        for (int k = 0; k < 6; k++) Strand(Fork(tap, .25f + .1f * k, k * 1.1f, .16f + .1f * R(), -.12f, .024f), t => .0046f - .0026f * t, -1, Tone(k, 0), .2f, 0);
        (Leaves, Fibres, Anchors, Lights) = (leaves, fibres, anchors, lights);

        // Силуэт одинаков при любом повороте, поэтому берётся расстояние от ствола.
        var shape = new List<(float, float, float)>(); const float Step = .1f;
        void Bands(float low, float high, IEnumerable<Vector3> points, int few)
        {
            var all = points.ToList();
            for (float y = low; y < high; y += Step)
            {
                var far = all.Where(p => p.Y >= y && p.Y < y + Step).Select(p => p.Flat()).Order().ToList();
                if (far.Count > few) shape.Add((y, y + Step, far[(int)(far.Count * .95f)] * 1.03f));
            }
        }
        Bands(.4f, 2.1f, leaves.Select(l => l.P), 60);
        for (float y = 0; y < .5f; y += Step) shape.Add((y, y + Step, .15f + .16f * Exp(-y * 8)));
        Bands(-.9f, -.1f, fibres.Where(f => f.Group >= Boughs).Select(f => f.B), 3);
        Silhouette = shape;
    }

    static Vector3 CatmullRom(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) =>
        .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
    static float Smooth(float v) { v = Clamp01(v); return v * v * (3 - 2 * v); }
    static float Clamp01(float v) => Max(0, Min(1, v));
    static float Flat(this Vector3 v) => Sqrt(v.X * v.X + v.Z * v.Z);
}
