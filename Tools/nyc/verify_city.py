"""Re-reads the produced files following NEW_YORK.md, checks their structure and draws previews.
  python3 verify_city.py [DIR] [PREVIEW_DIR]"""
import os, struct, sys, zlib
import numba as nb, numpy as np
from PIL import Image, ImageDraw

T = 5120
KX, KZ = 111320 * np.cos(np.radians(40.758)), 110540
STYLE_COLOR = [(122, 84, 67), (154, 90, 66), (183, 157, 128), (210, 205, 192), (110, 150, 190), (189, 181, 164), (216, 208, 190), (138, 90, 80),
               (164, 104, 78), (228, 224, 212), (130, 126, 120), (207, 198, 178), (150, 82, 61), (70, 60, 52), (200, 170, 110), (150, 150, 150)]
GROUND_COLOR = [(70, 70, 74), (160, 157, 150), (88, 140, 70), (122, 158, 88), (52, 104, 150), (224, 206, 160)]


@nb.njit(cache=True)
def _var(b, i):
    v = s = 0
    while True:
        c = b[i]
        i += 1
        v |= (c & 127) << s
        if c < 128:
            return v, i
        s += 7


@nb.njit(cache=True)
def _vars(b, i, n, signed):
    out = np.empty(n, np.int64)
    for k in range(n):
        v, i = _var(b, i)
        out[k] = (v >> 1) ^ -(v & 1) if signed else v
    return out, i


class Reader:
    def __init__(self, raw):
        self.b, self.i = np.frombuffer(raw, np.uint8), 0

    def u8(self):
        self.i += 1
        return int(self.b[self.i - 1])

    def var(self, n=None, signed=False):
        v, self.i = _vars(self.b, self.i, 1 if n is None else n, signed)
        return int(v[0]) if n is None else v

    def points(self, n):
        return np.cumsum(self.var(2 * n, True).reshape(-1, 2), axis=0)


def inflate(b):
    return zlib.decompress(b, -15)


def read_detail(raw):
    r = Reader(raw)
    blds = []
    for _ in range(r.var()):
        n, style, flags = r.u8(), r.u8(), r.u8()
        top, base = r.var(), r.var()
        blds.append((style, flags, top, base, r.u8(), r.points(n)))
    rds = []
    for _ in range(r.var()):
        cls, w, fl, name, n = r.u8(), r.u8(), r.u8(), r.var(), r.u8()
        p = r.points(n)
        rds.append((cls, w, fl, name, p, r.var(n) if fl & 2 else None))
    t = []
    x = z = 0
    for _ in range(r.var()):
        d = r.var(2, True)
        x, z = x + d[0], z + d[1]
        t.append((x, z, r.u8()))
    g = []
    for _ in range(r.var()):
        kind = r.u8()
        p = r.points(r.var())
        tri = r.var(3 * r.var()).reshape(-1, 3)
        for _ in range(r.var()):
            r.var(r.var())
        g.append((kind, p, tri))
    assert r.i == len(raw), "trailing bytes in detail block"
    return blds, rds, np.array(t, int).reshape(-1, 3), g


def read_skyline(raw):
    r = Reader(raw)
    out, x, z = [], 0, 0
    for _ in range(r.var()):
        d = r.var(2, True)
        x, z = x + d[0], z + d[1]
        w, dp = r.var(), r.var()
        a = r.u8() * np.pi / 256
        out.append((x, z, w, dp, a, r.var(), r.var(), r.u8()))
    assert r.i == len(raw), "trailing bytes in skyline block"
    return out


def cross(a, b, c):
    return (b[..., 0] - a[..., 0]) * (c[..., 1] - a[..., 1]) - (b[..., 1] - a[..., 1]) * (c[..., 0] - a[..., 0])


def area2(p):
    q = np.roll(p, -1, 0)
    return (p[:, 0] * q[:, 1] - q[:, 0] * p[:, 1]).sum()


class City:
    def __init__(self, d):
        self.data = open(f"{d}/city.bytes", "rb").read()
        self.names = open(f"{d}/names.txt").read().split("\n")
        assert self.data[:4] == b"NYC1"
        n = struct.unpack_from("<i", self.data, 4)[0]
        self.table = {}
        for i in range(n):
            tx, tz, *e = struct.unpack_from("<hhiiiii", self.data, 8 + 24 * i)
            assert (tx, tz) not in self.table
            self.table[tx, tz] = e

    def detail(self, k):
        a, n, raw, _, _ = self.table[k]
        b = inflate(self.data[a:a + n])
        assert len(b) == raw, "detailRawLength"
        return read_detail(b)

    def skyline(self, k):
        *_, a, n = self.table[k]
        return read_skyline(inflate(self.data[a:a + n])) if n else []


