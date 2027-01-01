#!/usr/bin/env python3
"""Hand-modelled New York landmarks -> Unity/Assets/Resources/NYC/landmarks.bytes (format: NEW_YORK.md).

Every builder runs twice, near and far (m.far). Local frames: x along the street (east), z uptown, y up, metres.
Real footprints come from $NYC_CACHE/landmark_footprints.json, bridge carriageways from $NYC_CACHE/roads.pkl.
"""
import json, math, os, pickle, struct, sys
import numpy as np
from shapely.geometry import Polygon, MultiPolygon
from shapely import constrained_delaunay_triangles

CACHE = os.environ.get("NYC_CACHE", os.path.expanduser("~/nyc-cache"))
OUT = os.environ.get("NYC_LM_OUT") or os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../Unity/Assets/Resources/NYC/landmarks.bytes")
FOOT = json.load(open(f"{CACHE}/landmark_footprints.json"))
RING = {b["name"]: b for b in FOOT["buildings"]}
GRID = -29.0  # Manhattan street grid, degrees
BLANK, SHOP = 8 / 256, 4 / 256
GLOW = lambda s: 200 + int(round(55 * s))
V = lambda *a: np.array(a, float)


def hexc(h): return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))
def rect(hw, hd, x=0., z=0.): return [(x - hw, z - hd), (x + hw, z - hd), (x + hw, z + hd), (x - hw, z + hd)]
def notched(hw, hd, nx, nz, x=0., z=0.):
    return [(x + a, z + b) for a, b in ((-hw + nx, -hd), (hw - nx, -hd), (hw - nx, -hd + nz), (hw, -hd + nz), (hw, hd - nz), (hw - nx, hd - nz), (hw - nx, hd), (-hw + nx, hd), (-hw + nx, hd - nz), (-hw, hd - nz), (-hw, -hd + nz), (-hw + nx, -hd + nz))]
def ngon(r, n, x=0., z=0., a0=0.): return [(x + r * math.cos(a0 + 2 * math.pi * k / n), z + r * math.sin(a0 + 2 * math.pi * k / n)) for k in range(n)]
def grow(ring, d):
    p = Polygon(ring).buffer(d, join_style=2, mitre_limit=3)
    if isinstance(p, MultiPolygon): p = max(p.geoms, key=lambda q: q.area)
    r = list(p.exterior.coords)[:-1]
    return r if p.exterior.is_ccw else r[::-1]


class Model:
    def __init__(self, far, angle=GRID, seed=90):
        a = math.radians(angle); self.c, self.s, self.far, self.seed = math.cos(a), math.sin(a), far, seed
        self.P, self.C = ([], []), ([], [])   # (vertices, indices) plain, city
        self.guard = None   # Span: thin bars that would cross one of its lanes are left out

    def w(self, p): return (p[0] * self.c - p[2] * self.s, p[1], p[0] * self.s + p[2] * self.c)

    # --- plain colour
    def face(self, pts, col, sm=45, out=None, normals=None):
        """Planar polygon fan. out = hint for the outside direction (local); without it the order decides (clockwise front)."""
        pts = [V(*p) for p in pts]; n = np.zeros(3)
        for k in range(1, len(pts) - 1): n += np.cross(pts[k] - pts[0], pts[k + 1] - pts[0])
        l = np.linalg.norm(n)
        if l < 1e-9: return
        n /= l
        if out is not None and np.dot(n, out) < 0:
            pts = pts[::-1]; n = -n; normals = normals[::-1] if normals else None
        v, i = self.P; b = len(v); col = hexc(col) if isinstance(col, str) else col
        for k, p in enumerate(pts): v.append((self.w(p), (*col, sm), self.w(normals[k] if normals else n)))
        for k in range(1, len(pts) - 1): i.extend((b, b + k, b + k + 1))

    def prism(self, ring, y0, y1, col, sm=45, top=True, bottom=False, ring1=None):
        r1 = ring1 or ring; n = len(ring)
        for k in range(n):
            a, b, c, d = ring[k], ring[(k + 1) % n], r1[(k + 1) % n], r1[k]
            self.face([(a[0], y0, a[1]), (b[0], y0, b[1]), (c[0], y1, c[1]), (d[0], y1, d[1])], col, sm, V(b[1] - a[1], 0, a[0] - b[0]))
        for on, r, y, up in ((top, r1, y1, 1), (bottom, ring, y0, -1)):
            if on:
                for t in constrained_delaunay_triangles(Polygon(r).buffer(0)).geoms: self.face([(p[0], y, p[1]) for p in list(t.exterior.coords)[:3]], col, sm, V(0, up, 0))

    def box(self, x, y, z, w, h, d, col, sm=45, bottom=False): self.prism(rect(w / 2, d / 2, x, z), y, y + h, col, sm, bottom=bottom)

    def tube(self, a, b, r, col, sm=70, n=4, r1=None):
        """Straight bar between two points."""
        a, b = V(*a), V(*b); t = b - a; l = np.linalg.norm(t)
        if l < 1e-6 or self.guard and r < .6 and self.guard.blocks(a, b, r): return
        t /= l; u = np.cross(t, V(0, 1, 0) if abs(t[1]) < .95 else V(1, 0, 0)); u /= np.linalg.norm(u); v = np.cross(t, u); r1 = r if r1 is None else r1
        A = [2 * math.pi * (k + .5) / n for k in range(n + 1)]; N = [u * math.cos(q) + v * math.sin(q) for q in A]
        for k in range(n): self.face([a + N[k] * r, a + N[k + 1] * r, b + N[k + 1] * r1, b + N[k] * r1], col, sm, N[k] + N[k + 1], [N[k], N[k + 1], N[k + 1], N[k]] if n > 4 else None)

    def path(self, pts, r, col, sm=70, n=5):
        for a, b in zip(pts, pts[1:]): self.tube(a, b, r, col, sm, n)

    def revolve(self, prof, n, col, sm=60, x=0., z=0., a0=0., a1=2 * math.pi, sx=1., sz=1., hard=False):
        """Profile [(radius, y)] bottom to top, smooth around and, unless hard, flat in between rings."""
        for (r0, y0), (r1, y1) in zip(prof, prof[1:]):
            dy, dr = y1 - y0, r0 - r1; l = math.hypot(dy, dr) or 1
            for k in range(n):
                p, q = a0 + (a1 - a0) * k / n, a0 + (a1 - a0) * (k + 1) / n
                f = lambda r, y, t: (x + sx * r * math.cos(t), y, z + sz * r * math.sin(t)); g = lambda t: V(math.cos(t) * dy / l, dr / l, math.sin(t) * dy / l)
                pts = [f(r0, y0, p), f(r0, y0, q), f(r1, y1, q), f(r1, y1, p)]; N = [g(p), g(q), g(q), g(p)]
                if r0 < 1e-6: pts, N = pts[1:], N[1:]
                elif r1 < 1e-6: pts, N = pts[:3], N[:3]
                self.face(pts, col, sm, g((p + q) / 2), None if hard else N)

    # --- city material
    def cface(self, pts, uvs, w, tint, out):
        pts = [V(*p) for p in pts]; n = np.zeros(3)
        for k in range(1, len(pts) - 1): n += np.cross(pts[k] - pts[0], pts[k + 1] - pts[0])
        l = np.linalg.norm(n)
        if l < 1e-9: return
        n /= l
        if np.dot(n, out) < 0: pts, uvs, n = pts[::-1], uvs[::-1], -n
        v, i = self.C; b = len(v)
        for p, u in zip(pts, uvs): v.append((self.w(p), u, w, (*hexc(tint), self.seed), self.w(n)))
        for k in range(1, len(pts) - 1): i.extend((b, b + k, b + k + 1))

    def walls(self, ring, y0, y1, style, tint, fh=3.75, H=None, ring1=None, flags=0, roof=True, blank=()):
        """City walls; ring1 = ring at the top for tapering shafts. blank = edges without windows."""
        H = H or y1; r1 = ring1 or ring; n = len(ring)
        for k in range(n):
            a, b, c, d = ring[k], ring[(k + 1) % n], r1[(k + 1) % n], r1[k]; l = math.hypot(b[0] - a[0], b[1] - a[1])
            if l < .05: continue
            ux, uz = (b[0] - a[0]) / l, (b[1] - a[1]) / l; U = lambda p: min(max((p[0] - a[0]) * ux + (p[1] - a[1]) * uz, 0), l)
            self.cface([(a[0], y0, a[1]), (b[0], y0, b[1]), (c[0], y1, c[1]), (d[0], y1, d[1])], [(0, y0), (l, y0), (U(c), y1), (U(d), y1)], (l, H, fh, style + (BLANK if k in blank else flags)), tint, V(uz, 0, -ux))
        if roof: self.roof(r1, y1, tint)

    def roof(self, ring, y, tint="A8A296"):
        for t in constrained_delaunay_triangles(Polygon(ring).buffer(0)).geoms:
            p = list(t.exterior.coords)[:3]; W = [self.w((q[0], y, q[1])) for q in p]
            self.cface([(q[0], y, q[1]) for q in p], [(q[0], q[2]) for q in W], (30, y, 3.5, 32), tint, V(0, 1, 0))

    def stone(self, pts, tint, out, style=11):
        """Any upright polygon in blank ashlar."""
        out = V(*out); d = np.cross(out, V(0, 1, 0)); d /= np.linalg.norm(d)
        self.cface(pts, [(float(np.dot(V(*p), d)) + 200, p[1]) for p in pts], (400, 400, 3.5, style + BLANK), tint, out)

    def stonebox(self, ring, y0, y1, tint, ring1=None, style=11, top=True):
        r1 = ring1 or ring; n = len(ring)
        for k in range(n):
            a, b, c, d = ring[k], ring[(k + 1) % n], r1[(k + 1) % n], r1[k]
            self.stone([(a[0], y0, a[1]), (b[0], y0, b[1]), (c[0], y1, c[1]), (d[0], y1, d[1])], tint, (b[1] - a[1], 0, a[0] - b[0]), style)
        if top: self.roof(r1, y1, tint)

    def screen(self, ad, a, b, y0, y1, out=.45):
        """Advertising screen in front of the wall a -> b (outside on the right), with a dark case."""
        l = math.hypot(b[0] - a[0], b[1] - a[1]); n = ((b[1] - a[1]) / l, -(b[0] - a[0]) / l)
        A, B = [(p[0] + n[0] * out, p[1] + n[1] * out) for p in (a, b)]
        self.cface([(A[0], y0, A[1]), (B[0], y0, B[1]), (B[0], y1, B[1]), (A[0], y1, A[1])], [(0, 0), (1, 0), (1, 1), (0, 1)], (l, y1, 4, 40 + ad), "FFFFFF", V(n[0], 0, n[1]))
        k = .22 / l; I = lambda p, q, e: (p[0] + (p[0] - q[0]) * k - n[0] * e, p[1] + (p[1] - q[1]) * k - n[1] * e)
        self.prism([I(a, b, -out + .05), I(b, a, -out + .05), I(b, a, 0), I(a, b, 0)], y0 - .22, y1 + .22, "1B1C1E", 60, bottom=True)

    def ledge(self, ring, y, h, out, col, sm=40):
        self.prism(grow(ring, out), y, y + h, col, sm, bottom=True)


LANDMARKS = []


def landmark(name, x, z, angle=GRID, collide=1, seed=90):
    def reg(fn): LANDMARKS.append((name, x, z, angle, collide, seed, fn)); return fn
    return reg


def local(name, angle, simplify=.6):
    """Real footprint in the landmark's own frame, counter-clockwise, origin = its centroid in the data."""
    b = RING[name]; a = math.radians(angle); c, s = math.cos(a), math.sin(a); out = []
    for ring in b["rings"]:
        p = Polygon([((x - b["x"]) * c + (z - b["z"]) * s, -(x - b["x"]) * s + (z - b["z"]) * c) for x, z in ring]).buffer(0).simplify(simplify); p = max(p.geoms, key=lambda q: q.area) if isinstance(p, MultiPolygon) else p
        r = list(p.exterior.coords)[:-1]; out.append(r if p.exterior.is_ccw else r[::-1])
    return out


def at(name): return RING[name]["x"], RING[name]["z"]


# ============================================================================ Midtown and downtown towers
LIME, LIMED = "C9C2B1", "A9A294"
WARM = (255, 226, 178); WHITE = (244, 246, 250)


@landmark("Empire State Building", *at("Empire State Building"), seed=40)
def empire(m):
    cx, cz = 3.5, 1.; T = lambda hw, hd, nx, nz: notched(hw, hd, nx, nz, cx, cz)
    tiers = [(local("Empire State Building", GRID)[0], 0, 24), (T(53, 24.5, 7, 3), 24, 84), (T(45, 23, 6, 3), 84, 101), (T(38, 21.5, 5, 2.5), 101, 120),
             (T(29, 20.5, 5.5, 2.4), 120, 284), (T(25, 17.6, 4.5, 2), 284, 305), (T(21, 14.6, 4, 2), 305, 320)]
    for k, (r, y0, y1) in enumerate(tiers):
        m.walls(r, y0, y1, 16, LIME, 3.72, flags=SHOP if k == 0 else 0)
        if not m.far: m.ledge(r, y1 - .1, 1.1, .12, "BDB6A6")
    # fins on the shaft catch the crown floodlights
    if not m.far:
        for y0, y1, hw, hd, nx in ((284, 306, 25, 17.6, 4.5), (305, 321, 21, 14.6, 4)):
            for s in (-1, 1):
                for x in np.linspace(-hw + nx + .6, hw - nx - .6, 9): m.box(cx + x, y0, cz + s * (hd + .15), .7, y1 - y0, .5, (214, 207, 190), GLOW(.30))
                for z in np.linspace(-hd + 3, hd - 3, 7): m.box(cx + s * (hw + .15), y0, cz + z, .5, y1 - y0, .7, (214, 207, 190), GLOW(.30))
    for hw, hd, y0, y1 in ((15, 11, 320, 326), (11, 9, 326, 332)): m.prism(rect(hw, hd, cx, cz), y0, y1, "B9B5AA", 60); m.prism(rect(hw - .8, hd + .1, cx, cz), y0 + 1, y1 - 1.2, (196, 190, 176), GLOW(.25))
    n = 8 if m.far else 20
    m.revolve([(5.9, 332), (5.9, 364)], n, (186, 196, 204), GLOW(.35), cx, cz)
    for k in range(4 if m.far else 16):   # steel mullions round the mast
        a = 2 * math.pi * k / (4 if m.far else 16); m.tube((cx + 6.1 * math.cos(a), 332, cz + 6.1 * math.sin(a)), (cx + 6.1 * math.cos(a), 365, cz + 6.1 * math.sin(a)), .28, "C6CACC", 130)
    for k in range(4):   # winged buttresses
        a = math.pi / 4 + k * math.pi / 2; c, s = math.cos(a), math.sin(a)
        for r, y1 in ((9.5, 341), (8.4, 349), (7.3, 357)): m.prism([(cx + c * q - s * t, cz + s * q + c * t) for q, t in ((5, -.9), (r, -.9), (r, .9), (5, .9))], 332, y1, "B4B8BA", 120)
    m.revolve([(7.2, 364), (7.2, 367.5), (6.3, 367.5), (6.3, 371), (5.2, 371), (5.0, 374), (4.0, 377), (2.6, 379.5), (1.7, 381)], n, (206, 208, 206), GLOW(.45), cx, cz)
    m.tube((cx, 381, cz), (cx, 410, cz), 1.25, "9DA3A6", 110, 4); m.tube((cx, 410, cz), (cx, 430, cz), .75, "9DA3A6", 110, 4); m.tube((cx, 430, cz), (cx, 443, cz), .3, "B04A3C", 90, 4)
    for y in (387, 394, 401, 408): m.prism(rect(1.55, 1.55, cx, cz), y, y + 4.6, "C7CBCC", 90, bottom=True)
    m.prism(rect(.45, .45, cx, cz), 442.6, 443.6, (255, 60, 40), GLOW(1))


