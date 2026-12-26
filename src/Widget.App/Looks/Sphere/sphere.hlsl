// Объёмная сфера: кольца, ось, ядро, орбиты, луч, осколки. Размеры – в радиусах сферы, глаз на расстоянии 4.
struct Ring { float4 A; float4 B; float4 C; };   // A: наклоны, радиус, полуширина; B: цвет, яркость; C: поворот, номер, приглушение, длина названия в высотах строки
struct Gem { float4 A; float4 B; float4 C; };   // A: место на экране в радиусах, глубина, половина высоты; B: цвет, яркость; C: номер формы (−1 – обычный осколок)
cbuffer C : register(b0)
{
    float4 Frame;   // время, точек в радиусе, металл (0 сталь, 1 золото), приглушение
    float4 View;    // полуширина, середина по высоте, полувысота, яркость ядра
    Ring Rings[5];
    float4 Extra;   // сколько осталось от украшений (осколки, искры), –, –, –
    Gem Gems[64];
};
static const float PI = 3.14159265;
static const float3 Ice = float3(.24, .62, 1), Violet = float3(.52, .26, 1);

float hash1(float n) { return frac(sin(n * 127.1) * 43758.5453); }
float hash(float3 p) { p = frac(p * .1031); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }
// Готовый шум 64×64×64 вместо восьми случайных чисел на каждую точку: в несколько раз дешевле.
Texture3D Noise : register(t1); SamplerState Wrap : register(s1);
float noise(float3 p) { float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return Noise.SampleLevel(Wrap, (i + f + .5) / 64, 0).r; }
float fbm(float3 p) { float s = 0, a = .5; for (int i = 0; i < 4; i++) { s += a * noise(p); p = p * 2.03 + 7.1; a *= .5; } return s; }
float2x2 turn(float a) { float s = sin(a), c = cos(a); return float2x2(c, -s, s, c); }

float4 project(float3 p)
{
    float w = (4 - p.z) / 4;
    return float4(p.x / View.x, (p.y - View.y * w) / View.z, (w / .55 - 1) / 1.1, w);
}
float3 tilt(float3 p, float2 t)
{
    float cx = cos(t.x), sx = sin(t.x), cy = cos(t.y), sy = sin(t.y);
    float y = p.y * cx - p.z * sx, z = p.y * sx + p.z * cx;
    return float3(p.x * cy + z * sy, y, z * cy - p.x * sy);
}
float3 tone(float3 c) { return 1 - exp(-c * 1.35); }
// Свет складывается, но немного закрывает фон: на светлых обоях он тоже виден.
float4 light(float3 c) { c = tone(c); return float4(c, max(c.r, max(c.g, c.b)) * .6); }

// Что отражает металл: тёмный зал, холодные лампы полосами, фиолетовое ядро, один тёплый огонь.
float lamp(float3 r, float3 at, float p) { return pow(saturate(dot(r, normalize(at))), p); }
float3 room(float3 r)
{
    float3 c = lerp(float3(.004, .006, .012), float3(.022, .032, .055), smoothstep(-.4, .9, r.y));
    c += float3(.80, .92, 1.1) * (lamp(r, float3(-.55, .75, .45), 40) * 2.1 + lamp(r, float3(-.55, .75, .45), 7) * .16);
    c += float3(.25, .55, 1.1) * (lamp(r, float3(.95, .15, .2), 26) * 1.5 + lamp(r, float3(.95, .15, .2), 5) * .10);
    c += float3(.10, .34, .95) * lamp(r, float3(0, -1, .15), 6) * .55;
    c += float3(1, .42, .14) * lamp(r, float3(.6, -.5, .6), 90) * 1.3;
    float bars = smoothstep(.035, .0, abs(r.y - .30 - .18 * r.x)) + .6 * smoothstep(.02, .0, abs(r.y - .52 + .1 * r.x));
    c += float3(.55, .72, .95) * bars * .34 * smoothstep(-.9, .6, -r.x + .3);
    return c;
}
float3 metal(float3 p, float3 n, float rough, float shade)
{
    float3 v = normalize(float3(0, 0, 4) - p), r = reflect(-v, n);
    float3 tint = lerp(float3(.80, .87, .97), float3(1.0, .68, .33), Frame.z);
    float3 c = room(normalize(r + n * rough)) * tint * (1.55 + .8 * Frame.z);
    c += tint * float3(.034, .039, .048) * (.25 + .75 * saturate(dot(n, normalize(float3(-.45, .7, .55)))));
    // Ядро светит изнутри.
    float d = length(p); float3 l = -p / max(d, .001), h = normalize(l + v);
    float3 glow = lerp(float3(.50, .30, 1), float3(.8, .75, .65), Frame.z) * View.w;
    c += glow * tint * (.13 * saturate(dot(n, l)) + .8 * pow(saturate(dot(n, h)), 30)) / (.3 + d * d);
    c += float3(.22, .42, .8) * tint * pow(1 - saturate(dot(n, v)), 5) * .5;
    return c * shade;
}

