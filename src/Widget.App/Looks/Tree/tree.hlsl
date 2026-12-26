// Объёмное древо. Поворот, ветер и огоньки считаются здесь, в памяти лежит только неподвижная форма.
// После правки собрать: tools/Tree.
cbuffer C : register(b0)
{
    float4 Turn;     // cos и sin поворота, cos и sin наклона
    float4 Place;    // середина и земля на картинке 0…1, единица дерева по ширине и высоте картинки
    float4 Misc;     // время, единица дерева в точках экрана, глаз, точка опоры взгляда
    float4 Main, Foliage, Hot, Hull;
    float4 Group[15]; // цвет темы и состояние: −1 погашена, 0 обычная, 1 открыта. 14 – ствол
};

float3 turned(float3 p) { return float3(p.x * Turn.x + p.z * Turn.y, p.y, p.z * Turn.x - p.x * Turn.y); }
// После поворота: x вправо, y вверх, z от зрителя.
float3 seen(float3 p) { p = turned(p); p.y -= Misc.w; return float3(p.x, p.y * Turn.z + p.z * Turn.w, p.z * Turn.z - p.y * Turn.w); }
float near(float3 v) { return Misc.z / (Misc.z + v.z); }
float4 screen(float3 v) { float f = near(v); return float4((Place.x + v.x * f * Place.z) * 2 - 1, 1 - (Place.y - (v.y * f + Misc.w) * Place.w) * 2, saturate((v.z + 2) / 4), 1); }
float4 state(float g) { return Group[g < 0 ? 14 : (uint)(g + .5)]; }
float3 shade(float3 c, float l) { return l <= 1 ? c * l : lerp(c, 1, min(1, l - 1)); }

float hash(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
float noise(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y); }

struct LeafIn { float4 P : P; float4 L : L; float2 N : N; uint I : SV_VertexID; };
struct LeafOut { float4 P : SV_Position; float3 C : COLOR0; float3 E : COLOR1; float2 U : TEXCOORD0; };

LeafOut leafv(LeafIn i)
{
    // Две половинки, согнутые по жилке: свет ложится на них по-разному, и лист не выглядит наклейкой.
    // Листья мелкие, поэтому рисуются только углы 0, 2 и 4 каждой половинки.
    static const float2 Rim[5] = { float2(-1,0), float2(-.6,.27), float2(-.05,.42), float2(.55,.29), float2(1,0) };
    uint corner = i.I % 6; float half_ = i.I < 6 ? 1 : -1; float3 q = corner == 5 ? float3(.05, .2, 0) : float3(Rim[corner].x, 0, Rim[corner].y * half_);
    float t = Misc.x, tone = i.L.z; float4 g = state(i.L.w);
    float3 p = i.P.xyz;
    float wave = sin(t * .9 + p.x * 2.6 + p.z * 1.9) + .5 * sin(t * 1.7 + tone * 40);
    p += float3(.010, .005, .008) * wave * (.4 + p.y * .6);
    float a = i.L.x + .16 * sin(t * 1.5 + tone * 31), b = i.L.y + .22 * sin(t * 1.9 + tone * 57);
    float3 along = float3(cos(a) * cos(b), sin(b), sin(a) * cos(b)), side = float3(-sin(a), 0, cos(a)), up = cross(side, along);
    // Листья, проплывающие перед стволом, сжимаются: сплетение ветвей видно при любом повороте.
    float3 c0 = seen(p); float open = smoothstep(.10, -.35, c0.z) * smoothstep(.85, .30, abs(c0.x)) * smoothstep(1.45, 1.05, p.y);
    p += (along * q.x + up * q.y + side * q.z) * i.P.w * (1 - .92 * open);
    float s = half_; float3 n = normalize(turned(up * .93 + side * s * .37));
    LeafOut o; float3 v = seen(p); o.P = screen(v);
    // Листва стоит фоном: по глубине она чуть дальше, чем на самом деле, и не закрывает ветви. Редкие листья остаются спереди.
    if (tone > .05) o.P.z += .17; o.U = float2(q.x, q.z / .42);
    if (n.z > 0) n = -n;                                          // лист виден с обеих сторон
    float light = saturate(dot(n, normalize(float3(-.45, .75, -.5))));
    // Крона синяя, а изнутри и снизу отливает цветом ствола.
    float inner = saturate(1.15 - length(p - float3(0, .62, 0)) / .85);
    float3 base = lerp(Foliage.rgb * (.42 + .34 * tone), Main.rgb * (.30 + .25 * tone), saturate(inner * .95 + .75 * i.N.x));
    base *= .75 + 1.25 * i.N.y;            // купы светлые и тёмные, как облака; узор посчитан заранее в TreeScene
    if (g.w > 0) base = lerp(base, shade(g.rgb, 1.15), .75 * g.w);
    float dark = g.w < 0 ? 1 + .66 * g.w : 1 + .25 * g.w;
    float deep = lerp(1.12, .40, saturate((v.z + 1.2) / 2.4));    // дальние листья темнее
    float up01 = .72 + .4 * saturate((p.y - .4) / 1.3);
    o.C = base * (.45 + .45 * light) * deep * up01 * dark;
    // Свет ствола и веток подсвечивает листву изнутри.
    float3 d = p - float3(0, .72, 0); o.C += Main.rgb * base * .55 * exp(-dot(d, d) * 3.2) * dark;
    o.E = base * .20 * deep * dark;
    return o;
}
float4 leafp(LeafOut i) : SV_Target
{
    float edge = abs(i.U.y) / max(.05, 1 - i.U.x * i.U.x), vein = smoothstep(.16, .0, abs(i.U.y));
    return float4(saturate(i.C + i.E * (.55 * smoothstep(.55, 1, edge) + .5 * vein)), 1);
}