@landmark("Chrysler Building", *at("Chrysler Building"), seed=121)
def chrysler(m):
    cx, cz, BR, ST = 0., -1., "CFCCC4", "C3C8CC"
    sq = lambda h, n: notched(h, h, n, n * .6, cx, cz)
    for r, y0, y1 in ((local("Chrysler Building", GRID)[0], 0, 60), (sq(26, 5), 60, 92), (sq(21.5, 4), 92, 118), (sq(16.6, 3.4), 118, 210)):
        m.walls(r, y0, y1, 16, BR, 3.6, flags=SHOP if y0 == 0 else 0)
        if not m.far: m.ledge(r, y1 - .2, 1., .15, "6F7275" if y1 > 100 else "BDB9B0")
    m.walls(sq(14.6, 2.4), 210, 229, 16, BR, 3.6)
    for a in range(4):   # radiator caps with wings at 118, eagles at 210
        t = math.pi / 4 + a * math.pi / 2; c, s = math.cos(t), math.sin(t); q = lambda r, o: (cx + c * r - s * o, cz + s * r + c * o)
        m.revolve([(1.7, 118), (1.9, 119.6), (1.2, 121.2), (.25, 122.6)], 8, ST, 165, *q(25.2, 0))
        for o in (-1, 1): m.tube((*q(25.2, o * 1.4)[:1], 119.6, q(25.2, o * 1.4)[1]), (*q(23.5, o * 4.2)[:1], 121.8, q(23.5, o * 4.2)[1]), .5, ST, 165, 4, .12)
        P = [(*q(19.5, 0), 207.8, 1.3), (*q(22.3, 0), 208.9, 1.15), (*q(24.3, 0), 209.9, .95), (*q(25.5, 0), 209.7, .6), (*q(26.5, 0), 208.8, .15)]
        for (x0, z0, y0, r0), (x1, z1, y1, r1) in zip(P, P[1:]): m.tube((x0, y0, z0), (x1, y1, z1), r0, ST, 170, 6, r1)
    # crown: seven stainless arches per side, a cross vault stepping in and up
    N = 8 if m.far else 18
    for k in range(7):
        f = k / 6; w = 13.9 * (1 - f) ** .92 + 2.3 * f; yb = 226 + 40 * f ** 1.05; h = 20.5 - 7.5 * f; d = 14.0 * (1 - f) + 2.2 * f
        ang = [math.pi * i / N for i in range(N + 1)]; arch = [(w * math.cos(t), yb + h * math.sin(t) ** .86) for t in ang]
        nrm = [V(math.cos(t) * h, math.sin(t) * w, 0) for t in ang]; nrm = [n / np.linalg.norm(n) for n in nrm]
        for ax in (0, 1):
            S = (lambda x, y, z: (cx + x, y, cz + z)) if ax == 0 else (lambda x, y, z: (cx + z, y, cz + x)); D = lambda v: V(v[0], v[1], v[2]) if ax == 0 else V(v[2], v[1], v[0])
            for i in range(N): (x0, y0), (x1, y1) = arch[i], arch[i + 1]; m.face([S(x0, y0, -d), S(x0, y0, d), S(x1, y1, d), S(x1, y1, -d)], ST, 172, D((nrm[i] + nrm[i + 1]) / 2), [D(nrm[i]), D(nrm[i]), D(nrm[i + 1]), D(nrm[i + 1])])
            for s in (-1, 1):
                base = yb - 12 if k else 222
                m.face([S(w, base, s * d)] + [S(x, y, s * d) for x, y in arch] + [S(-w, base, s * d)], ST, 168, D(V(0, 0, s)))
                if k == 6: continue
                wins = (9, 9, 7, 7, 5, 3)[k]; f2 = (k + 1) / 6; iw = 13.9 * (1 - f2) ** .92 + 2.3 * f2; ib = 226 + 40 * f2 ** 1.05; ih = 20.5 - 7.5 * f2
                for i in range(wins):   # triangular windows in the sunburst
                    t = math.pi * (i + 1) / (wins + 1); e = .5 * math.pi / (wins + 1); R = lambda q, g: S(w * g * math.cos(q), yb + h * g * math.sin(q) ** .86, s * (d + .10))
                    m.face([R(t - e, .76), R(t + e, .76), R(t, .955)], (255, 232, 186), GLOW(.85), D(V(0, 0, s)))
                if not m.far:   # ribs between the rays and a rim
                    for i in range(0, N, 1): (x0, y0), (x1, y1) = arch[i], arch[i + 1]; m.face([S(x0, y0, s * (d + .22)), S(x1, y1, s * (d + .22)), S(x1 * .965, yb + (y1 - yb) * .965, s * (d + .22)), S(x0 * .965, yb + (y0 - yb) * .965, s * (d + .22))], "D9DDE0", 180, D(V(0, 0, s)))
    m.revolve([(2.5, 276), (1.9, 283), (1.15, 292), (.55, 304), (.18, 319)], 4 if m.far else 8, ST, 175, cx, cz)


@landmark("One World Trade Center", *at("One World Trade Center"), angle=-29.5, seed=11)
def wtc(m):
    h, T = 30.6, "C3CCD1"; B = rect(h, h); m.walls(B, 0, 57, 4, "D3DADD", 4.2, H=61, roof=False)
    if not m.far:   # glass fins over the concrete base
        for k in range(4):
            a, b = V(*B[k]), V(*B[(k + 1) % 4])
            for t in np.linspace(.03, .97, 30): p = a + (b - a) * t; o = V(b[1] - a[1], a[0] - b[0]) / 61.2; m.box(p[0] + o[0] * .3, 9, p[1] + o[1] * .3, .28, 46, .28, "DCE4E6", 185)
    top = [(0, -h * 1.0), (h, 0), (0, h), (-h, 0)]; H = 406.
    W = lambda l: (l, 417., 3.95, 4.)
    for k in range(4):
        a, b, c = B[k], B[(k + 1) % 4], top[k]; d = top[(k + 1) % 4]; l = 2 * h; o = V(b[1] - a[1], 0, a[0] - b[0])
        m.cface([(a[0], 57, a[1]), (b[0], 57, b[1]), (c[0], H, c[1])], [(0, 57), (l, 57), (l / 2, H)], W(l), T, o)
        l2 = math.dist(c, d); m.cface([(b[0], 57, b[1]), (d[0], H, d[1]), (c[0], H, c[1])], [(l2 / 2, 57), (l2, H), (0, H)], W(l2), T, V(b[0], 0, b[1]))
    m.prism(top, H, 417, "AEB9BF", 185)
    n = 10 if m.far else 32
    for r, y in ((17, 419), (17.6, 422.5), (17, 426)): m.revolve([(r, y), (r, y + 1.1), (r - 1.1, y + 1.1), (r - 1.1, y)], n, "D6DADB", 120, hard=True)
    for k in range(n): a = 2 * math.pi * k / n; m.tube((17 * math.cos(a), 417, 17 * math.sin(a)), (17 * math.cos(a), 427, 17 * math.sin(a)), .22, "D6DADB", 120)
    for (r0, y0), (r1, y1) in zip(((3, 417), (2.5, 452), (1.9, 487), (1.3, 517), (.7, 538)), ((2.5, 452), (1.9, 487), (1.3, 517), (.7, 538), (.2, 541.3))): m.tube((0, y0, 0), (0, y1, 0), r0, "DADDDD", 110, 4 if m.far else 8, r1); m.prism(ngon(r1 + .7, 8), y1 - 1, y1, "B9BEC0", 110, bottom=True)
    if not m.far:
        for k in range(8): a = 2 * math.pi * k / 8; m.tube((16 * math.cos(a), 427, 16 * math.sin(a)), (0, 470, 0), .12, "C9CDCE", 110, 3)
    m.prism(rect(1, 1), 538.5, 541, (255, 255, 250), GLOW(1))


@landmark("Flatiron Building", *at("Flatiron Building"), angle=-6, seed=77)
def flatiron(m):
    r = local("Flatiron Building", -6, .35 if not m.far else 1.5)[0]; T = "CDBE9F"; S = "BFAE8E"
    m.walls(r, 0, 86.9, 2, T, 3.95, flags=SHOP)
    for y, h, o in ((15.6, 1.0, .5), (20.1, .6, .3), (66.5, .8, .45), (70.6, .6, .3)) if not m.far else ((15.6, 1.0, .5),): m.ledge(r, y, h, o, S)
    for k, (o, h) in enumerate(((.5, .8), (1.0, .7), (1.6, .9), (2.0, .6))): m.ledge(r, 83.6 + sum((.8, .7, .9, .6)[:k]), h, o, "C4B495")
    if not m.far:
        for k in range(len(r)):   # cornice brackets
            a, b = V(*r[k]), V(*r[(k + 1) % len(r)]); l = np.linalg.norm(b - a)
            if l < 3: continue
            o = V(b[1] - a[1], a[0] - b[0]) / l
            for t in np.arange(.8, l, 1.6): p = a + (b - a) * t / l + o * .8; m.box(p[0], 82.2, p[1], .5, 1.7, .5, S)
    m.prism(grow(r, .25), 86.6, 88.2, "C4B495"); m.box(-6, 87, -13, 9, 4.5, 12, "9F937D")


@landmark("Woolworth Building", *at("Woolworth Building"), angle=-31, seed=63)
def woolworth(m):
    T, G = "DAD0B9", "6E9A86"; r = local("Woolworth Building", -31)[0]
    m.walls(r, 0, 117, 16, T, 3.9, flags=SHOP); tx, tz = 13.5, 0.
    for h, y0, y1, n in ((13.3, 117, 171, 1.6), (11.2, 171, 196, 1.5), (8.6, 196, 207, 1.8)): m.walls(notched(h, h, n, n, tx, tz), y0, y1, 16, T, 3.9)
    if not m.far:
        for q, y in ((r, 116.4), (notched(13.3, 13.3, 1.6, 1.6, tx, tz), 170.3), (notched(11.2, 11.2, 1.5, 1.5, tx, tz), 195.4)):
            m.ledge(q, y, 1.3, .55, "D2C6AC"); m.ledge(q, y - 2.2, .5, .3, "D2C6AC")
            Q = grow(q, .2)   # gothic cresting: little pinnacles along every parapet
            for k in range(len(Q)):
                a, b = V(*Q[k]), V(*Q[(k + 1) % len(Q)]); l = np.linalg.norm(b - a)
                for t in np.arange(0, l, 2.9): p = a + (b - a) * t / l; m.prism(rect(.28, .28, *p), y + 1.3, y + 4, "D9CFB6", ring1=rect(.03, .03, *p), top=False)
    pin = lambda x, z, y, h, s: (m.prism(rect(s, s, x, z), y - h * .4, y + h * .25, T), m.prism(rect(s * 1.15, s * 1.15, x, z), y + h * .25, y + h, G, 70, ring1=rect(.05, .05, x, z), top=False))
    for a in (-1, 1):
        for b in (-1, 1): pin(tx + a * 12.4, tz + b * 12.4, 171, 19, 1.5); pin(tx + a * 10.2, tz + b * 10.2, 196, 15, 1.3); pin(tx + a * 7.8, tz + b * 7.8, 207, 11, .9)
    oct_ = lambda q: ngon(q, 8, tx, tz, math.pi / 8)
    m.prism(oct_(9.0), 207, 228, G, 75, ring1=oct_(3.4)); m.prism(oct_(3.1), 228, 233, (236, 214, 158), GLOW(.5)); m.prism(oct_(3.6), 233, 234, "C9A84E", 150, bottom=True); m.prism(oct_(3.2), 234, 241.4, G, 75, ring1=oct_(.1), top=False)
    if not m.far:
        for k in range(8): a = math.pi / 8 + k * math.pi / 4; m.tube((tx + 9 * math.cos(a), 207, tz + 9 * math.sin(a)), (tx + 3.4 * math.cos(a), 228, tz + 3.4 * math.sin(a)), .22, "C9A84E", 140, 4)


