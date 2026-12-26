// Солнце и чёрная дыра над фигурой. Считается для каждой точки, картинок внутри нет.
cbuffer C : register(b0) { float Time; float Hot; float Hole; float Pixels; };

struct V { float4 P : SV_Position; float2 U : TEXCOORD0; };
V vs(uint i : SV_VertexID) { V o; o.U = float2((i << 1) & 2, i & 2) * 2 - 1; o.P = float4(o.U.x, -o.U.y, 0, 1); return o; }

// Случайные числа лежат готовыми в кубике 64×64×64 (Star.cs): считать их на каждую точку в разы дороже.
Texture3D Grain : register(t0); SamplerState Wrap : register(s0);
float noise(float3 p) { float3 i = floor(p), f = frac(p); f = f * f * f * (f * (f * 6 - 15) + 10); return Grain.SampleLevel(Wrap, (i + f + .5) / 64, 0).r; }
float fbm(float3 p) { float s = 0, a = .5; for (int i = 0; i < 5; i++) { s += a * noise(p); p = p * 2.03 + 7.1; a *= .5; } return s; }
float2x2 turn(float a) { float s = sin(a), c = cos(a); return float2x2(c, -s, s, c); }

// Цвет раскалённого газа: от тёмно-красного через оранжевый к белому.
float3 heat(float t) { t = max(t, 0); return float3(1.0, .36, .055) * t * 1.25 + float3(.35, .5, .12) * t * t * 1.1 + float3(.15, .3, .55) * t * t * t * .55; }

static const float R = .4;

float4 sun(float2 u)
{
    float r = length(u); float3 c = 0;
    float2 d = u / max(r, .001);
    if (r < R)
    {
        float z = sqrt(R * R - r * r) / R; float3 n = float3(u / R, z), p = n;
        p.xy = mul(turn(.35), p.xy); p.xz = mul(turn(Time * .11), p.xz);
        // Газ течёт: рисунок искажается сам собой.
        float3 w = float3(fbm(p * 2.2 + Time * .05), fbm(p * 2.2 + 11 - Time * .04), fbm(p * 2.2 + 23));
        float flow = fbm(p * 3.2 + w * 2.4), grain = 1 - abs(2 * fbm(p * 7.5 + w * 1.6 + Time * .06) - 1);
        float spots = smoothstep(.42, .26, fbm(p * 2.3 + 40)) * .22, veins = pow(saturate(grain), 5);
        float t = .5 + .5 * smoothstep(.25, .75, flow) + .3 * veins - spots;
        t *= .5 + .5 * pow(z, .6);              // край диска темнее: шар, а не кружок
        t *= 1 + .2 * Hot; c = float3(1.9, .52, .05) * t + float3(.7, .75, .16) * t * t * t + float3(.2, .4, .5) * pow(t, 6) * .5;
        c += float3(1, .32, .06) * pow(saturate(1 - z), 3.2) * .9;   // тонкая светящаяся оболочка по краю
    }
    // Корона и языки пламени.
    float e = max(r / R - 1, 0), ang = fbm(float3(d * 1.7, Time * .07)), rays = fbm(float3(d * 4.2, e * 1.3 - Time * .22));
    float fade = smoothstep(.98, .5, r);
    float tongues = smoothstep(.46, .78, fbm(float3(d * 3.1, e * 2.2 - Time * .3)) + .16 - e * .75) * smoothstep(0, .06, e);
    float glow = exp(-e * 5.2) * .75 + exp(-e * 2.1) * (.12 + .75 * ang * rays * 1.7);
    float3 g = (float3(1, .47, .13) * glow * (.8 + .4 * Hot) + heat(tongues * .85) * exp(-e * 2.6)) * fade;
    if (r >= R) c = g;
    c = 1 - exp(-c * 1.25);
    float lum = max(c.r, max(c.g, c.b));
    return float4(c, r < R ? 1 : lum * .62);
}

float swirl(float3 p, float r, float w, float t)
{
    float2 dir = mul(turn(-t * w * 1.6), p.xz) / r;
    return fbm(float3(dir * 2.6, r * 2.1)) * .65 + fbm(float3(dir * 1.2, r * 6.5)) * .55;
}

