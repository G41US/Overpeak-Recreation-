// The whole look of a New York wall. Also compiled as GLSL by the art preview, so keep to plain shared syntax.
#ifndef PEAK_CITY_CORE
#define PEAK_CITY_CORE

// Per style: bay width m, roof-edge band height m, roof-edge strip, street-level kind (0 none, 1 office lobby, 2 apartment house, 3 brownstone door, 4 row house)
static const float4 kStyleA[18] = {
    float4(2.3, 1.15, 0, 3), float4(2.4, 1.15, 0, 3), float4(2.9, 1.5, 1, 2), float4(4.4, 1.0, 3, 2), float4(3.0, 2.6, 4, 1), float4(3.0, 2.0, 5, 1),
    float4(2.7, 1.3, 0, 0), float4(4.2, 1.1, 2, 0), float4(2.7, 0.9, 2, 4), float4(3.3, 0.5, 6, 0), float4(4.6, 0.8, 7, 0), float4(3.5, 1.5, 1, 0),
    float4(3.6, 0.9, 3, 2), float4(2.9, 2.4, 4, 1), float4(4.2, 0.9, 7, 0), float4(3.6, 1.0, 7, 0), float4(2.9, 1.4, 5, 1), float4(4.75, 0.1, 7, 0) };
// wall smoothness, glass reflectance at normal incidence, office lighting (0 home, 1 office), blank wall quadrant (0 brick, 1 stucco, 2 ashlar, 3 siding)
static const float4 kStyleB[18] = {
    float4(0.12, 0.05, 0, 1), float4(0.10, 0.05, 0, 0), float4(0.10, 0.05, 0, 0), float4(0.16, 0.06, 0, 0), float4(0.50, 0.26, 1, 1), float4(0.22, 0.08, 1, 2),
    float4(0.26, 0.05, 0.5, 1), float4(0.08, 0.04, 0.7, 0), float4(0.10, 0.05, 0, 0), float4(0.28, 0.05, 0, 3), float4(0.08, 0.04, 0.7, 0), float4(0.16, 0.06, 0.8, 2),
    float4(0.10, 0.05, 0, 0), float4(0.45, 0.16, 1, 1), float4(0.14, 0.05, 0.6, 1), float4(0.12, 0.06, 0.5, 1), float4(0.18, 0.08, 1, 2), float4(0.20, 0.14, 0, 1) };

#define L_SHOP 18.0
#define L_LOBBY 21.0
#define L_HOUSE 22.0
#define L_BLANK 23.0
#define L_TRIM 24.0
#define L_ROOF 25.0
#define L_ADS 26.0

