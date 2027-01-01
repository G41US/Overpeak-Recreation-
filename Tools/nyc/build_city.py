"""Builds the New York data files described in Documentation/NEW_YORK.md.

  python3 fetch.py                                 once: downloads into the cache
  python3 build_city.py                            whole city -> Assets/Resources/NYC
  python3 build_city.py OUT_DIR tx0 tz0 tx1 tz1    a rectangle of tiles (inclusive)
"""
import gc, multiprocessing as mp, os, struct, sys, time, zlib
import numba as nb, numpy as np, pyarrow.parquet as pq, shapely
from PIL import Image, ImageDraw
import buildings, ground, roads
from fetch import CACHE

T = ground.T
REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "../.."))


@nb.njit(cache=True)
def varints(v):
    """Unsigned LEB128 of every value."""
    out = np.empty(len(v) * 5 + 1, np.uint8)
    n = 0
    for x in v:
        while x >= 128:
            out[n] = (x & 127) | 128
            x >>= 7
            n += 1
        out[n] = x
        n += 1
    return out[:n]


def zz(v):
    v = np.asarray(v, np.int64)
    return np.where(v < 0, -2 * v - 1, 2 * v)


def var(*v):
    return varints(np.asarray(v, np.int64)).tobytes()


def points(p):
    """Point list: first absolute, then deltas, zigzag."""
    return varints(zz(np.diff(p, axis=0, prepend=np.zeros((1, 2), np.int64)).ravel())).tobytes()


def deflate(b):
    c = zlib.compressobj(9, zlib.DEFLATED, -15, 9)
    return c.compress(b) + c.flush()


@nb.njit(cache=True)
def boxes(xy, off):
    """Smallest rectangle around each ring: centre x, z, width, depth, angle (0..pi)."""
    out = np.empty((len(off) - 1, 5))
    for r in range(len(off) - 1):
        a, b = off[r], off[r + 1]
        best = 1e30
        for i in range(a, b):
            j = i + 1 if i + 1 < b else a
            dx, dz = float(xy[j, 0] - xy[i, 0]), float(xy[j, 1] - xy[i, 1])
            l = np.hypot(dx, dz)
            if l < 2:
                continue
            dx, dz = dx / l, dz / l
            u0, u1, v0, v1 = 1e30, -1e30, 1e30, -1e30
            for k in range(a, b):
                u, v = xy[k, 0] * dx + xy[k, 1] * dz, xy[k, 1] * dx - xy[k, 0] * dz
                u0, u1, v0, v1 = min(u0, u), max(u1, u), min(v0, v), max(v1, v)
            if (u1 - u0) * (v1 - v0) < best:
                best = (u1 - u0) * (v1 - v0)
                cu, cv = (u0 + u1) / 2, (v0 + v1) / 2
                out[r] = cu * dx - cv * dz, cu * dz + cv * dx, u1 - u0, v1 - v0, np.arctan2(dz, dx) % np.pi
    return out


def prepare():
    """Buildings with centroids, tile lists and the residential flag that decides where gardens are."""
    B = buildings.load()
    B["poly"] = buildings.polys_from(B["xy"] / 10, B["off"])
    c = shapely.centroid(B["poly"])
    B["c"] = np.c_[shapely.get_x(c), shapely.get_y(c)]
    B["area"] = shapely.area(B["poly"])
    B["box"] = boxes(B["xy"], B["off"])
    s = B["style"]
    B["homely"] = (np.isin(s, [0, 8, 9, 10, 12]) | (s == 1) & (B["top"] < 170) | (s == 3) & (B["top"] < 250)).astype(float)
    B["tree"] = shapely.STRtree(B["poly"])
    B["tiles"] = by_tile(B["c"])
    return B


