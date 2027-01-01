#!/usr/bin/env python3
"""Paints every facade, shopfront, roof and advert of the city texture array, and the ground textures.

Each layer is a 2x2 sheet of bay variants. A bay is painted as a height field in metres plus colour, so
ambient occlusion, overhang shadows and normals all come from the same relief.
Output: Unity/Assets/Resources/NYC/facades/facade_albedo.png (rgb colour, a = takes the building's wall colour),
facade_detail.png (rg normal, b glass, a night light, half size) and the ground/leaf/water textures.
Usage: make_facades.py [layer ...]   (only those layers, for previews; written to $NYC_ART_OUT if set)
"""
import os, sys
from functools import lru_cache
from multiprocessing import Pool
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import gaussian_filter, uniform_filter

S = 1024          # painted bay, 2x supersampled
CELL = S // 2     # stored bay
COLS, ROWS = 4, 7
OUT = os.environ.get("NYC_ART_OUT") or os.path.join(os.path.dirname(__file__), "../../Unity/Assets/Resources/NYC/facades")
FONTS = "/usr/share/fonts"


def rgb(h):
    return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)], np.float32)


def lin(c):
    return np.where(c <= .04045, c / 12.92, ((np.maximum(c, 0) + .055) / 1.055) ** 2.4)


def srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)


@lru_cache(None)
def noise(seed, *sizes):
    """Tileable noise, 0 mean, about +-1."""
    r = np.random.default_rng(seed)
    out = np.zeros((S, S), np.float32)
    for s in sizes:
        sx, sy = s if isinstance(s, tuple) else (s, s)
        n = gaussian_filter(r.standard_normal((S, S)).astype(np.float32), (sy, sx), mode="wrap")
        out += n / n.std()
    return out / (2.2 * len(sizes) ** .5)


@lru_cache(None)
def font(kind, size):
    import subprocess
    path = subprocess.run(["fc-match", "-f", "%{file}", kind], capture_output=True, text=True, check=True).stdout
    f = ImageFont.truetype(path, size)
    if kind.endswith(":bold"):
        try: f.set_variation_by_name("Bold")
        except OSError: pass  # a static font, already the right weight
    return f