// ---- Кольца ----
struct RI { float4 At : A; float3 N : B; uint I : SV_InstanceID; };           // угол, радиус, ширина, вид; нормаль: по радиусу, по ширине, вдоль
struct RO { float4 P : SV_Position; float3 W : W; float3 N : N; float4 U : U; nointerpolation uint I : I; };
RO ring_vs(RI i)
{
    Ring g = Rings[i.I]; RO o; float a = i.At.x + g.C.x, c = cos(a), s = sin(a), R = g.A.z + i.At.y;
    float2 q = normalize(float2(i.N.x * g.A.w, i.N.y) + 1e-6); float along = abs(i.N.z);
    float3 n = lerp(float3(c * q.x, s * q.x, q.y), float3(-s, c, 0) * sign(i.N.z), along);
    o.W = tilt(float3(c * R, s * R, i.At.z * g.A.w), g.A.xy); o.N = tilt(n, g.A.xy);
    o.P = project(o.W); o.U = i.At; o.I = i.I; return o;
}
// Названия разделов, строка на кольцо (SphereRenderer.Names).
Texture2D Names : register(t2); SamplerState Fine : register(s2);
// Блок w×h с фаской: сдвиг нормали у края, чтобы накладка ловила свет ребром. p – от середины, half – половины сторон.
float2 bevel(float2 p, float2 half_, float b) { float2 k = saturate((abs(p) - half_ + b) / b); return sign(p) * k * step(abs(p), half_); }
float4 ring_ps(RO i) : SV_Target
{
    Ring g = Rings[i.I]; float a = i.U.x, R = g.A.z, hb = g.A.w, v = i.U.z, px = 1 / Frame.y, seed = g.C.y * 31 + 3;
    float3 n = normalize(i.N), col = g.B.rgb; float lit = g.B.w, shade = 1; float3 glow = 0;
    float3 axis = tilt(float3(0, 0, 1), g.A.xy), along3 = normalize(cross(axis, normalize(i.N + axis * .001)));
    bool block = i.U.w > .5, outer = i.U.y > -.02, inner = i.U.y < -.045, flank = !block && !outer && !inner;
    float turnA = a / (2 * PI); turnA -= floor(turnA);
    // Бегущий огонь: два на кольцо, за каждым хвост.
    float run = pow(frac((turnA * (i.I % 2 ? 1 : -1) + Frame.x * .035) * 2), 9);
    float round_ = 2 * PI * R, cells = floor(round_ / .30), cell = turnA * cells, id = floor(cell), len = round_ / cells, along = (frac(cell) - .5) * len;
    float wide = v * hb; float2 lean = 0;
    // Надпись всегда верхом вверх, на внутренней стороне – тоже не зеркально.
    float h = hb * 1.36, line_ = h * .92, up = axis.y - .35 * axis.x < 0 ? -1 : 1, tall = up * wide / line_ + .5;
    float period = g.C.w * line_ + h * 1.5, times = max(1, floor(round_ / period)); period = round_ / times;
    // Надпись едет навстречу повороту кольца (SphereLayout: чётные поворачиваются в плюс, нечётные в минус).
    float way = (a + g.C.x + (i.I % 2 ? -1 : 1) * Frame.x * .08) / (2 * PI) * times * up * (inner ? -1 : 1);
    float2 flat_ = float2(way * period / line_ / 16, -tall / 5), ddx_ = ddx(flat_), ddy_ = ddy(flat_);
    // Накал кромок неровный: где-то почти погас, где-то ярче.
    float vary = .30 + .95 * smoothstep(.40, .72, noise(float3(turnA * 9 + seed, seed, Frame.x * .12)));
    if (flank)
    {
        // Торец: зубчатые прорези.
        float t = turnA * round(round_ / .035), k = abs(frac(t) - .5); shade *= lerp(.45, 1, smoothstep(.30, .36, k + .12 * step(.7, hash1(floor(t / 6) + seed))));
    }
    else if (!block)
    {
        float rail = step(.72, abs(v));
        if (rail > 0)
        {
            // Боковые рельсы из коротких накладок с фаской.
            float m = floor(round_ / .105), q = turnA * m, qi = floor(q), ql = round_ / m; float2 p = float2((frac(q) - .5) * ql, wide - sign(wide) * hb * .86);
            float2 hs = float2(ql / 2 - .003, hb * .125); lean = bevel(p, hs, .0045); shade *= step(abs(p.x), hs.x) * .85 + .15;
            shade *= .7 + .5 * hash1(qi * 1.7 + seed + step(0, wide) * 9);
            float bolt = length(float2(abs(p.x) - ql * .36, p.y)); shade *= lerp(.25, 1, smoothstep(.0026, .0026 + 1.3 * px, bolt));
        }
        else
        {
            // Тёмный жёлоб, по нему едет название раздела, между повторами – три косых огонька.
            float2 p = float2(along, wide), hs = float2(len / 2 - .004, h / 2 - .004);
            shade *= .50 + .22 * hash1(id * 3.1 + seed); lean = bevel(p, hs, .006); shade *= step(abs(p.x), hs.x) * .5 + .5;
            float in_ = abs(wide) - h * .43; shade *= lerp(.20, 1, smoothstep(-.002, .002 + px, in_)); shade *= 1 + 1.6 * smoothstep(px * 1.4, 0, abs(in_ - .002));
            float x = frac(way) * period, word = g.C.w * line_;
            if (x < word && tall > 0 && tall < 1)
            {
                float2 uv = float2(x / line_ / 16, (g.C.y + 1 - tall) / 5);
                float ink = Names.SampleGrad(Fine, uv, ddx_, ddy_).a, halo = Names.SampleLevel(Fine, uv, 3).a;
                glow += lerp(col, 1, .34) * ink * (1.25 + 1.0 * lit + 2.6 * run) + col * halo * (.10 + .18 * lit + .35 * run);
            }
            else
            {
                float y = wide / h, k0 = (x - word - (period - word) / 2 + y * h * .5) / (h * .24), k = abs(frac(k0) - .5), on = step(abs(k0), 1.5) * step(abs(y), .22), e = max(.03, px / h * 3);
                glow += col * on * smoothstep(.20 + e, .20 - e, k) * (1.0 + 1.0 * lit + 3 * run);
            }
        }
        // Тонкая светящаяся щель между рельсом и желобом.
        float slit = abs(abs(v) - .715) * hb, w1 = max(.0016, .42 * px);
        glow += col * smoothstep(w1 + px, w1 * .5, slit) * (vary * (1.25 + 1.5 * lit) + 3 * run);
        glow += col * exp(-slit / .007) * (vary * (.07 + .16 * lit) + .22 * run);
    }
    else
    {
        // Замок: ступени, прорезь с огнём, болты.
        float x = (frac(turnA * 3 + .5) - .5) * round_ / 3; float2 p = float2(x, wide);
        lean = bevel(p, float2(.052, hb * .62), .009); shade *= lerp(.25, 1, smoothstep(.0, .004 + px, abs(max(abs(p.x) - .052, abs(p.y) - hb * .62))));
        float bolt = length(abs(p) - float2(.066, hb * .80)); shade *= lerp(.2, 1, smoothstep(.004, .004 + 1.3 * px, bolt));
        float2 slot = abs(p) - float2(.0045, hb * .36); float hole = max(slot.x, slot.y);
        if (abs(i.U.y + .022) > .03) { shade *= lerp(.15, 1, smoothstep(.0, .008, hole)); glow += col * smoothstep(px, -px * .3, hole) * (1.9 + 1.5 * lit + 2 * run); }
        shade *= .95;
    }
    float grain = noise(float3(a * R * 14, wide * 420, seed)), dirt = .1 + .5 * noise(float3(a * R * 6, wide * 14, seed)) + .28 * noise(float3(a * R * 15, wide * 34, seed + 5));
    n = normalize(n + along3 * lean.x * .8 + axis * lean.y * .8 + axis * (grain - .5) * .16 + (dirt - .47) * .10);
    float back = lerp(.34, 1, smoothstep(-.9, .4, i.W.z));                     // дальняя сторона уходит в темноту
    float3 c = metal(i.W, n, .10 + .35 * dirt, shade * (.62 + .75 * dirt)) * back * (1 + .35 * lit) + glow * lerp(.45, 1, back);
    c *= g.C.z;
    return float4(tone(c) * Frame.w, lerp(.55, 1, Frame.w));
}