float Hash2(float2 p) { float3 q = frac(float3(p.x, p.y, p.x) * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float3 ToLinear(float3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }

// Sun glints on glass overflow a half-float target, and one infinite pixel floods the bloom.
float3 CityLimit(float3 c) { return min(max(c, 0.0), 10.0); }

struct CityCell { float3 uvl; float2 dx, dy; float flip, kind, lit, fade, tintMul; float3 litColor; };
// kind: 0 wall with windows, 1 street level, 2 blank wall, 3 roof edge, 4 roof, 5 screen

// The per-wall values are interpolated, so they carry rounding noise: every floor() below is offset away from the
// round numbers real walls have, or neighbouring pixels would disagree about the bay they are in.
// Picks the piece of the texture array for this pixel. uv = metres along the wall / above the street, w = wall length, height, floor height, style + flags/256.
CityCell CityLocate(float2 uv, float4 w, float seed, float3 wpos, float3 n, out float style)
{
    CityCell c; c.flip = 1.0; c.lit = 0.0; c.fade = 0.0; c.tintMul = 1.0; c.litColor = float3(1.0, 0.72, 0.42);
    float raw = floor(w.w + 0.001); float flags = floor(frac(w.w + 0.001) * 256.0);
    float2 dx = ddx(uv), dy = ddy(uv);
    float id = floor(seed * 255.0 + 0.5);
    float2 cell, scale; float2 q = float2(0.0, 0.0); float layerId;
    style = clamp(raw, 0.0, 17.0);
    if (raw > 39.5)
    {
        float ad = raw - 40.0; layerId = L_ADS + floor(ad / 4.0); ad = fmod(ad, 4.0);
        q = float2(fmod(ad, 2.0), floor(ad / 2.0)); cell = clamp(uv, 0.004, 0.996); scale = float2(1.0, 1.0); c.kind = 5.0;
    }
    else if (raw > 31.5)
    {
        float k = fmod(id, 7.0); float pitched = step(n.y, 0.97);
        float2 p = uv;
        if (pitched > 0.5)
        {   // along the eaves and up the slope
            float2 d = normalize(float2(-n.z, n.x) + float2(0.00001, 0.0)); float up = sqrt(max(0.02, 1.0 - n.y * n.y));
            p = float2(dot(wpos.xz, d), wpos.y / up); dx = ddx(p); dy = ddy(p); q = float2(0.0, 1.0);
        }
        else q = k < 4.0 ? float2(0.0, 0.0) : float2(1.0, 0.0);
        cell = frac(p / 8.0); scale = float2(0.125, 0.125); layerId = L_ROOF; c.kind = 4.0;
        c.tintMul = pitched > 0.5 ? 1.0 : (k < 4.0 ? 0.75 + k * 0.28 : 0.65 + (k - 4.0) * 0.28);
    }
    else
    {
        int si = int(style); float4 A = kStyleA[si]; float4 B = kStyleB[si];
        float len = max(w.x, 0.1), top = w.y, fh = max(w.z, 2.2);
        float band = min(A.y, top * 0.14), ground = 0.0;
        bool shop = fmod(floor(flags / 4.0), 2.0) > 0.5, party = fmod(floor(flags / 8.0), 2.0) > 0.5;
        if (!party && len > 2.6 && (shop || A.w > 0.5)) { ground = clamp(fh * 1.22, 3.5, A.w > 0.5 && A.w < 1.5 ? 6.0 : 4.6); if (top - band - ground < 2.3) ground = top - band; }
        float body = max(top - band - ground, 0.1), floors = max(1.0, floor(body / fh + 0.5137)), y = uv.y;
        if (y >= top - band)
        {
            float v = clamp((y - top + band) / band, 0.03, 0.97); layerId = L_TRIM; c.kind = 3.0;
            cell = float2(frac(uv.x / 4.0) * 2.0, (A.z + v) * 0.25); scale = float2(0.5, 0.25 / band);
        }
        else if (y < ground)
        {
            float bays = max(1.0, floor(len / 5.0 + 0.5137)), b = floor(uv.x / len * bays); scale = float2(bays / len, 1.0 / ground);
            cell = float2(frac(uv.x * scale.x), y * scale.y); c.kind = 1.0;
            float h = Hash2(float2(b * 3.7 + id, id * 1.3 + floor(len * 2.0 + 0.137)));
            if (shop) { float k = floor(h * 11.999); layerId = L_SHOP + floor(k / 4.0); k = fmod(k, 4.0); q = float2(fmod(k, 2.0), floor(k / 2.0)); c.lit = 1.0; c.litColor = h > 0.5 ? float3(1.0, 0.84, 0.64) : float3(1.0, 0.95, 0.88); }
            else
            {
                layerId = A.w > 2.5 ? L_HOUSE : L_LOBBY; float mid = floor(bays * 0.5);
                float doorHere = A.w > 2.5 ? step(0.5, frac(b * 0.5 + 0.25) * 2.0) : 1.0 - step(0.5, abs(b - mid));  // one entrance in the middle, windows elsewhere
                q = float2(doorHere, (A.w > 1.5 && A.w < 2.5) || A.w > 3.5 ? 1.0 : 0.0); c.lit = A.w < 2.5 ? 1.0 : step(0.6, h); c.litColor = float3(1.0, 0.80, 0.56);
            }
        }
        else if (party || len < A.x * 0.55)
        {
            float2 m = uv / 3.0; cell = frac(m); scale = float2(1.0 / 3.0, 1.0 / 3.0); layerId = L_BLANK; q = float2(fmod(B.w, 2.0), floor(B.w / 2.0)); c.kind = 2.0;
        }
        else
        {
            float bays = max(1.0, floor(len / A.x + 0.5137)), rise = body / floors; scale = float2(bays / len, 1.0 / rise);
            float2 g = float2(uv.x * scale.x, (y - ground) * scale.y); float b = min(floor(g.x), bays - 1.0), f = min(floor(g.y), floors - 1.0);
            cell = g - float2(b, f); c.kind = 0.0; layerId = raw;
            float wall = id * 7.13 + floor(len * 3.0 + 0.0437) * 0.37 + floor(n.x * 4.0 + 4.137) * 1.31;
            float h1 = Hash2(float2(b + wall, f * 1.7 + id)), h2 = Hash2(float2(f * 2.3 + id, b * 1.9 + wall)), column = Hash2(float2(b * 1.37 + wall, id + 0.5));
            q = float2(step(0.5, h1), step(0.5, h2));
            if (si == 1) q.y = step(0.60, column);       // fire escapes run the full height of a column
            if (si == 3) q.y = step(0.72, column);       // so do balconies
            if (frac(h1 * 7.31) > 0.5) { cell.x = 1.0 - cell.x; c.flip = -1.0; }
            float2 px = max(abs(dx), abs(dy)) * scale; c.fade = smoothstep(0.22, 0.7, max(px.x, px.y)); float2 blurred = smoothstep(float2(0.3, 0.3), float2(0.9, 0.9), px);
            // night: offices light whole floors and runs of bays, homes one window at a time
            float office = B.z, fl = Hash2(float2(f + id * 3.1, id * 1.7)), run = Hash2(float2(floor(b / 3.0) + wall, f * 3.3)), one = frac(h2 * 13.7);
            float officeOn = fl < 0.30 ? step(run, 0.86) : step(run, 0.16); float homeOn = step(one, 0.40);
            float on = lerp(homeOn * (0.45 + 0.75 * frac(h1 * 23.0)), officeOn * (0.7 + 0.3 * frac(h1 * 23.0)), step(0.5, office));
            // seen edge-on the bays melt together first but whole floors stay lit or dark; far away only the average is left
            float row = lerp(0.20 + 0.26 * fl, (fl < 0.30 ? 0.86 : 0.16) * 0.8, step(0.5, office));
            c.lit = lerp(lerp(on, row, blurred.x), lerp(0.33, 0.30, office), blurred.y);
            float tone = frac(h2 * 41.0);
            float3 home = tone < 0.62 ? float3(1.0, 0.62, 0.30) : (tone < 0.92 ? float3(1.0, 0.80, 0.55) : float3(0.45, 0.62, 1.0));
            float3 work = fl < 0.55 ? float3(1.0, 0.90, 0.72) : float3(0.82, 0.94, 1.0);
            c.litColor = lerp(lerp(home, work, step(0.5, office)), lerp(float3(1.0, 0.70, 0.42), float3(0.95, 0.92, 0.84), office), c.fade);
        }
    }
    float2 grad = scale * 0.5;
    c.uvl = float3((cell + q) * 0.5, layerId); c.dx = dx * grad * float2(c.flip, 1.0); c.dy = dy * grad * float2(c.flip, 1.0);
    if (c.kind > 0.5)
    {   // neighbours in these sheets differ, so blur only so far into them
        float far = c.kind < 1.5 ? 0.06 : 0.016, m = far / max(far, max(length(c.dx), length(c.dy))); c.dx *= m; c.dy *= m;
    }
    return c;
}

struct CitySurf { float3 albedo, emission; float2 nrm; float smooth_, f0, occ; };

// tex = facade_albedo, det = facade_detail (low path passes det = (.5,.5,glass guess,glow guess)), grime = two noise channels
CitySurf CityShade(CityCell c, float4 tex, float4 det, float2 grime, float style, float2 uv, float4 w, float4 color, float night)
{
    CitySurf o; int si = int(style); float4 B = kStyleB[si]; float id = floor(color.a * 255.0 + 0.5);
    float3 tint = ToLinear(color.rgb); float mask = tex.a, glass = det.z, y = uv.y;
    if (style > 1.5 && style < 2.5 && w.y > 20.0 && y < max(w.z, 2.2) * 3.25 && c.kind < 2.5) tint = float3(0.60, 0.55, 0.44);  // limestone base of pre-war towers
    o.albedo = tex.rgb * lerp(float3(0.85, 0.85, 0.85), tint * 1.7, mask);
    o.nrm = float2((det.x * 2.0 - 1.0) * c.flip, det.y * 2.0 - 1.0);
    o.smooth_ = lerp(B.x, 0.89, glass); o.f0 = lerp(0.04, B.y, glass); o.occ = 1.0;
    float g = grime.x * 0.6 + grime.y * 0.4;
    if (c.kind > 4.5)
    {   // LED screens: bright by day too
        o.emission = tex.rgb * lerp(0.9, 2.4, night); o.albedo = tex.rgb * 0.1; o.smooth_ = 0.4; o.nrm = float2(0.0, 0.0); return o;
    }
    if (c.kind > 3.5) { o.albedo *= c.tintMul * (0.72 + 0.55 * grime.y); o.smooth_ = 0.14; o.f0 = 0.04; o.emission = float3(0.0, 0.0, 0.0); return o; }
    float wallness = 1.0 - glass;
    o.albedo *= lerp(1.0, 0.74 + 0.50 * g, wallness);                                     // weathering
    float soot = smoothstep(5.0, 0.0, y) * 0.22 + smoothstep(w.y - 7.0, w.y, y) * 0.10 * grime.x;
    o.albedo *= 1.0 - soot * wallness;
    o.occ = lerp(0.68, 1.0, saturate(y / 2.5)) * lerp(0.88, 1.0, saturate(y / 30.0));      // street canyon
    // panes never sit perfectly flat: each one catches another bit of sky
    float2 pane = floor(float2(uv.x / 1.5, uv.y / max(w.z, 2.2)));
    float2 tilt = float2(Hash2(pane + id), Hash2(pane.yx * 1.7 + id)) - 0.5;
    o.nrm += tilt * glass * (B.y > 0.1 ? 0.035 : 0.02) * (1.0 - c.fade);
    float open = det.w * c.lit;
    if (c.kind > 0.5) o.emission = c.litColor * open * (tex.rgb * lerp(0.35, 5.5, night) + 0.9 * night * open * open * open);  // shops and lobbies: the lit room itself
    else o.emission = c.litColor * open * lerp(0.012, 0.95, night) * (0.4 + 0.6 * glass);
    // light thrown up from street lamps and shopfronts
    o.emission += o.albedo * float3(1.0, 0.66, 0.36) * (0.30 * exp(-y * 0.16) * night);
    return o;
}

// Streets, pavements and lawns: two turned copies of the tile hide the repeat, macro noise breaks up the rest.
float3 GroundColor(float3 a, float3 b, float2 macro, float2 p, float mixing, float patches)
{
    float m = macro.x * 0.5 + macro.y * 0.5; float3 c = lerp(a, b, smoothstep(0.42, 0.58, m) * mixing);
    float2 cell = floor(p / float2(9.0, 7.0)), f = frac(p / float2(9.0, 7.0)); float h = Hash2(cell);
    float2 lo = float2(0.08, 0.15) + h * 0.25, hi = float2(0.5, 0.45) + 0.35 * frac(h * 9.0);
    float dig = step(0.70, h) * step(lo.x, f.x) * step(f.x, hi.x) * step(lo.y, f.y) * step(f.y, hi.y);   // trenches cut by the utilities and filled again
    return c * lerp(1.0, lerp(0.66, 1.15, frac(h * 17.0)), dig * patches) * (0.74 + 0.52 * m);
}
#endif