def by_tile(c):
    t = np.floor(c / T).astype(int)
    k = (t[:, 0] + 500) * 1000 + t[:, 1] + 500
    o = np.argsort(k, kind="stable")
    u, s = np.unique(k[o], return_index=True)
    return {(int(x) // 1000 - 500, int(x) % 1000 - 500): i for x, i in zip(u, np.split(o, s[1:]))}


def park_paths():
    """Foot paths inside parks from Overture, as class 4 roads."""
    parks = ground.read("openp", lambda t: t.sub_code == "498000", .5)
    parks = np.r_[parks, ground.read("openo", lambda t: t.sub_code == "250000", .5)]
    g = shapely.get_parts(shapely.from_wkb(pq.read_table(f"{CACHE}/ov_path.parquet")["g"].to_numpy(zero_copy_only=False)))
    g = g[shapely.get_type_id(g) == 1]
    hit = shapely.STRtree(parks).query(shapely.line_interpolate_point(g, .5, normalized=True), "within")[0]
    out = []
    for l in shapely.simplify(g[np.unique(hit)], .5):
        c = np.round(shapely.get_coordinates(l) * 10).astype(int)
        c = c[np.r_[True, np.any(np.diff(c, axis=0) != 0, axis=1)]]
        if len(c) > 1 and l.length > 4:
            out += [[4, 15, 0, "", c[i:i + 200], None, None] for i in range(0, len(c) - 1, 199)]
    return out


def load_roads():
    r, p = roads.load(), park_paths()
    lines = shapely.STRtree([shapely.LineString(x[4] / 10) for x in p])
    # the city's own centreline of a park path would lie on top of the better mapped one
    return [x for x in r if x[0] != 4 or x[2] & 2 or
            not len(lines.query(shapely.line_interpolate_point(shapely.LineString(x[4] / 10), .5, normalized=True), "dwithin", 5))] + p


def encode_buildings(B, ids, o):
    b = [var(len(ids))]
    for i in ids:
        r = B["xy"][B["off"][i]:B["off"][i + 1]] - o
        b.append(bytes((len(r), B["style"][i], B["flags"][i])) + var(B["top"][i], B["base"][i]) + bytes((B["floors"][i],)) + points(r))
    return b"".join(b)


def encode_roads(rs, o):
    b = [var(len(rs))]
    for cls, w, fl, name, p, h, _ in rs:
        b.append(bytes((cls, min(w, 255), fl)) + var(name) + bytes((len(p),)) + points(p - o) + (varints(h).tobytes() if fl & 2 else b""))
    return b"".join(b)


def encode_trees(t):
    q = np.round(t[:, :2] * 10).astype(np.int64)
    d = zz(np.diff(q, axis=0, prepend=np.zeros((1, 2), np.int64)))
    return var(len(t)) + b"".join(varints(a).tobytes() + bytes((h,)) for a, h in zip(d, np.clip(np.round(t[:, 2] * 5), 1, 255).astype(int)))


def encode_ground(ms):
    # kerb loops are always 0: the loader finds kerbs as the open edges of each mesh
    return var(len(ms)) + b"".join(bytes((k,)) + var(len(p)) + points(p) + var(len(t)) + varints(t.ravel()).tobytes() + b"\0" for k, p, t in ms)


def encode_skyline(B, ids, o):
    ids = ids[(B["top"][ids] >= 140) & (B["top"][ids] - B["base"][ids] > 25) & (B["area"][ids] > 12)]
    if not len(ids):
        return b""
    x = B["box"][ids]
    c = np.round(x[:, :2]).astype(np.int64) - o
    d = zz(np.diff(c, axis=0, prepend=np.zeros((1, 2), np.int64)))
    ang = np.round(x[:, 4] * 256 / np.pi).astype(int) % 256
    return var(len(ids)) + b"".join(
        var(*d[k], max(1, round(x[k, 2])), max(1, round(x[k, 3]))) + bytes((ang[k],)) + var(B["top"][i], B["base"][i]) + bytes((B["style"][i],))
        for k, i in enumerate(ids))


G = {}


def work(key):
    tx, tz = key
    o = np.array([tx * T * 10, tz * T * 10])
    ids = G["B"]["tiles"].get(key, np.zeros(0, int))
    try:
        meshes, trees = ground.tile(G["L"], tx, tz)
    except Exception as e:
        raise RuntimeError(f"tile {key}: {e}") from e
    rs = [G["roads"][i] for i in G["rtiles"].get(key, [])]
    if not (meshes or len(ids) or rs):
        return key, None
    parts = encode_buildings(G["B"], ids, o), encode_roads(rs, o), encode_trees(trees), encode_ground(meshes)
    raw, sky = b"".join(parts), encode_skyline(G["B"], ids, o)
    stat = (len(raw), len(ids), sum(G["B"]["off"][i + 1] - G["B"]["off"][i] for i in ids), len(trees), len(rs), sum(len(m[1]) for m in meshes), *map(len, parts))
    return key, (deflate(raw), len(raw), deflate(sky) if sky else b"", stat)


def write_land(out, land, parks):
    """Whole-city low-detail ground."""
    b = [var(2)]
    for kind, g in ((0, land), (2, parks)):
        g = [q for q in ground.polygons(g) if q.area > 2000]
        p, t = ground.mesh(shapely.set_precision(np.array(g, object), 1.))
        b.append(bytes((kind,)) + var(len(p)) + points(np.round(p / 10).astype(np.int64)) + var(len(t)) + varints(t.ravel()).tobytes())
    open(f"{out}/land.bytes", "wb").write(b"".join(b))


def write_map(out, L, land, rs, B):
    x0, z0, x1, z1 = land.bounds
    s = max(x1 - x0, z1 - z0) + 1600
    mx, mz = (x0 + x1 - s) / 2, (z0 + z1 - s) / 2
    n = 2048 * 3
    k = n / s
    im = Image.new("RGB", (n, n), (9, 22, 42))
    d = ImageDraw.Draw(im)
    f = lambda c: [tuple(v) for v in np.c_[(c[:, 0] - mx) * k, (mz + s - c[:, 1]) * k]]

    def fill(polys, col, hole=None):
        for p in polys:
            d.polygon(f(shapely.get_coordinates(p.exterior)), fill=col)
            for h in p.interiors if hole else ():
                d.polygon(f(shapely.get_coordinates(h)), fill=hole)
    coast = ground.polygons(land)
    for p in coast:  # a soft glow along the shore
        d.line(f(shapely.get_coordinates(p.exterior)), fill=(20, 48, 82), width=16, joint="curve")
    fill(coast, (33, 51, 79), (9, 22, 42))
    tall = B["top"] > 350
    for i in np.nonzero((B["area"] > 250) & (B["base"] == 0))[0]:
        d.polygon(f(B["xy"][B["off"][i]:B["off"][i + 1]] / 10), fill=(62, 84, 120) if tall[i] else (43, 63, 95))
    fill(L["park"].g[shapely.area(L["park"].g) > 1500], (30, 82, 74))
    fill(L["lake"].g[shapely.area(L["lake"].g) > 3000], (9, 22, 42))
    for cls, col, w in ((0, (54, 75, 108), 2), (1, (88, 112, 150), 5), (3, (120, 138, 170), 4), (2, (214, 172, 96), 8)):
        for r in rs:
            if r[0] == cls:
                d.line(f(r[4] / 10), fill=col, width=w, joint="curve")
    im.resize((2048, 2048), Image.LANCZOS).save(f"{out}/map.png", optimize=True)
    open(f"{out}/map.txt", "w").write(f"{mx:.1f} {mz:.1f} {mx + s:.1f} {mz + s:.1f}\n")


CREDIT = """New York City data, adapted for this game (simplified, reprojected to a flat plane, heights and setbacks partly estimated).

NYC Open Data (https://opendata.cityofnewyork.us), public domain / NYC Open Data terms of use:
  Building Footprints (5zhs-2jue), Centerline (inkn-q76z), Borough Boundaries (gthc-hcne), PLUTO (64uk-42ks, Department of City Planning),
  2015 Street Tree Census (uvpi-gqnh, NYC Parks) and the NYC Planimetric Database: Roadbed (i36f-5ih7), Median (ees7-4ufv),
  Hydrography (pjs3-c3z5), Hydrography Structures (6hbv-tek4), Open Space Parks (y6ja-fw4f) and Other (b7j8-z8a7).

Overture Maps Foundation, release 2026-12-16.0 (https://overturemaps.org): building parts, buildings, land, land use and foot paths.
  These themes contain data (c) OpenStreetMap contributors, available under the Open Database License (ODbL) 1.0,
  https://www.openstreetmap.org/copyright and https://opendatacommons.org/licenses/odbl/1-0/
  The parts of city.bytes derived from it (tower parts, some heights, park paths, woods, lawns, single trees) remain under the ODbL.
"""


def main(out=f"{REPO}/Assets/Resources/NYC", *rect):
    t0 = time.time()
    os.makedirs(out, exist_ok=True)
    B, rs = prepare(), load_roads()
    names = [""] + sorted({r[3] for r in rs} - {""})
    index = {n: i for i, n in enumerate(names)}
    mid = np.array([shapely.get_coordinates(shapely.line_interpolate_point(shapely.LineString(r[4] / 10), .5, normalized=True))[0] for r in rs])
    G.update(B=B, L=ground.layers(rs, B), roads=[[*r[:3], index[r[3]], *r[4:]] for r in rs], rtiles=by_tile(mid))
    print(f"loaded {time.time() - t0:.0f} s", flush=True)
    land = shapely.union_all(G["L"]["land"].g)
    if rect:
        a, b, c, d = map(int, rect)
        todo = [(x, z) for x in range(a, c + 1) for z in range(b, d + 1)]
    else:
        x0, z0, x1, z1 = np.floor(np.array(land.bounds) / T).astype(int)
        cells = np.array([(x, z) for x in range(x0, x1 + 1) for z in range(z0, z1 + 1)])
        shapely.prepare(land)
        hit = shapely.intersects(land, shapely.box(cells[:, 0] * T, cells[:, 1] * T, cells[:, 0] * T + T, cells[:, 1] * T + T))
        todo = sorted(set(map(tuple, cells[hit].tolist())) | set(G["rtiles"]) | set(B["tiles"]))
    gc.collect()
    gc.freeze()
    done = {}
    with mp.get_context("fork").Pool(2) as pool:
        for n, (key, r) in enumerate(pool.imap_unordered(work, todo, 4)):
            if r:
                done[key] = r
            if n % 200 == 199:
                print(f"{n + 1}/{len(todo)} tiles {time.time() - t0:.0f} s", flush=True)
    keys = sorted(done)
    table, blobs, pos = [], [], 8 + 24 * len(keys)
    for k in keys:
        det, raw, sky, _ = done[k]
        table.append(struct.pack("<hhiiiii", *k, pos, len(det), raw, pos + len(det) if sky else 0, len(sky)))
        blobs += [det, sky]
        pos += len(det) + len(sky)
    with open(f"{out}/city.bytes", "wb") as f:
        f.write(b"NYC1" + struct.pack("<i", len(keys)) + b"".join(table) + b"".join(blobs))
    open(f"{out}/names.txt", "w").write("\n".join(names) + "\n")
    write_land(out, shapely.simplify(land, 8), shapely.simplify(shapely.union_all(G["L"]["park"].g[shapely.area(G["L"]["park"].g) > 8000]), 8))
    write_map(out, G["L"], land, rs, B)
    open(f"{out}/ATTRIBUTION.txt", "w").write(CREDIT)
    s = np.array([done[k][3] for k in keys])
    print(f"{len(keys)} tiles, city.bytes {pos / 1e6:.1f} MB; raw max {s[:, 0].max() / 1e3:.0f} KB median {np.median(s[:, 0]) / 1e3:.0f} KB")
    for n, c in zip(("raw", "buildings", "building vertices", "trees", "roads", "ground vertices", "bytes bld", "bytes road", "bytes tree", "bytes ground"), s.T):
        print(f"  {n:18} total {c.sum():>11,} max {c.max():>8,} at {keys[c.argmax()]}")
    print(f"done in {time.time() - t0:.0f} s")


if __name__ == "__main__":
    main(*sys.argv[1:])