// ---- Ореолы кромок и тонкие орбиты: лента постоянной толщины, повёрнутая к глазу ----
struct LO { float4 P : SV_Position; float2 U : U; float3 C : C; };
static const int Steps = 112;
LO line_vs(uint id : SV_VertexID, uint k : SV_InstanceID)
{
    static const float2 Q[6] = { float2(0, -1), float2(1, -1), float2(0, 1), float2(0, 1), float2(1, -1), float2(1, 1) };
    float2 q = Q[id % 6]; float a = (id / 6 + q.x) * 2 * PI / Steps, R, z, w; float2 t; float3 c; LO o;
    if (k < 10) { Ring g = Rings[k / 2]; R = g.A.z; z = (k & 1 ? .87 : -.87) * g.A.w; t = g.A.xy; w = .030; c = g.B.rgb * (.07 + .20 * g.B.w) * g.C.z; }
    else { float j = k - 10; R = 1.06 + .038 * j; z = 0; t = float2(1.30 - .41 * j, -.6 + .73 * j); w = max(.0026, .7 / Frame.y); c = lerp(Ice, float3(1, .72, .36), Frame.z) * (.42 + .1 * sin(a * 2 + Frame.x * .3 + j)); if (j == 1 || j == 4) { w *= 3.2; c *= .8 * step(.55, frac(a * 40 / PI)); } }
    float4 p0 = project(tilt(float3(cos(a) * R, sin(a) * R, z), t)), p1 = project(tilt(float3(cos(a + .02) * R, sin(a + .02) * R, z), t));
    float2 d = (p1.xy / p1.w - p0.xy / p0.w) * View.xz; d = normalize(d + 1e-5);
    p0.xy += float2(-d.y, d.x) * q.y * w / View.xz * p0.w; p0.z -= .004 * p0.w;
    if (k >= 10) c *= smoothstep(.1, .9, .5 + .5 * sin(a * 3 + k * 2.1)) ;      // орбиты прерываются
    else c *= lerp(.35, 1, smoothstep(.3, -.2, p0.w - 1));
    o.P = p0; o.U = float2(q.y, k < 10 ? 0 : 1); o.C = c; return o;
}
float4 line_ps(LO i) : SV_Target { float d = abs(i.U.x); return light(i.C * (i.U.y > .5 ? 1 - d * d : exp(-d * d * 5) - .0067) * Frame.w); }