struct FibreIn { float4 A : A; float4 B : B; float4 T : T; float4 G : G; float4 H : H; float4 S : S; float4 R : R; uint I : SV_VertexID; };
struct FibreOut { linear noperspective centroid float4 P : SV_Position; float2 U : TEXCOORD0; float2 T : TEXCOORD1; float3 C : COLOR0; float4 K : COLOR1; float4 M : TEXCOORD2; float4 W : TEXCOORD3; };

FibreOut fibre(FibreIn i, float wide)
{
    static const float2 Q[4] = { float2(0,-1), float2(0,1), float2(1,-1), float2(1,1) };
    float2 q = Q[i.I]; float3 a = seen(i.A.xyz), b = seen(i.B.xyz), v; bool ball = i.A.w > 0 && i.B.w == 0 && i.T.x == 1; float4 g = state(i.G.x);
    // Цвет темы проступает там, где ветвь или корень отходит от ствола, а не внутри него.
    if (i.H.w > 0 && i.G.x >= 0) g.w *= i.G.x < 7.5 ? smoothstep(.16, .36, lerp(i.T.x, i.T.y, q.x)) : smoothstep(.35, .24, lerp(i.T.x, i.T.y, q.x));
    float thick = 0;
    if (ball) { v = a + float3((q.x * 2 - 1), q.y, 0) * i.A.w * (wide > 1 && i.T.y < 1.5 ? 2.2 : 1); v.z -= i.A.w; }
    float4 round_ = 0; bool limb = i.H.w > 0;
    bool body_ = wide <= 1; if (limb && wide > 1) wide = 1.55;
    if (!ball)
    {
        // Поперечник берётся по касательной, общей с соседним отрезком: лента идёт без стыков.
        float2 d = seen(q.x > .5 ? i.H.xyz : i.G.yzw).xy - seen(0).xy; float l = length(d); d = l > .02 ? d / l : normalize(b.xy - a.xy + 1e-5); v = lerp(a, b, q.x);
        // Не тоньше точки экрана, иначе нитка рябит.
        float w = max(lerp(i.A.w, i.B.w, q.x), .55 / Misc.y) * wide;
        v.xy += float2(-d.y, d.x) * q.y * w;
        if (wide <= 1) thick = w;
        // Ореолу поворот тела не нужен, поэтому для него это не считается.
        if (body_ && limb)
        {
            // Как повёрнуто тело ветви к зрителю: по этому пиксель узнаёт своё место на окружности.
            float3 t = normalize(seen(q.x > .5 ? i.H.xyz : i.G.yzw) - seen(0)), f = seen(q.x > .5 ? i.R.xyz : i.S.xyz) - seen(0), e = cross(t, f), s = float3(-d.y, d.x, 0), n = cross(s, t); if (n.z > 0) n = -n;
            round_ = float4(dot(s, f), dot(n, f), dot(s, e), dot(n, e));
        }
    }
    FibreOut o; o.P = screen(v); o.P.z -= thick / 4; o.M = round_; o.W = float4(lerp(i.S.w, i.R.w, q.x), i.H.w, i.T.z, thick); o.U = ball ? float2(q.x * 2 - 1, q.y) : float2(0, q.y); o.T = float2(lerp(i.T.x, i.T.y, q.x), i.T.w);
    float tone = i.T.z; float3 c = tone > .9 ? Hot.rgb : lerp(Main.rgb, Foliage.rgb, smoothstep(.30, .62, tone));
    float on = max(g.w, 0), low = g.w < 0 ? 1 + .6 * g.w : 1;
    c = lerp(c, shade(g.rgb, 1.1), on * .85); o.C = c;
    o.K = float4(low * lerp(1.1, .55, saturate((v.z + 1) / 2)), on, limb ? 1 : 0, ball ? (i.T.y > 1.5 ? 2 : 1) : 0);
    return o;
}
FibreOut fibrev(FibreIn i) { return fibre(i, 1); }
FibreOut glowv(FibreIn i) { return fibre(i, 4.2); }

