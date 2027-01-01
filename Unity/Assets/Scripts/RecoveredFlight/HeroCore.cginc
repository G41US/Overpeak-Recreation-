// The hero's surfaces and how they take light. Plain shared syntax: the look preview compiles this file as GLSL too.
#ifndef HERO_CORE
#define HERO_CORE

struct HeroSurf { float3 albedo; float2 nrm; float smooth_, occ, hair; };

// Same highlight as Unity's mobile Standard, facing term included.
float HeroSpec(float3 N, float3 V, float3 L, float smooth_)
{
    float3 H = normalize(L + V); float nh = saturate(dot(N, H)), lh = saturate(dot(L, H)), a = (1.0 - smooth_) * (1.0 - smooth_);
    float d = nh * nh * (a * a - 1.0) + 1.00001;
    return min(a * a / (max(0.1, lh * lh) * (a + 0.5) * d * d * 4.0), 12.0) * saturate(dot(N, L));
}
float HeroFresnel(float3 N, float3 V) { float f = 1.0 - saturate(dot(N, V)); return f * f * f; }
float HeroLum(float3 c) { return dot(c, float3(0.3, 0.6, 0.1)); }

// 1 up close, 0 before threads get as small as pixels and start to shimmer.
float HeroNear(float2 threads) { return saturate(1.45 - 4.0 * max(length(ddx(threads)), length(ddy(threads)))); }
// Bends a normal by a slope map without tangents: the cape is rebuilt every frame and has none.
float3 HeroBend(float3 N, float3 p, float2 uv, float2 slope)
{
    float3 dx = ddx(p), dy = ddy(p), a = cross(dy, N), b = cross(N, dx); float2 ux = ddx(uv), uy = ddy(uv);
    float3 T = a * ux.x + b * uy.x, B = a * ux.y + b * uy.y;
    return normalize(N + (T * slope.x + B * slope.y) / sqrt(max(max(dot(T, T), dot(B, B)), 1e-20)));
}

// ---- skin: vertex colour r = hair roots, g = blood near the surface, b = occlusion, a = lips
HeroSurf HeroSkinSurf(sampler2D detail, sampler2D strands, float2 uv, float4 c, float3 skin, float3 hair)
{
    c = saturate(c);                                                    // antialiasing reads past a triangle's edge, and a root of less than 0 blooms red
    HeroSurf o; float4 d = tex2D(detail, uv * 14.0);
    float2 p = uv - float2(0.516, 0.70);                               // hair grows away from the face, which is the middle of the head's map
    float2 flow = float2(atan2(p.x, p.y + 0.0001) * 1.9, length(p) * 0.9);
    float3 s = tex2D(strands, flow).rgb;
    o.hair = smoothstep(0.38, 0.58, c.r + (s.r - 0.5) * 0.45 * step(0.01, c.r));
    float3 a = skin * (0.90 + 0.20 * d.a) * (0.94 + 0.12 * d.b);
    a *= lerp(float3(1.0, 1.0, 1.0), float3(1.06, 0.80, 0.78), c.g);   // blood
    a *= lerp(float3(1.0, 1.0, 1.0), float3(0.86, 0.52, 0.55), c.a);   // lips
    o.albedo = lerp(a, hair * (0.25 + 0.95 * s.r), o.hair);
    o.nrm = (d.rg * 2.0 - 1.0) * 0.16 * (1.0 - o.hair);
    o.smooth_ = lerp(0.40 + 0.12 * (d.b - 0.5) + 0.14 * c.a + 0.05 * c.g, 0.25, o.hair); o.occ = c.b;
    return o;
}
// light = after shadows, raw = before. A little red light bleeds past the edge of shadow and into creases.
float3 HeroSkinLit(HeroSurf s, float3 N, float3 V, float3 L, float3 light, float3 raw, float3 ambient, float3 env)
{
    float skin = 1.0 - s.hair, nl = dot(N, L), open = saturate(light.g / max(raw.g, 0.0001)), nv = HeroFresnel(N, V);
    float3 wrap = float3(0.22, 0.09, 0.06) * skin + 0.06;
    float3 d = saturate((nl + wrap) / (1.0 + wrap)), reach = float3(lerp(open, sqrt(open), skin), open, open), ao = float3(lerp(s.occ, sqrt(s.occ), skin * 0.5), s.occ, s.occ);
    float3 c = s.albedo * (raw * reach * d * saturate(ao * 1.5) + ambient * ao);
    c += light * (0.030 + 0.02 * s.hair) * HeroSpec(N, V, L, s.smooth_) * s.occ;
    c += (env * (0.022 + 0.10 * nv) * 0.8 + ambient * s.albedo * nv * 0.5) * s.occ * s.occ;
    return c;
}