// ---- Ось и наконечники ----
struct SI { float3 At : A; float2 N : B; };
struct SO { float4 P : SV_Position; float3 W : W; float3 N : N; float3 U : U; };
SO axis_vs(SI i)
{
    SO o; float a = i.At.x + Frame.x * .12, c = cos(a), s = sin(a), y = i.At.z; float2 q = normalize(i.N);
    float3 p = float3(c * i.At.y, y, s * i.At.y), n = float3(c * q.x, q.y, s * q.x);
    p = tilt(p, float2(.22, 0)); n = tilt(n, float2(.22, 0)); p.xz *= 1; o.W = p; o.N = n; o.P = project(p); o.U = i.At; return o;
}
float4 axis_ps(SO i) : SV_Target
{
    float px = 1 / Frame.y, r = i.U.y, y = abs(i.U.z); float3 c0 = lerp(Ice, float3(1, .62, .22), Frame.z);
    float ribs = frac(i.U.x / (2 * PI) * 16), rib = min(ribs, 1 - ribs) * 2 * PI * r / 16, shade = 1;
    if (r > .04) shade *= lerp(.22, 1, smoothstep(.001, .003 + px, rib)) * (.7 + .5 * hash1(floor(i.U.x / (2 * PI) * 16) + floor(y * 30) * 3));
    shade *= lerp(.55, 1, smoothstep(0, .25, abs(frac(y * 34) - .5)));
    float3 c = metal(i.W, normalize(i.N), .12, shade), hot = float3(1, .42, .12);
    // Окошки, светящиеся пояса, лопатки турбины у ядра.
    if (y > 1.115 && y < 1.15 && r > .08) c += (frac(i.U.x / (2 * PI) * 4) > .5 ? hot : c0) * smoothstep(.30, .22, abs(ribs - .5)) * 1.5;
    c += c0 * smoothstep(.003 + px, .001, abs(y - 1.072)) * 1.6;
    if (y < .64) { c += c0 * smoothstep(.003 + px, .001, abs(y - .485)) * 1.8; if (r > .06) c += lerp(Violet, c0, .4) * smoothstep(.12, .04, abs(ribs - .5)) * smoothstep(.40, .44, y) * smoothstep(.475, .46, y) * .9; }
    if (r < .03 && y > .64 && y < 1.02) c += c0 * smoothstep(.12, .06, abs(ribs - .5)) * step(.35, frac(y * 9 - Frame.x * .4)) * .8;
    return float4(tone(c) * Frame.w, lerp(.55, 1, Frame.w));
}

// ---- Осколки кристаллов ----
struct CO { float4 P : SV_Position; float3 W : W; float3 N : N; float3 U : U; };
CO shard_vs(SI i, uint k : SV_InstanceID)
{
    // At – вершина, N.x и N.y – номер грани и угла.
    float h = hash1(k * 3.7 + 1), h2 = hash1(k * 9.1 + 2), a = k * 2.399 + Frame.x * .02 * (h > .5 ? 1 : -1), R = 1.12 + .13 * h;
    float3 at = float3(cos(a) * R, .15 + sin(a) * .78 * R, -.35 + .5 * h2);
    float3 p = i.At * float3(.42, 1, .42) * lerp(.032, .058, h2) * Extra.x;
    float f = i.N.x; float3 n = normalize(float3(((uint)f & 1) ? 1 : -1, ((uint)f & 2) ? .42 : -.42, ((uint)f & 4) ? 1 : -1));
    float2x2 t1 = turn(Frame.x * .25 * (h2 - .5) + h * 6), t2 = turn(.5 + h2 * .8 - .9);
    p.xz = mul(t1, p.xz); n.xz = mul(t1, n.xz); p.xy = mul(t2, p.xy); n.xy = mul(t2, n.xy);
    CO o; o.W = p + at; o.N = n; o.P = project(o.W); o.U = float3(i.N.y == 0, i.N.y == 1, i.N.y == 2); return o;
}
float4 shard_ps(CO i) : SV_Target
{
    float3 b = i.U / fwidth(i.U); float edge = 1 - saturate(min(b.x, min(b.y, b.z)) - .4);
    float f = pow(1 - abs(normalize(i.N).z), 2); float3 base = lerp(lerp(Ice, Violet, .45), float3(.75, .8, .9), Frame.z);
    float3 c = room(reflect(float3(0, 0, -1), normalize(i.N))) * 1.3 + base * (.05 + .22 * f + .55 * edge);
    c = tone(c * Frame.w); return float4(c, .35 * Frame.w);
}