@landmark("30 Rockefeller Plaza", *at("30 Rockefeller Plaza"), seed=52)
def rock(m):
    T = "C2BAA8"; R = lambda x0, x1, z: [(x0, -z), (x1, -z), (x1, z), (x0, z)]
    m.walls(local("30 Rockefeller Plaza", GRID)[0], 0, 38, 16, T, 3.8, flags=SHOP); m.walls(R(-80, -48, 20), 38, 66, 16, T, 3.8)
    for x0, x1, z, y1 in ((-48, 78, 20, 84), (-44, 78.5, 16.5, 128), (-41, 74, 15.6, 176), (-38, 69, 14.8, 222), (-35, 63, 14, 259)):
        y0 = {84: 38, 128: 84, 176: 128, 222: 176, 259: 222}[y1]; m.walls(R(x0, x1, z), y0, y1, 16, T, 3.8)
        if not m.far: m.ledge(R(x0, x1, z), y1 - .2, 1.2, .15, "B5AD9B")
    for x0, x1, y0, y1 in ((-24, 52, 38, 246), (-10, 38, 38, 255)):   # projecting centre bays on the long sides
        z = 17.4 if x0 == -24 else 18.6
        m.walls(R(x0, x1, z), y0, y1, 16, T, 3.8)
    m.box(14, 259, 0, 60, 6, 15, "ADA593"); m.box(14, 265, 0, 34, 4, 9, "B9B2A2"); m.prism(R(-34, 62, 13.4), 259, 260.6, (232, 226, 208), GLOW(.3))


@landmark("MetLife Building", *at("MetLife Building"), seed=33)
def metlife(m):
    T = "BDB4A3"; m.walls(local("MetLife Building", GRID, 1.)[0], 0, 34, 5, T, 3.9, flags=SHOP)
    o = lambda g=0.: [(x, z - 8) for x, z in ((-28, -18.5 - g), (28, -18.5 - g), (47 + g, -7), (47 + g, 7), (28, 18.5 + g), (-28, 18.5 + g), (-47 - g, 7), (-47 - g, -7))]
    for y0, y1 in ((34, 84), (91, 176), (183, 246.3)): m.walls(o(), y0, y1, 5, T, 3.75)
    for y in (84, 176):   # the two open plant floors
        m.prism(o(-1.6), y, y + 7, "2E3134", 60); r = o()
        for k in range(8):
            a, b = V(*r[k]), V(*r[(k + 1) % 8]); l = np.linalg.norm(b - a)
            for t in np.arange(1, l, 6 if m.far else 3): p = a + (b - a) * t / l; m.box(p[0] * .99, y, p[1], .9, 7, .9, "B3AA99")
    m.prism(o(.5), 246.3, 249, "B3AA99"); m.box(0, 249, -8, 50, 6, 20, "9C9486")


@landmark("One Vanderbilt", *at("One Vanderbilt"), seed=17)
def vanderbilt(m):
    T = "C6CBCB"; m.walls([(-31, -29), (31, -29), (31, 29), (-31, 29)], 0, 34, 4, T, 4.6, H=38)
    for sx, sz, top, slope in ((-1, -1, 372, 18), (1, -1, 334, -16), (1, 1, 396, 20), (-1, 1, 352, 15)):   # four interlocking tapering shafts
        f = lambda y: 1 - .46 * (y - 34) / 362; q = lambda y: [(min(p), max(p)) for p in ((-3 * sx, 31 * sx * f(y)), (-3 * sz, 29 * sz * f(y)))]
        R = lambda y: [(q(y)[0][0], q(y)[1][0]), (q(y)[0][1], q(y)[1][0]), (q(y)[0][1], q(y)[1][1]), (q(y)[0][0], q(y)[1][1])]
        m.walls(R(34), 34, top, 4, T, 4.3, H=440, ring1=R(top), roof=False); r = R(top)
        ys = [top + (abs(slope) if (p[0] > np.mean([a[0] for a in r])) == (slope > 0) else 0) for p in r]   # raked glass crown
        for k in range(4):
            a, b = r[k], r[(k + 1) % 4]; l = math.dist(a, b); ya, yb = ys[k], ys[(k + 1) % 4]; m.cface([(a[0], top, a[1]), (b[0], top, b[1]), (b[0], yb, b[1]), (a[0], ya, a[1])], [(0, top), (l, top), (l, yb), (0, ya)], (l, 440., 4.3, 4.), T, V(b[1] - a[1], 0, a[0] - b[0]))
        m.face([(p[0], y, p[1]) for p, y in zip(r, ys)], "9FB0BA", 188, V(0, 1, 0))
        if not m.far:
            for p in r: m.tube((p[0], top, p[1]), (p[0], ys[r.index(p)] + .4, p[1]), .22, (230, 238, 245), GLOW(.5))
    m.tube((4, 396, 4), (4, 427, 4), 1.3, "D2D8DA", 150, 6, .15); m.prism(rect(.5, .5, 4, 4), 425, 427.4, (255, 255, 255), GLOW(1))


@landmark("432 Park Avenue", *at("432 Park Avenue"), angle=-28.5, seed=5)
def park432(m):
    T, h, cx, cz = "E2E0D9", 14.25, -11.3, 8.5; R = rect(h, h, cx, cz); y = 0.; f = 4.72
    for k in range(7):   # seven stacks of twelve floors, two open floors between them so the wind passes through
        y1 = 425.5 if k == 6 else y + 12 * f; m.walls(R, y, y1, 17, T, f, roof=k == 6, H=y1)
        if k == 6: break
        m.prism(ngon(8.5, 8 if m.far else 16, cx, cz), y1, y1 + 8.6, "3A3D3F", 120, top=False); m.prism(R, y1 - .1, y1, "B8B6AF", 50)
        for s in np.linspace(-h + .75, h - .75, 4 if m.far else 7):
            for a, b in ((s, -h + .6), (s, h - .6), (-h + .6, s), (h - .6, s)): m.box(cx + a, y1, cz + b, 1.45, 8.6, 1.15, "DAD8D1", 50)
        m.prism(R, y1 + 8.6, y1 + 8.7, "B8B6AF", 50, top=False, bottom=True); y = y1 + 8.6
    m.walls(rect(13, 6.5, 33, -13), 0, 12, 4, "C6C9C8", 5); m.walls(rect(14, 6, -11, 31), 0, 18, 5, "DAD7CE", 4.5)


@landmark("111 West 57th Street", *at("111 West 57th Street"), seed=71)
def w111(m):
    T, B = "D9CCB6", "8C6B45"; m.walls(rect(15, 13.5, 0, 17.3), 0, 63, 11, "CDC3AE", 3.9, flags=SHOP); m.walls(rect(12, 16, 0, -13), 0, 26, 13, "5A4632", 4.5)
    z1, steps = 3.6, [(26, 150, 30), (150, 205, 27), (205, 248, 24), (248, 284, 21), (284, 314, 18), (314, 338, 15), (338, 360, 12.2), (360, 380, 9.6), (380, 400, 7), (400, 417, 4.6), (417, 435.3, 2.4)]
    for y0, y1, d in steps:   # sheer north wall, the south side feathers back
        r = [(-9.1, z1 - d), (9.1, z1 - d), (9.1, z1), (-9.1, z1)]
        for k in range(4):
            a, b = r[k], r[(k + 1) % 4]; l = math.dist(a, b); o = V(b[1] - a[1], 0, a[0] - b[0])
            m.cface([(a[0], y0, a[1]), (b[0], y0, b[1]), (b[0], y1, b[1]), (a[0], y1, a[1])], [(0, y0), (l, y0), (l, y1), (0, y1)], (l, 437., 4.3, 16. if k % 2 else 13.), T if k % 2 else "6B5236", o)
        m.roof(r, y1, "8D8577")
        for s in (-1, 1):   # bronze filigree running up the terracotta piers
            for z in np.arange(z1 - d + .4, z1, 6 if m.far else 2.9): m.tube((s * 9.3, y0, z), (s * 9.3, y1, z), .16, B, 130, 4)
        m.prism([(-9.1, z1 - d), (9.1, z1 - d), (9.1, z1 - d + .35), (-9.1, z1 - d + .35)], y1, y1 + 2.4, (236, 214, 176), GLOW(.45))