// ---- eyes: vertex colour b = shade of the lids
HeroSurf HeroEyeSurf(sampler2D eye, float2 uv, float4 c)
{
    HeroSurf o; float3 t = tex2D(eye, uv).rgb; float red = saturate((t.r - t.b) * 2.0);
    o.albedo = lerp(t * float3(0.72, 0.74, 0.76), t * 1.25, red * step(t.r, 0.5)); o.nrm = float2(0.0, 0.0); o.smooth_ = 0.90; o.occ = saturate(c.b); o.hair = 0.0;
    return o;
}
float3 HeroEyeLit(HeroSurf s, float3 N, float3 V, float3 L, float3 light, float3 ambient, float3 env)
{
    float3 c = s.albedo * (light * saturate((dot(N, L) + 0.2) / 1.2) + ambient) * s.occ;
    // The sky seen in the tear film: one small spot high on the eye, so that they live in shade too.
    float3 S = normalize(V + float3(0.0, 0.55, 0.0) + cross(V, float3(0.0, 0.25, 0.0)));
    float w = saturate(dot(N, normalize(S + V)));
    w *= w; w *= w; w *= w; w *= w; w *= w; w *= w; w *= w;
    return c + light * 0.04 * HeroSpec(N, V, L, s.smooth_) + env * (0.035 + 0.25 * HeroFresnel(N, V)) * s.occ + ambient * w * 0.55 * s.occ;
}

// ---- hair: v runs from the tips (0) to the roots (1)
float HeroStrandEnds(float3 s, float2 uv) { return saturate((uv.y + 0.02 - s.b * 0.30) * 14.0) * saturate((0.985 - s.g * 0.12 - uv.y) * 30.0); }
HeroSurf HeroHairSurf(sampler2D strands, float2 uv, float3 hair)
{
    HeroSurf o; float3 s = tex2D(strands, float2(uv.x * 1.1, uv.y * 0.35)).rgb;
    o.albedo = hair * (0.40 + 0.95 * s.r) * lerp(1.1, 0.7, uv.y); o.hair = HeroStrandEnds(s, uv);
    o.nrm = float2(s.g - 0.5, s.r); o.smooth_ = 0.3; o.occ = lerp(1.0, 0.62, smoothstep(0.55, 1.0, uv.y)) * (0.7 + 0.5 * s.r);
    return o;
}
float HeroStrandSpec(float3 T, float3 H, float power) { float d = dot(T, H); return pow(max(1.0 - d * d, 0.0001), power * 0.5); }
float3 HeroHairLit(HeroSurf s, float3 N, float3 T, float3 V, float3 L, float3 light, float3 ambient, float3 env)
{
    float3 H = normalize(L + V), c = s.albedo * (light * saturate((dot(N, L) + 0.3) / 1.3) + ambient * s.occ);
    float shift = s.nrm.x * 0.5, face = saturate(dot(N, L) * 1.5 + 0.25);
    float3 first = normalize(T + N * (shift - 0.10)), second = normalize(T + N * (shift + 0.18));
    c += light * face * s.occ * (0.030 * s.nrm.y * HeroStrandSpec(first, H, 90.0) + s.albedo * 0.7 * HeroStrandSpec(second, H, 18.0));
    float3 up = normalize(float3(0.0, 1.0, 0.0) + V);                  // the bright sky as a second, wide light
    c += (ambient * 0.07 * HeroStrandSpec(first, up, 24.0) * s.nrm.y * saturate(N.y + 0.4) + (env * 0.05 + ambient * 0.07) * HeroFresnel(N, V)) * s.occ;
    return c;
}