// ---- Кристаллы тем и осколки-записи ----
struct GO { float4 P : SV_Position; float3 W : W; float3 N : N; float3 U : U; nointerpolation uint I : I; };
GO gem_vs(RI i)
{
    Gem g = Gems[i.I]; float w = (4 - g.A.z) / 4, big = saturate(g.A.w * 4); GO o;
    // Маленькие медленно покачиваются, большой в середине поворачивается целиком.
    float spin = lerp(.45 * sin(Frame.x * .7 + i.I * 1.9), Frame.x * .30, step(.2, g.A.w)) + .3, lean = lerp(.10 * sin(Frame.x * .5 + i.I * 2.7), .06, big);
    float3 p = i.At.xyz * float3(lerp(.62, .56, big), 1, lerp(.62, .56, big)), n = i.N; n.y *= .62; n = normalize(n);
    p.xz = mul(turn(spin), p.xz); n.xz = mul(turn(spin), n.xz); p.xy = mul(turn(lean), p.xy); n.xy = mul(turn(lean), n.xy);
    if (g.C.x >= 0) p = 0;      // у этого форма значка, его рисует glyph
    o.N = n; o.U = float3(i.At.w, i.At.y, 0); o.I = i.I; o.W = float3(g.A.x * w, -g.A.y * w, g.A.z) + p * g.A.w * w; o.P = project(o.W); return o;
}
float4 gem_ps(GO i) : SV_Target
{
    Gem g = Gems[i.I]; float px = 1 / (Frame.y * g.A.w); float3 n = normalize(i.N), v = float3(0, 0, 1), col = g.B.rgb; float lit = g.B.w;
    clip(n.z + .02);
    // Грани-рёбра: вертикальные по краям грани и пояса, где призма переходит в остриё.
    float side = (1 - abs(i.U.x)) * .32, belt = abs(abs(i.U.y) - .46), e = min(side, belt), line_ = smoothstep(1.3 * px + .012, .3 * px, e);
    // Внутри: тёмное стекло, прожилки и свет из середины, который видно сквозь грани.
    float3 q = float3(i.W.xy / g.A.w, n.x * .8) * 1.5 + float3(i.I * 3.1, -Frame.x * .05, 0); float cloud = noise(q * 1.7), vein = pow(1 - abs(2 * noise(q * 2.3 + cloud * 2) - 1), 7);
    float2 c0 = (i.W.xy - g.A.xy * float2(1, -1) * (4 - g.A.z) / 4) / (g.A.w * (4 - g.A.z) / 4); float heart_ = exp(-dot(c0 * float2(2.4, 1), c0 * float2(2.4, 1)) * 5), facet = .35 + .9 * saturate(dot(n, normalize(float3(-.6, .55, .5))));
    // Грань чуть неровная: отражение по ней плывёт, а не лежит ровным пятном.
    float f = pow(1 - saturate(n.z), 2); float3 r = reflect(-v, normalize(n + float3(c0.x * 1.1, c0.y * .55, 0) + (cloud - .5) * .5));
    float3 deep = col * col;      // в толще стекла цвет гуще и темнее
    float3 c = float3(.006, .010, .022) + deep * (.02 + .10 * cloud * cloud) * facet + lerp(deep, col, .5) * heart_ * (.16 + .30 * lit) + col * vein * (.10 + .30 * lit) * (.4 + heart_);
    c += room(r) * lerp(1, col + .25, .55) * 1.25 + col * f * .22 * facet;
    c += (col * 1.1 + .22) * line_ * (.55 + .9 * lit) * (.5 + .6 * facet) + col * exp(-e * 22) * (.07 + .16 * lit);
    c += .5 * lamp(r, float3(-.5, .7, .5), 60);
    return float4(tone(c), .94);
}