float spark(float2 t)
{
    float d = frac(t.x - Misc.x * .11 - t.y); d = min(d, 1 - d);
    return t.y > .45 || t.y == 0 ? 0 : exp(-d * d * 2600);        // огонёк бежит не по каждой нитке
}
// Кора: тонкие линии текут вдоль круглого тела ветви, розовое переходит в голубое, край светится.
float3 bark(FibreOut i)
{
    float u = clamp(i.U.y, -1, 1), k = sqrt(1 - u * u), way = i.W.x, core = i.W.z;
    float2 at = normalize(float2(u * i.M.x + k * i.M.y, u * i.M.z + k * i.M.w) + 1e-5);
    float turn = atan2(at.y, at.x), seed = i.T.y * 40, bend = way * 2.2 + 1.0 * (noise(at * .8 + way * 2.6 + seed) - .5) + .16 * (noise(at * 1.8 - way * 8) - .5);
    // Окружность целиком – целое число линий, поэтому шва нет. Производную берём там, где угол не перескакивает.
    i.W.y = round(i.W.y); float n = i.W.y / 6.2831853, f = (turn + bend) * n, g = ((turn < 0 ? turn + 6.2831853 : turn) + bend) * n, w = min(fwidth(f), fwidth(g));
    // Номер линии: середина линии приходится на целое f, на стыке окружности номер тот же.
    float line_ = round(frac(round(f) / i.W.y) * i.W.y);
    // Каждая линия начинается на своей высоте, поэтому у начала ветви нет общей границы: пряди вплетаются в то, что под ними.
    float thick = i.W.y * .00135;
    if (core <= 0 || core > .01) clip(way - thick * (.6 + 5 * hash(float2(line_, seed * 17))));
    float wide = smoothstep(.35, .95, abs(frac(f) * 2 - 1)), thin = smoothstep(.30, .95, abs(frac(f * 3) * 2 - 1));
    // Линии мельче точки экрана превращаются в ровный тон, а не в рябь.
    float ink = lerp(wide, .4, saturate(w * 1.7 - .35)) * .50 + lerp(thin, .4, saturate(w * 5 - .35)) * .50;
    // Нажим неровный, как у пера: линии то гуще, то пропадают.
    ink *= .45 + 1.1 * noise(float2(line_ * 1.7 + seed, way * 9));
    // Цвет течёт теми же прядями, что и линии: соседние пряди бывают разными.
    float lane = turn + bend, hue = smoothstep(.30, .70, noise(at * 1.1 + float2(way * 1.8, -way * 1.3) + seed) + .22 * sin(lane * 5 + seed * 9) + .12 * sin(lane * 13));
    float3 c = lerp(Main.rgb, Foliage.rgb, hue); c = lerp(c, lerp(Foliage.rgb, Hot.rgb, .55 + .45 * hue), core); c = lerp(c, i.C, i.K.y * .85);
    // На крутом краю линии сжимаются тоньше точки: самые яркие там гаснут, иначе край идёт белым пунктиром.
    float calm = saturate(1.5 - w * 2.2) * smoothstep(.15, .5, k);
    float light = .22 + .78 * k * k, rim = pow(1 - k, 2.2), id = hash(float2(line_, seed * 91));
    float3 o = lerp(c, lerp(Main.rgb, Foliage.rgb, .45), .5) * (.07 + .15 * k) + Hull.rgb * .15 + c * c * .10 * k + c * ink * light * .72 + lerp(c, Hot.rgb, .5) * ink * ink * (id > .82 ? .10 + .35 * calm : .10) + lerp(c, Foliage.rgb, .4) * rim * .34;
    float run = frac(i.T.x - Misc.x * .11 - id * 2.2); run = min(run, 1 - run);
    return o * i.K.x * (1 + .5 * i.K.y + .35 * core) + Hot.rgb * exp(-run * run * 1500) * wide * calm * (id < .4 ? .8 : 0);
}
// Глубина настоящего круглого тела: ветви входят друг в друга по кривой, а не обрезаются по прямой.
// Лента уже стоит на ближней точке тела, здесь только отодвигаем: так карта заранее отбрасывает закрытое.
float body(FibreOut i) { return i.P.z + i.W.w * (1 - sqrt(saturate(1 - i.U.y * i.U.y))) / 4; }
float4 wood(FibreOut i)
{
    float r = dot(i.U, i.U); if (i.K.w > 0 && r > 1) discard;
    if (i.K.z > 0) return float4(saturate(bark(i)), 1);
    // Круглое волокно: тёмное тело, свет сверху слева и горящая кромка.
    float z = sqrt(saturate(1 - r)); float light = saturate(-.45 * i.U.y + .75 * z), rim = pow(1 - z, 1.6);
    float3 c = i.C * (.24 + .62 * light * light + .85 * rim) * i.K.x * (1 + .5 * i.K.y);
    c += pow(light, 14) * .5 * i.K.x + Hot.rgb * spark(i.T) * 1.4;
    return float4(saturate(c), 1);
}
float4 fibrep(FibreOut i, out float depth : SV_DepthGreaterEqual) : SV_Target { depth = body(i); return wood(i); }
// Для старых видеокарт (уровень 10): рисунок тот же, но без раннего отсева.
float4 fibreold(FibreOut i, out float depth : SV_Depth) : SV_Target { depth = body(i); return wood(i); }
float4 glowp(FibreOut i) : SV_Target
{
    if (i.K.z > 0)
    {
        float f = saturate(1 - abs(i.U.y)); f *= f; float3 c = lerp(lerp(Main.rgb, Foliage.rgb, .5), Hot.rgb, i.W.z * .5);
        return float4(lerp(c, i.C, i.K.y) * f * i.K.x * (.16 + .25 * i.K.y + .30 * i.W.z), f * .10);
    }
    if (i.K.w > 1.5)
    {
        // Пятно света: рыхлое, с мягким краем.
        float d = saturate(1 - length(i.U)), soft = d * d * (3 - 2 * d) * (.55 + .75 * noise(i.U * 5 + i.T.y * 90));
        return float4(i.C * soft * i.K.x * (.085 + .07 * i.K.y) * (i.W.z > .9 ? 2.6 : i.W.z < .1 ? 4.5 : 1), soft * .10);
    }
    float r = i.K.w > 0 ? length(i.U) : abs(i.U.y), f = saturate(1 - r); f *= f;
    float3 c = i.C * f * i.K.x * (.10 + .30 * i.K.y + .25 * i.K.w) + Hot.rgb * spark(i.T) * f * .8;
    return float4(c, dot(c, .33) * .6);
}