// ---- suit. map: rg = relief of the painted panels, b = creases, a = knitted mesh, not plate
HeroSurf HeroSuitSurf(sampler2D suit, sampler2D map, sampler2D weave, float2 uv, float4 c)
{
    HeroSurf o; float4 m = tex2D(map, uv), w = tex2D(weave, uv * 52.0); float4 t = tex2D(suit, uv);   // alpha is the painted gloss
    float knit = m.a * HeroNear(uv * 832.0);
    o.albedo = t.rgb * (1.0 + (w.b - 0.5) * 0.5 * knit) * lerp(0.65, 1.12, m.b);
    o.nrm = m.rg * 2.0 - 1.0 + (w.rg * 2.0 - 1.0) * 0.45 * knit;
    o.smooth_ = lerp(0.26, 0.56, t.a) * lerp(0.6, 1.0, m.b); o.occ = saturate(c.b) * lerp(0.45, 1.0, m.b); o.hair = knit;
    return o;
}
float3 HeroSuitLit(HeroSurf s, float3 N, float3 V, float3 L, float3 light, float3 ambient, float3 env, float night)
{
    float f = HeroFresnel(N, V), nl = saturate(dot(N, L));
    float3 c = s.albedo * (light * nl + ambient * s.occ) + light * 0.045 * HeroSpec(N, V, L, s.smooth_) * s.occ;
    c += env * (0.03 + 0.14 * f) * s.smooth_ * s.occ;
    // Short fibres catch light at the edges: what lifts a black suit off a dark street.
    float3 tint = lerp(float3(1.0, 1.0, 1.0), s.albedo / max(HeroLum(s.albedo), 0.01), 0.5);
    c += tint * s.occ * (light * nl * f * 0.07 + ambient * (f * lerp(0.16, 0.34, night) + lerp(0.0, 0.035, night)) * (0.65 + 0.35 * N.y));
    return c;
}

// ---- cape
HeroSurf HeroCapeSurf(sampler2D weave, float2 uv, float3 color)
{
    HeroSurf o; float4 w = tex2D(weave, uv * 30.0); float fine = HeroNear(uv * 480.0); w.b = lerp(0.55, w.b, fine);
    o.albedo = color * (0.90 + 0.18 * w.b); o.nrm = (w.rg * 2.0 - 1.0) * 0.20 * fine; o.smooth_ = 0.32; o.occ = 1.0; o.hair = w.b;
    return o;
}
float3 HeroCapeLit(HeroSurf s, float3 N, float3 V, float3 L, float3 light, float3 raw, float3 ambient, float3 env, float night)
{
    float f = HeroFresnel(N, V), nl = dot(N, L); float3 cloth = s.albedo;
    float3 c = cloth * (light * saturate((nl + 0.15) / 1.15) + ambient);
    c += light * 0.025 * HeroSpec(N, V, L, s.smooth_) + env * (0.008 + 0.05 * f);
    float3 sheen = sqrt(cloth) * 0.25 + 0.015;
    c += sheen * f * (light * saturate(nl) * 0.45 + ambient * lerp(0.35, 0.8, night));
    // Sun through the cloth. Its own shadow lies on this side, so most of it has to ignore shadows.
    float3 through = cloth * (0.35 + 0.65 * s.hair);
    c += through * lerp(light, raw, 0.5) * saturate(-nl) * 0.45 * (0.6 + 0.4 * saturate(-dot(V, L)));
    return c;
}

// Normal and crease map of the suit from its own painting. px = one texel.
float HeroSuitHeight(sampler2D suit, float2 uv) { float3 c = tex2D(suit, uv).rgb; return HeroLum(sqrt(c)) + 0.5 * max(0.0, sqrt(c.r) - sqrt(c.g)); }
float4 HeroSuitMap(sampler2D suit, float2 uv, float2 px)
{
    float h = HeroSuitHeight(suit, uv), sum = 0.0, rough = 0.0; float2 g = float2(0.0, 0.0);
    for (int i = 0; i < 8; i++)
    {
        float a = float(i) * 0.7853982; float2 d = float2(cos(a), sin(a));
        g += d * (HeroSuitHeight(suit, uv + d * px * 1.3) * 0.7 + HeroSuitHeight(suit, uv + d * px * 2.8) * 0.3);
        float n = HeroSuitHeight(suit, uv + d * px * 7.0); sum += n; rough += abs(HeroSuitHeight(suit, uv + d * px * 4.0) - n);
    }
    float crease = saturate(1.0 - max(0.0, sum / 8.0 - h) * 6.0), knit = smoothstep(0.007, 0.016, rough / 8.0) * (1.0 - smoothstep(0.028, 0.05, rough / 8.0)); // between smooth plates and hard outlines
    float2 n = -g * 2.0; n /= max(1.0, length(n) / 0.8);
    return float4(n * 0.5 + 0.5, crease, knit);
}
#endif