// ---- Кристаллы в форме значка: тело с гранями по карте расстояний, одинаковое спереди и сзади ----
Texture2DArray Shapes : register(t3); SamplerState Soft : register(s0);
struct HO { float4 P : SV_Position; float2 U : U; nointerpolation uint I : I; };
HO glyph_vs(uint id : SV_VertexID, uint k : SV_InstanceID)
{
    static const float2 Q[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(-1, 1), float2(1, -1), float2(1, 1) };
    Gem g = Gems[k]; float w = (4 - g.A.z) / 4; HO o; o.U = Q[id] * 1.15; o.I = k; o.P = project(float3(g.A.x * w, -g.A.y * w, g.A.z) + float3(o.U, 0) * g.A.w * w); return o;
}
static const float LineW = .1292, Plate = .12;
float2 shape(float2 p, float k) { return Shapes.SampleLevel(Soft, float3(p * float2(.5, -.5) / 1.2 + .5, k), 0).xy; }
// Высота тела. Маленький значок: скос от края до пластины, на ней двускатное ребро по каждой линии.
// Большой (big = 1) огранён как камень: отвесный бок, крутой скос, пологий купол и площадка наверху.
float tall(float2 p, float k, float big)
{
    float2 s = shape(p, k); float x = -s.x, ridge = x > 0 ? max(0, LineW - s.y) : 0;
    float flat_ = min(x * 1.15, Plate) + ridge * .85, stone = min(x * (x > 0 ? 5 : 1.15), .07) + clamp(x - .014, 0, .10) * 1.0 + clamp(x - .114, 0, .30) * .46 + ridge * .55;
    return lerp(flat_, stone, big);
}
float3 slope(float2 p, float k, float e, float big)
{
    return normalize(float3(tall(p - float2(e, 0), k, big) - tall(p + float2(e, 0), k, big), tall(p - float2(0, e), k, big) - tall(p + float2(0, e), k, big), 2 * e));
}
// Скол: ближайшая и вторая точки на неровной сетке. xy – наклон грани, z – её случайное число, seam – расстояние до шва.
float3 facets(float2 p, out float seam)
{
    float2 c = floor(p), best = 0; float a = 9, b = 9;
    [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++)
    {
        float2 q = c + float2(x, y), v = q + .5 + .42 * (float2(hash1(q.x * 1.7 + q.y * 9.2), hash1(q.x * 6.3 + q.y * 2.9)) * 2 - 1) - p; float d = dot(v, v);
        if (d < a) { b = a; a = d; best = q + 100; } else b = min(b, d);
    }
    seam = (sqrt(b) - sqrt(a)) * .15; float h = hash1(best.x * 3.1 + best.y * 7.7), h2 = hash1(best.x * 5.3 + best.y * 1.9);
    return float3(float2(h, h2) - .5, frac(h * 7 + h2 * 3));
}
float3 rainbow(float t) { return .5 + .5 * cos(2 * PI * (t + float3(0, .33, .67))); }
float4 glyph_ps(HO i) : SV_Target
{
    Gem g = Gems[i.I]; float k = g.C.x, t = Frame.x, px = 1 / (Frame.y * g.A.w), lit = g.B.w, big = smoothstep(.12, .22, g.A.w), Tall = lerp(.235, .39, big); float3 col = g.B.rgb;
    float2x2 yaw = turn(lerp(.46, .40, big) * sin(t * .7 + i.I * 1.9) + .34 * big), nod = turn(.17 * sin(t * .5 + i.I * 2.7) - lerp(.10, .22, big));
    float3 o = float3(i.U, 0), d = normalize(float3(i.U * .28 * big, -1));   // большой виден с перспективой
    o.yz = mul(o.yz, nod); d.yz = mul(d.yz, nod); o.xz = mul(o.xz, yaw); d.xz = mul(d.xz, yaw);
    // Луч идёт сквозь слой, где стоит тело; самое близкое касание даёт гладкий край.
    float from = (Tall - o.z) / d.z, to = (-Tall - o.z) / d.z, best = 9, at = from, was = from; bool hit = false;
    int steps = big > 0 ? 32 : 20;
    [loop] for (int n = 0; n <= steps && !hit; n++)
    {
        float s = lerp(from, to, n / (float)steps); float3 p = o + d * s; float f = abs(p.z) - tall(p.xy, k, big);
        if (f < best) { best = f; at = s; }
        if (f < 0) { hit = true; float a = was, b = s; [loop] for (int m = 0; m < 5; m++) { float c = (a + b) / 2; float3 q = o + d * c; if (abs(q.z) < tall(q.xy, k, big)) b = c; else a = c; } at = b; }
        was = s;
    }
    float cover = hit ? 1 : saturate(1 - best * .75 / px); clip(cover - .02);
    float3 p = o + d * at; float face = p.z < 0 ? -1 : 1, e = max(.014, px * .7); float2 s = shape(p.xy, k);
    // Огранка: пластина и рёбра сколоты на грани, у каждой свой наклон. Сзади грани другие, и сквозь стекло они ломают рисунок.
    float seam, seam2; float3 cut = facets(p.xy * 3.3 + k * 5.7, seam), nb = slope(p.xy, k, e, big); nb = normalize(nb + float3(cut.xy * lerp(.55, .22, big), 0)) * float3(1, 1, face);
    float3 bend = refract(d, nb, .66); float deepness = 2 * max(tall(p.xy, k, big), .02); float2 far = p.xy + bend.xy / max(.3, abs(bend.z)) * deepness;
    float3 cut2 = facets(far * 2.6 + k * 3.1 + 40, seam2), nf = normalize(slope(far, k, e * 1.5, big) + float3(cut2.xy * .9, 0)) * float3(1, 1, -face);
    float3 w = nb, r2 = reflect(bend, nf); w.xz = mul(yaw, w.xz); w.yz = mul(nod, w.yz); r2.xz = mul(yaw, r2.xz); r2.yz = mul(nod, r2.yz);
    float nz = saturate(w.z), fres = pow(1 - nz, 3), spark = pow(saturate(dot(r2, normalize(float3(-.35, .55, -.75)))), 5) + pow(saturate(dot(r2, normalize(float3(.6, -.3, -.7)))), 9);
    // Перелив густой: цвет темы главный, радуга приходит гранями и уходит при повороте.
    float3 film = rainbow(nz * 1.1 + cut.z * .55 + w.x * .5 - w.y * .3 + t * .05); film *= film; float3 inner = rainbow(cut2.z * .9 + dot(r2, float3(.5, .4, .2)) + t * .04); inner *= inner;
    float3 deep = col * col * col, tint = lerp(col, film, lerp(.45, .6, big));
    float3 c = float3(.004, .007, .016) + deep * (.05 + .16 * cut2.z) + lerp(deep, inner * (.25 + .75 * col), .5) * spark * (.55 + .5 * lit);
    c += room(reflect(float3(0, 0, -1), w)) * lerp(1, film * 1.3 + .1, .6) * (.25 + 1.0 * cut.z * cut.z) + room(r2) * (deep + .05) * (.35 + .9 * cut2.z) + tint * fres * .16;
    // Большой камень освещён сверху слева: верхние скосы светлее, нижние и бок уходят в тень.
    float sun = saturate(dot(w, normalize(float3(-.50, .72, .48))));
    c = c * lerp(1, .40 + 1.1 * sun, big) + lerp(deep, film * (.35 + .65 * col), .55) * pow(sun, 2.5) * (.12 + .34 * cut.z) * big;
    // Гребень ребра и край тела горят тонкой нитью: по ним значок и узнаётся.
    float crest = smoothstep(px * 1.2 + .004, 0, s.y), rim = smoothstep(px * 1.5 + .006, 0, -s.x), chip = smoothstep(px * 1.4 + .006, 0, seam) * smoothstep(0, .05, -s.x);
    c += (lerp(col, film, .35) * 1.5 + .22) * crest * (.62 + .8 * lit) + tint * rim * (.55 + .5 * lit) + tint * chip * lerp(.26, .05, big) + deep * exp(-s.y * 22) * (.10 + .3 * lit);
    c += lamp(w, float3(-.32, .5, .8), 160) * 1.1 * float3(.9, .95, 1);
    return float4(tone(c), lerp(.90, .98, saturate(fres + crest))) * cover;
}