float3 gas(float3 p, float r, float3 v)
{
    // Ближе к дыре быстрее и горячее. Летящая на нас сторона ярче.
    float w = 2.6 / pow(r, 1.5), k = (r - 2.6) / 5.4;
    // Внутри газ крутится быстрее, и рисунок бы бесконечно наматывался. Поэтому два слоя по 12 секунд сменяют друг друга.
    float a = frac(Time / 12), b = frac(Time / 12 + .5);
    float n = lerp(swirl(p, r, w, (b - .5) * 12), swirl(p, r, w, (a - .5) * 12), 1 - abs(2 * a - 1));
    // Сгустки и рукава летят по кругу целиком, оборот около 7 секунд: по ним и видно вращение.
    float2 q = mul(turn(-Time * .9), p.xz) / r; float turnAt = atan2(q.y, q.x) + r * .55;
    float arms = pow(.5 + .5 * cos(turnAt * 2), 2), spot = pow(saturate(.5 + .5 * cos(turnAt + 1.1)), 14);
    float body = smoothstep(0, .07, k) * pow(saturate(1 - k), 1.5) * (.12 + 2.6 * n * n * (.25 + 1.15 * arms) + 1.5 * spot);
    float3 move = normalize(float3(-p.z, 0, p.x)); float beam = pow(saturate(1 / (1 + .52 * dot(move, v) * sqrt(2.6 / r))), 3.2);
    return heat(body * (1.75 - 1.1 * k)) * beam * 1.5;
}

float4 hole(float2 u)
{
    float tilt = .3 + .025 * sin(Time * .3), roll = -.3;
    u = mul(turn(roll), u) * 8.9;
    float3 o = float3(0, 0, -18), v = float3(0, 0, 1), p = float3(u.x, u.y * -1, 0) + o;
    p.yz = mul(turn(tilt), p.yz); v.yz = mul(turn(tilt), v.yz);
    float3 h = cross(p, v); float h2 = dot(h, h); float3 c = 0; float a = 0; bool fell = false; float low = 99;
    [loop] for (int i = 0; i < 260; i++)
    {
        float r2 = dot(p, p), r = sqrt(r2);
        low = min(low, r);
        if (r < 1.02) { fell = true; break; }
        if (r > 8.05 && dot(p, v) > 0) break;   // улетает и диска уже не встретит
        float s = clamp((r - .8) * .07, .012, 1.1);
        v += -1.5 * h2 * p / (r2 * r2 * r) * s; float3 q = p + v * s;
        if (p.y * q.y < 0)
        {
            float3 x = lerp(p, q, p.y / (p.y - q.y)); float rr = length(x);
            if (rr > 2.6 && rr < 8 && low > 1.75)   // лучи, обернувшиеся вокруг дыры, на малом размере дают рябь
            { float3 g = gas(x, rr, normalize(v)); float m = saturate(max(g.r, g.g) * 1.1); c += g * (1 - a); a += (1 - a) * m * .8; }
        }
        p = q;
    }
    c *= 1 + .45 * Hot; c = 1 - exp(-c * 1.35);
    float lum = max(c.r, max(c.g, c.b));
    return float4(c, fell ? 1 : max(a * .9, lum * .6));
}

float4 ps(V i) : SV_Target
{
    // Четыре пробы на точку: края ровные.
    float4 s = 0; float h = .47 / Pixels;   // не .5: проба ровно в центре даёт деление на ноль
    // Солнцу четыре пробы нужны только у края диска, остальное и так гладкое.
    if (Hole < .5 && abs(length(i.U) - R) > 3 / Pixels) return sun(i.U + .13 * h);
    // Дыре хватает двух проб наискосок: она рисуется вдвое чаще солнца.
    int step = Hole > .5 ? 3 : 1;
    [loop] for (int k = 0; k < 4; k += step)
    {
        float2 u = i.U + float2(k % 2 == 0 ? -h : h, k < 2 ? -h : h);
        s += Hole > .5 ? hole(u) : sun(u);
    }
    s *= Hole > .5 ? .5 : .25;
    if (Hole > .5)
    {
        // Мягкое сияние вокруг, чтобы дыра не была наклейкой.
        float r = length(i.U); float g = exp(-abs(r - .34) * 7) * .2 * smoothstep(.98, .55, r);
        s.rgb += float3(1, .45, .15) * g * (1 - s.a); s.a = max(s.a, g * .5);
    }
    return s;
}