class Bay:
    def __init__(self, w, h, seed=0):
        self.w, self.h_, self.r = w, h, np.random.default_rng(seed)
        self.seed = seed
        self.h = np.zeros((S, S), np.float32)
        self.a = np.full((S, S, 3), .735, np.float32)
        self.t = np.ones((S, S), np.float32)
        self.g = np.zeros((S, S), np.float32)
        self.e = np.zeros((S, S), np.float32)
        self.y, self.x = np.meshgrid((S - .5 - np.arange(S)) * h / S, (np.arange(S) + .5) * w / S, indexing="ij")

    # --- masks (metres, y up)
    def sl(self, x0, y0, x1, y1):
        px = lambda v, m: int(np.clip(round(v / m * S), 0, S))
        return slice(S - px(y1, self.h_), S - px(y0, self.h_)), slice(px(x0, self.w), px(x1, self.w))

    def draw(self, fn):
        im = Image.new("L", (S, S))
        fn(ImageDraw.Draw(im), lambda pts: [(x / self.w * S, S - y / self.h_ * S) for x, y in pts])
        return np.asarray(im, np.float32) / 255

    def poly(self, pts):
        return self.draw(lambda d, m: d.polygon(m(pts), fill=255)) > .5

    def lines(self, segs, width):
        """Bars with the same thickness in metres whatever the direction."""
        m = np.zeros((S, S), bool)
        for x0, y0, x1, y1 in segs:
            l = np.hypot(x1 - x0, y1 - y0); nx, ny = -(y1 - y0) / l * width / 2, (x1 - x0) / l * width / 2
            m |= self.poly([(x0 + nx, y0 + ny), (x1 + nx, y1 + ny), (x1 - nx, y1 - ny), (x0 - nx, y0 - ny)])
        return m

    # --- painting
    def put(self, m, h=None, col=None, tint=0., glass=0., glow=0., add=0.):
        if h is not None: self.h[m] = h if np.isscalar(h) else h[m]
        self.h[m] += add
        if col is not None:
            col = rgb(col) if isinstance(col, str) else np.asarray(col, np.float32)
            self.a[m] = col[m] if col.ndim == 3 else col
            self.t[m], self.g[m], self.e[m] = tint, glass, glow
        return m

    def box(self, x0, y0, x1, y1, h=None, col=None, **k):
        self.put(self.sl(x0, y0, x1, y1), h if h is None or np.isscalar(h) else None, col, **k)
        if h is not None and not np.isscalar(h):
            s = self.sl(x0, y0, x1, y1); self.h[s] = h[s]

    def moulding(self, x0, y0, x1, y1, profile, col=None, tint=0., base=0.):
        """Horizontal moulding: profile = heights bottom to top, softly interpolated."""
        s = self.sl(x0, y0, x1, y1)
        t = (self.y[s] - y0) / (y1 - y0)
        if col is not None: self.put(s, None, col, tint=tint)
        self.h[s] = base + np.interp(t, np.linspace(0, 1, len(profile)), profile)

    def vary(self, amount, seed, *sizes, m=...):
        self.a[m] *= (1 + amount * noise(seed, *sizes)[m])[..., None]

    def text(self, s, kind, x, y, height, col, width=None, glow=0., h=None, spacing=0):
        """Centred text, cap height in metres, squeezed to fit width."""
        f = font(kind, 200)
        im = Image.new("L", (int(f.getlength(s)) + 60 + spacing * len(s), 300)); d = ImageDraw.Draw(im)
        if spacing:
            cx = 20
            for ch in s: d.text((cx, 30), ch, 255, f); cx += f.getlength(ch) + spacing
        else: d.text((20, 30), s, 255, f)
        im = im.crop(im.getbbox())
        ph = height / self.h_ * S; pw = im.width / im.height * height / self.w * S
        if width: pw = min(pw, width / self.w * S)
        im = im.resize((max(1, int(pw)), max(1, int(ph))), Image.LANCZOS)
        full = Image.new("L", (S, S)); full.paste(im, (int(x / self.w * S - im.width / 2), int(S - y / self.h_ * S - im.height / 2)))
        m = np.asarray(full, np.float32) / 255
        self.a += m[..., None] * (rgb(col) - self.a)
        self.t *= 1 - m; self.g *= 1 - m; self.e += m * (glow - self.e)
        if h: self.h += m * h
        return m

    # --- finish: occlusion + normals from the relief, downsample in linear light
    def finish(self, wrap=True):
        mx, my = self.w / S, self.h_ / S; h = self.h; mode = ("nearest", "wrap") if wrap else "nearest"
        occ = np.zeros_like(h)
        for r, k in ((.025, .5), (.09, .45), (.3, .4)):
            size = (max(3, int(2 * r / my) | 1), max(3, int(2 * r / mx) | 1))
            b = uniform_filter(uniform_filter(h, size, mode=mode), size, mode=mode)
            occ += k * np.clip((b - h) / r, 0, 1)
        over = np.zeros_like(h)
        for d in (.02, .05, .09, .15, .24, .36, .55):
            n = int(d / my)
            if 0 < n < S:
                up = np.vstack([np.repeat(h[:1], n, 0), h[:-n]])
                over = np.maximum(over, np.clip((up - h) * 1.25 / d - .35, 0, 1) * (1 - d))
        over = gaussian_filter(over, (.012 / my, .012 / mx), mode="nearest")
        light = np.clip(1 - .75 * np.clip(occ, 0, 1), .2, 1) * (1 - .52 * over)
        hs = gaussian_filter(h, 1.0, mode=mode)
        nx = -np.clip(np.gradient(hs, axis=1) / mx, -1.6, 1.6); ny = np.clip(np.gradient(hs, axis=0) / my, -1.6, 1.6)
        half = lambda v, n=2: v.reshape(S // n, n, S // n, n, *v.shape[2:]).mean((1, 3))
        alb = srgb(half(lin(np.clip(self.a, 0, 1)) * light[..., None]))
        a = np.dstack([alb, half(self.t)])
        q = 1 / np.sqrt(1 + nx * nx + ny * ny)
        b = np.dstack([half(nx * q, 4) * .5 + .5, half(ny * q, 4) * .5 + .5, half(self.g, 4), half(np.clip(self.e, 0, 1), 4)])
        return (a * 255 + .5).astype(np.uint8), (np.clip(b, 0, 1) * 255 + .5).astype(np.uint8)


# ------------------------------------------------------------------ wall materials (neutral, tinted by the building)
def brick(c, seed=1, course=.0675, length=.21, contrast=.10, mortar=.80, glazed=False, header_every=6):
    rows = max(2, 2 * round(c.h_ / course / 2)); cols = max(2, round(c.w / length))
    v = c.y / c.h_ * rows; row = np.floor(v).astype(int); fv = v - row
    header = (row % header_every == header_every - 1) if header_every else np.zeros_like(row, bool)
    n = np.where(header, cols * 2, cols)
    u = c.x / c.w * n + np.where(row % 2 == 1, .5, 0) ; col = np.floor(u).astype(int) % n; fu = u - np.floor(u)
    r = np.random.default_rng(seed); tab = r.standard_normal((rows, cols * 2)).astype(np.float32)
    k = tab[row % rows, col]
    bw, bh = c.w / n, c.h_ / rows
    edge = np.minimum(np.minimum(fu, 1 - fu) * bw, np.minimum(fv, 1 - fv) * bh)
    face = np.clip((edge - .0042) / .003, 0, 1)
    tone = .735 * (1 + contrast * np.clip(k, -2, 2) * .8) * (1 - .12 * (np.abs(tab[row % rows, (col * 7 + 3) % n]) > 1.9))
    hue = (tab[(row * 3 + 1) % rows, col] * .013)[..., None] * np.array([1, .25, -.35], np.float32)
    c.a = (tone[..., None] * (1 + hue)) * face[..., None] + .735 * mortar * (1 - face[..., None]) * np.array([1.0, 1.0, .98], np.float32)
    c.h = -.006 * (1 - face)
    c.t = .55 + .45 * face
    c.vary(.035, 901, 2, 30)
    return c


def stone(c, bw, bh, seed=2, joint=.008, contrast=.03, bond=True):
    rows = max(1, round(c.h_ / bh)); cols = max(1, round(c.w / bw)); v = c.y / c.h_ * rows; row = np.floor(v).astype(int)
    u = c.x / c.w * cols + (row % 2) * .5 * bond; col = np.floor(u).astype(int) % cols
    k = np.random.default_rng(seed).standard_normal((rows, cols)).astype(np.float32)[row % rows, col]
    fu, fv = u - np.floor(u), v - np.floor(v)
    edge = np.minimum(np.minimum(fu, 1 - fu) * c.w / cols, np.minimum(fv, 1 - fv) * c.h_ / rows)
    f = np.clip((edge - joint / 2) / .006, 0, 1)
    c.a[:] = (.735 * (1 + contrast * k) * (.78 + .22 * f))[..., None]; c.h = -.008 * (1 - f)
    c.vary(.03, 902, 3, 40); c.vary(.025, 903, (4, 90))
    return c


def smooth(c, amount=.03):
    c.vary(amount, 904, 4, 50); c.vary(amount * .8, 903, (4, 90)); return c


def siding(c, step=.11):
    n = round(c.h_ / step); f = c.y / c.h_ * n % 1
    c.h = .016 * (1 - f); c.a *= (1 - .32 * np.clip((f - .9) / .1, 0, 1) - .03 * f)[..., None]
    c.vary(.015, 905, (80, 2)); return c


# ------------------------------------------------------------------ windows
STONE = "CFC6B4"


def room(c, x0, y0, x1, y1, depth, r, office=False, dark=1., curtains=.5, blinds=.4, tintcol=None):
    """What is seen through a pane: dark room, maybe curtains, a blind; and the same lit at night."""
    s = c.sl(x0, y0, x1, y1)
    if c.h[s].size == 0: return
    u = (c.x[s] - x0) / (x1 - x0); v = (c.y[s] - y0) / (y1 - y0)
    base = np.array([.115, .125, .135], np.float32) * (tintcol if tintcol is not None else 1)
    shade = (.75 + .5 * (1 - v) ** 2) * dark * (1 + .10 * noise(77, 60)[s])
    a = base * shade[..., None]
    if office:  # ceiling with light strips, desks and partitions low down
        glow = .42 + .30 * np.clip((v - .55) / .45, 0, 1)
        # ceiling panels receding towards the core: rows get thinner and closer with depth
        z = .30 / np.maximum(v - .52, .02); cx = (u - .5) * z * (x1 - x0) / 1.2
        strip = (v > .66) & (z % .5 < .16) & (np.abs(cx % 1 - .5) < .33)
        glow = np.where(strip, 1, glow) * np.where(v < .16 + .16 * (np.sin(u * 9 + r.random() * 9) > .2), .45, 1)
        a = a + (strip * .055)[..., None]
    else:
        lx, ly = .2 + .6 * r.random(), .62 + .25 * r.random()
        d = np.hypot((u - lx) * (x1 - x0), (v - ly) * (y1 - y0))
        glow = .30 + .50 * np.exp(-d * 1.6) + .5 * (d < .07)
        sil = .12 + .16 * r.random() + .12 * (np.abs(u - r.random()) < .18)
        glow = np.where(v < sil, glow * .35, glow)
        # picture or shelf on the back wall
        bx, by = .15 + .5 * r.random(), .45 + .15 * r.random()
        pic = (np.abs(u - bx) < .13) & (np.abs(v - by) < .08); a = np.where(pic[..., None], a * 1.5, a); glow = np.where(pic, glow * .7, glow)
    if r.random() < curtains:
        w0, w1 = .12 + .22 * r.random(), .12 + .22 * r.random(); fold = .5 + .5 * np.sin(u * (x1 - x0) * 75 + 2 * np.sin(v * 2.5))
        m = (u < w0 + .03 * v) | (u > 1 - w1 - .03 * v)
        cc = np.array([[.62, .60, .55], [.55, .50, .42], [.60, .62, .64], [.42, .30, .26]], np.float32)[r.integers(4)] * .78
        a = np.where(m[..., None], cc * (.72 + .28 * fold)[..., None], a); glow = np.where(m, .62 + .25 * fold, glow)
    if r.random() < blinds:
        drop = r.choice([.18, .3, .45, .6, 1.0], p=[.2, .25, .25, .2, .1]); m = v > 1 - drop
        slat = (v * (y1 - y0) / .045) % 1 if r.random() < .6 or office else np.full_like(v, .5)
        cc = np.array([[.66, .65, .61], [.60, .57, .50], [.52, .53, .54]], np.float32)[r.integers(3)] * .85
        a = np.where(m[..., None], cc * (.74 + .26 * np.clip(slat * 1.6, 0, 1))[..., None], a); glow = np.where(m, .55 + .2 * slat, glow)
    edge = np.clip(np.minimum(np.minimum(u * (x1 - x0), (1 - u) * (x1 - x0)) / .07, (1 - v) * (y1 - y0) / .22), 0, 1)
    c.a[s] = a * (.55 + .45 * edge)[..., None]; c.h[s] = depth; c.t[s] = 0; c.g[s] = 1; c.e[s] = glow * (.6 + .4 * edge)


def sash(c, x0, y0, x1, y1, r, frame="E9E6DC", depth=.13, cols=1, rows=1, meet=True, bar=.05, **k):
    """Double-hung window: reveal, frame, two sashes (upper one proud), optional muntins."""
    c.box(x0, y0, x1, y1, -depth, frame)
    b = bar; ym = (y0 + y1) / 2 if meet else y1
    room(c, x0 + b, y0 + b, x1 - b, y1 - b, -depth - .05, r, **k)
    bars = [(x0 + b, ym - .028, x1 - b, ym + .028)] if meet else []
    for i in range(1, cols):
        x = x0 + b + (x1 - x0 - 2 * b) * i / cols; bars.append((x - .013, y0, x + .013, y1))
    for lo, hi in (((y0, ym), (ym, y1)) if meet else ((y0, y1),)):
        for i in range(1, rows):
            y = lo + (hi - lo) * i / rows; bars.append((x0, y - .013, x1, y + .013))
    for q in bars: c.box(*q, -depth + .005, frame)
    if meet:  # lower sash sits behind the upper one
        c.h[c.sl(x0 + .02, y0 + .02, x0 + b, ym)] -= .02; c.h[c.sl(x1 - b, y0 + .02, x1 - .02, ym)] -= .02


def ac_unit(c, x, y, r, w=.62, h=.40):
    c.box(x - w / 2, y, x + w / 2, y + h, .24, "B9B6AB"); c.vary(.05, 906, 3, m=c.sl(x - w / 2, y, x + w / 2, y + h))
    s = c.sl(x - w / 2 + .04, y + .05, x + w / 2 - .04, y + h - .05)
    f = (c.y[s] / .028) % 1; c.a[s] *= (.62 + .38 * (f > .35))[..., None]; c.h[s] -= .012 * (f < .35)
    c.box(x - w / 2 - .25, y + .02, x - w / 2, y + h - .02, -.10, "D8D4C8"); c.box(x + w / 2, y + .02, x + w / 2 + .25, y + h - .02, -.10, "D8D4C8")


def streaks(c, x0, x1, y, length, seed, k=.16):
    s = c.sl(x0, max(0, y - length), x1, y); f = np.clip((c.y[s] - y + length) / length, 0, 1)
    n = np.clip(noise(seed, (5, 60))[s] * 1.3 + .3, 0, 1); c.a[s] *= (1 - k * f ** 1.5 * n)[..., None]


def lintel(c, x0, x1, y, h=.24, ext=.14, proj=.035, col=STONE, tint=.15):
    c.box(x0 - ext, y, x1 + ext, y + h, proj, col, tint=tint); s = c.sl(x0 - ext, y, x1 + ext, y + h); c.vary(.05, 907, 3, 30, m=s)


def sill(c, x0, x1, y, h=.11, ext=.09, proj=.085, col=STONE, tint=.15, seed=31):
    c.box(x0 - ext, y - h, x1 + ext, y, proj, col, tint=tint); c.vary(.05, 907, 3, 30, m=c.sl(x0 - ext, y - h, x1 + ext, y))
    streaks(c, x0 - ext, x1 + ext, y - h, .7, seed)


def fire_escape(c, side, r):
    """Iron balcony at floor level with railing, brackets and the ladder run to the next floor."""
    iron = ["2B2A29", "3A2622", "31332F"][0]; w, H = c.w, c.h_; d = .03
    y0 = .34; top = y0 + .92
    shade = c.sl(0, 0, w, y0); c.a[shade] *= .80
    lad = (.25, 1.05) if side else (w - 1.05, w - .25)
    # stair flight behind the railing
    xa, xb = (lad[0], w - .5) if side else (lad[1], .5)
    L = [(xa, y0, xb, H + .3), (xa + (.34 if side else -.34), y0, xb + (.34 if side else -.34), H + .3)]
    c.put(c.lines(L, .055), .18, iron)
    steps = []
    for i in range(1, 16):
        t = i / 16; x = xa + (xb - xa) * t; y = y0 + (H + .3 - y0) * t; steps.append((x, y, x + (.34 if side else -.34), y))
    c.put(c.lines(steps, .035), .2, iron)
    c.put(c.lines([(0, y0, w, y0), (0, y0 - .07, w, y0 - .07)], .06), .5, iron)
    slats = c.sl(0, y0 - .06, w, y0 + .02); c.a[slats] *= (.7 + .3 * ((c.x[slats] / .06) % 1 > .4))[..., None]
    bars = [(0, top, w, top), (0, y0 + .10, w, y0 + .10)] + [(x, y0, x, top) for x in np.arange(.06, w, .125)]
    c.put(c.lines(bars, .022), .5, iron); c.put(c.lines([(.02, y0, .02, top + .05), (w - .02, y0, w - .02, top + .05), (0, top, w, top)], .045), .5, iron)
    c.put(c.lines([(.25, 0, .25, y0), (w - .25, 0, w - .25, y0)], .05), .25, iron)


# ------------------------------------------------------------------ styles: fn(variant x, variant y) -> Bay
def s_brownstone(i, j):
    c = Bay(2.3, 3.4, 10 + i + 2 * j); r = c.r; stone(c, 1.15, .425, joint=.005, contrast=.025)
    x0, x1, y0, y1 = .62, 1.68, .72, 2.72
    c.box(x0 - .17, y0, x1 + .17, y1 + .14, .05, [.76] * 3, tint=1); c.h[c.sl(x0 - .10, y0, x1 + .10, y1 + .08)] = .025
    c.moulding(x0 - .27, y1 + .14, x1 + .27, y1 + .44, [.06, .08, .09, .16, .20, .19], [.79] * 3, tint=1)
    for x in (x0 - .2, x1 + .06): c.box(x, y1 - .12, x + .14, y1 + .16, .13, [.74] * 3, tint=1)
    c.moulding(x0 - .22, y0 - .15, x1 + .22, y0, [.10, .11, .13, .13], [.78] * 3, tint=1)
    for x in (x0 - .15, x1 + .02): c.box(x, y0 - .32, x + .13, y0 - .15, .08, [.72] * 3, tint=1)
    sash(c, x0, y0, x1, y1, r, ["23211F", "ECE8DC", "3B2A22", "1F2A24"][i + 2 * j], .17, curtains=.7, blinds=.5)
    streaks(c, x0 - .22, x1 + .22, y0 - .15, .6, 32 + i, .13); c.vary(.04, 908, 20, 80)
    if i and j: ac_unit(c, (x0 + x1) / 2, y0 + .03, r, .58)
    return c


def s_walkup(i, j):
    c = brick(Bay(2.4, 3.1, 20 + i + 2 * j)); r = c.r; x0, x1, y0, y1 = .70, 1.70, .70, 2.42
    lintel(c, x0, x1, y1, .27, .13); c.box(x0 - .13, y1 + .27, x1 + .13, y1 + .33, .07, STONE, tint=.15)
    if i == 0: c.put(c.poly([(1.08, y1), (1.32, y1), (1.38, y1 + .36), (1.02, y1 + .36)]), .07, "D6CDBB", tint=.1)
    sill(c, x0, x1, y0)
    sash(c, x0, y0, x1, y1, r, ["E4E1D6", "4A4B49", "E4E1D6", "6A6C6A"][i + 2 * j], .12, curtains=.5, blinds=.5)
    if i and not j: ac_unit(c, 1.2, y0 + .03, r)
    if j: fire_escape(c, i, r)
    return c


def s_prewar(i, j):
    c = brick(Bay(2.9, 3.1, 30 + i + 2 * j), 3, contrast=.08); r = c.r; fr = ["E8E4D8", "34403A", "E8E4D8", "5A3B2C"][i + 2 * j]
    wins = [(.80, 2.10)] if j == 0 else [(.42, 1.37), (1.53, 2.48)]
    y0, y1 = .78, 2.45
    for a, b in wins:
        # soldier course lintel in brick
        s = c.sl(a - .1, y1, b + .1, y1 + .215); f = (c.x[s] / .0675) % 1; c.a[s] = (.70 * (.84 + .16 * (f > .12)))[..., None] * (1 + .06 * noise(5, 6)[s])[..., None]; c.h[s] = .006; c.t[s] = 1
        if j == 0: sash(c, a, y0, (a + b) / 2 - .02, y1, r, fr, .13, 2 if i else 1, 2 if i else 1, curtains=.5, blinds=.45); sash(c, (a + b) / 2 + .02, y0, b, y1, r, fr, .13, 2 if i else 1, 2 if i else 1, curtains=.5, blinds=.45)
        else: sash(c, a, y0, b, y1, r, fr, .13, 3 if i else 1, 2 if i else 1, curtains=.5, blinds=.45)
    sill(c, wins[0][0], wins[-1][1], y0, .13)
    if i != j: ac_unit(c, wins[-1][0] + .5 if j else 1.12, y0 + .03, r, .56)
    return c


def s_postwar(i, j):
    c = brick(Bay(4.4, 2.8, 40 + i + 2 * j), 4, contrast=.045, mortar=.86, header_every=0); r = c.r; al = "AEB1B0"
    y0, y1 = .78, 2.36
    if j == 0:
        x0, x1 = .85, 3.55
        for a, b in ((x0, x0 + .72), (x0 + .72, x1 - .72), (x1 - .72, x1)): sash(c, a, y0, b, y1, r, al, .10, meet=(b - a) < 1, bar=.045, curtains=.6, blinds=.5)
        sill(c, x0, x1, y0, .07, .04, .05, "BDB9AE")
        gx = 2.2 if i else 1.4  # through-wall air conditioner sleeve
        c.box(gx - .36, .24, gx + .36, .66, .02, "9A9A95"); s = c.sl(gx - .33, .27, gx + .33, .63); f = (c.y[s] / .03) % 1; c.a[s] *= (.5 + .5 * (f > .4))[..., None]; c.h[s] = -.02 * (f < .4)
        streaks(c, gx - .36, gx + .36, .24, .24, 41, .25)
    else:  # recessed balcony
        x0, x1 = .35, 4.05
        c.box(x0, .12, x1, 2.62, -1.1, [.55] * 3, tint=.8); c.box(x0, 2.35, x1, 2.62, -.6, [.62] * 3, tint=.6)
        s = c.sl(x0, .12, x1, 2.62); c.a[s] *= (.62 + .38 * np.clip(1 - (c.y[s] - .2) / 2.3, 0, 1))[..., None]
        for a, b in ((.75, 2.35), (2.35, 3.05)): sash(c, a, .15, b, 2.3, r, al, 1.12, meet=False, bar=.05, curtains=.6, blinds=.3)
        c.box(.2, 0, 4.2, .16, .12, "B5B1A6", tint=.3)
        if i:  # solid panel rail or pickets
            c.box(.25, .16, 4.15, 1.1, .10, "8F979A"); s = c.sl(.25, .16, 4.15, 1.1); f = (c.x[s] / .65) % 1; c.a[s] *= (.85 + .15 * (f > .03))[..., None]; c.box(.22, 1.08, 4.18, 1.15, .12, "C9CBC9")
        else: c.put(c.lines([(.25, 1.1, 4.15, 1.1), (.25, .25, 4.15, .25)] + [(x, .16, x, 1.1) for x in np.arange(.28, 4.2, .13)], .028), .10, "4B4D4D")
    return c


def curtain(c, r, mull, span, y_sp, n, frame_h, proj, glass_tint, ribs=0, blinds=.35):
    """Glass curtain wall: n panes, spandrel from 0 to y_sp, mullions proud of the glass."""
    w = c.w / n
    for k in range(n):
        x = k * w
        room(c, x, y_sp, x + w, c.h_, -.06, np.random.default_rng(c.seed * 9 + k), office=True, dark=1.0, curtains=0, blinds=blinds, tintcol=glass_tint)
        c.box(x, 0, x + w, y_sp, -.05, span, glass=.72); c.vary(.05, 909 + k, 60, m=c.sl(x, 0, x + w, y_sp))
    c.box(0, y_sp - frame_h / 2, c.w, y_sp + frame_h / 2, proj * .6, mull, tint=.6); c.box(0, 0, c.w, frame_h * .5, proj * .6, mull, tint=.6); c.box(0, c.h_ - frame_h * .5, c.w, c.h_, proj * .6, mull, tint=.6)
    for k in range(n + 1): c.box(k * w - .03, 0, k * w + .03, c.h_, proj, mull, tint=.6)


def s_blueglass(i, j):
    c = Bay(3.0, 3.9, 50 + i + 2 * j)
    curtain(c, c.r, [.66] * 3, "33454F", 1.05, 2, .07, .06, np.array([.55, .85, 1.05], np.float32), blinds=.3); return c


def s_grid(i, j):
    c = stone(Bay(3.0, 3.75, 60 + i + 2 * j), 1.5, 1.25, joint=.006); r = c.r
    c.box(.36, 0, 2.64, c.h_, -.16, "6B6F70", tint=.1)
    s = c.sl(.36, 0, 2.64, 1.12); f = (c.x[s] / .19) % 1; c.h[s] = -.16 + .035 * (np.abs(f - .5) < .22); c.a[s] = rgb("7B7F80") * (.9 + .1 * (np.abs(f - .5) < .22))[..., None]
    for k in range(2): sash(c, .36 + 1.14 * k, 1.12, 1.5 + 1.14 * k, 3.45, r, "8E9292", .19, meet=False, bar=.045, office=True, curtains=0, blinds=.6)
    c.box(.36, 3.45, 2.64, 3.75, -.13, "74787A", tint=.1); c.box(.30, 1.06, 2.70, 1.13, -.08, "9A9E9E")
    c.box(1.46, 0, 1.54, c.h_, -.09, "9A9E9E")
    return c


def s_castiron(i, j):
    c = smooth(Bay(2.7, 4.2, 70 + i + 2 * j), .025); r = c.r; fr = ["2E3230", "E6E0CF", "2E3230", "4A2F26"][i + 2 * j]
    x0, x1 = .36, 2.34; top = 3.38
    c.box(x0, .42, x1, top, -.3, [.60] * 3, tint=1)
    arch = j == 1
    for k in range(2):
        a = x0 + .99 * k; sash(c, a + .02, .5, a + .97, top, r, fr, .30, bar=.055, curtains=.25, blinds=.45, office=i == 0)
    if arch:  # spandrel over a flat segmental arch
        xs = np.linspace(x0, x1, 24); m = c.poly([(x0, top + .05)] + [(x, top - .42 + .42 * np.sqrt(max(0, 1 - ((x - 1.35) / 1.0) ** 2))) for x in xs] + [(x1, top + .05)])
        c.put(m, -.02, [.72] * 3, tint=1)
    c.moulding(x0 - .02, .30, x1 + .02, .50, [.02, .06, .10, .09], [.74] * 3, tint=1)
    for xc in (0., 2.7):  # fluted columns at the bay edge, half each side
        s = c.sl(xc - .2, .55, xc + .2, 3.1); d = (c.x[s] - xc) / .2; c.h[s] = .16 * np.sqrt(np.clip(1 - d * d, 0, 1)) + .012 * np.sin(d * 22); c.a[s] = .74; c.t[s] = 1
        for y, h, w, p in ((.42, .13, .25, .2), (3.08, .07, .23, .2), (3.15, .2, .26, .22), (3.33, .08, .30, .26)): c.box(xc - w, y, xc + w, y + h, p, [.76] * 3, tint=1)
        s = c.sl(xc - .24, 3.15, xc + .24, 3.33); c.h[s] += .03 * np.sin(c.x[s] * 70) * np.sin(c.y[s] * 50)
    c.moulding(0, 3.40, 2.7, 3.62, [.06, .07, .07, .10], [.75] * 3, tint=1)
    c.box(0, 3.62, 2.7, 3.86, .05, [.72] * 3, tint=1)
    for x in np.arange(.0675, 2.7, .135): c.box(x - .035, 3.72, x + .035, 3.86, .16, [.74] * 3, tint=1)
    c.moulding(0, 3.86, 2.7, 4.10, [.18, .22, .30, .36, .36], [.78] * 3, tint=1); c.box(0, 4.10, 2.7, 4.2, .04, [.72] * 3, tint=1); c.box(0, 0, 2.7, .30, .02, [.73] * 3, tint=1)
    streaks(c, 0, 2.7, 3.4, 1.2, 71, .12)
    return c


def s_warehouse(i, j):
    c = brick(Bay(4.2, 4.2, 80 + i + 2 * j), 5, contrast=.13, mortar=.72); r = c.r
    c.box(0, 0, .42, 4.2, None, None); c.h[c.sl(0, 0, .45, 4.2)] += .11; c.h[c.sl(3.75, 0, 4.2, 4.2)] += .11
    x0, x1, y0, y1 = .78, 3.42, .9, 3.3; rise = .26
    xs = np.linspace(x0, x1, 30); yy = lambda x: y1 + rise * (1 - ((x - 2.1) / 1.32) ** 2)
    ring = c.poly([(x0 - .02, y1 - .02)] + [(x, yy(x) + .24) for x in xs] + [(x1 + .02, y1 - .02)]); c.a[ring] *= .86 + .12 * ((c.x[ring] / .07) % 1 > .15)[..., None]; c.h[ring] = .02
    op = c.poly([(x0, y0)] + [(x, yy(x)) for x in xs] + [(x1, y0)])
    fr = ["3C4A44", "6E6A60", "3A3A3A", "7A7468"][i + 2 * j]; bx = Bay(c.w, c.h_, c.seed + 50)
    if i and j:  # bricked-up opening with a small window left
        brick(bx, 9, contrast=.1, mortar=.82); bx.a *= .88; bx.h -= .10
        sash(bx, 1.5, 1.5, 2.7, 2.9, r, "B9B6AB", .2, 2, 1, office=True, curtains=0, blinds=.3)
    else:
        room(bx, x0, y0, x1, y1 + rise, -.24, r, office=True, curtains=0, blinds=.25)
        n, q = 6, 7; L = [(x0 + (x1 - x0) * k / n, y0, x0 + (x1 - x0) * k / n, y1 + rise) for k in range(n + 1)] + [(x0, y0 + 2.66 * k / q, x1, y0 + 2.66 * k / q) for k in range(q + 1)]
        # a few panes painted over, replaced or cracked
        for _ in range(7):
            a, b = r.integers(n), r.integers(q); s = bx.sl(x0 + (x1 - x0) * a / n, y0 + 2.66 * b / q, x0 + (x1 - x0) * (a + 1) / n, y0 + 2.66 * (b + 1) / q)
            bx.a[s] = rgb(["5C6462", "7C7F78", "46504F"][r.integers(3)]); bx.g[s] = .5; bx.e[s] *= .5
        bx.put(bx.lines(L, .035), -.20, fr); bx.put(bx.lines([(x0 + .9, y0 + .76, x0 + 1.76, y0 + .76), (x0 + .9, y0 + 1.9, x0 + 1.76, y0 + 1.9), (x0 + .9, y0 + .76, x0 + .9, y0 + 1.9), (x0 + 1.76, y0 + .76, x0 + 1.76, y0 + 1.9)], .06), -.18, fr)
    for f in "haetg": getattr(c, f)[op] = getattr(bx, f)[op]
    sill(c, x0, x1, y0, .16, .06, .08, "A8A294", .3); return c


def s_rowhouse(i, j):
    c = brick(Bay(2.7, 3.0, 90 + i + 2 * j), 6, contrast=.09); r = c.r
    x0, x1, y0, y1 = (.55, 2.15, .80, 2.35) if j else (.80, 1.90, .80, 2.35)
    lintel(c, x0, x1, y1, .2, .08, .02, "D8D0C0"); sill(c, x0, x1, y0, .1, .06)
    if j: sash(c, x0, y0, 1.35, y1, r, "EDEBE3", .08, curtains=.7, blinds=.5); sash(c, 1.35, y0, x1, y1, r, "EDEBE3", .08, curtains=.7, blinds=.5)
    else: sash(c, x0, y0, x1, y1, r, "EDEBE3", .08, curtains=.7, blinds=.5)
    if i and not j:  # corrugated aluminium awning
        m = c.poly([(x0 - .12, y1 - .45), (x1 + .12, y1 - .45), (x1 + .05, y1 + .16), (x0 - .05, y1 + .16)]); st = ((c.x / .22) % 1 > .5)
        c.a[m] = np.where(st[m][:, None], rgb("E8E4D8"), rgb("4E6E5A")); c.t[m] = c.g[m] = c.e[m] = 0; c.h[m] = (.08 + .55 * np.clip((y1 + .16 - c.y) / .6, 0, 1))[m]
    if i and j: ac_unit(c, .96, y0 + .03, r, .56)
    return c


def s_house(i, j):
    c = siding(Bay(3.3, 2.8, 100 + i + 2 * j)); r = c.r; W = "F1EFE8"
    x0, x1, y0, y1 = (1.15, 2.15, .75, 2.2) if j == 0 else (.75, 2.55, .75, 2.2)
    c.box(x0 - .11, y0 - .1, x1 + .11, y1 + .13, .045, W); c.moulding(x0 - .15, y1 + .13, x1 + .15, y1 + .20, [.05, .08, .09], W); c.box(x0 - .14, y0 - .12, x1 + .14, y0 - .05, .09, W)
    if j: sash(c, x0, y0, 1.63, y1, r, W, .03, 2 if i else 1, 1, curtains=.8, blinds=.4); sash(c, 1.67, y0, x1, y1, r, W, .03, 2 if i else 1, 1, curtains=.8, blinds=.4)
    else:
        sash(c, x0, y0, x1, y1, r, W, .03, 2, 2, curtains=.8, blinds=.4)
        if i:
            for a in (x0 - .53, x1 + .13):
                c.box(a, y0 - .06, a + .40, y1 + .08, .05, "2F4038"); s = c.sl(a + .05, y0, a + .35, y1); f = (c.y[s] / .05) % 1; c.h[s] = .03 + .02 * f; c.a[s] *= (.7 + .5 * f)[..., None]
    return c


def s_garage(i, j):
    c = Bay(4.6, 4.0, 110 + i + 2 * j); r = c.r
    stone(c, .46, .2, joint=.01, contrast=.035) if j else brick(c, 7, contrast=.1, mortar=.76)
    if not (i and j):
        x0, x1, y0, y1 = 1.1, 3.5, 2.0, 3.1; lintel(c, x0, x1, y1, .18, .15, .01, "9A968C", .4); sill(c, x0, x1, y0, .1, .04, .05, "9A968C", .4)
        room(c, x0, y0, x1, y1, -.12, r, office=True, curtains=0, blinds=.2)
        if i: s = c.sl(x0, y0, x1, y1); f = np.minimum((c.x[s] / .2) % 1, (c.y[s] / .2) % 1) < .07; c.a[s] = np.where(f[..., None], rgb("8C928F"), rgb("6F7D7C") * (1 + .1 * noise(8, 14)[s])[..., None]); c.g[s] = .45; c.e[s] = .4  # glass block
        else: c.put(c.lines([(x, y0, x, y1) for x in np.linspace(x0, x1, 6)] + [(x0, y, x1, y) for y in np.linspace(y0, y1, 4)], .04), -.09, "4A524E")
    streaks(c, 0, 4.6, 4.0, 1.6, 111, .2); c.vary(.05, 910, 30, 100); return c


def s_limestone(i, j):
    c = stone(Bay(3.5, 4.3, 120 + i + 2 * j), 1.17, .537, contrast=.022, joint=.012); r = c.r; x0, x1, y0, y1 = 1.05, 2.45, .95, 3.35
    L = [.78, .775, .765]
    c.box(x0 - .22, y0 - .05, x1 + .22, y1 + .2, .07, L, tint=1); c.h[c.sl(x0 - .12, y0, x1 + .12, y1 + .1)] = .035
    c.moulding(x0 - .36, y1 + .28, x1 + .36, y1 + .52, [.08, .12, .20, .26, .26], L, tint=1)
    if j == 0: c.put(c.poly([(x0 - .36, y1 + .52), (1.75, y1 + .86), (x1 + .36, y1 + .52)]), .22, L, tint=1); c.put(c.poly([(x0 - .12, y1 + .56), (1.75, y1 + .77), (x1 + .12, y1 + .56)]), .10, [.70] * 3, tint=1)
    for x in (x0 - .34, x1 + .18): c.box(x, y1 - .1, x + .16, y1 + .28, .16, L, tint=1)
    c.moulding(x0 - .3, y0 - .22, x1 + .3, y0, [.10, .14, .17, .16], L, tint=1)
    if i:  # balusters under the sill
        c.box(x0, .2, x1, y0 - .22, -.02, [.55] * 3, tint=1)
        for x in np.arange(x0 + .09, x1, .175): s = c.sl(x - .06, .2, x + .06, y0 - .22); t = (c.y[s] - .2) / (y0 - .42); w = .03 + .03 * np.sin(t * np.pi) ** 2; m = np.abs(c.x[s] - x) < w; c.h[s] = np.where(m, .08, c.h[s]); c.a[s] = np.where(m[..., None], .76, c.a[s])
    sash(c, x0, y0, x1, y1, r, ["3A4A42", "4A3A2E"][i], .26, 2, 3, bar=.07, curtains=.35, blinds=.5, office=j == 1); return c


def s_housing(i, j):
    c = brick(Bay(3.6, 2.75, 130 + i + 2 * j), 8, contrast=.06, mortar=.78, header_every=0); r = c.r; al = "C7C9C6"
    wins = [(.6, 1.65), (1.95, 3.0)] if j else [(.95, 2.65)]; y0, y1 = .85, 2.25
    for a, b in wins: sash(c, a, y0, (a + b) / 2, y1, r, al, .09, bar=.04, curtains=.6, blinds=.5); sash(c, (a + b) / 2, y0, b, y1, r, al, .09, bar=.04, curtains=.6, blinds=.5); sill(c, a, b, y0, .09, .05, .05, "A9A598")
    if i != j: ac_unit(c, wins[-1][0] + .35, y0 + .03, r, .5)
    if i and j:  # window guards
        a, b = wins[0]; c.put(c.lines([(a, y0 + .08 + .11 * k, b, y0 + .08 + .11 * k) for k in range(5)] + [(a + .02, y0, a + .02, y0 + .6), (b - .02, y0, b - .02, y0 + .6)], .022), .02, "D5D6D2")
    return c


def s_bronze(i, j):
    c = Bay(2.9, 3.8, 140 + i + 2 * j)
    curtain(c, c.r, [.60] * 3, "2A211A", 1.0, 2, .08, .05, np.array([1.05, .78, .52], np.float32), blinds=.45)
    for k in range(3): x = 1.45 * k; c.box(x - .065, 0, x + .065, c.h_, .17, [.70] * 3, tint=.9); c.box(x - .02, 0, x + .02, c.h_, .10, [.5] * 3, tint=.9)
    return c


def s_strip(i, j):
    c = Bay(4.2, 3.8, 150 + i + 2 * j); r = c.r
    (smooth(c, .035) if j else brick(c, 11, contrast=.08, mortar=.8))
    x0, x1, y0, y1 = .6, 3.6, .75, 2.75; c.box(x0 - .1, y0 - .1, x1 + .1, y1 + .1, .03, "55585A")
    for k in range(3): sash(c, x0 + k, y0, x0 + k + 1, y1, r, "6A6E70", .07, meet=False, bar=.045, office=i == 0, curtains=.3, blinds=.5)
    if i:
        t = ["DANCE STUDIO", "TAX & NOTARY"][j]; c.box(x0 + .1, 2.0, x1 - .1, 2.6, .02, ["7A1F2B", "1F3B5A"][j], glow=.55); c.text(t, "Archivo Black", 2.1, 2.3, .27, "F4EFE0", 2.5, glow=1)
    c.moulding(0, 3.25, 4.2, 3.5, [.03, .06, .1, .1], [.76] * 3, tint=.8); streaks(c, 0, 4.2, 3.25, 1, 151, .15); return c


def s_concrete(i, j):
    c = Bay(3.6, 3.5, 160 + i + 2 * j); r = c.r; smooth(c, .045)
    f = (c.y / .175) % 1; c.h = -.004 * (f < .06); c.a *= (1 - .10 * (f < .06))[..., None]
    for x in (.2, 1.8, 3.4):
        for y in (.3, 3.2): c.put((c.x - x) ** 2 + (c.y - y) ** 2 < .02 ** 2, -.03, [.5] * 3, tint=1)
    x0, x1, y0, y1 = .28, 3.32, 1.05, 2.95; c.box(x0, y0, x1, y1, -.35, [.6] * 3, tint=1)
    for k in range(2): sash(c, x0 + 1.52 * k, y0 + .05, x0 + 1.52 * (k + 1), y1, r, "4C4F50", .36, meet=False, bar=.05, office=j == 0, curtains=.4, blinds=.5)
    m = c.poly([(x0, y0 - .12), (x1, y0 - .12), (x1, y0 + .05), (x0, y0 + .05)]); c.put(m, .03, [.74] * 3, tint=1); streaks(c, x0, x1, y0 - .1, .9, 161 + i, .28); return c


def s_deco(i, j):
    """Limestone piers running unbroken up the tower, dark spandrels: Empire State, 30 Rock, Chrysler."""
    c = stone(Bay(2.9, 3.75, 170 + i + 2 * j), 1.45, 1.25, joint=.005, contrast=.025); r = c.r
    for a in (.36, 1.57):
        b = a + .97
        c.box(a, 0, b, c.h_, -.14, "5E6265"); s = c.sl(a, 0, b, 1.15); d = np.abs(c.x[s] - (a + b) / 2)
        c.h[s] = -.14 + .03 * (((d / .12) % 1) < .5) * (np.abs(c.y[s] - .57) < .46); c.a[s] = rgb("6A6E70") * (.88 + .18 * (((d / .12) % 1) < .5))[..., None]
        sash(c, a + .03, 1.15, b - .03, 3.45, r, "7B7F80", .17, bar=.05, office=True, curtains=.1, blinds=.55)
    c.box(1.36, 0, 1.54, c.h_, .0, [.72] * 3, tint=1)
    c.box(.02, 0, .30, c.h_, .05, None); c.box(2.60, 0, 2.88, c.h_, .05, None); return c


def s_square(i, j):
    """432 Park: one 3 m square window per bay in a white concrete grid."""
    c = smooth(Bay(4.75, 4.75, 180 + i + 2 * j), .012); c.box(.72, .72, 4.03, 4.03, -.45, [.68] * 3, tint=1)
    sash(c, .78, .78, 3.97, 3.97, c.r, "5A5E60", .46, meet=False, bar=.05, curtains=.45, blinds=.35)
    c.box(2.0, .78, 2.05, 3.97, -.44, "5A5E60"); return c


# ------------------------------------------------------------------ street level
def display(c, x0, y0, x1, y1, r, kind, frame="2B2D2E", wall="C9A878"):
    """Shop window with a shallow lit interior: back wall, ceiling lamps, shelves or tables."""
    s = c.sl(x0, y0, x1, y1); u = c.x[s] - x0; v = c.y[s] - y0; w, h = x1 - x0, y1 - y0
    c.box(x0, y0, x1, y1, -.10, frame)
    # one-point perspective room: back wall, side walls, floor, ceiling with lamps
    W = rgb(wall); px, py = (u / w - .5) * 2, (v / h - .46) * 2; k = np.maximum(np.maximum(np.abs(px), np.abs(py)), .5); z = 1 / k - 1
    top, low, side = (py >= k - 1e-4), (-py >= k - 1e-4), (np.abs(px) >= k - 1e-4); back = k <= .5001
    lum = np.where(back, .36, np.where(top, .24, np.where(low, .30, .27))) * (1 - .25 * (1 - z))
    a = W * lum[..., None]; g = np.where(back, .72, np.where(low, .55, .45)) * (.7 + .3 * z)
    tile = (((px / k * 3) % 1 < .05) | ((z * 5) % 1 < .07)) & low; a[tile] *= .75
    lamp = top & (np.abs((px / k * 1.5) % 1 - .5) < .10) & (np.abs((z * 4) % 1 - .5) < .22); g[lamp] = 1; a[lamp] = .85
    a += (.10 * np.exp(-np.hypot(px, py - .55) * 2.5))[..., None]; g += .25 * np.exp(-np.hypot(px, py - .45) * 2)
    pal = [rgb(x) for x in ("B5483A", "D8B25A", "4F7A57", "EDE6D2", "3F6489", "C77F4B", "7B4F6E", "E3DFD3")]
    def item(ix, iy, iw, ih, col, br):
        m = (u > ix) & (u < ix + iw) & (v > iy) & (v < iy + ih); a[m] = col * br * .62; g[m] = .25 + .55 * col.mean()
    if kind == "shelf":
        for iy in np.arange(.05, h - .5, .34):
            m = (v > iy - .035) & (v < iy); a[m] = .28; g[m] = .5; ix = .05
            while ix < w - .1:
                iw = .03 + .03 * r.random(); item(ix, iy, iw, .17 + .09 * r.random(), pal[r.integers(8)], .5 + .5 * r.random()); ix += iw + .004
    elif kind == "goods":  # facings of the same product side by side
        for iy in np.arange(.05, h - .55, .38):
            m = (v > iy - .035) & (v < iy); a[m] = .42; g[m] = .6; ix = .04
            while ix < w - .1:
                iw, ih, col, br = .06 + .07 * r.random(), .14 + .14 * r.random(), pal[r.integers(8)], .7 + .4 * r.random()
                for _ in range(r.integers(3, 7)):
                    if ix > w - .1: break
                    item(ix, iy, iw, ih, col, br); item(ix + .01, iy + ih * .35, iw - .02, ih * .3, pal[3], .9); ix += iw + .012
    elif kind == "lobby":  # stone back wall, desk, lift doors
        for ix in (w * .30, w * .46, w * .62): item(ix, h * .25, w * .11, h * .30, rgb("B79A62"), .75)
        item(w * .28, h * .12, w * .44, h * .10, rgb("4A3A2C"), .9); item(w * .28, h * .215, w * .44, h * .012, rgb("EFE6D4"), 1.2)
    elif kind == "table":
        for ix in np.arange(.2, w - .5, .95):
            item(ix, .55, .62, .05, rgb("8A5A36"), .9); item(ix + .28, 0, .05, .55, rgb("333333"), .8); item(ix - .1, .0, .2, .85, rgb("4A3226"), .8); item(ix + .52, .0, .2, .85, rgb("4A3226"), .8)
        item(w * .1, h * .52, w * .3, h * .2, pal[r.integers(8)], .8); item(w * .55, h * .5, w * .35, h * .24, rgb("2D2A26"), 1)
    elif kind == "mannequin":
        for ix in np.arange(.35, w - .2, .62):
            top, leg, d = pal[r.integers(8)], pal[r.integers(8)] * .5, np.abs(u - ix)   # dressed figures: coat or dress, legs, arms, head
            cut = r.choice([.55, .78]); flare = .5 if cut < .6 else .1
            for m, col in (((v > .08) & (v < cut + .05) & (np.abs(d - .055) < .035), leg), ((v > .05) & (v < .10) & (np.abs(d - .06) < .05), leg * .4),
                           ((v > cut) & (v < 1.30) & (d < np.interp(v, [cut, .95, 1.22, 1.30], [.10 + .12 * flare, .085, .135, .05])), top), ((v > .72) & (v < 1.26) & (np.abs(d - .155 - .05 * (1.26 - v)) < .026), top * .8),
                           ((v >= 1.29) & (v < 1.36) & (d < .03), V_ := np.array([.75, .72, .68])), (np.hypot(d, (v - 1.44) * .8) < .062, V_)):
                a[m] = col * .62; g[m] = .25 + .55 * np.mean(col)
    elif kind == "machines":
        for ix in np.arange(.06, w - .5, .68):
            for iy in (.05, .95): item(ix, iy, .62, .84, rgb("E6E6E2"), .8); m = np.abs(np.hypot(u - ix - .31, v - iy - .4) - .19) < .03; a[m] = .5; m = np.hypot(u - ix - .31, v - iy - .4) < .16; a[m] = .12; g[m] = .25
    elif kind == "produce":
        for iy, ih in ((.05, .5), (.6, .32)):
            b = np.floor(u / .4).astype(int); col = np.array(pal)[(b * 5 + int(iy * 9)) % 8]; q = v / .075; n = 1.25 - .95 * np.clip(np.hypot((u / .085 + .5 * (np.floor(q) % 2)) % 1 - .5, q % 1 - .5) * 1.7, 0, 1) ** 2; m = (v > iy) & (v < iy + ih); a[m] = (col * n[..., None] * .55)[m]; g[m] = .55
    c.a[s] = np.clip(a, 0, 1); c.e[s] = np.clip(g, 0, 1); c.g[s] = .85; c.t[s] = 0; c.h[s] = -.16
    for x in np.linspace(x0, x1, max(2, round(w / 1.5) + 1)): c.box(max(x0, x - .035), y0, min(x1, x + .035), y1, -.06, frame)
    c.box(x0, y0, x1, y0 + .05, -.06, frame); c.box(x0, y1 - .06, x1, y1, -.06, frame)


def door(c, x0, x1, h, r, frame="2B2D2E", glassy=True, y0=.06, wood="5A3A28"):
    if glassy:
        display(c, x0, y0, x1, h, r, "none", frame); c.box(x0 + .07, y0, x0 + .15, h, -.05, frame); c.box(x1 - .15, y0, x1 - .07, h, -.05, frame); c.box(x0, y0, x1, y0 + .22, -.05, frame); c.box(x1 - .24, 1.0, x1 - .20, 1.4, .02, "C9C7C0")
    else:
        c.box(x0, y0, x1, h, -.14, wood); s = c.sl(x0, y0, x1, h); c.a[s] *= (1 + .07 * noise(12, (2, 50))[s])[..., None]
        for a, b in ((y0 + .15, .85), (1.0, h - .15)): c.box(x0 + .14, a, x1 - .14, b, -.17, None); c.box(x0 + .2, a + .06, x1 - .2, b - .06, -.13, None)
        m = (c.x - x1 + .12) ** 2 + (c.y - 1.05) ** 2 < .03 ** 2; c.put(m, -.08, "C8A552")


def awning(c, x0, x1, y0, y1, col, col2=None, name=None, kind="Bitter", out=.9):
    s = c.sl(x0, y0, x1, y1); t = (y1 - c.y[s]) / (y1 - y0)
    c.a[s] = rgb(col) * (1.05 - .25 * t)[..., None]
    if col2: st = ((c.x[s] - x0) / .28) % 2 > 1; c.a[s] = np.where(st[..., None], rgb(col2) * (1.05 - .25 * t)[..., None], c.a[s])
    c.a[s] *= (1 + .03 * noise(13, 5, 30)[s])[..., None]
    c.t[s] = c.g[s] = 0; c.e[s] = .12; c.h[s] = .05 + out * t
    val = c.sl(x0, y0, x1, y0 + .26); c.h[val] = out + .05; c.a[val] *= .92
    if name: c.text(name, kind, (x0 + x1) / 2, y0 + .13, .15, "F3EEDF", x1 - x0 - .3, glow=.25)


def gate(c, x0, y0, x1, y1, r, tag=False, col="8E9190"):
    f_ = (c.y / .085) % 1; s = c.sl(x0, y0, x1, y1); f = f_[s]; c.a[s] = rgb(col) * (.80 + .22 * np.sin(f * np.pi))[..., None] * (1 + .03 * noise(14, 60, 20)[s])[..., None]
    c.h[s] = -.05 + .018 * np.sin(f * np.pi); c.t[s] = c.g[s] = c.e[s] = 0; c.box(x0 - .06, y0, x0 + .03, y1, .02, "5E6160"); c.box(x1 - .03, y0, x1 + .06, y1, .02, "5E6160"); c.box(x0, y0, x1, y0 + .12, .0, "6E7170")
    if tag:  # a throw-up and a quick tag
        for word, x, y, size, rot, fill, edge in (("KOZE", .46, .46, 1.75, 5, "BFD3DA", "22243A"), ("nine6", .80, .17, .40, 14, None, "1C1C1E"), ("RVL", .17, .80, .42, -8, None, "8E1F2A")):
            f = font("Comic Relief" if fill is None else "Archivo Black", 300); im = Image.new("L", (1500, 520)); d = ImageDraw.Draw(im); d.text((90, 60), word, 255, f, stroke_width=26 if fill else 4)
            core = Image.new("L", im.size); ImageDraw.Draw(core).text((90, 60), word, 255, f)
            box = im.getbbox(); w = int(size * 2.1 / c.w * S * (1 if fill else 1.2)); hh = int(w * (box[3] - box[1]) / (box[2] - box[0]) * c.w / c.h_ * (1.15 if fill else 1))
            for lay, col in ((im, edge), (core, fill)):
                if col is None: continue
                q = lay.crop(box).resize((w, hh), Image.LANCZOS).rotate(rot, expand=True, resample=Image.BICUBIC); full = Image.new("L", (S, S)); full.paste(q, (int((x0 + (x1 - x0) * x) / c.w * S - q.width / 2), int(S - (y0 + (y1 - y0) * y) / c.h_ * S - q.height / 2)))
                m = (gaussian_filter(np.asarray(full, np.float32) / 255, 1.2) * .88)[..., None]; c.a = c.a * (1 - m) + rgb(col) * m * (.75 + .3 * np.sin(f_ * np.pi))[..., None]

def sign(c, x0, x1, y0, y1, bg, text, fg, kind="Archivo Black", size=.34, glow=.5, sub=None):
    c.box(x0, y0, x1, y1, .09, bg, glow=glow * .5 * (1 - .6 * rgb(bg).mean())); c.vary(.02, 15, 60, m=c.sl(x0, y0, x1, y1))
    for q in ((x0, y0, x1, y0 + .04), (x0, y1 - .04, x1, y1)): c.box(*q, .12, "4A4A48")
    c.text(text, kind, (x0 + x1) / 2, (y0 + y1) / 2 + (.09 if sub else 0), size, fg, x1 - x0 - .4, glow=1, h=.03)
    if sub: c.text(sub, "DM Sans:bold", (x0 + x1) / 2, y0 + .15, .11, fg, x1 - x0 - .6, glow=.8)


SHOPS = [  # name, sub, sign colour, text colour, font, interior, awning colours, frame
    ("Halloran's Deli", "SANDWICHES  ·  COFFEE  ·  BEER", "1F5B3A", "F6E7B8", "Bitter:bold", "goods", ("1F5B3A", "F0EAD8"), "3A3D3C"),
    ("LUNA PIZZA", "BY THE SLICE", "A8261F", "FFF3D6", "Archivo Black", "table", None, "B9BAB6"),
    ("Mercer Street Books", None, "20201E", "E0C68A", "Cardo", "shelf", ("23322B", None), "1E2A24"),
    ("BRIGHT LAUNDROMAT", "WASH & FOLD  ·  OPEN 7 DAYS", "2C69A8", "FFFFFF", "Archivo Black", "machines", None, "C9CBC9"),
    ("Tin Cup Coffee", None, "E8DFC8", "3A2A20", "Gelasio:bold", "table", ("7A3B2A", None), "2A2420"),
    ("KWAN'S NOODLE HOUSE", "HAND PULLED NOODLES", "B98A1E", "7B1712", "Anton", "table", None, "6E1D18"),
    ("LA ESQUINA GROCERY", "FRUITS  ·  FLORES  ·  ATM", "D9B21C", "A3201B", "Anton", "produce", ("D9B21C", "A3201B"), "8E908E"),
    ("NINTH AVENUE BARBERS", None, "262A33", "F2F0EA", "Archivo Black", "table", None, "B33A32"),
    ("Parkside Pharmacy", "PRESCRIPTIONS", "F1EFEA", "1D6A52", "DM Sans:bold", "goods", None, "A6A9A8"),
    ("ORLA", None, "17181A", "F4F1EA", "DM Sans", "mannequin", None, "17181A"),
    ("HARDWARE & PAINT", "KEYS MADE", "C4551D", "FFF6E0", "Archivo Black", None, None, "77797A"),
    ("Flor & Fern", None, "4C5E4A", "F3EEDD", "Cardo:bold", "produce", ("50654E", "EEE8D6"), "33402F"),
]


def shop(n):
    def fn(i, j):
        k = n * 4 + i + 2 * j; name, sub, bg, fg, f, inside, aw, fr = SHOPS[k]
        c = Bay(5.0, 4.2, 200 + k); r = c.r; stone(c, 1.25, .6, joint=.006)
        c.box(.22, 0, 4.78, 3.95, -.04, fr); dx = 3.5 if k % 2 else .55
        disp = [(.3, 3.4)] if k % 2 else [(1.6, 4.7)]
        if k % 3 == 2: dx = 2.05; disp = [(.3, 1.95), (3.05, 4.7)]
        if inside is None: gate(c, .32, .05, 4.68, 2.85, r, True)
        else:
            for a, b in disp: c.box(a, .05, b, .5, -.03, fr); c.box(a + .08, .12, b - .08, .44, -.05, None); display(c, a, .5, b, 2.85, r, inside, fr)
            door(c, dx, dx + .95, 2.35, r, fr); display(c, dx, 2.38, dx + .95, 2.85, r, "none", fr)
            if k in (1, 7): a = disp[0][0] + .8; c.text("OPEN", "Archivo Black", a, 2.25, .17, "FF6A4D", glow=1)
        sign(c, .22, 4.78, 3.0, 3.85, bg, name, fg, f, .36, sub=sub)
        if aw: awning(c, .25, 4.75, 2.45, 3.02, aw[0], aw[1], None)
        c.moulding(0, 3.95, 5.0, 4.2, [.06, .1, .16, .16], [.76] * 3, tint=1); c.box(0, 0, 5, .06, .03, "77746C"); return c
    return fn


def g_lobby(i, j):
    c = Bay(5.0, 4.6, 230 + i + 2 * j); r = c.r
    if j == 0:  # office tower lobby
        stone(c, 1.25, .92, joint=.005, contrast=.03); c.a *= .9
        display(c, .35, .08, 4.65, 3.75, r, "lobby", "9DA2A4" if i else "4A4038", "D9CDB8"); c.box(.3, 3.75, 4.7, 4.1, .12, "8B9092" if i else "4A4038")
        if i:  # revolving door
            door(c, 1.8, 3.2, 2.7, r, "B8BBBB"); c.box(1.7, 2.7, 3.3, 2.95, .25, "A9ADAD"); c.box(2.46, .08, 2.54, 2.7, .0, "B8BBBB")
        else: c.text("2 1 0", "DM Sans:bold", 2.5, 3.92, .17, "E9DFC8", glow=.8)
    else:  # apartment house: limestone base, canopy door or barred ground-floor windows
        stone(c, 1.25, .46, joint=.014, contrast=.03); c.t[:] *= .35; c.a *= rgb("F4ECDC")
        if i:
            c.box(1.55, .05, 3.45, 3.2, .06, STONE, tint=.1); door(c, 1.8, 2.5, 2.6, r, "6B4A2C"); door(c, 2.5, 3.2, 2.6, r, "6B4A2C"); display(c, 1.8, 2.65, 3.2, 3.05, r, "none", "6B4A2C")
            awning(c, 1.45, 3.55, 2.75, 3.3, "24402F", None, "THE ALDERWOOD", "Cardo:bold", 1.4)
            for x in (1.2, 3.8): c.box(x - .07, 2.0, x + .07, 2.45, .15, "D9C79A", glow=1); c.box(x - .1, 2.45, x + .1, 2.52, .17, "2A2A28")
        else:
            for a in (.7, 2.9): sash(c, a, 1.2, a + 1.4, 3.1, r, "2E3A33", .2, 2, 1, curtains=.6, blinds=.6); sill(c, a, a + 1.4, 1.2, .14); c.put(c.lines([(x, 1.25, x, 3.05) for x in np.arange(a + .12, a + 1.4, .16)] + [(a, 1.6, a + 1.4, 1.6), (a, 2.7, a + 1.4, 2.7)], .025), -.02, "1F2020")
        c.moulding(0, 4.2, 5, 4.6, [.04, .08, .18, .2, .2], STONE, tint=.1)
    for a, b in ((0, 5),) if j else ((0, .33), (4.67, 5)): c.box(a, 0, b, .55, .05, "6A6862" if j else "5E5C58")
    c.box(0, 0, 5, .06, .06, "45443F")
    if j and i: door(c, 1.8, 2.5, 2.6, r, "6B4A2C"); door(c, 2.5, 3.2, 2.6, r, "6B4A2C")
    return c


def g_house(i, j):
    c = Bay(5.0, 3.5, 240 + i + 2 * j); r = c.r
    if j == 0:  # brownstone / tenement entry: rusticated base, door with transom, one window
        stone(c, .84, .39, joint=.02, contrast=.03)
        dx = .6 if i else 3.1
        c.box(dx - .2, .0, dx + 1.4, 2.95, .07, [.77] * 3, tint=1); c.moulding(dx - .36, 2.95, dx + 1.56, 3.25, [.10, .14, .24, .30, .28], [.79] * 3, tint=1)
        for x in (dx - .3, dx + 1.28): c.box(x, 2.55, x + .22, 2.98, .2, [.75] * 3, tint=1)
        door(c, dx, dx + 1.2, 2.3, r, glassy=False, y0=.2, wood=["3A2418", "27322A"][i]); sash(c, dx, 2.34, dx + 1.2, 2.8, r, "2A211C", .14, meet=False, bar=.05, curtains=0, blinds=0)
        for k in range(3): c.box(dx - .2 - .05 * k, .2 - .066 * (k + 1), dx + 1.4 + .05 * k, .2 - .066 * k, .12 + .1 * k, [.70] * 3, tint=1)
        w = 2.5 if i else .7
        for k in range(2): a = w + 1.15 * k; sash(c, a, .8, a + .85, 2.6, r, "23211F", .16, curtains=.6, blinds=.6); sill(c, a, a + .85, .8, .14, tint=1, col=[.75] * 3); c.put(c.lines([(x, .8, x, 2.6) for x in np.arange(a + .1, a + .85, .15)] + [(a, 1.1, a + .85, 1.1), (a, 2.3, a + .85, 2.3)], .022), -.02, "1F2020")
    else:  # row house / small garage
        brick(c, 6, contrast=.09); c.box(0, 0, 5, .45, .03, "8E8A80", tint=.2)
        door(c, .5, 1.45, 2.25, r, glassy=False, y0=.18, wood=["F0EEE6", "6B2A26"][i]); c.box(.38, 0, .5, 2.35, .02, "ECE9DF"); c.box(1.45, 0, 1.57, 2.35, .02, "ECE9DF"); c.box(.38, 2.25, 1.57, 2.4, .03, "ECE9DF")
        awning(c, .3, 1.65, 2.35, 2.75, ["5B6E62", "7B3030"][i], "E6E1D2", out=.7)
        if i: gate(c, 2.3, .05, 4.7, 2.35, r, col="E3E0D6"); c.box(2.2, 2.35, 4.8, 2.5, .02, "D8D0C0")
        else: sash(c, 2.4, .9, 3.5, 2.4, r, "EDEBE3", .08, curtains=.8, blinds=.5); sash(c, 3.5, .9, 4.6, 2.4, r, "EDEBE3", .08, curtains=.8, blinds=.5); sill(c, 2.4, 4.6, .9)
    return c


def g_blank(i, j):
    """Windowless wall materials, 3 m: common brick, stucco/concrete, ashlar, siding."""
    c = Bay(3.0, 3.0, 250 + i + 2 * j); k = i + 2 * j
    [lambda: brick(c, 21, contrast=.13, mortar=.78), lambda: smooth(c, .05), lambda: stone(c, 1.0, .5, joint=.008), lambda: siding(c, .111)][k](); return c


def g_trim(_i, _j): raise NotImplementedError


def trim_layer():
    """Eight 4 m x 1 m roof-edge strips stacked in one layer (strip 0 at the bottom)."""
    A = np.zeros((1024, 1024, 4), np.uint8); B = np.zeros((512, 512, 4), np.uint8)
    for k in range(8):
        c = Bay(4.0, 1.0, 260 + k); N = [.77] * 3
        if k == 0:    # pressed-metal bracketed cornice
            c.box(0, 0, 4, .38, .03, N, tint=1); c.moulding(0, 0, 4, .08, [.04, .09, .07], N, tint=1)
            for x in np.arange(.25, 4, .5): c.box(x - .17, .13, x + .17, .34, .01, [.70] * 3, tint=1)
            c.moulding(0, .38, 4, .50, [.05, .10, .12], N, tint=1)
            for x in np.arange(0, 4.1, .5): s = c.sl(x - .07, .10, x + .07, .72); c.a[s] = .78; c.t[s] = 1; c.h[s] = .10 + .34 * np.clip((c.y[s] - .1) / .6, 0, 1) ** 1.6
            for x in np.arange(.0625, 4, .125): c.box(x - .03, .50, x + .03, .60, .17, N, tint=1)
            c.moulding(0, .72, 4, 1.0, [.42, .46, .55, .60, .58], [.80] * 3, tint=1)
        elif k == 1:  # stone cornice with dentils
            c.box(0, 0, 4, 1, .02, STONE, tint=.35); c.moulding(0, .1, 4, .24, [.04, .09, .09], STONE, tint=.35)
            for x in np.arange(.08, 4, .16): c.box(x - .05, .28, x + .05, .44, .14, STONE, tint=.35)
            c.moulding(0, .46, 4, .74, [.16, .22, .34, .42, .42], "D8CFBD", tint=.3); c.box(0, .74, 4, .92, .05, STONE, tint=.35); c.box(0, .92, 4, 1, .12, "BDB4A3", tint=.3)
        elif k == 2:  # corbelled brick parapet, terracotta coping
            brick(c, 31, contrast=.10)
            for q in range(3): c.h[c.sl(0, .2 + .07 * q, 4, .5)] += .025
            for x in np.arange(.1, 4, .2): c.h[c.sl(x - .05, .08, x + .05, .2)] += .05
            c.box(0, .88, 4, 1, .09, "A06A4E", tint=.2); s = c.sl(0, .88, 4, 1); c.a[s] *= (.85 + .15 * ((c.x[s] / .5) % 1 > .03))[..., None]; streaks(c, 0, 4, .88, .5, 262, .2)
        elif k == 3:  # plain parapet with metal coping
            brick(c, 32, contrast=.045, mortar=.86, header_every=0); c.box(0, .87, 4, 1, .06, "9DA1A0"); streaks(c, 0, 4, .87, .6, 263, .15)
        elif k == 4:  # louvred plant floor
            f = (c.y / .09) % 1; c.h = .05 * f; c.a[:] = .46; c.a *= (.45 + .55 * f)[..., None]; c.t[:] = .7
            for x in np.arange(0, 4.1, 1.0): c.box(x - .035, 0, x + .035, 1, .09, [.62] * 3, tint=.7)
            c.box(0, .9, 4, 1, .1, [.66] * 3, tint=.7)
        elif k == 5:  # limestone parapet with fluted band
            stone(c, 1.0, .5, joint=.007); s = c.sl(0, .25, 4, .6); c.h[s] = .03 * (np.abs((c.x[s] / .25) % 1 - .5) < .3); c.moulding(0, .6, 4, .7, [.03, .08, .08], N, tint=1); c.box(0, .88, 4, 1, .07, N, tint=1)
        elif k == 6:  # wooden fascia, soffit and gutter
            siding(c, .111); c.box(0, .45, 4, 1, .05, "EFEDE6"); s = c.sl(0, .45, 4, .6); c.a[s] *= .55; c.moulding(0, .72, 4, .9, [.14, .22, .24, .22], "DAD9D3"); c.box(0, .9, 4, 1, .12, "6B665E")
        else:         # concrete edge
            smooth(c, .04); c.box(0, .8, 4, 1, .05, [.76] * 3, tint=1); streaks(c, 0, 4, .8, .8, 267, .25)
        a, b = c.finish(); y = 1024 - 128 * (k + 1)
        wide = lambda im, w, h: np.asarray(Image.merge("RGBA", [Image.fromarray(im[..., q]).resize((w, h), Image.BOX if h < im.shape[0] else Image.BICUBIC) for q in range(4)]))
        A[y:y + 128] = wide(a, 1024, 128); B[y // 2:y // 2 + 64] = wide(b, 512, 64)
    return A, B


def g_roof(i, j):
    k = i + 2 * j; c = Bay(8.0, 8.0, 270 + k); r = c.r
    if k == 0:  # rolled tar with lapped seams, patches, ponding stains
        c.a[:] = .30; c.vary(.10, 281, 2, 3); c.vary(.13, 282, 60, 110); f = (c.x / 1.0) % 1; c.h = .012 * f; c.a *= (1 - .25 * (f < .02))[..., None]
        for _ in range(7): x, y, w, h = r.uniform(.3, 6.5), r.uniform(.3, 6.5), r.uniform(.4, 1.6), r.uniform(.3, 1.2); c.a[c.sl(x, y, x + w, y + h)] *= r.choice([.7, .8, 1.25]); c.h[c.sl(x, y, x + w, y + h)] += .01
        c.t[:] = .12
    elif k == 1:  # gravel ballast / silver coat
        c.a[:] = .56; c.vary(.16, 283, 1.5); c.vary(.10, 284, 3, 90); c.a *= np.array([1.02, 1, .95], np.float32); c.h = .02 * noise(283, 1.5); c.t[:] = .15
    elif k == 2:  # asphalt shingles
        rows, cols = 32, 24; v = c.y / 8 * rows; row = np.floor(v).astype(int); fv = v - row; u = c.x / 8 * cols + (row % 3) / 3; col = np.floor(u).astype(int) % cols; fu = u - np.floor(u)
        t = r.standard_normal((rows, cols)).astype(np.float32)[row % rows, col]; c.a[:] = (.40 * (1 + .09 * t) * (1 - .35 * (fu < .03)) * (1 - .4 * (fv < .06)))[..., None]; c.h = .012 * (1 - fv); c.vary(.09, 285, 1.5); c.vary(.05, 286, 80); c.a *= np.array([1.03, 1, .95], np.float32); c.t[:] = .25
    else:  # standing-seam metal / copper
        c.a[:] = .62; f = (c.x / .5) % 1; c.h = .05 * (np.abs(f - .5) < .03); c.vary(.05, 287, 70, (4, 120)); c.t[:] = .8
    return c


ADS = [  # made-up brands only
    ("NOCTURNE", "a new musical", "12061F", "FF4FA0", "Cardo:bold", "rings"), ("VOLT COLA", "WAKE UP THE CITY", "D8121C", "FFFFFF", "Archivo Black", "burst"),
    ("HELIO 9", "the phone that sees in the dark", "04101F", "7FE3FF", "DM Sans:bold", "waves"), ("AURELIA", "AUTUMN COLLECTION", "E9DCCB", "2A1A14", "Cardo", "arches"),
    ("SKYLARK AIR", "42 CITIES · ONE SKY", "1E7FD0", "FFFFFF", "Archivo Black", "clouds"), ("BIG APPLE BURGER CO.", "OPEN ALL NIGHT", "F2B705", "B01212", "Anton", "burst"),
    ("THE LAST FERRY", "ONLY IN THEATRES", "0B1B22", "F2C14E", "Anton", "waves"), ("PIXELDROME", "PLAY FOREVER", "2B0B5A", "4CFFB3", "Archivo Black", "grid"),
]


def ads(n):
    def fn(i, j):
        t, sub, bg, fg, f, art = ADS[n * 4 + i + 2 * j]; c = Bay(8.0, 8.0, 300 + n * 4 + i + 2 * j); r = c.r; B, F = rgb(bg), rgb(fg); u, v = c.x / 8, c.y / 8
        A2 = rgb(["FFB347", "FFD400", "3A6BFF", "B5543A", "BFE6FF", "FFFFFF", "1F7A8C", "FF3DBB"][n * 4 + i + 2 * j])
        if art == "rings": d = np.hypot(u - .5, v - .62); m = np.clip(np.sin(d * 60) * 2, 0, 1) * np.exp(-d * 3.5); c.a[:] = B + m[..., None] * (A2 - B) * .9 + np.exp(-d * 9)[..., None] * F * .8
        elif art == "burst": a = np.arctan2(v - .6, u - .5); m = np.clip(np.sin(a * 14) * 8, 0, 1); c.a[:] = B * (1 - .18 * m)[..., None] + A2 * np.exp(-np.hypot(u - .5, v - .6) * 5)[..., None] * .55
        elif art == "waves":
            c.a[:] = B * (1 + v)[..., None]
            for k in range(7): y = .25 + .08 * k + .05 * np.sin(u * 7 + k * 1.3); m = np.exp(-np.abs(v - y) * 55); c.a += m[..., None] * (A2 * (.35 + .1 * k))
        elif art == "arches":
            c.a[:] = B; yy = np.maximum(v - .46, 0); d = np.hypot((u - .5), yy); band = np.floor(d / .055).astype(int); pal = np.array([rgb(q) for q in ("2A1A14", "8E3F2C", "B5543A", "D08A54", "E6B887", "6E7A5A", "3F4D44", "E9DCCB")])
            m = (v > .33) & (d < .44); c.a[m] = pal[np.clip(band, 0, 7)][m]; c.a[m] *= (.88 + .12 * np.clip(d / .055 % 1 * 3, 0, 1))[m][..., None]
        elif art == "clouds": c.a[:] = B * (.75 + .6 * (1 - v))[..., None]; m = np.clip(noise(310, 60, 25) * 1.2 - .1, 0, 1) * (v < .6); c.a += m[..., None] * (1 - c.a) * .9; c.a[c.poly([(2, 5.2), (6.4, 6.4), (6.9, 6.2), (5, 4.9), (4.6, 3.9), (4.2, 3.8), (4.3, 4.75), (2.6, 4.8)])] = 1
        else: c.a[:] = B; m = np.minimum((u * 16) % 1, (v * 16) % 1) < .07; c.a[m] = A2 * .55; r2 = r.random((16, 16)) > .8; q = r2[(v * 16).astype(int), (u * 16).astype(int)]; c.a[q] = A2 * .8
        c.a = np.clip(c.a, 0, 1); dark = c.sl(0, .4, 8, 2.5); c.a[dark] = c.a[dark] * .35 + B * .65 if art != "arches" else c.a[dark]
        c.text(t, f, 4, 1.75, 1.0 if len(t) < 13 else .8, fg, 7.2); c.text(sub, "DM Sans:bold", 4, .8, .34, fg, 6.6)
        # LED pitch and module seams
        s = ((c.x / .5) % 1 < .02) | ((c.y / .5) % 1 < .02); c.a[s] *= .8; c.t[:] = 0; c.g[:] = 0; c.e[:] = 1; return c
    return fn


LAYERS = [s_brownstone, s_walkup, s_prewar, s_postwar, s_blueglass, s_grid, s_castiron, s_warehouse, s_rowhouse, s_house, s_garage, s_limestone, s_housing, s_bronze, s_strip, s_concrete,
          s_deco, s_square, shop(0), shop(1), shop(2), g_lobby, g_house, g_blank, g_trim, g_roof, ads(0), ads(1)]
assert len(LAYERS) == COLS * ROWS


def layer(n):
    if LAYERS[n] is g_trim: return trim_layer()
    A = np.zeros((2 * CELL, 2 * CELL, 4), np.uint8); B = np.zeros((CELL, CELL, 4), np.uint8)
    for j in range(2):
        for i in range(2):
            a, b = LAYERS[n](i, j).finish(); y = (1 - j) * CELL; x = i * CELL
            A[y:y + CELL, x:x + CELL] = a; B[y // 2:(y + CELL) // 2, x // 2:(x + CELL) // 2] = b
    return A, B


def ground():
    """Tileable ground, bark, grime, water and leaf textures."""
    def save(name, c, rough=None):
        a, b = c.finish(); a[..., 3] = 255 if rough is None else (np.clip(rough, 0, 1)[::2, ::2] * 255).astype(np.uint8)
        Image.fromarray(a).save(f"{OUT}/{name}.png", optimize=True)
        n = np.dstack([b[..., 0], b[..., 1], np.full(b.shape[:2], 255, np.uint8)]); Image.fromarray(n).save(f"{OUT}/{name}_n.png", optimize=True)
    # asphalt: 8 m, aggregate, patches, sealed cracks
    c = Bay(8, 8, 400); r = c.r; c.a[:] = .335; c.vary(.17, 401, .9); c.vary(.07, 402, 4); c.vary(.09, 403, 50, 120); c.h = .004 * noise(401, .9)
    for _ in range(6):
        p = [np.array([r.uniform(.3, 7.7), r.uniform(.3, 7.7)])]; d = r.uniform(0, 6.28)
        for _ in range(40):
            d += r.normal(0, .35); q = p[-1] + .07 * np.array([np.cos(d), np.sin(d)])
            if not (.1 < q[0] < 7.9 and .1 < q[1] < 7.9): break
            p.append(q)
        m = gaussian_filter(c.draw(lambda D, M: D.line(M(p), fill=255, width=3)), .8); c.a *= (1 - .38 * m)[..., None]; c.h -= .004 * m
    c.a *= np.array([.99, 1, 1.02], np.float32); save("asphalt", c, .12 + .10 * np.clip(noise(403, 50, 120) + .3, 0, 1))
    # pavement: 1.5 m scored concrete flags, 6 m
    c = Bay(6, 6, 410); r = c.r; u, v = c.x / 1.5, c.y / 1.5; t = r.standard_normal((4, 4)).astype(np.float32)[np.floor(v).astype(int), np.floor(u).astype(int)]; e = np.minimum(np.minimum(u % 1, 1 - u % 1), np.minimum(v % 1, 1 - v % 1)) * 1.5
    c.a[:] = (.60 * (1 + .045 * t))[..., None]; c.a *= np.array([1.01, 1, .965], np.float32); c.vary(.06, 411, 1.2); c.vary(.05, 412, 4, 60); j = np.clip((.012 - e) / .006, 0, 1); c.a *= (1 - .45 * j)[..., None]; c.h = -.01 * j + .002 * noise(411, 1.2)
    for _ in range(70): x, y, q = r.uniform(.05, 5.95), r.uniform(.05, 5.95), r.uniform(.012, .035); c.a[(c.x - x) ** 2 + ((c.y - y) * 1.2) ** 2 < q * q] *= .62  # old gum
    save("pavement", c, .16 + .05 * noise(412, 4, 60))
    # grass 4 m, garden (rougher, bare patches) is the same texture with another tint
    c = Bay(4, 4, 420); k = noise(421, (1, 4)) * .5 + noise(422, (1.5, 2.5)) * .35 + noise(423, 9) * .35; lo, hi = rgb("35451F"), rgb("7E9148"); q = np.clip(.5 + .42 * k, 0, 1)[..., None]; c.a[:] = lo + (hi - lo) * q
    dry = np.clip(noise(424, 70, 25) * .9 - .25, 0, 1)[..., None]; c.a = c.a * (1 - .55 * dry) + rgb("8A7E4E") * .55 * dry; c.h = .02 * k; save("grass", c, np.full((S, S), .06))
    # bark 1 m
    c = Bay(1, 1, 430); k = noise(431, (3, 28)) + .5 * noise(432, (2, 9)); c.a[:] = rgb("BDB3A6"); c.a *= (.85 + .30 * np.clip(k, -1, 1))[..., None]; c.h = .02 * np.clip(k, -1, 1); save("bark", c, np.full((S, S), .08))
    # grime: r = vertical streaks, g = blotches
    g = np.dstack([np.clip(.5 + .28 * noise(441, (3, 70), (9, 160)), 0, 1), np.clip(.5 + .28 * noise(442, 90, 30), 0, 1), np.full((S, S), .5)])
    Image.fromarray((g.reshape(256, 4, 256, 4, 3).mean((1, 3)) * 255).astype(np.uint8)).save(f"{OUT}/grime.png", optimize=True)
    # water: normal of two crossed swells
    h = .6 * noise(451, (26, 11)) + .4 * noise(452, (9, 14)) + .12 * noise(453, 4); gx = np.roll(h, -1, 1) - np.roll(h, 1, 1); gy = np.roll(h, 1, 0) - np.roll(h, -1, 0); s = 7
    n = np.dstack([-gx * s, -gy * s, np.ones_like(h)]); n /= np.linalg.norm(n, axis=-1, keepdims=True); n = n.reshape(512, 2, 512, 2, 3).mean((1, 3)); Image.fromarray(((n * .5 + .5) * 255).astype(np.uint8)).save(f"{OUT}/water_n.png", optimize=True)
    # leaf cards: 2x2 clusters of London plane leaves on twigs
    r = np.random.default_rng(460); im = Image.new("RGBA", (S, S), (70, 88, 40, 0)); d = ImageDraw.Draw(im)
    for cx in (256, 768):
        for cy in (256, 768):
            d.line([(cx, cy + 190), (cx + 10, cy)], fill=(70, 58, 42, 255), width=7)
            for k in range(150):
                t = k / 150; a = r.uniform(0, 6.28); q = (1 - t * .75) * 215 * r.uniform(.55, 1) ** .6; x, y = cx + q * np.cos(a), cy + q * np.sin(a) * .94
                z = r.uniform(17, 27); th = r.uniform(0, 6.28); b = r.uniform(.5, 1.0) * (.62 + .42 * t); col = tuple(int(v * b) for v in ((118, 142, 62), (98, 128, 54), (136, 150, 72))[r.integers(3)])
                P = [(x + z * m * np.cos(th + o), y + z * m * np.sin(th + o)) for o, m in ((0, 1.25), (.35, .55), (.8, 1.1), (1.25, .5), (1.9, .85), (2.7, .45), (3.14, .35), (3.6, .45), (4.4, .85), (5.03, .5), (5.48, 1.1), (5.93, .55))]
                d.polygon(P, fill=col + (255,)); d.line([(x, y), P[0]], fill=tuple(int(v * 1.25) for v in col) + (255,), width=2); d.line([(x - .3 * z * np.cos(th), y - .3 * z * np.sin(th)), (x - z * np.cos(th), y - z * np.sin(th))], fill=(96, 92, 50, 255), width=2)
    im.resize((CELL, CELL), Image.LANCZOS).save(f"{OUT}/leaves.png", optimize=True)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True); only = [int(a) for a in sys.argv[1:]]
    if only:
        with Pool(2) as p:
            for n, (a, b) in zip(only, p.imap(layer, only)): Image.fromarray(a).save(f"{OUT}/L{n:02d}_a.png"); Image.fromarray(b).save(f"{OUT}/L{n:02d}_b.png")
        sys.exit()
    A = np.zeros((ROWS * 1024, COLS * 1024, 4), np.uint8); B = np.zeros((ROWS * 512, COLS * 512, 4), np.uint8)
    with Pool(2) as p:
        for n, (a, b) in enumerate(p.imap(layer, range(len(LAYERS)))):
            y, x = n // COLS, n % COLS; A[y * 1024:(y + 1) * 1024, x * 1024:(x + 1) * 1024] = a; B[y * 512:(y + 1) * 512, x * 512:(x + 1) * 512] = b
    Image.fromarray(A).save(f"{OUT}/facade_albedo.png"); Image.fromarray(B).save(f"{OUT}/facade_detail.png"); ground()
    print({f: os.path.getsize(f"{OUT}/{f}") // 1024 for f in sorted(os.listdir(OUT)) if f.endswith(".png")}, "KB")