// ---- Плоские картины: ядро, луч с подставкой, искры ----
Texture2D Tex : register(t0); SamplerState Sam : register(s0);
struct FO { float4 P : SV_Position; float2 U : U; nointerpolation float K : K; };
FO flat_vs(uint id : SV_VertexID, uint k : SV_InstanceID)
{
    static const float2 Q[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(-1, 1), float2(1, -1), float2(1, 1) };
    FO o; float2 q = Q[id]; o.K = k; float3 p;
    if (k == 0) { p = float3(q * float2(.8, .62), 0); o.U = p.xy; }
    else if (k == 1) { p = float3(q.x * .82, -1.37 + q.y * .235, 0); o.U = p.xy; }
    else
    {
        float h = hash1(k * 1.3), h2 = hash1(k * 5.9), a = k * 2.4 + Frame.x * .04 * (1 + h), R = .55 + .75 * h2, r = lerp(.004, .011, h * h);
        p = float3(cos(a) * R, sin(k * 5.1 + Frame.x * .1) * .95, sin(a) * R * .8) + float3(q * r, 0); o.U = q;
    }
    o.P = project(p); return o;
}
static const float CR = .37;
float3 heart(float2 u)
{
    float r = length(u) / CR, t = Frame.x; float3 c = 0; float2 p = u / CR;
    float gold = Frame.z;
    if (r < 1)
    {
        float z = sqrt(1 - r * r);
        // Несколько прозрачных оболочек друг в друге: туман виден на разной глубине.
        for (int k = 0; k < 3; k++)
        {
            float s = 1 - k * .26; if (r > s) continue;
            float3 q = float3(p, sqrt(s * s - r * r)); q.xz = mul(turn(t * (.10 + .07 * k) + k * 2), q.xz); q.xy = mul(turn(.4 + k), q.xy);
            float3 w = q * (2.1 + k * .5) + float3(0, 0, t * .06); float bend = fbm(w + 5);
            float ridge = 1 - abs(2 * fbm(w * 1.35 + bend * 1.9) - 1); ridge = pow(saturate(ridge), 9);
            float cloud = smoothstep(.36, .74, bend); float3 hue = lerp(float3(.16, .34, 1), float3(.86, .2, .95), smoothstep(.35, .62, fbm(w * .8 + 20)));
            hue = lerp(hue, k == 1 ? float3(.65, .78, .95) : float3(1, .7, .32), gold);
            c += hue * (cloud * .24 + ridge * 1.5) * (1 - .15 * k);
            float3 sp = q * 13, si = floor(sp); float star = hash(si + k * 7), m = length(frac(sp) - .5);
            c += step(.962, star) * smoothstep(.28, .0, m) * float3(.9, .92, 1) * (1.3 + .9 * sin(t * 1.5 + star * 900));
        }
        c *= .55 + .6 * smoothstep(1, .3, r);
        c += lerp(float3(.30, .5, 1), float3(.8, .85, .9), gold) * (pow(1 - z, 2.6) * 1.0 + .05);         // стекло по краю
        c += .55 * smoothstep(.05, 0, abs(length(p - float2(.1, -.12)) - .88)) * pow(saturate(dot(normalize(p + 1e-4), normalize(float2(-.6, .8)))), 6) * float3(.7, .85, 1);
    }
    // Вспышка в середине и её длинный луч.
    float d = length(u); float beat = 1 + .07 * sin(t * 1.3) + .05 * sin(t * 2.9);
    float3 hot = lerp(float3(1, .72, 1), float3(1, .86, .6), gold);
    c += hot * (exp(-d * 34) * 2.6 + exp(-d * 11) * .34) * beat * lerp(1, .5, gold);
    c += lerp(float3(.75, .45, 1), float3(1, .7, .35), gold) * exp(-abs(u.y) * 130) * exp(-abs(u.x) * 4.2) * .8 * beat * smoothstep(.8, .5, abs(u.x));
    c += lerp(float3(.75, .45, 1), float3(1, .7, .35), gold) * exp(-abs(u.x) * 170) * exp(-abs(u.y) * 9) * .6 * beat;
    // Ореол вокруг шара.
    if (r >= 1) c += lerp(lerp(Ice, Violet, .5), float3(.8, .6, .35), gold) * (exp(-(r - 1) * 9) * .50 + exp(-(r - 1) * 2.4) * .16) * smoothstep(1.66, 1.1, r);
    return c * View.w;
}
float4 beam(float2 u)
{
    float t = Frame.x, y = u.y, top = -1.150, floor_ = -1.45; float3 c = 0; float2 e = float2(u.x, (y - floor_) / .165); float r = length(e);
    float down = saturate((top - y) / (top - floor_)), w = lerp(.012, .24, down), side = u.x / w;
    float rays = .55 + .9 * noise(float3(side * 5, t * .35, 3)) * noise(float3(side * 11, t * .2, 9)) * 2;
    if (y < top && y > floor_ - .01) c += lerp(Ice, Violet, .75 * (1 - down)) * exp(-side * side * 2.0) * lerp(1.5, .42, down) * rays + float3(.8, .85, 1) * exp(-abs(u.x) * 110) * (1.4 - .5 * down);
    float px = 2 / Frame.y, ring = 0, ang = atan2(e.y, e.x);
    [unroll] for (int k = 0; k < 7; k++)
    {
        float R = .11 + .098 * k, d = abs(r - R), a = ang + t * .12 * (k % 2 ? 1 : -1) * (1 + k * .2), wide = k == 3 || k == 5 ? .016 : 0;
        float cut = k % 2 ? step(.30, frac(a * (3 + k) / PI)) : 1; if (k == 5) cut *= step(.5, frac(a * 30 / PI));
        ring += smoothstep(px * 1.6, 0, (d - wide) * lerp(.4, 1, abs(e.x) / max(r, .01))) * cut * (1 - k * .10) * (wide > 0 ? .5 : 1) + exp(-d * 40) * .13;
    }
    c += lerp(Ice, float3(.1, .4, 1), .4) * ring * smoothstep(.82, .5, r) + float3(.7, .85, 1) * (exp(-r * 20) * 2.6 + exp(-r * 6) * .45) * smoothstep(.8, .3, r);
    return light(c * (1 - Frame.z) * Frame.w);
}
// Ядро считается отдельной картинкой без сглаживания: краёв внутри него нет.
FO heart_vs(uint id : SV_VertexID) { FO o; float2 q = float2((id << 1) & 2, id & 2) * 2 - 1; o.U = q * float2(.8, .62); o.K = 0; o.P = float4(q, .5, 1); return o; }
float4 heart_ps(FO i) : SV_Target
{
        float3 c = tone(heart(i.U)); float r = length(i.U) / CR, l = max(c.r, max(c.g, c.b));
        return float4(c, r < 1 ? max(l * .6, lerp(.80, .55, Frame.z) * smoothstep(1, .985, r) * saturate(View.w)) : l * .6);
}
float4 flat_ps(FO i) : SV_Target
{
    if (i.K < .5) return Tex.Sample(Sam, i.U / float2(1.6, -1.24) + .5);
    if (i.K < 1.5) return beam(i.U);
    float d = length(i.U), h = hash1(i.K * 2.2); float3 col = lerp(h > .85 ? float3(1, .5, .2) : Ice, float3(1, .75, .4), Frame.z);
    return light(col * (exp(-d * d * 5) - .0067) * (.5 + .5 * sin(Frame.x * (.6 + h) + h * 40)) * 1.4 * Frame.w * Extra.x);
}