@landmark("Central Park Tower", *at("Central Park Tower"), seed=29)
def cpt(m):
    T = "C9D1D6"; m.walls(local("Central Park Tower", GRID)[0], 0, 46, 4, T, 4.8, flags=0)
    for x0, x1, z0, z1, y0, y1 in ((-13, 13, -17, 15, 46, 472.4), (-19, -13, -13, 12, 46, 396), (13, 21, -14, 11, 92, 428), (-9, 9, 15, 19, 46, 440), (-10, 10, -21, -17, 46, 352)):
        r = [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]; m.walls(r, y0, y1, 4, T, 4.2)
        if y0 > 46: m.face([(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], "8C979E", 120, V(0, -1, 0))
        if not m.far:
            for x, z in r: m.tube((x, y0, z), (x, y1 + 1, z), .3, "E4E8EA", 170, 4)
    for y in (150, 262, 372): m.prism(rect(13.15, 16.2, 0, -1), y, y + 7, "7D8A92", 150)
    m.prism(rect(12.6, 15.6, 0, -1), 472, 474.5, (226, 234, 242), GLOW(.45))


@landmark("Citigroup Center", *at("Citigroup Center"), angle=-28.5, seed=101)
def citigroup(m):
    A, cx, cz, h = "DDE0E0", -33., -3., 24.; m.walls(rect(28, 27, 31, -3), 0, 32, 13, "6E655A", 4)
    m.walls(rect(8, 8, cx, cz), 0, 35, 15, A, 4)
    for dx, dz in ((0, -20.5), (20.5, 0), (0, 20.5), (-20.5, 0)): m.walls(rect(3.7, 3.7, cx + dx, cz + dz), 0, 35, 15, A, 4, flags=BLANK)
    r = rect(h, h, cx, cz); m.walls(r, 35, 231, 15, A, 3.9, roof=False); m.face([(x, 35, z) for x, z in r], "B9BDBD", 100, V(0, -1, 0))
    z0, z1, x0, x1 = cz - h, cz + h, cx - h, cx + h
    m.face([(x0, 231, z0), (x1, 231, z0), (x1, 279, z1), (x0, 279, z1)], "CBD1D3", 150, V(0, 1, -1)); m.face([(x0, 231, z1), (x1, 231, z1), (x1, 279, z1), (x0, 279, z1)], A, 120, V(0, 0, 1))
    for x, s in ((x0, -1), (x1, 1)): m.face([(x, 231, z0), (x, 231, z1), (x, 279, z1)], A, 120, V(s, 0, 0))
    if not m.far:
        for t in np.linspace(.04, .96, 22): m.tube((x0, 231 + 48 * t + .15, z0 + 48 * t), (x1, 231 + 48 * t + .15, z0 + 48 * t), .12, "AEB6B9", 130, 3)
    m.prism([(x0 + .3, z1 - .8), (x1 - .3, z1 - .8), (x1 - .3, z1 + .2), (x0 + .3, z1 + .2)], 277.4, 279.6, (236, 240, 246), GLOW(.6), bottom=True)


@landmark("30 Hudson Yards", *at("30 Hudson Yards"), angle=-29.5, seed=83)
def hy30(m):
    T = "A3B1BA"; m.walls(local("30 Hudson Yards", -29.5, 1.)[0], 0, 36, 4, "B7BDBF", 5)
    b, t = [(-6, 28), (54, 28), (54, 80), (-6, 80)], [(6, 36), (46, 36), (46, 72), (6, 72)]
    mid = [(p[0] + (q[0] - p[0]) * .86, p[1] + (q[1] - p[1]) * .86) for p, q in zip(b, t)]
    m.walls(b, 36, 335, 4, T, 4.15, H=387, ring1=mid, roof=False); ys = (352, 387, 378, 343)   # raked top, high to the east
    for k in range(4):
        p, q, r, s = mid[k], mid[(k + 1) % 4], t[(k + 1) % 4], t[k]; l = math.dist(p, q)
        m.cface([(p[0], 335, p[1]), (q[0], 335, q[1]), (r[0], ys[(k + 1) % 4], r[1]), (s[0], ys[k], s[1])], [(0, 335), (l, 335), (l * .97, ys[(k + 1) % 4]), (l * .03, ys[k])], (l, 400., 4.15, 4.), T, V(q[1] - p[1], 0, p[0] - q[0]))
    m.face([(p[0], y, p[1]) for p, y in zip(t, ys)], "7F929D", 185, V(-.3, 1, 0))
    d = [(20, mid[0][1] + 2), (28, mid[0][1] - 20), (46, mid[0][1] + 2)]   # the Edge: a wedge of a deck hung off the 100th floor
    m.prism(d, 334, 336.4, "C5CACC", 120, bottom=True); m.prism(d, 336.4, 339, "9FB4BF", 190, top=False); m.prism(grow(d, .15), 335.6, 336, (240, 244, 255), GLOW(.5), bottom=True)
    if not m.far:
        for p, q in zip(b, mid): m.tube((p[0], 36, p[1]), (q[0], 335, q[1]), .35, "CBD3D7", 160, 4)


@landmark("United Nations Secretariat", *at("UN Secretariat"), seed=21)
def un(m):
    r = rect(10.6, 43.3); m.walls(r, 0, 154, 4, "97A8A2", 3.75, blank=(0, 2), roof=False); m.C[0][:] = [v if abs(v[2][3] - int(v[2][3])) < .001 else (v[0], v[1], (*v[2][:3], 11 + BLANK), (*hexc("E6E4DD"), m.seed), v[4]) for v in m.C[0]]
    m.prism(rect(10.9, 43.6), 154, 156.3, "DAD8D0", 60)
    for s in (-1, 1): m.box(0, 0, s * 43.1, 21.9, 155, .9, "E2E0D8", 60)
    for y in (22, 62, 102, 144):
        for s in (-1, 1): m.box(s * 10.6, y, 0, .5, 4, 85, "3F4A48", 90)
    m.box(0, 156.3, 0, 12, 4, 50, "A9A79F")


@landmark("Grand Central Terminal", *at("Grand Central Terminal"), seed=58)
def gct(m):
    T, D = "CFC4AC", "B8AD95"; r = local("Grand Central Terminal", GRID, 1.)[0]; zf = -44.
    m.walls([(-46, -37), (46, -37), (46, 43), (-46, 43)], 0, 27, 11, T, 4.5); m.walls(rect(30, 26, 0, 6), 27, 38, 11, T, 4.5, roof=False)
    m.prism(rect(30, 26, 0, 6), 38, 46, "6F9482", 70, ring1=rect(24, 14, 0, 6)); G = "6F9482"
    m.stonebox([(-43, zf), (43, zf), (43, -36), (-43, -36)], 0, 6, D); ar = [(-20.5, 5.3), (0, 5.3), (20.5, 5.3)]; top, spring = 26.5, 18.
    # south front: three great arches between paired columns
    xs = [-43] + [v for x, w in ar for v in (x - w, x + w)] + [43]
    for a, b in zip(xs[::2], xs[1::2]): m.stone([(a, 6, zf), (b, 6, zf), (b, top, zf), (a, top, zf)], T, (0, 0, -1))
    n = 6 if m.far else 14
    for x, w in ar:
        A = [(x + w * math.cos(math.pi * k / n), spring + w * 1.02 * math.sin(math.pi * k / n)) for k in range(n + 1)]
        for (x0, y0), (x1, y1) in zip(A, A[1:]): m.stone([(x0, y0, zf), (x1, y1, zf), (x1, top, zf), (x0, top, zf)], T, (0, 0, -1)); m.face([(x0, y0, zf), (x1, y1, zf), (x1, y1, zf + 2.4), (x0, y0, zf + 2.4)], D, 40, V(x - x0, spring - y0, 0))
        for s in (-1, 1): m.face([(x + s * w, 6, zf), (x + s * w, spring, zf), (x + s * w, spring, zf + 2.4), (x + s * w, 6, zf + 2.4)], D, 40, V(-s, 0, 0))
        m.face([(x - w, 6, zf + 2.3), (x + w, 6, zf + 2.3)] + [(p, q, zf + 2.3) for p, q in A[1:-1]], (74, 66, 50), GLOW(.75), V(0, 0, -1))
        if not m.far:
            for q in np.linspace(-w, w, 9)[1:-1]: m.box(x + q, 6, zf + 2.1, .22, spring - 6 + w * math.sqrt(max(0, 1 - (q / w) ** 2)), .2, "3D4540", 90)
            for y in (9, 12, 15, 18): m.box(x, y, zf + 2.1, 2 * w, .25, .2, "3D4540", 90)
    for x in (-38.5, -28.6, -12.4, -8.1, 8.1, 12.4, 28.6, 38.5):
        m.box(x, 5, zf - 1.3, 2.9, 1.4, 2.6, D); m.revolve([(1.15, 6.4), (1.1, 14), (.98, 23.4)], 6 if m.far else 14, "D6CCB5", 45, x, zf - 1.3); m.box(x, 23.4, zf - 1.3, 2.7, 1.2, 2.6, "D6CCB5")
    for y, h, o in ((24.6, 1.6, 2.4), (26.2, .9, 3.0), (27.1, .8, 3.7)): m.prism([(-43.6, zf - o), (43.6, zf - o), (43.6, -36), (-43.6, -36)], y, y + h, "D2C7AF", bottom=True)
    m.stonebox([(-42, zf), (42, zf), (42, -36), (-42, -36)], 27.9, 32.5, T); m.ledge([(-42, zf), (42, zf), (42, -36), (-42, -36)], 32.5, .8, .5, "D2C7AF")
    m.box(0, 32.5, zf + .6, 20, 2.4, 4, T);   # sculpture group over the clock
    m.prism(rect(2.6, 1.0, 0, zf - .6), 34, 39, T)
    for k in range(20 if not m.far else 8):
        a, b = (2 * math.pi * q / (20 if not m.far else 8) for q in (k, k + 1)); m.face([(0, 36.4, zf - 1.75), (2 * math.cos(a), 36.4 + 2 * math.sin(a), zf - 1.75), (2 * math.cos(b), 36.4 + 2 * math.sin(b), zf - 1.75)], (244, 236, 205), GLOW(.7), V(0, 0, -1))
    S = "C7BCA4"; zs = zf - .2; q = 5 if m.far else 10
    def limb(*P, r=.5): [m.tube((a[0], a[1], zs + a[2]), (b[0], b[1], zs + b[2]), r * (1 - .16 * k), S, 40, q, r * (.84 - .16 * k)) for k, (a, b) in enumerate(zip(P, P[1:]))]
    ball = lambda x, y, r, dz=0.: m.revolve([(0, y - r), (r * .7, y - r * .7), (r, y), (r * .7, y + r * .7), (0, y + r)], q, S, 40, x, zs + dz)
    limb((-.5, 39, 0), (-.6, 41.2, -.3), (-.3, 43.2, 0), r=.62); limb((.9, 39, .3), (.7, 41.2, 0), (.3, 43.2, 0), r=.62)   # Mercury striding
    limb((0, 43, 0), (0, 44.6, 0), (0, 46.3, 0), r=1.05); ball(0, 47.5, .62); m.revolve([(.95, 47.7), (.5, 48.1), (.05, 48.5)], q, S, 40, 0, zs)
    limb((.8, 46, 0), (2.4, 46.4, -.2), (3.2, 48.0, -.4), r=.38); limb((-.8, 46, 0), (-1.9, 44.6, -.2), (-2.5, 43, -.2), r=.38); m.tube((-3.0, 41.5, zs - .3), (-2.1, 45.2, zs - .3), .12, S, 40, 4)
    m.face([(-1, 46.2, zs + .5), (1, 46.2, zs + .5), (2.1, 40, zs + 1.1), (-1.6, 39.6, zs + 1.1)], S, 40, V(0, 0, 1)); m.face([(-1, 46.2, zs + .5), (1, 46.2, zs + .5), (2.1, 40, zs + 1.1), (-1.6, 39.6, zs + 1.1)], S, 40, V(0, 0, -1))
    for e in (-1, 1):   # Hercules and Minerva reclining against the clock
        limb((e * 3.4, 37.2, 0), (e * 4.0, 39.2, 0), r=1.05); ball(e * 4.05, 40.9, .66); limb((e * 3.8, 36.6, -.3), (e * 6.2, 37.3, -.9), (e * 8.3, 35.4, -.6), r=.75); limb((e * 3.8, 36.2, .2), (e * 6.6, 36.0, -.2), (e * 9.2, 35.2, 0), r=.72)
        limb((e * 4.6, 39.1, 0), (e * 5.7, 37.8, -.5), (e * 5.3, 36.9, -1.0), r=.42); limb((e * 3.3, 39.2, 0), (e * 2.6, 40, -.3), r=.42); m.prism([(e * a, b) for a, b in ((2.4, zs - .9), (9.6, zs - .9), (9.6, zs + 1.2), (2.4, zs + 1.2))][::e], 34.9, 35.6, S); m.revolve([(1.9, 34.9), (1.7, 36.2), (.9, 37.6)], q, S, 40, e * 3.3, zs + .4)


@landmark("Guggenheim Museum", *at("Solomon R. Guggenheim Museum"), seed=9)
def guggenheim(m):
    W, D, n = "E9E4D8", "2C3134", 16 if m.far else 56; cx, cz = -3.5, -13.
    m.walls([(6, -4), (19, -4), (19, 27), (6, 27)], 0, 41, 5, "D6D0C2", 3.9)
    m.prism([(-15, -27), (12, -27), (12, 29), (-15, 29)], 0, 4.6, D, 150)
    band = [(-19.5, -26), (-15, -30), (14, -30), (18, -26), (18, 28), (-16, 30), (-19.5, 27)]; m.prism(band, 4.6, 8.8, W, 50, bottom=True)
    y = 8.8
    for k in range(5):   # each ramp leans out further than the one below
        r0, r1 = 12.2 + .95 * k, 12.2 + .95 * k + .75; h = 3.45 if k < 4 else 4.6
        m.revolve([(r0 - 1.2, y), (r0 - 1.2, y + .75)], n, (70, 72, 70), GLOW(.35), cx, cz); m.revolve([(r0 - 1.2, y + .75), (r0, y + .75), (r1, y + .75 + h), (r1 - .5, y + .75 + h), (r1 - .5, y + h)], n, W, 50, cx, cz, hard=False); y += .75 + h
    m.revolve([(16.2, y - .6), (0, y - .55)], n, "B9B6AC", 50, cx, cz); m.revolve([(9.5, y - .5), (9.2, y + .6), (5, y + 2.2), (0, y + 2.9)], n, "A9BBC2", 180, cx, cz)
    for r, y0, y1 in ((8.4, 8.8, 12.4), (7.6, 12.9, 16.3), (6.8, 16.8, 20)): m.revolve([(r - .8, y0 - .5), (r - .8, y0), (r, y0), (r + .25, y1), (0, y1 + .1)], n // 2, W, 50, -6, 19)


# ============================================================================ Statue of Liberty
@landmark("Statue of Liberty", *at("Statue of Liberty"), angle=-55, seed=14)
def liberty(m):
    # local +z is the way she faces: south-east, down the harbour (heading 145 degrees)
    G, GR, GD = "7FAE9B", "C2B49A", "8F8672"; b = RING["Statue of Liberty"]; ang = math.radians(-145); c, s = math.cos(ang), math.sin(ang)
    m.c, m.s = c, s
    star = local("Statue of Liberty", -145, .8)[0]
    m.stonebox(star, 0, 9.5, GD, ring1=grow(star, -1.1)); m.ledge(grow(star, -1.0), 9.0, 1.3, .25, "A79C86"); m.prism(grow(star, -2.4), 9.5, 10.35, "6E8048", 10)
    for h0, h1, y0, y1 in ((20, 19.2, 10, 15.5), (16.5, 15.6, 15.5, 20)): m.stonebox(rect(h0, h0), y0, y1, GR, ring1=rect(h1, h1))
    m.stonebox(rect(9.9, 9.9), 20, 27, GR, ring1=rect(9.5, 9.5)); m.ledge(rect(9.6, 9.6), 27, .9, .6, "CBBEA5")
    m.stonebox(rect(8.2, 8.2), 27.9, 38, GD, ring1=rect(7.8, 7.8)); m.stonebox(rect(8.9, 8.9), 38, 43.4, GR, ring1=rect(8.3, 8.3))
    for a in range(4):   # loggia: piers and dark openings on each side
        t = a * math.pi / 2; R = lambda x, z: (x * math.cos(t) - z * math.sin(t), x * math.sin(t) + z * math.cos(t))
        for x in (-8.3, -4.9, -1.6, 1.6, 4.9, 8.3): m.stonebox([R(x - .75, 7.6), R(x + .75, 7.6), R(x + .75, 9.0), R(x - .75, 9.0)], 27.9, 38, GR, ring1=[R(x - .68, 7.4), R(x + .68, 7.4), R(x + .68, 8.8), R(x - .68, 8.8)], top=False)
    m.ledge(rect(8.5, 8.5), 43.4, 1.1, .9, "CBBEA5"); m.ledge(rect(8.2, 8.2), 44.5, .9, .3, "CBBEA5"); m.stonebox(rect(7.0, 7.0), 45.4, 46.9, GR)
    Y = 46.9; n = 14 if m.far else 48

    def loft(sec, n, col=G, folds=0., k=11, sm=50, cap=True):
        """Stack of ellipses (y, rx, rz, cx, cz) with hanging folds, smooth normals."""
        g = []
        for y, rx, rz, x, z in sec:
            row = []
            for q in range(n):
                t = 2 * math.pi * q / n; f = 1 + folds * (abs(math.sin(k * t / 2 + .35 * math.sin(y * .45))) ** 1.4 - .55) * min(1, max(.15, (sec[-1][0] - y) / 9)); row.append(V(x + rx * f * math.cos(t), y, z + rz * f * math.sin(t)))
            g.append(row)
        N = [[None] * n for _ in g]
        for i in range(len(g)):
            for q in range(n):
                du = g[i][(q + 1) % n] - g[i][q - 1]; dv = g[min(i + 1, len(g) - 1)][q] - g[max(i - 1, 0)][q]; v = np.cross(dv, du); l = np.linalg.norm(v); v = v / l if l > 1e-6 else V(0, 1, 0)
                N[i][q] = v if np.dot(v, g[i][q] - V(sec[i][3], sec[i][0], sec[i][4])) >= 0 else -v
        for i in range(len(g) - 1):
            for q in range(n): p = (q + 1) % n; m.face([g[i][q], g[i][p], g[i + 1][p], g[i + 1][q]], col, sm, N[i][q] + N[i + 1][p], [N[i][q], N[i][p], N[i + 1][p], N[i + 1][q]])
        if cap: m.face(g[-1], col, sm, V(0, 1, 0))
    y = lambda v: Y + v; h2 = n // 2
    # her right is +x here (left-handed world, facing +z): torch on +x, tablet on -x; weight on the left leg, right knee bent
    loft([(y(0), 4.9, 4.4, 0, .2), (y(3), 4.5, 4.15, 0, .15), (y(8), 4.25, 3.9, .05, .1), (y(13), 4.15, 3.7, .1, 0), (y(17.5), 4.05, 3.45, .1, 0), (y(21), 3.75, 3.1, .05, 0), (y(23.5), 3.45, 2.8, 0, 0), (y(25.5), 3.65, 2.65, 0, 0), (y(27), 3.45, 2.2, 0, -.1), (y(28), 2.4, 1.7, 0, -.1), (y(28.8), 1.3, 1.25, 0, 0)], n, folds=.17, k=17)
    rows = 3 if m.far else 10; grid = []   # outer cloak: hem rises from the right knee to the left hip
    for i in range(rows + 1):
        f, row = i / rows, []
        for q in range(n):
            t = 2 * math.pi * q / n; hem = 10.2 + 3.4 * (.5 - .5 * math.cos(t)) + .5 * math.sin(5 * t); v = hem + (22.6 - hem) * f
            fold = .48 * (abs(math.sin(5 * t + 3.4 * f)) ** 1.2 - .45) * (1 - .55 * f)
            row.append(V(.05 + (4.85 - 1.15 * f + fold) * math.cos(t), y(v), .05 + (4.25 - 1.2 * f + fold) * math.sin(t)))
        grid.append(row)
    N = [[None] * n for _ in grid]
    for i in range(rows + 1):
        for q in range(n): w = np.cross(grid[min(i + 1, rows)][q] - grid[max(i - 1, 0)][q], grid[i][(q + 1) % n] - grid[i][q - 1]); w /= np.linalg.norm(w); N[i][q] = w if w @ (grid[i][q] * V(1, 0, 1)) > 0 else -w
    for i in range(rows):
        for q in range(n): p = (q + 1) % n; m.face([grid[i][q], grid[i][p], grid[i + 1][p], grid[i + 1][q]], G, 50, N[i][q] + N[i + 1][p], [N[i][q], N[i][p], N[i + 1][p], N[i + 1][q]])
    if not m.far:
        for k in range(5): m.path([V(3.0 - .15 * k, y(24.6 + .5 * k), 1.55 - .1 * k), V(.9 - .1 * k, y(25.2 + .55 * k), 2.55 - .16 * k), V(-1.6, y(26.4 + .38 * k), 2.05 - .16 * k), V(-2.9, y(27.0 + .2 * k), 1.2 - .14 * k)], .20, G, 50, 6)   # gown gathered at the shoulders
    m.tube((0, y(28.2), -.05), (0, y(30), .1), 1.1, G, 50, 12, .95)
    loft([(y(29.2), .5, .55, 0, .85), (y(29.6), .95, 1.1, 0, .5), (y(30.3), 1.25, 1.5, 0, .25), (y(31.2), 1.42, 1.68, 0, .12), (y(32), 1.5, 1.75, 0, .02), (y(33), 1.42, 1.65, 0, -.1), (y(33.9), .9, 1.05, 0, -.15), (y(34.2), .3, .35, 0, -.15)], h2)
    if not m.far:
        D = "557F70"
        m.face([(-.17, y(31.75), 1.78), (.17, y(31.75), 1.78), (.24, y(30.75), 2.12), (-.24, y(30.75), 2.12)], G, 50, V(0, .3, 1))   # nose
        for e in (-1, 1): m.face([(e * .2, y(31.75), 1.77), (e * .24, y(30.75), 2.11), (e * .36, y(30.75), 1.72)], G, 50, V(e, 0, .4)); m.box(e * .58, y(31.3), 1.60, .55, .24, .16, D); m.box(e * .6, y(31.58), 1.60, .78, .14, .34, G)
        m.face([(-.24, y(30.75), 2.1), (.24, y(30.75), 2.1), (.3, y(30.72), 1.7), (-.3, y(30.72), 1.7)], D, 50, V(0, -1, 0)); m.box(0, y(30.28), 1.66, .66, .10, .18, D); m.box(0, y(30.38), 1.70, .62, .12, .18, G); m.box(0, y(30.12), 1.68, .5, .14, .18, G)
        for k in range(9): t = math.pi * (.98 + 1.04 * k / 8); m.revolve([(.02, y(30.2)), (.42, y(30.7)), (.48, y(31.6)), (.3, y(32.2))], 6, G, 50, 1.45 * math.cos(t), -.15 + 1.6 * math.sin(t))   # waved hair
    m.revolve([(1.62, y(31.9)), (1.95, y(32.9)), (1.85, y(33.05)), (1.5, y(32.9))], h2, G, 60, 0, 0, sz=1.1)
    if not m.far:
        for k in range(13): t = math.pi * (.04 + .92 * k / 12); m.box(1.80 * math.cos(t), y(32.25), 1.98 * math.sin(t), .2, .42, .2, "4B7062")   # crown windows
    for k in range(7):   # seven rays
        t = math.pi * (k + .5) / 7; u = V(math.cos(t), .55 + .5 * math.sin(t), .30 * math.sin(t)); u /= np.linalg.norm(u); o = V(1.75 * math.cos(t), y(32.9), 1.7 * math.sin(t)); m.tube(o, o + u * 3.0, .24, G, 60, 4, .03)
    arm = [(2.7, 26.4, -.1, 1.45), (3.9, 29.6, .1, 1.2), (4.6, 32.6, .3, .92), (4.75, 36, .5, .68), (4.7, 38.9, .55, .5)]   # raised right arm
    for a, b_ in zip(arm, arm[1:]): m.tube((a[0], y(a[1]), a[2]), (b_[0], y(b_[1]), b_[2]), a[3], G, 50, 6 if m.far else 12, b_[3])
    loft([(y(23.6), .5, .7, 3.3, -.2), (y(25), 1.25, 1.3, 3.2, -.15), (y(27.5), 1.6, 1.45, 3.35, 0), (y(30), 1.45, 1.35, 4.0, .1), (y(31.8), 1.1, 1.05, 4.4, .22)], h2, folds=.2, k=9)   # sleeve fallen to the elbow
    x, z = 4.68, .55
    m.revolve([(.42, y(38)), (.5, y(40.6)), (1.0, y(41.6)), (1.75, y(41.9)), (1.75, y(42.8)), (1.6, y(42.8)), (1.6, y(42.1)), (.8, y(42.1)), (.85, y(43.1))], 8 if m.far else 16, G, 60, x, z)
    m.revolve([(.8, y(43)), (1.15, y(43.8)), (.95, y(44.6)), (.5, y(45.5)), (.02, y(46.1))], 8, (255, 196, 84), GLOW(.6), x, z)
    for a, b_, r0, r1 in (((-3.0, 26.4, -.1), (-4.3, 22.9, .3), 1.35, 1.25), ((-4.3, 22.9, .3), (-3.9, 21.6, 3.1), 1.15, .7)): m.tube((a[0], y(a[1]), a[2]), (b_[0], y(b_[1]), b_[2]), r0, G, 50, 6 if m.far else 12, r1)
    e, f, g = (v / np.linalg.norm(v) for v in (V(-.62, .30, .72), V(.76, .05, .64), V(.16, .95, -.26)))   # tablet: normal, width, height; rests in the crook of the arm
    o = V(-4.35, y(23.6), 2.5); C = [o + f * a + g * b_ + e * d for d in (-.3, .3) for a, b_ in ((-2.0, -3.4), (2.0, -3.4), (2.0, 3.4), (-2.0, 3.4))]
    for idx, d in (((0, 1, 2, 3), -e), ((4, 5, 6, 7), e), ((0, 1, 5, 4), -g), ((3, 2, 6, 7), g), ((0, 3, 7, 4), -f), ((1, 2, 6, 5), f)): m.face([C[k] for k in idx], G, 50, d)


# ============================================================================ arenas and the seaside
def bowl(ring, k):
    """Ring resampled by angle round its centre so that an inner and an outer outline can be joined."""
    p = Polygon(ring); from_ = p.centroid; out = []
    from shapely.geometry import LineString
    for t in range(k):
        a = 2 * math.pi * t / k; hit = LineString([(from_.x, from_.y), (from_.x + 400 * math.cos(a), from_.y + 400 * math.sin(a))]).intersection(p.exterior); pts = [hit] if hit.geom_type == "Point" else list(hit.geoms)
        q = max(pts, key=lambda g: g.distance(from_)); out.append((q.x, q.y))
    return out


def stadium(m, name, angle, wall, style, tint, seat, trim, frieze):
    R = local(name, angle, 1.); outer = R[0]; n = 32 if m.far else 84
    m.walls(outer, 0, wall, style, tint, 6, roof=False)
    O = bowl(outer, n); c = Polygon(outer).centroid; I = bowl(R[1], n) if len(R) > 1 else [(c.x + (x - c.x) * .55, c.y + (z - c.y) * .55) for x, z in O]
    L = lambda f: [(a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f) for a, b in zip(I, O)]
    def strip(f0, y0, f1, y1, col, up, sm=40):
        a, b = L(f0), L(f1)
        for k in range(n):
            q = (k + 1) % n; w = V(c.x - a[k][0], 0, c.y - a[k][1]); w /= np.linalg.norm(w); m.face([(a[k][0], y0, a[k][1]), (a[q][0], y0, a[q][1]), (b[q][0], y1, b[q][1]), (b[k][0], y1, b[k][1])], col, sm, w * (1 - up) + V(0, up, 0))
    m.prism(I, 0, .25, "4E7A35", 15)
    hx, hz = c.x, c.y - min(abs(p[1] - c.y) for p in I if abs(p[0] - c.x) < 15) * .45
    m.prism(ngon(24, 24, hx, hz), .25, .30, "9A6B45", 15); m.prism([(hx, hz - 15), (hx + 15, hz), (hx, hz + 15), (hx - 15, hz)], .30, .36, "4E7A35", 15)
    strip(.0, .2, .0, 1.4, trim, 0)
    for f0, y0, f1, y1, drop in ((0, 1.4, .36, 11, 0), (.33, 14, .52, 20, 3), (.48, 23, .90, wall + 4, 3)):
        if not m.far:
            steps = 7 if drop == 0 else 5   # rows of seats as broad steps
            for s in range(steps): a, b = s / steps, (s + 1) / steps; fa, fb, ya, yb = f0 + (f1 - f0) * a, f0 + (f1 - f0) * b, y0 + (y1 - y0) * a, y0 + (y1 - y0) * b; strip(fa, ya, fb, yb - .5, seat, .8); strip(fb, yb - .5, fb, yb, "8E9194", 0)
        else: strip(f0, y0, f1, y1, seat, .8)
        if drop: strip(f0, y0 - drop, f0, y0, trim, 0); strip(f0, y0 - drop, f1, y1 - drop, "6A6C6E", -.8)
    strip(.90, wall + 4, .90, wall + 9, trim, 0); strip(.70, wall + 9, 1.0, wall + 9.4, frieze, .9)
    a = L(.70)
    for k in range(n):   # scalloped frieze hanging from the roof edge, and lights on top
        q = (k + 1) % n; A, B = a[k], a[q]; w = V(c.x - A[0], 0, c.y - A[1]); mid = ((A[0] + B[0]) / 2, (A[1] + B[1]) / 2)
        m.face([(A[0], wall + 9, A[1]), (B[0], wall + 9, B[1]), (B[0], wall + 5.5, B[1]), (*mid[:1], wall + 7.6, mid[1]), (A[0], wall + 5.5, A[1])], frieze, 50, w)
        if k % 3 == 0: m.face([(A[0], wall + 9.5, A[1]), (B[0], wall + 9.5, B[1]), (B[0], wall + 11.5, B[1]), (A[0], wall + 11.5, A[1])], (255, 252, 240), GLOW(1), w)
    for k in range(n): a, b = O[k], O[(k + 1) % n]; m.stone([(a[0], wall, a[1]), (b[0], wall, b[1]), (b[0], wall + 9.4, b[1]), (a[0], wall + 9.4, a[1])], tint, (b[1] - a[1], 0, a[0] - b[0]), style)


@landmark("Yankee Stadium", *at("Yankee Stadium"), angle=-24, seed=66)
def yankee(m): stadium(m, "Yankee Stadium", -24, 25, 11, "D5CAB4", "23406E", "CFC7B4", "F2F1EC")


@landmark("Citi Field", *at("Citi Field"), angle=21.5, seed=97)
def citifield(m): stadium(m, "Citi Field", 21.5, 21, 7, "9E5A44", "1F4A39", "8D4F3C", "3F5A6B")


@landmark("Barclays Center", *at("Barclays Center"), angle=-15, seed=44)
def barclays(m):
    r = local("Barclays Center", -15, .5)[0]; r = list(Polygon(r).buffer(-9).buffer(9, quad_segs=3 if m.far else 8).simplify(.2).exterior.coords)[:-1]; r = r if Polygon(r).exterior.is_ccw else r[::-1]
    m.prism(grow(r, -3), 0, 9, "39434A", 165); n = len(r); cx = sum(p[0] for p in r) / n; cz = sum(p[1] for p in r) / n
    wave = lambda p, k: 1.5 * math.sin(math.atan2(p[1] - cz, p[0] - cx) * 2 + k)
    for k, (y0, y1, o) in enumerate(((7.5, 15.5, 1.2), (17, 26, -.5), (27.5, 34, -3))):   # bands of weathered steel panels
        q = grow(r, o)
        if k < 2: m.prism(grow(r, o - 2.6), y1 - 1, y1 + 3, (116, 100, 76), GLOW(.4), top=False)
        for i in range(len(q)):
            a, b = q[i], q[(i + 1) % len(q)]; l = math.dist(a, b); s = 1 if m.far else max(1, int(l / 1.6))
            for j in range(s):
                f = lambda t: (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t); p0, p1 = f(j / s), f((j + 1) / s); c = (V(88, 58, 46) * (.82 + .36 * ((i * 7 + j * 13 + k * 5) % 11) / 11)).astype(int)
                m.face([(p0[0], y0 + wave(p0, k), p0[1]), (p1[0], y0 + wave(p1, k), p1[1]), (p1[0], y1 + wave(p1, k + .7), p1[1]), (p0[0], y1 + wave(p0, k + .7), p0[1])], tuple(int(v) for v in c), 55, V(b[1] - a[1], 0, a[0] - b[0]))
        m.prism(grow(r, o - .3), y1 - 1.8, y1 - 1.6, "4A3024", 40)
    k_ = lambda f: [(cx + (x - cx) * f, cz + (z - cz) * f) for x, z in r]   # planted roof, a shallow dome
    m.prism(k_(.95), 33, 36.5, "5E7247", 15, ring1=k_(.80), top=False); m.prism(k_(.80), 36.5, 41, "66794D", 15, ring1=k_(.45))


@landmark("Madison Square Garden", *at("Madison Square Garden"), seed=39)
def msg(m):
    cx, cz, R, n = -12., 0., 62., 24 if m.far else 64; T = "C5B8A2"
    m.walls(rect(20, 30, 74, 0), 0, 16, 5, "B5AC9C", 4, flags=SHOP); m.revolve([(R - 2.5, 0), (R - 2.5, 9)], n, (88, 84, 76), GLOW(.45), cx, cz); m.revolve([(R - 2.5, 9), (R + 1.2, 9), (R + 1.2, 11.5), (R, 11.5), (R, 41), (R + 1.2, 41), (R + 1.2, 44.4), (R - 1, 44.4), (R - 1, 42.5), (18, 39.5), (0, 39)], n, T, 40, cx, cz, hard=False)
    for k in range(n):   # precast ribs
        a = 2 * math.pi * k / n; c, s = math.cos(a), math.sin(a); m.prism([(cx + c * r - s * t, cz + s * r + c * t) for r, t in ((R - .2, -.45), (R + 1.1, -.45), (R + 1.1, .45), (R - .2, .45))], 11.5, 41, "D3C8B4")
    if not m.far:
        for k in range(0, n, 4): a = 2 * math.pi * k / n; m.screen(k // 4 % 8, *[(cx + (R + 1.3) * math.cos(a + e), cz + (R + 1.3) * math.sin(a + e)) for e in (-.085, .085)], 20, 31) if k % 16 == 0 else None


@landmark("Wonder Wheel", 561, -20330, angle=0, seed=1)
def wheel(m):
    n = 16 if m.far else 48; R, H = 20.5, 23.5; C = lambda r, t, z: (r * math.cos(t), H + r * math.sin(t), z)
    for z in (-1.7, 1.7):
        for r, w in ((R, .22), (R - 2.2, .16)): m.path([C(r, 2 * math.pi * k / n, z) for k in range(n + 1)], w, "D9D6CC", 80, 4)
        for k in range(16): t = 2 * math.pi * k / 16; m.tube((0, H, z * .6), C(R, t, z), .13, (222, 84, 62) if k % 2 else (70, 140, 180), GLOW(.5), 3)
        for k in range(n): t = 2 * math.pi * k / n; m.tube(C(R - 2.2, t, z), C(R, t + math.pi / n, z), .07, "D9D6CC", 80, 3)
    for s in (-1, 1):
        for x in (-10.5, 10.5): m.tube((x, 0, s * 4.6), (0, H, s * 2.3), .42, "5E7F95", 80, 4)
        m.tube((-5.4, 11.4, s * 3.5), (5.4, 11.4, s * 3.5), .22, "5E7F95", 80, 4)
    m.tube((0, H, -3), (0, H, 3), 1.0, "C94F3D", 90, 8)
    for k in range(24):
        t = 2 * math.pi * k / 24 + .1; r = R + .2 if k % 3 == 0 else R - 5.2; x, y, _ = C(r, t, 0); c = ((206, 62, 48), (226, 178, 60), (64, 120, 168))[k % 3]
        m.box(x, y - 2.0, 0, 1.9, 1.0, 2.2, c, 100, bottom=True); m.box(x, y - .15, 0, 2.1, .22, 2.4, c, 100, bottom=True)
        for a in (-.85, .85): m.box(x + a, y - 1.1, 0, .1, 1, 2, "EEEBE2", 80)
    m.prism(rect(13, 7), 0, .5, "8F8A80"); m.box(0, .5, 5.2, 9, 3, 2.5, "C94F3D")


@landmark("Parachute Jump", 93, -20433, angle=0, seed=1)
def jump(m):
    RED = "C2392F"; H = 76.; n = 6; f = lambda y: 5.6 * (1 - y / H) ** .8 + 1.5; P = lambda k, y: (f(y) * math.cos(k * math.pi / 3), y, f(y) * math.sin(k * math.pi / 3)); L = np.linspace(0, H, 6 if m.far else 15)
    for a, b in zip(L, L[1:]):
        for k in range(n):
            m.tube(P(k, a), P(k, b), .24, RED, 70, 4); m.tube(P(k, b), P(k + 1, b), .14, (226, 76, 52), GLOW(.55), 3)
            if not m.far: m.tube(P(k, a), P(k + 1, b), .09, RED, 70, 3); m.tube(P(k + 1, a), P(k, b), .09, RED, 70, 3)
    r0 = 11.; ring = lambda r, y: [(r * math.cos(2 * math.pi * k / 24), y, r * math.sin(2 * math.pi * k / 24)) for k in range(25)]
    m.path(ring(r0, H + 1), .3, (232, 84, 56), GLOW(.6), 4); m.path(ring(r0 * .55, H + 2.4), .2, RED, 70, 4)
    for k in range(12): t = k * math.pi / 6; c, s = math.cos(t), math.sin(t); m.tube((1.2 * c, H + 3.6, 1.2 * s), (r0 * 1.12 * c, H + .8, r0 * 1.12 * s), .2, RED, 70, 4); m.tube((1.4 * c, H - 4, 1.4 * s), (r0 * .7 * c, H + 1.8, r0 * .7 * s), .14, RED, 70, 3)
    m.tube((0, H, 0), (0, H + 8, 0), .5, RED, 70, 6, .1); m.prism(ngon(13, 12), 0, 1.2, "A9A498"); m.prism(ngon(8, 12), 1.2, 5, "B5533F")


@landmark("Times Square", -60, -190, angle=0, seed=8)
def times_square(m):
    """One Times Square rebuilt, and screens hung on the real facades that face the square."""
    ox, oz = -60, -190; r = [(-75.3, -177.0), (-81.1, -173.7), (-94.1, -195.0), (-102.8, -210.2), (-86.2, -219.6)]; r = [(x - ox, z - oz) for x, z in r]
    r = r if Polygon(r).exterior.is_ccw else r[::-1]; m.walls(r, 0, 102.7, 5, "B9BABA", 4, flags=SHOP); n = len(r); ad = 0
    for k in range(n):
        a, b = V(*r[k]), V(*r[(k + 1) % n]); l = np.linalg.norm(b - a)
        if l < 5: continue
        for y0, y1 in ((8, 20), (22, 38), (40, 52), (54, 72), (74, 92)) if l < 13 else ((10, 26), (30, 54)):
            e = .06 if l < 13 else .14; m.screen(ad % 8, tuple(a + (b - a) * e), tuple(b - (b - a) * e), y0, y1); ad += 3
    m.tube((-26, 102.7, -3), (-26, 124, -3), .45, "C8CCCE", 120, 6); m.revolve([(0, 113.2), (1.3, 113.8), (1.85, 115), (1.3, 116.2), (0, 116.8)], 6 if m.far else 12, (214, 232, 255), GLOW(1), -26, -3, hard=True)
    for (x0, z0, x1, z1, h) in facades_on_the_square():
        a, b = V(x0 - ox, z0 - oz), V(x1 - ox, z1 - oz); l = np.linalg.norm(b - a); top = min(h - 1.5, 74); y = 7.5; k = 0
        while y + 6 < top and k < 5:
            w = min(l * .84, (24, 15, 19)[(ad + k) % 3]); t = min((12, 17, 9)[(ad + k) % 3], top - y); c = (a + b) / 2 + (b - a) / l * (l * .84 - w) * (((ad * 7 + k * 5) % 5) / 4 - .5); u = (b - a) / l * w / 2
            m.screen((ad * 5 + k * 3) % 8, tuple(c - u), tuple(c + u), y, y + t); y += t + 1.6; k += 1
        ad += 1


def facades_on_the_square():
    """Street walls along Broadway and Seventh Avenue between 43rd and 48th Street, from the building data."""
    import pandas as pd, shapely
    b = pd.read_parquet(f"{CACHE}/bld.parquet", columns=["bin", "height_roof", "g"]); near = shapely.box(-330, -390, 330, 390); G = shapely.from_wkb(b.pop("g").to_numpy()); k = shapely.intersects(G, near); G, b = G[k], b[k]
    u, v = V(.8746, -.4848), V(.4848, .8746); out = []
    for g, bin_, h in zip(G, b.bin, pd.to_numeric(b.height_roof, errors="coerce").fillna(0) * .3048):
        if str(bin_) == "1022581" or h < 14: continue
        for p in getattr(g, "geoms", [g]):
            q = [V(*c[:2]) for c in p.simplify(1.).exterior.coords]; q = q if p.exterior.is_ccw else q[::-1]
            for s, t in zip(q, q[1:]):
                l = np.linalg.norm(t - s); mid = (s + t) / 2
                if not 9 < l < 75 or abs(mid @ v) > 215: continue
                n = V(t[1] - s[1], s[0] - t[0]) / l; end = mid + n * 24   # open to an avenue: nothing built for 24 m in front
                facing_uptown = n @ v < -.8 and 90 < mid @ v < 230 and abs(mid @ u) < 40   # the north end of the bow tie looks south
                if abs(mid @ u + 18) > 62 or (abs(n @ v) > .55 and not facing_uptown): continue
                if not shapely.intersects(G, shapely.LineString([mid + n * 1.5, end])).any(): out.append((*(round(float(c), 2) for c in (*s, *t)), float(h)))
    return sorted(set(out))


# ============================================================================ bridges
ROADS = None


class Span:
    """Axis of a bridge with the real carriageways: edge(s) and deck(s) by distance s from mid span."""
    def __init__(self, key, lat, lon, lo, hi):
        global ROADS
        ROADS = ROADS or pickle.load(open(f"{CACHE}/roads.pkl", "rb"))
        self.c = V((lon + 73.9855) * 111320 * math.cos(math.radians(40.758)), (lat - 40.758) * 110540)
        pts = np.concatenate([np.array(l) for b in FOOT["bridges"] if key in b["name"] for l in b["lines"]]); near = pts[np.hypot(*(pts - self.c).T) < 900]
        u = np.linalg.svd(near - near.mean(0))[2][0]; self.u = u if u[0] > 0 else -u; self.n = V(-self.u[1], self.u[0]); self.angle = math.degrees(math.atan2(self.u[1], self.u[0]))
        self.S = np.arange(lo, hi + 1, 10.); L, R, HL, HR = (np.full(len(self.S), np.nan) for _ in range(4))
        for r in ROADS:
            if r[0] != 2 or r[5] is None: continue
            p = np.asarray(r[4], float) / 10 - self.c; q, v = p @ self.u, p @ self.n
            if abs(v).min() > 60 or q.max() < lo or q.min() > hi: continue
            for i in range(len(q) - 1):
                if q[i] == q[i + 1] or abs(q[i + 1] - q[i]) < abs(v[i + 1] - v[i]) * 3: continue
                for k in np.nonzero((self.S >= min(q[i], q[i + 1])) & (self.S <= max(q[i], q[i + 1])))[0]:
                    t = (self.S[k] - q[i]) / (q[i + 1] - q[i]); x = v[i] + (v[i + 1] - v[i]) * t; h = (r[5][i] + (r[5][i + 1] - r[5][i]) * t) / 10; w = r[1] / 10
                    if abs(x) > 45: continue
                    if not x - w > L[k]: L[k], HL[k] = x - w, h
                    elif x - w < L[k] + 1: HL[k] = max(HL[k], h)
                    if not x + w < R[k]: R[k], HR[k] = x + w, h
                    elif x + w > R[k] - 1: HR[k] = max(HR[k], h)
        fill = lambda a: np.interp(self.S, self.S[~np.isnan(a)], a[~np.isnan(a)]); sm = lambda a: np.convolve(np.pad(a, 4, "edge"), np.ones(9) / 9, "valid")
        self.L, self.R, self.HL, self.HR = sm(self.wide(fill(L), np.min)), sm(self.wide(fill(R), np.max)), sm(fill(HL)), sm(fill(HR))
        from scipy.spatial import cKDTree
        lanes = []
        for r in ROADS:
            if r[0] > 3 or r[5] is None: continue
            p = np.asarray(r[4], float) / 10 - self.c
            if np.hypot(*p.T).min() > hi + 200: continue
            for a, b, h0, h1 in zip(p, p[1:], r[5], r[5][1:]):
                for t in np.linspace(0, 1, max(2, int(np.hypot(*(b - a)) / 1.5))): q = a + (b - a) * t; lanes.append((q @ self.u, q @ self.n, r[1] / 10, (h0 + (h1 - h0) * t) / 10))
        self.lane = np.array(lanes); self.tree = cKDTree(self.lane[:, :2])
    @staticmethod
    def wide(a, f): p = np.pad(a, 3, "edge"); return np.array([f(p[k:k + 7]) for k in range(len(a))])
    def blocks(self, a, b, r):
        k = max(2, int(np.linalg.norm(b - a) / 1.5)); P = a + (b - a) * np.linspace(0, 1, k)[:, None]
        for p, near in zip(P, self.tree.query_ball_point(P[:, [0, 2]], 7.5)):
            for s, v, w, h in self.lane[near]:
                if h > 8 and math.hypot(p[0] - s, p[2] - v) < w + r + .5 and h - .3 < p[1] < h + 4.8: return True
        return False
    def lanes(self, s, hmin=8):
        """Carriageways at s as merged (left, right) plus their lowest deck."""
        q = self.lane[(abs(self.lane[:, 0] - s) < 9) & (self.lane[:, 3] > hmin) & (abs(self.lane[:, 1]) < 45)]; I = sorted((v - w, v + w) for _, v, w, _ in q); out = []
        for a, b in I:
            if out and a < out[-1][1]: out[-1][1] = max(out[-1][1], b)
            else: out.append([a, b])
        return out, float(q[:, 3].min())
    def left(self, s): return float(np.interp(s, self.S, self.L))
    def right(self, s): return float(np.interp(s, self.S, self.R))
    def deck(self, s, side=0): a, b = float(np.interp(s, self.S, self.HL)), float(np.interp(s, self.S, self.HR)); return a if side < 0 else b if side > 0 else max(a, b)


def cables(m, B, offs, towers, tops, ends, sag, col, r, hang=8., lights=True, side_hang=True):
    """Main cables over the towers: parabola between them, slacker curves to the anchorages, hangers down to the deck. offs: functions s -> offset."""
    s0, s1 = towers; mid = (s0 + s1) / 2; half = (s1 - s0) / 2
    def y(s, e):
        if s0 <= s <= s1: low = tops - sag; return low + sag * ((s - mid) / half) ** 2
        a, b = (s0, ends[0]) if s < s0 else (s1, ends[1]); t = (s - a) / (b - a); ye = B.deck(b, e) + 1.5; return tops + (ye - tops) * t - (.0 if not side_hang else 4 * (tops - ye) * .10) * t * (1 - t)
    for o, e in offs:
        grid = np.linspace(ends[0], ends[1], 25 if m.far else 73); grid = np.unique(np.concatenate([grid, [s0, s1]]))
        pts = [(s, y(s, e), o(s)) for s in grid]; m.path(pts, r * (1.6 if m.far else 1), col, 70, 3 if m.far else 5)
        if lights:
            for s in np.linspace(s0, s1, 20 if m.far else 42): m.prism(rect(.35, .35, s, o(s)), y(s, e) + r, y(s, e) + r + .7, (255, 240, 206), GLOW(1), bottom=True)
        for s in np.arange(ends[0] + hang, ends[1], hang * (4 if m.far else 1)):
            if not side_hang and not s0 < s < s1: continue
            if min(abs(s - s0), abs(s - s1)) < 3: continue
            d = B.deck(s, e) + .6
            if y(s, e) - d > 1.5: m.tube((s, d, o(s)), (s, y(s, e), o(s)), .07 if not m.far else .16, col, 70, 3)


def side_truss(m, B, off, e, s0, s1, h, step, col, below=0., r=.16):
    """Stiffening truss beside (and under) the deck: two chords, posts, diagonals."""
    grid = np.arange(s0, s1 + .1, step * (4 if m.far else 1)); P = lambda s, v: (s, B.deck(s, e) + v, off(s)); a, b = -below - .9, h
    for k, (p, q) in enumerate(zip(grid, grid[1:])):
        for v in (a, b): m.tube(P(p, v), P(q, v), r * 1.5, col, 60, 4)
        if m.far: continue
        m.tube(P(p, a), P(p, b), r, col, 60, 4); m.tube(P(p, a if k % 2 else b), P(q, b if k % 2 else a), r, col, 60, 3)


def centre(B, s): return (B.left(s) + B.right(s)) / 2


BK = Span("BROOKLYN", 40.70608, -73.9969, -520, 520)


@landmark("Brooklyn Bridge", *BK.c, angle=BK.angle, seed=30)
def brooklyn(m):
    m.guard = BK
    T, D, H = "AEA28E", "978B79", 84.3; B = BK; n = 5 if m.far else 10
    for s0 in (-243., 243.):
        L, R = B.left(s0) - .9, B.right(s0) + .9; c = (L + R) / 2; aw = (R - L - 3.4) / 2; deck = min(B.deck(s0, -1), B.deck(s0, 1)) - 2; d = 7.2
        P = [(L - 5.4, L), (c - 1.7, c + 1.7), (R, R + 5.4)]; lo, hi = L - 5.4, R + 5.4; sq = lambda x0, x1, g, k=1.: [(s0 - d * g, x0), (s0 + d * g, x0), (s0 + d * g, x1), (s0 - d * g, x1)]
        m.stonebox(sq(lo - 4, hi + 4, 1.5), -4, 3, D); m.stonebox(sq(lo - 1.8, hi + 1.8, 1.22), 3, deck, T, ring1=sq(lo - .6, hi + .6, 1.08))
        spring, peak, top = B.deck(s0) + 19, B.deck(s0) + 31.5, 79.
        for a, b in P: m.stonebox(sq(a, b, 1), deck, spring, T, top=False)
        for a, b in ((L, c - 1.7), (c + 1.7, R)):   # pointed gothic arch: two arcs meeting at the crown
            w = (b - a) / 2; x0 = (a + b) / 2; f = lambda t: (x0 - w + w * t, spring + (peak - spring) * math.sqrt(max(0, 1 - (1 - t) ** 1.75)))
            left = [f(k / n) for k in range(n + 1)]; arc = left + [(2 * x0 - x, y) for x, y in left[::-1][1:]]
            for (xa, ya), (xb, yb) in zip(arc, arc[1:]):
                for e in (-1, 1): m.stone([(s0 + e * d, ya, xa), (s0 + e * d, yb, xb), (s0 + e * d, top, xb), (s0 + e * d, top, xa)], T, (e, 0, 0))
                m.stone([(s0 - d, ya, xa), (s0 + d, ya, xa), (s0 + d, yb, xb), (s0 - d, yb, xb)], D, (0, 0, 1) if xa < x0 else (0, 0, -1))
        for a, b in P:
            for e in (-1, 1): m.stone([(s0 + e * d, spring, a), (s0 + e * d, spring, b), (s0 + e * d, top, b), (s0 + e * d, top, a)], T, (e, 0, 0))
        for x, e in ((lo, -1), (hi, 1)): m.stone([(s0 - d, spring, x), (s0 + d, spring, x), (s0 + d, top, x), (s0 - d, top, x)], T, (0, 0, e))
        for a, b in P:   # buttresses on the faces
            for e in (-1, 1): m.stonebox(sorted_rect(s0 + e * d, s0 + e * (d + 1.3), (a + b) / 2 - 1.2, (a + b) / 2 + 1.2), deck, top - 4, T)
        for o, y, h in ((.6, top, 1.2), (1.3, top + 1.2, 1.3), (.8, top + 2.5, 1.0), (.2, top + 3.5, H - top - 3.5)): m.stonebox([(s0 - d - o, lo - o), (s0 + d + o, lo - o), (s0 + d + o, hi + o), (s0 - d - o, hi + o)], y, y + h, D if h < 1.3 else T); m.face([(s0 - d - o, y, lo - o), (s0 + d + o, y, lo - o), (s0 + d + o, y, hi + o), (s0 - d - o, y, hi + o)], D, 30, V(0, -1, 0))
    offs = [(lambda s, B=B: B.left(s) - 1.3, -1), (lambda s, B=B: centre(B, s) - 1.9, -1), (lambda s, B=B: centre(B, s) + 1.9, 1), (lambda s, B=B: B.right(s) + 1.3, 1)]
    cables(m, B, offs, (-243., 243.), H - 1, (-515., 515.), H - 1 - 45.5, "B9AE9A", .24, 10.)
    for o, e in offs:   # the web of diagonal stays
        for s0 in (-243., 243.):
            for k in range(1, 4 if m.far else 13):
                for q in (-1, 1): s = s0 + q * k * (30 if m.far else 9.5); m.tube((s0 + q * 4, H - 3, o(s0)), (s, B.deck(s, e) + .7, o(s)), .05 if not m.far else .13, "B9AE9A", 60, 3)
    for o, e in (offs[0], offs[3]): side_truss(m, B, o, e, -500, 500, 2.6, 10., "A89A84", 1.6)


def sorted_rect(x0, x1, z0, z1): x0, x1 = min(x0, x1), max(x0, x1); return [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]


def lattice(m, a, b, w0, d0, w1, d1, col, panels, r=.5, x=True):
    """Box column of four posts with X bracing. a, b = (s, y, v) foot and head centres; w across the bridge, d along it."""
    a, b = V(*a), V(*b); C = lambda t, i: a + (b - a) * t + V((-1, 1, 1, -1)[i] * (d0 + (d1 - d0) * t) / 2, 0, (-1, -1, 1, 1)[i] * (w0 + (w1 - w0) * t) / 2); p = max(2, panels // 3) if m.far else panels
    for i in range(4):
        m.tube(C(0, i), C(1, i), r, col, 60, 4)
        for k in range(p):
            t0, t1 = k / p, (k + 1) / p; j = (i + 1) % 4; m.tube(C(t1, i), C(t1, j), r * .55, col, 60, 4)
            if x: m.tube(C(t0, i), C(t1, j), r * .42, col, 60, 3); m.tube(C(t0, j), C(t1, i), r * .42, col, 60, 3)


MB = Span("MANHATTAN", 40.7072, -73.9908, -450, 450)


@landmark("Manhattan Bridge", *MB.c, angle=MB.angle, seed=30)
def manhattan(m):
    m.guard = MB
    B, C, H = MB, "6C8598", 102.
    for s0 in (-224., 224.):
        y0 = 6.; ln, _ = B.lanes(s0); gap = [(a[1], b[0]) for a, b in zip(ln, ln[1:])]; legs = [ln[0][0] - 1.1, *(sum(g) / 2 for g in gap), ln[-1][1] + 1.1]; c = (legs[0] + legs[-1]) / 2; assert len(legs) == 4, ln
        W = [.75, *(min(.75, (b - a) / 2 - .12) for a, b in gap), .75]
        m.stonebox(sorted_rect(s0 - 11, s0 + 11, legs[0] - 5, legs[3] + 5), -4, y0, "A89C88")
        for v, h in zip(legs, W): m.prism(sorted_rect(s0 - 4.2, s0 + 4.2, v - h, v + h), y0, H - 6, C, 60, ring1=sorted_rect(s0 - 1.7, s0 + 1.7, v - h, v + h)); m.revolve([(1.0, H - 2), (1.9, H - .6), (1.9, H + .8), (.9, H + 2), (.1, H + 4.4)], 8, C, 60, s0, v)
        yd = B.deck(s0) + 11
        for v0, v1 in zip(legs, legs[1:]):
            for a, b in ((y0 + 2, yd - 24), (yd + 2, yd + 22), (yd + 22, H - 8)):
                if b - a > 4: m.tube((s0, a, v0), (s0, b, v1), .38, C, 60, 4); m.tube((s0, b, v0), (s0, a, v1), .38, C, 60, 4)
            n = 4 if m.far else 10; w = (v1 - v0) / 2; x = (v0 + v1) / 2   # arched portal over each roadway
            A = [(x + w * math.cos(math.pi * k / n), yd - 4 + 5 * math.sin(math.pi * k / n)) for k in range(n + 1)]
            for (p, q), (p1, q1) in zip(A, A[1:]):
                for e in (-1, 1): m.face([(s0 + e * 1.6, q, p), (s0 + e * 1.6, q1, p1), (s0 + e * 1.6, yd + 2.4, p1), (s0 + e * 1.6, yd + 2.4, p)], C, 60, V(e, 0, 0))
        m.box(s0, H - 7.5, c, 5, 3.4, legs[3] - legs[0] + 2.4, C, 60, bottom=True); m.box(s0, H - 4.1, c, 6, 2.1, legs[3] - legs[0] + 3.6, "7C94A6", 60, bottom=True); m.box(s0, y0 + 3, c, 4, 3, legs[3] - legs[0], C, 60, bottom=True)
    k = [1.1 - 16.5, 10.3 - 16.5, 22.5 - 16.5, 31.1 - 16.5]; offs = [(lambda s, v=v: centre(B, s) + v, -1 if v < 0 else 1) for v in k]
    cables(m, B, offs, (-224., 224.), H - 1, (-445., 445.), H - 1 - 46, "7F95A5", .28, 8.)
    for o, e in (offs[0], offs[3]): side_truss(m, B, o, e, -440, 440, 3.2, 8., C, 5.5, .2)


WB = Span("WILLIAMSBURG", 40.7136, -73.9718, -430, 430)


@landmark("Williamsburg Bridge", *WB.c, angle=WB.angle, seed=30)
def williamsburg(m):
    m.guard = WB
    B, C, H = WB, "8C8F8A", 102.; rel = (-19.3, -3.7, 2.7, 19.3)
    for s0 in (-244., 244.):
        c = centre(B, s0); m.stonebox(sorted_rect(s0 - 12, s0 + 12, c - 24, c + 24), -4, 7, "A79C89"); yd = B.deck(s0)
        for v in rel: lattice(m, (s0, 7, c + v), (s0, H, c + v * .97), 1.3, 13, 1.3, 3.2, C, 7, .36)
        for v0, v1 in zip(rel, rel[1:]):
            for a, b in ((9, yd - 9), (yd + 9, yd + 24), (yd + 24, yd + 39), (yd + 39, H - 3)):
                for e in (-1, 1) if not m.far else (0,): m.tube((s0 + e * 2.2, a, c + v0), (s0 + e * 2.2, b, c + v1), .3, C, 60, 4); m.tube((s0 + e * 2.2, b, c + v0), (s0 + e * 2.2, a, c + v1), .3, C, 60, 4)
        for y in (yd + 8, yd + 24, yd + 39, H - 2): m.box(s0, y, c, 4, 1.5, 40, C, 60, bottom=True)
        for v in rel: m.revolve([(1.3, H), (1.3, H + 1.5), (.2, H + 4)], 6, C, 60, s0, c + v)
    offs = [(lambda s, v=v: centre(B, s) + v, -1 if v < 0 else 1) for v in rel]
    cables(m, B, offs, (-244., 244.), H, (-425., 425.), H - 46, "9B9E99", .25, 11., side_hang=False)
    for o, e in (offs[0], offs[3]): side_truss(m, B, o, e, -425, 425, 7.5, 9.5, C, 3., .24)


QB = Span("QUEENSBORO", 40.7567, -73.9548, -600, 540)


@landmark("Queensboro Bridge", *QB.c, angle=QB.angle, seed=30)
def queensboro(m):
    m.guard = QB
    B, C = QB, "A39480"; tw = (-456., -96., 96., 396.); ends = (-599., 536.)
    def top(s):   # upper chord: peaks over the piers, sags between
        K = [(ends[0], 9), (tw[0], 46), ((tw[0] + tw[1]) / 2, 13), (tw[1], 46), (0, 25), (tw[2], 46), ((tw[2] + tw[3]) / 2, 13), (tw[3], 46), (ends[1], 9)]
        for (a, p), (b, q) in zip(K, K[1:]):
            if a <= s <= b: t = (s - a) / (b - a); g = t if q > p else 1 - t; return min(p, q) + abs(q - p) * g ** 1.75
        return 9
    for o, e in ((lambda s: B.left(s) - 1.2, -1), (lambda s: B.right(s) + 1.2, 1)):
        knots = [ends[0], *tw, ends[1]]; grid = []
        for a, b in zip(knots, knots[1:]): grid += list(np.linspace(a, b, max(2, round((b - a) / (36 if m.far else 15)) + 1)))[:-1]
        grid.append(ends[1]); P = lambda s, v: (s, B.deck(s, e) + v, o(s))
        for k, (a, b) in enumerate(zip(grid, grid[1:])):
            m.tube(P(a, top(a)), P(b, top(b)), .62, C, 50, 4); m.tube(P(a, -7), P(b, -7), .55, C, 50, 4); m.tube(P(a, -.9), P(b, -.9), .35, C, 50, 4)
            m.tube(P(a, -7), P(a, top(a)), .42, C, 50, 4); up = top(b) > top(a); m.tube(P(a, -7 if up else top(a)), P(b, top(b) if up else -7), .38, C, 50, 4)
            if not m.far and max(top(a), top(b)) > 22: m.tube(P(a, top(a) * .5), P(b, top(b) * .5), .22, C, 50, 3)
    for k, s in enumerate(grid[1:-1]):   # portal bracing over the roadway, clear of traffic
        l, r, y = B.left(s) - 1.2, B.right(s) + 1.2, B.deck(s)
        if k % (1 if not m.far else 3) == 0: m.tube((s, y + top(s), l), (s, y + top(s), r), .3, C, 50, 4)
        if not m.far and top(s) > 16: m.tube((s, y + top(s), l), (s, y + 12, r), .2, C, 50, 3); m.tube((s, y + top(s), r), (s, y + 12, l), .2, C, 50, 3); m.tube((s, y + 12, l), (s, y + 12, r), .28, C, 50, 4)
    for s in tw:
        l, r, y = B.left(s) - 1.2, B.right(s) + 1.2, B.deck(s)
        for v, e in ((l, -1), (r, 1)):
            base = B.deck(s, e); pier = min(base - 9, B.lanes(s)[1] - 2); m.stonebox(sorted_rect(s - 6, s + 6, v - 4.5, v + 4.5), -4, pier, "B3A68F", ring1=sorted_rect(s - 4.6, s + 4.6, v - 3.4, v + 3.4))
            for q in (-2.6, 2.6): m.tube((s + q, pier, v), (s + q * .6, base + 47, v), .7, C, 50, 4)
            m.revolve([(1.5, base + 47), (1.9, base + 49), (1.0, base + 51), (.9, base + 55), (.1, base + 63)], 6, C, 50, s, v)
        for h in (14, 30, 45): m.tube((s, y + h, l), (s, y + h, r), .55, C, 50, 4)


GW = Span("GEORGE WASHINGTON", 40.8517, -73.9527, -60, 740)
GW.L = np.minimum(GW.L, 0); GW_W = lambda s: centre(GW, max(s, 0.)) if s > 0 else centre(GW, 0.)


@landmark("George Washington Bridge", *GW.c, angle=GW.angle, seed=30)
def gwb(m):
    m.guard = GW
    B, C, H = GW, "A7ADAF", 184.; w = 23.5; deck = lambda s, e: B.deck(s, e) if s > -20 else max(B.deck(0), 60) + (65 - max(B.deck(0), 60)) * min(1, (-20 - s) / 200)
    class D:  # New Jersey has no road data: a level deck out to the Palisades
        pass
    D = D(); D.deck = lambda s, e=0: deck(s, e); D.left = lambda s: B.left(max(s, 0)); D.right = lambda s: B.right(max(s, 0))
    for s0 in (-533., 533.):
        c = GW_W(s0); base = 4.; m.stonebox(sorted_rect(s0 - 15, s0 + 15, c - w - 11, c + w + 11), -4, base, "A59B8A"); yd = D.deck(s0)
        for e in (-1, 1):   # each leg is a cage of bare steel
            lattice(m, (s0, base, c + e * (w + 2.6)), (s0, H - 4, c + e * (w + .2)), 9.5, 17, 7.5, 11, C, 11, .72)
            if not m.far: lattice(m, (s0, base, c + e * (w + 2.6)), (s0, H - 4, c + e * (w + .2)), 3.5, 17, 2.8, 11, C, 6, .4, False)
        n = 6 if m.far else 14; wi = w - 3.6
        for y0, y1, h in ((yd + 17, yd + 27, 13), (H - 31, H - 15, 18)):   # arched portals above the road and at the head
            A = [(c + wi * math.cos(math.pi * k / n), y0 - h + h * math.sin(math.pi * k / n) ** .9 + 2) for k in range(n + 1)]
            for q in (-5.5, 5.5):
                for (p, y), (p1, yy) in zip(A, A[1:]): m.tube((s0 + q, y, p), (s0 + q, yy, p1), .55, C, 60, 4); m.tube((s0 + q, yy, p1), (s0 + q, y1, p1), .32, C, 60, 3); m.tube((s0 + q, y, p), (s0 + q, y1, p1), .28, C, 60, 3)
                m.tube((s0 + q, y1, c - w), (s0 + q, y1, c + w), .7, C, 60, 4)
            if not m.far:
                for v in np.linspace(c - wi, c + wi, 9): m.tube((s0 - 5.5, y1, v), (s0 + 5.5, y1, v), .3, C, 60, 3)
        m.box(s0, H - 4, c, 13, 4, 2 * w + 11, C, 60, bottom=True)
        for v in np.linspace(c - wi, c + wi, 2 if m.far else 5): m.tube((s0, yd - 9, v), (s0, yd - 9, v + .1), .3, C)
        for a, b in (((base + 6), yd - 12),):
            for q in (-5, 5): m.tube((s0 + q, a, c - w), (s0 + q, b, c + w), .6, C, 60, 4); m.tube((s0 + q, b, c - w), (s0 + q, a, c + w), .6, C, 60, 4)
    offs = [(lambda s, v=v: GW_W(s) + v, -1 if v < 0 else 1) for v in (-w - 1.6, -w + 1.0, w - 1.0, w + 1.6)]
    cables(m, D, offs, (-533., 533.), H + 1, (-719., 731.), H + 1 - 71, "AEB3B4", .46, 18.)
    for o, e in (offs[0], offs[3]): side_truss(m, D, o, e, -715, 730, 1.4, 20., C, 8.5, .32)
    l, r = D.left(0) - 1, D.right(0) + 1   # deck and cliffs on the New Jersey side
    for a, b in zip(np.linspace(-760, -10, 16), np.linspace(-760, -10, 16)[1:]):
        ya, yb = D.deck(a), D.deck(b); m.face([(a, ya, l), (b, yb, l), (b, yb, r), (a, ya, r)], "4A4B4D", 25, V(0, 1, 0)); m.face([(a, ya - 1.4, l), (b, yb - 1.4, l), (b, yb - 1.4, r), (a, ya - 1.4, r)], "6D7172", 40, V(0, -1, 0))
        for v, e in ((l, -1), (r, 1)): m.face([(a, ya - 1.4, v), (b, yb - 1.4, v), (b, yb + 1, v), (a, ya + 1, v)], "9A9C9A", 40, V(0, 0, e)); m.face([(a, ya, v - e * .3), (b, yb, v - e * .3), (b, yb + 1, v - e * .3), (a, ya + 1, v - e * .3)], "9A9C9A", 40, V(0, 0, -e))
        m.face([(a, ya + .03, -.1 + (l + r) / 2), (b, yb + .03, -.1 + (l + r) / 2), (b, yb + .03, .1 + (l + r) / 2), (a, ya + .03, .1 + (l + r) / 2)], "D8B23A", 30, V(0, 1, 0))
    R = np.random.default_rng(4); K = 24 if m.far else 60; v = np.linspace(-900, 900, K); foot = -735 + R.normal(0, 7, K); head = foot - 22 + R.normal(0, 5, K); hh = 72 + 9 * np.sin(v / 170) + R.normal(0, 3, K); hh[np.abs(v) < 45] = 64.6
    for k in range(K - 1):   # the Palisades: columnar basalt, talus, woods on top
        g = lambda a, y0, y1, c0: m.face([(a[k], y0[k], v[k]), (a[k + 1], y0[k + 1], v[k + 1]), (y1[0][k + 1], y1[1][k + 1], v[k + 1]), (y1[0][k], y1[1][k], v[k])], c0, 20, V(1, .4, 0))
        sh = R.uniform(.85, 1.15); g(foot + 26, np.full(K, -2.), (foot, np.full(K, 26.)), tuple(int(q * sh) for q in (92, 98, 66))); g(foot, np.full(K, 26.), (head, hh), tuple(int(q * sh) for q in (124, 104, 88)))
        m.face([(head[k], hh[k], v[k]), (head[k + 1], hh[k + 1], v[k + 1]), (head[k + 1] - 260, hh[k + 1] - 4, v[k + 1]), (head[k] - 260, hh[k] - 4, v[k])], tuple(int(q * sh) for q in (70, 92, 46)), 10, V(0, 1, 0))


VZ = Span("VERRAZZANO", 40.6066, -74.0447, -1000, 1000)


@landmark("Verrazzano Bridge", *VZ.c, angle=VZ.angle, seed=30)
def verrazzano(m):
    m.guard = VZ
    B, C, H = VZ, "97A3A4", 211.; w = 15.6
    for s0 in (-649., 649.):
        c = centre(B, s0); m.stonebox(sorted_rect(s0 - 18, s0 + 18, c - 30, c + 30), -4, 7, "A79D8C"); yd = B.deck(s0)
        for e in (-1, 1):
            f = [(s0 - 7, c + e * w), (s0 + 7, c + e * w)]; a, b = sorted((c + e * (w + .6), c + e * (w + 9.2))); a1, b1 = sorted((c + e * (w + .6), c + e * (w + 7.0)))
            m.prism(sorted_rect(s0 - 7.5, s0 + 7.5, a, b), 7, H, C, 80, ring1=sorted_rect(s0 - 5, s0 + 5, a1, b1))
            if not m.far:
                for q in (-1, 1): m.prism(sorted_rect(s0 + q * 7.5 - .25, s0 + q * 7.5 + .25, (a + b) / 2 - 1.3, (a + b) / 2 + 1.3), 7, H - 3, "8A9697", 80, ring1=sorted_rect(s0 + q * 5 - .25, s0 + q * 5 + .25, (a1 + b1) / 2 - 1.1, (a1 + b1) / 2 + 1.1))
        n = 6 if m.far else 16
        for top, h, t in ((H - 2, 13, 12), (B.lanes(s0)[1] - 9, 9, 7)):   # round-headed portal at the top, one below the deck
            A = [(c + (w + .8) * math.cos(math.pi * k / n), top - t - h + h * math.sin(math.pi * k / n)) for k in range(n + 1)]
            for (p, y), (p1, y1) in zip(A, A[1:]):
                for e in (-1, 1): m.face([(s0 + e * 4.4, y, p), (s0 + e * 4.4, y1, p1), (s0 + e * 4.4, top, p1), (s0 + e * 4.4, top, p)], C, 80, V(e, 0, 0))
                m.face([(s0 - 4.4, y, p), (s0 + 4.4, y, p), (s0 + 4.4, y1, p1), (s0 - 4.4, y1, p1)], "7F8B8C", 60, V(0, -1, 0) + V(0, 0, c - p) * .05)
        m.box(s0, H - 2, c, 11.5, 3, 2 * w + 16, C, 80, bottom=True)
    offs = [(lambda s, v=v: centre(B, s) + v, -1 if v < 0 else 1) for v in (-w - 3.4, -w - .8, w + .8, w + 3.4)]
    cables(m, B, offs, (-649., 649.), H + 1, (-990., 990.), H + 1 - 74, "A5B0B1", .46, 18.)
    for o, e in (offs[1], offs[2]): side_truss(m, B, o, e, -985, 985, 1.5, 15., C, 7.5, .3)


def check_roadway(name, m, c, reach):
    """No bridge geometry may stand in a traffic lane: every lane is traced at bumper and lorry height."""
    v, i = ([q[0] for q in m.P[0]] + [q[0] for q in m.C[0]]), m.P[1] + [k + len(m.P[0]) for k in m.C[1]]
    T = np.array(v)[np.array(i).reshape(-1, 3)]; a, e1, e2 = T[:, 0], T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]; hits = set()
    for r in ROADS:
        if r[0] > 3 or r[5] is None: continue
        p = np.asarray(r[4], float) / 10 - c; h = np.asarray(r[5], float) / 10; w = r[1] / 10 - .6
        for k in range(len(p) - 1):
            d = p[k + 1] - p[k]; l = np.hypot(*d)
            if l < .5 or min(h[k], h[k + 1]) < 8 or np.hypot(*p[k]) > reach: continue
            n = V(-d[1], d[0]) / l
            for off in (-w, 0, w):
                for up in (1., 4.):
                    o = V(p[k][0] + n[0] * off, h[k] + up, p[k][1] + n[1] * off); D = V(d[0], h[k + 1] - h[k], d[1])   # Moeller-Trumbore against all triangles
                    q = np.cross(D, e2); det = (e1 * q).sum(1); ok = np.abs(det) > 1e-9; f = np.where(ok, 1 / np.where(ok, det, 1), 0); t0 = o - a; u = f * (t0 * q).sum(1); g = np.cross(t0, e1); x = f * (g @ D); t = f * (e2 * g).sum(1)
                    for j in np.nonzero(ok & (u >= 0) & (x >= 0) & (u + x <= 1) & (t >= 0) & (t <= 1))[0]: hits.add(tuple((o + D * t[j]).round()))
    if hits: print(f"  WARNING {name}: geometry in the roadway at {len(hits)} places, e.g. {sorted(hits)[:6]}")


# ============================================================================ file
def varint(n):
    b = bytearray()
    while n > 127: b.append(n & 127 | 128); n >>= 7
    b.append(n); return bytes(b)


def part(v, i, city):
    assert len(v) < 65536, f"{len(v)} vertices in one part"
    assert not i or max(i) < len(v)
    o = bytearray(varint(len(v)))
    for q in v:
        o += struct.pack("<3f", *q[0])
        if city: o += struct.pack("<2f4f", *q[1], *q[2])
        c, n = (q[3], q[4]) if city else (q[1], q[2]); l = math.sqrt(sum(k * k for k in n)) or 1
        o += struct.pack("4B3b", *(int(k) for k in c), *(int(round(max(-1, min(1, k / l)) * 127)) for k in n))
    o += varint(len(i) // 3)
    for k in i: o += varint(k)
    return bytes(o)


def main(only=None):
    out = bytearray(); count = 0
    for name, x, z, angle, collide, seed, fn in LANDMARKS:
        if only and not any(o.lower() in name.lower() for o in only): continue
        M = []
        for far in (False, True): m = Model(far, angle, seed); fn(m); M.append(m)
        P = np.array([v[0] for v in M[0].P[0] + M[0].C[0]]); radius = float(np.linalg.norm(P, axis=1).max()); assert np.isfinite(P).all(), name
        if "Bridge" in name: check_roadway(name, M[0], V(x, z), radius)
        out += struct.pack("B", len(name)) + name.encode("ascii") + struct.pack("<4f", x, 0, z, radius) + bytes([collide])
        for m in M: out += part(*m.P, False) + part(*m.C, True)
        count += 1; t = [len(q[1]) // 3 for m in M for q in (m.P, m.C)]
        print(f"{name:28s} near {t[0] + t[1]:6d} ({t[1]} city)  far {t[2] + t[3]:5d}  height {P[:, 1].max():.0f} radius {radius:.0f}")
    data = b"NYL2" + varint(count) + bytes(out); os.makedirs(os.path.dirname(OUT), exist_ok=True); open(OUT, "wb").write(data); print(count, "landmarks,", len(data) // 1024, "KB")


if __name__ == "__main__": main(sys.argv[1:])