def check(city, whole):
    tot = dict(buildings=0, vertices=0, raised=0, roads=0, trees=0, triangles=0, sky=0)
    kinds, styles, ends, rows = np.zeros(6), np.zeros(16, int), {}, []
    border = {}
    for k in city.table:
        b, rd, tr, g = city.detail(k)
        seen = set()
        for style, fl, top, base, floors, p in b:
            assert style < 16 and 0 <= base < top <= 5500 and floors >= 1 and len(p) >= 3, (k, style, base, top, floors)
            assert area2(p) > 0, (k, "ring not counter-clockwise")
            assert (np.abs(np.diff(p, axis=0, append=p[:1])).sum(1) > 0).all(), (k, "repeated vertex")
            assert (base > 0) <= bool(fl & 1), (k, "raised part without its flag")
            c = p.mean(0)
            assert (np.abs(c - T / 2) < T).all(), (k, "building far outside its tile", c)
            key = (p.tobytes(), base)
            assert key not in seen, (k, "same volume twice")
            seen.add(key)
            styles[style] += 1
        for cls, w, fl, name, p, h in rd:
            assert cls < 5 and w > 0 and fl < 4 and name < len(city.names) - 1 and len(p) >= 2, (k, cls, w, fl, name)
            if h is not None:
                assert h.max() < 750
                l = np.maximum(np.hypot(*np.diff(p, axis=0).T), 50)
                assert (np.abs(np.diff(h)) / l).max() < .14, (k, "deck too steep", city.names[name], (np.abs(np.diff(h)) / l).max())
                o = np.array(k) * T
                for q, y in ((p[0] + o, h[0]), (p[-1] + o, h[-1])):
                    ends.setdefault(tuple(q), []).append(int(y))
        if len(tr):
            assert tr[:, :2].min() >= -5 and tr[:, :2].max() <= T + 5 and tr[:, 2].min() > 0
        land = 0
        for kind, p, t in g:
            assert kind < 6 and t.min() >= 0 and t.max() < len(p), (k, kind)
            assert p.min() >= 0 and p.max() <= T, (k, "ground outside the tile")
            cr = cross(p[t[:, 0]], p[t[:, 1]], p[t[:, 2]])
            assert (cr < 0).all(), (k, kind, "triangle winding")
            a = -cr.sum() / 2
            kinds[kind] += a / 1e8
            land += a if kind in (0, 4) else 0
            tot["triangles"] += len(t)
        over = sum(-cross(p[t[:, 0]], p[t[:, 1]], p[t[:, 2]]).sum() / 2 for kind, p, t in g if kind in (1, 2, 3, 5))
        assert over <= land * 1.001 + 1000, (k, "ground kinds overlap", over / max(land, 1))
        s = city.skyline(k)
        assert all(x[5] >= 140 and x[2] > 0 for x in s)
        tot["sky"] += len(s)
        tot["buildings"] += len(b)
        tot["raised"] += sum(x[3] > 0 for x in b)
        v = sum(len(x[5]) for x in b)
        tot["vertices"] += v
        tot["roads"] += len(rd)
        tot["trees"] += len(tr)
        rows.append((city.table[k][2], len(b), v, len(tr), sum(len(x[1]) for x in g), k))
    mism = sum(max(v) - min(v) > 2 for v in ends.values())
    print("totals", tot)
    print("styles", dict(enumerate(styles)))
    print("ground km2: asphalt %.1f pavement %.1f park %.1f lawn %.1f lake %.2f sand %.2f" % tuple(kinds))
    print(f"deck ends at a shared point with different heights (crossings on other levels included): {mism} of {len(ends)}")
    raw = np.array([r[0] for r in rows])
    print(f"tiles {len(rows)}, raw KB max {raw.max() / 1e3:.0f} median {np.median(raw) / 1e3:.0f}, over 400 KB: {(raw > 4e5).sum()}")
    for r in sorted(rows, reverse=True)[:6]:
        print("  tile %s raw %d KB, %d buildings, %d vertices, %d trees, %d ground vertices" % (r[5], r[0] // 1000, *r[1:5]))
    if whole:
        assert len(rows) > 2500 and tot["buildings"] > 950000 and tot["trees"] > 600000 and tot["roads"] > 90000
    return tot


def check_land(d):
    r = Reader(open(f"{d}/land.bytes", "rb").read())
    for _ in range(r.var()):
        kind, n = r.u8(), r.var()
        p = r.points(n)
        t = r.var(3 * r.var()).reshape(-1, 3)
        assert kind in (0, 2) and t.max() < n and (cross(p[t[:, 0]], p[t[:, 1]], p[t[:, 2]]) < 0).all()
        print(f"land.bytes kind {kind}: {n} vertices, {len(t)} triangles, {-cross(p[t[:, 0]], p[t[:, 1]], p[t[:, 2]]).sum() / 2e6:.1f} km2")
    assert r.i == len(r.b)
    a = [float(x) for x in open(f"{d}/map.txt").read().split()]
    assert abs((a[2] - a[0]) - (a[3] - a[1])) < 1 and Image.open(f"{d}/map.png").size == (2048, 2048)


def tiles_in(city, x0, z0, x1, z1):
    return [k for k in city.table if k[0] * 512 < x1 + 100 and k[0] * 512 + 512 > x0 - 100 and k[1] * 512 < z1 + 100 and k[1] * 512 + 512 > z0 - 100]


def top_down(city, path, cx, cz, size, px=1400, trees=True):
    x0, z0 = cx - size / 2, cz - size / 2
    im = Image.new("RGB", (px, px), (24, 48, 84))
    d = ImageDraw.Draw(im)
    s = px / size / 10
    data = [(np.array(k) * T - np.array([x0, z0]) * 10, city.detail(k)) for k in tiles_in(city, x0, z0, x0 + size, z0 + size)]
    f = lambda p, o: [(x * s, px - z * s) for x, z in (p + o).tolist()]
    for o, (_, _, _, g) in data:
        for kind, p, t in sorted(g, key=lambda q: q[0]):
            q = f(p, o)
            for a, b, c in t:
                d.polygon([q[a], q[b], q[c]], fill=GROUND_COLOR[kind])
    for o, (b, rd, tr, _) in data:
        for cls, w, fl, name, p, h in rd:
            if not fl & 2:
                d.line(f(p, o), fill=(190, 170, 130) if cls == 4 else (225, 215, 120) if cls == 1 else (200, 200, 200), width=max(1, int(w * 2 * s)) if cls == 4 else 1)
        if trees:
            for (x, z), h in zip(f(tr[:, :2], o), tr[:, 2]):
                r = max(.6, h * 2 * .25 * s)
                d.ellipse((x - r, z - r, x + r, z + r), fill=(44, 92, 40))
    for o, (b, _, _, _) in data:
        for style, fl, top, base, floors, p in sorted(b, key=lambda q: q[2]):
            k = .72 + .5 * min(top / 2500, 1)
            d.polygon(f(p, o), fill=tuple(min(255, int(c * k)) for c in STYLE_COLOR[style]), outline=(40, 30, 30) if size < 2500 else None)
    for o, (_, rd, _, _) in data:
        for cls, w, fl, name, p, h in rd:
            if fl & 2:
                q = f(p, o)
                for i in range(len(q) - 1):
                    v = (h[i] + h[i + 1]) / 2
                    d.line(q[i:i + 2], fill=(255, max(0, int(210 - v * .45)), max(0, int(90 - v * .2))), width=max(1, int(w * 2 * s)))
    im.save(path)


def oblique(city, path, cx, cz, size, px=1500, yaw=30, pitch=38):
    """Painter-sorted extrusions seen from the south west: enough to judge massing."""
    ca, sa, sp, cp = np.cos(np.radians(yaw)), np.sin(np.radians(yaw)), np.sin(np.radians(pitch)), np.cos(np.radians(pitch))
    im = Image.new("RGB", (px, int(px * .75)), (150, 180, 210))
    d = ImageDraw.Draw(im)
    s = px / size

    def pr(x, z, y):
        u, v = x * ca - z * sa, x * sa + z * ca
        return u * s + px / 2, px * .55 - (v * sp + y * cp) * s
    faces = []
    for k in tiles_in(city, cx - size, cz - size, cx + size, cz + size):
        b, rd, _, g = city.detail(k)
        o = np.array(k) * 512. - (cx, cz)
        for kind, p, t in sorted(g, key=lambda q: q[0]):
            q = p / 10 + o
            x, y = pr(q[:, 0], q[:, 1], 0)
            for tri in t:
                d.polygon([(x[i], y[i]) for i in tri], fill=GROUND_COLOR[kind])
        for style, fl, top, base, floors, p in b:
            q = p / 10 + o
            n = np.roll(q, -1, 0) - q
            col = STYLE_COLOR[style]
            dep = q[:, 0] * sa + q[:, 1] * ca
            for i in range(len(q)):
                j = (i + 1) % len(q)
                l = np.hypot(*n[i]) or 1
                nx, nz = n[i, 1] / l, -n[i, 0] / l
                if nx * sa + nz * ca < 0:  # faces the viewer
                    lit = .55 + .4 * max(0, nx * .8 - nz * .3)
                    (x0, y0), (x1, y1) = pr(*q[i], base / 10), pr(*q[j], base / 10)
                    up = (top - base) / 10 * cp * s
                    faces.append((-(dep[i] + dep[j]) / 2, base, [(x0, y0), (x1, y1), (x1, y1 - up), (x0, y0 - up)], tuple(int(c * lit) for c in col)))
            x, y = pr(q[:, 0], q[:, 1], top / 10)
            faces.append((-dep.min() + .01, top, list(zip(x, y)), tuple(min(255, int(c * 1.05)) for c in col)))
        for cls, w, fl, name, p, h in rd:
            if fl & 2:
                q = p / 10 + o
                for i in range(len(q) - 1):
                    a, b2 = pr(*q[i], h[i] / 10), pr(*q[i + 1], h[i + 1] / 10)
                    e = (q[i + 1] - q[i])[::-1] * (1, -1) / max(np.hypot(*(q[i + 1] - q[i])), .1) * w / 10
                    c0, c1 = pr(*(q[i] + e), h[i] / 10), pr(*(q[i + 1] + e), h[i + 1] / 10)
                    c2, c3 = pr(*(q[i + 1] - e), h[i + 1] / 10), pr(*(q[i] - e), h[i] / 10)
                    faces.append((-(q[i] @ (sa, ca)), h[i], [c0, c1, c2, c3], (90, 90, 95)))
    for _, _, poly, col in sorted(faces, key=lambda q: (q[0], q[1])):
        d.polygon(poly, fill=col, outline=tuple(int(c * .8) for c in col))
    im.save(path)


def ll(lat, lon):
    return (lon + 73.9855) * KX, (lat - 40.758) * KZ


def overview(city, path):
    ks = np.array(list(city.table))
    lo, hi = ks.min(0), ks.max(0) + 1
    s = 28
    im = Image.new("RGB", tuple((hi - lo) * s), (24, 48, 84))
    d = ImageDraw.Draw(im)
    for k in city.table:
        b, rd, tr, g = city.detail(k)
        o = (np.array(k) - lo) * s
        f = lambda p: [(o[0] + x * s / T, im.size[1] - o[1] - z * s / T) for x, z in p.tolist()]
        for kind, p, t in sorted(g, key=lambda q: q[0]):
            q = f(p)
            for tri in t:
                d.polygon([q[i] for i in tri], fill=GROUND_COLOR[kind])
        for style, fl, top, base, fl2, p in b:
            d.polygon(f(p), fill=STYLE_COLOR[style])
        for r in rd:
            if r[2] & 2:
                d.line(f(r[4]), fill=(255, 150, 60), width=2)
    im.save(path)


AREAS = {"midtown": (40.7565, -73.9785, 1700), "fidi": (40.7085, -74.0090, 1700), "village": (40.7325, -74.0020, 1100), "parkslope": (40.6700, -73.9790, 1400),
         "foresthills": (40.7200, -73.8430, 1400), "statenisland": (40.5950, -74.0900, 1600), "centralpark": (40.7750, -73.9690, 2600),
         "brooklynbridge": (40.7045, -73.9950, 2400), "coneyisland": (40.5760, -73.9800, 2200), "lic": (40.7480, -73.9420, 1800),
         "triboro": (40.7920, -73.9230, 3000), "eastny": (40.6560, -73.8900, 1800), "gwb": (40.8490, -73.9390, 2200), "hudsonyards": (40.7540, -74.0020, 1300)}
VIEWS = {"o_midtown": (40.7540, -73.9800, 1500, -28), "o_fidi": (40.7075, -74.0100, 1000, 20), "o_village": (40.7325, -74.0020, 500, 30),
         "o_foresthills": (40.7190, -73.8430, 450, 10), "o_bridge": (40.7040, -73.9930, 1700, 50), "o_parkslope": (40.6710, -73.9770, 500, 30)}


def main(d=os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../Unity/Assets/Resources/NYC"), out=os.path.expanduser("~/nyc-cache/preview"), draw="1"):
    city = City(d)
    check(city, len(city.table) > 1000)
    check_land(d)
    print("structure OK")
    if draw != "1":
        return
    os.makedirs(out, exist_ok=True)
    for n, (la, lo, size) in AREAS.items():
        if tuple(int(np.floor(v / 512)) for v in ll(la, lo)) in city.table:
            top_down(city, f"{out}/{n}.png", *ll(la, lo), size)
    for n, (la, lo, size, yaw) in VIEWS.items():
        if tuple(int(np.floor(v / 512)) for v in ll(la, lo)) in city.table:
            oblique(city, f"{out}/{n}.png", *ll(la, lo), size, yaw=yaw)
    if len(city.table) > 1000:
        overview(city, f"{out}/whole.png")


if __name__ == "__main__":
    main(*sys.argv[1:])