// ---- Дымка за сферой: на ней держатся свет и подписи, если обои светлые ----
FO haze_vs(uint id : SV_VertexID)
{
    static const float2 Q[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(-1, 1), float2(1, -1), float2(1, 1) };
    FO o; o.U = Q[id]; o.K = 0; o.P = float4(Q[id].x, (Q[id].y * 1.36 - View.y) / View.z, .5, 1); return o;
}
float4 haze_ps(FO i) : SV_Target   // в маленькую картинку: дымка мягкая и почти стоит
{
    float r = length(i.U * float2(1.02, 1)), a = smoothstep(1.0, .45, r); float3 q = float3(i.U * 1.7, Frame.x * .02);
    float smoke = fbm(q + fbm(q * 1.6 + 4) * 1.2); float3 blue = lerp(float3(.02, .13, .40), float3(.10, .07, .05), Frame.z);
    a *= .46 + .30 * smoke; return float4((float3(.008, .016, .035) + blue * smoothstep(.35, .85, smoke) * .55 + blue * exp(-r * 3) * .5) * a, a);
}

// ---- Сияние: яркое размывается и ложится поверх ----
struct BO { float4 P : SV_Position; float2 U : U; };
BO full_vs(uint i : SV_VertexID) { BO o; o.U = float2((i << 1) & 2, i & 2); o.P = float4(o.U * float2(2, -2) + float2(-1, 1), 0, 1); return o; }
float4 copy_ps(BO i) : SV_Target { return Tex.Sample(Sam, i.U); }
float4 pick_ps(BO i) : SV_Target
{
    float w, h; Tex.GetDimensions(w, h); float2 d = 1 / float2(w, h); float4 c = 0;
    c += Tex.Sample(Sam, i.U + d * float2(-1, -1)); c += Tex.Sample(Sam, i.U + d * float2(1, -1)); c += Tex.Sample(Sam, i.U + d * float2(-1, 1)); c += Tex.Sample(Sam, i.U + d * float2(1, 1));
    c /= 4; float l = max(c.r, max(c.g, c.b)); return float4(c.rgb * smoothstep(.30, .85, l), 1);
}
float4 blur(float2 u, float2 d) { float4 c = Tex.Sample(Sam, u) * .16; [unroll] for (int k = 1; k < 7; k++) { float g = exp(-k * k / 14.0) * .155; c += (Tex.Sample(Sam, u + d * k) + Tex.Sample(Sam, u - d * k)) * g; } return c; }
float4 blurx_ps(BO i) : SV_Target { float w, h; Tex.GetDimensions(w, h); return blur(i.U, float2(1.35 / w, 0)); }
float4 blury_ps(BO i) : SV_Target { float w, h; Tex.GetDimensions(w, h); return blur(i.U, float2(0, 1.35 / h)); }
float4 add_ps(BO i) : SV_Target { float3 c = Tex.Sample(Sam, i.U).rgb * .50; return float4(c, max(c.r, max(c.g, c.b)) * .5); }