// Свечение рисуется отдельно, в половину размера и без проб сглаживания: оно мягкое, а складывать его в четырёх пробах дорого.
Texture2D Soft : register(t0); SamplerState Smooth : register(s0);
float4 coverv(uint i : SV_VertexID) : SV_Position { return float4(i == 1 ? 3 : -1, i == 2 ? 3 : -1, 0, 1); }
float4 coverp(float4 p : SV_Position) : SV_Target { float2 size; Soft.GetDimensions(size.x, size.y); return Soft.SampleLevel(Smooth, p.xy / 2 / size, 0); }

struct RingOut { float4 P : SV_Position; float2 U : TEXCOORD0; };
RingOut ringv(uint i : SV_VertexID)
{
    // Сетка 20×20: на двух больших треугольниках перспектива ломала бы круги.
    uint n = i / 6, k = i % 6; float2 q = (float2(n % 20, n / 20) + float2(k == 1 || k == 3 || k == 4, k == 2 || k == 4 || k == 5)) / 10 - 1;
    RingOut o; o.U = q * 1.35; o.P = screen(seen(float3(o.U.x, -.045, o.U.y))); return o;
}
float4 ringp(RingOut i) : SV_Target
{
    // Круги расходятся от ствола и гаснут у края.
    float r = length(i.U), w = max(fwidth(r), 1e-4), t = Misc.x * .05; float3 c = 0;
    [unroll] for (int k = 0; k < 5; k++)
    {
        float at = .28 + .98 * frac(t + k * .2), d = abs(r - at), a = smoothstep(.28, .42, at) * smoothstep(1.26, .8, at);
        c += lerp(Hot.rgb, Foliage.rgb, k % 2) * a * (.62 * smoothstep(1.5 * w, .4 * w, d) + .12 * exp(-d * 34));
    }
    c += Main.rgb * .22 * exp(-r * r * 9);
    return float4(c, dot(c, .33) * .6);
}
