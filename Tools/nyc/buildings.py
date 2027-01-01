"""Buildings: footprints, heights, styles, setbacks. load() returns a dict of flat arrays (one row per extruded volume)."""
import json, os
import numba as nb, numpy as np, pyarrow.parquet as pq, shapely, shapely.affinity
from fetch import CACHE

HERE = os.path.dirname(os.path.abspath(__file__))
RAISED, PITCHED, SHOP, PREWAR, TANK = 1, 2, 4, 8, 16
FT = .3048
# typical storey height per style, used when PLUTO's floor count does not fit the height
STOREY = np.array([3.4, 3.1, 3.2, 2.9, 3.9, 3.7, 4.0, 4.5, 3.1, 3.0, 3.0, 4.6, 2.8, 3.9, 4.0, 4.0])
BROWNSTONE_ZIPS = ["11201", "11217", "11215", "11238", "11216", "11205", "11231", "11221", "11233", "11225", "11213",
                   "10023", "10024", "10025", "10026", "10027", "10030", "10031", "10037", "10039", "10021", "10028", "10128",
                   "10065", "10014", "10011", "10016", "10003", "10454", "10451"]
# heights the footprint dataset gets wrong (podium instead of tower)
HEIGHT_FIX = {1085630: 246.3}


@nb.njit(cache=True)
def clean_rings(xy, off, tol, maxn=250):
    """Round to decimetres, drop repeats and every vertex closer than tol to the chord of its neighbours; make rings CCW."""
    out = np.empty((len(xy), 2), np.int32)
    noff = np.zeros(len(off), np.int64)
    n = 0
    for r in range(len(off) - 1):
        a, b = off[r], off[r + 1]
        k = 0
        px = np.empty(b - a, np.float64)
        pz = np.empty(b - a, np.float64)
        for i in range(a, b):
            x, z = np.round(xy[i, 0] * 10), np.round(xy[i, 1] * 10)
            if k == 0 or x != px[k - 1] or z != pz[k - 1]:
                px[k], pz[k] = x, z
                k += 1
        while k > 1 and px[0] == px[k - 1] and pz[0] == pz[k - 1]:
            k -= 1
        t = tol[r] * 10
        while k >= 3:
            best, bi = 1e18, -1
            for i in range(k):
                h, j = (i - 1) % k, (i + 1) % k
                dx, dz = px[j] - px[h], pz[j] - pz[h]
                l = np.hypot(dx, dz)
                ex, ez = px[i] - px[h], pz[i] - pz[h]
                d = abs(dx * ez - dz * ex) / l if l > 0 else 0.
                # a spike folding back on itself is always removed
                if l > 0 and (ex * dx + ez * dz < 0 or ex * dx + ez * dz > l * l) and d >= 1:
                    d = min(np.hypot(ex, ez), np.hypot(px[i] - px[j], pz[i] - pz[j]), 1e9) if d < t else d
                if d < best:
                    best, bi = d, i
            if best >= t and k <= maxn:
                break
            if k == 3:
                k = 0
                break
            for i in range(bi, k - 1):
                px[i], pz[i] = px[i + 1], pz[i + 1]
            k -= 1
        if k >= 3:
            s = 0.
            for i in range(k):
                j = (i + 1) % k
                s += px[i] * pz[j] - px[j] * pz[i]
            if s != 0:
                for i in range(k):
                    j = i if s > 0 else k - 1 - i
                    out[n, 0], out[n, 1] = int(px[j]), int(pz[j])
                    n += 1
        noff[r + 1] = n
    return out[:n], noff


def rings_of(polys):
    """(coords, offsets) of the exterior rings."""
    xy, idx = shapely.get_coordinates(shapely.get_exterior_ring(polys), return_index=True)
    return xy, np.concatenate([[0], np.cumsum(np.bincount(idx, minlength=len(polys)))])


def polys_from(xy, off):
    """Polygons (decimetres) for rings that may be empty."""
    ok = np.diff(off) >= 3
    out = np.full(len(ok), None, object)
    close = np.concatenate([np.r_[a:b, a] for a, b in zip(off[:-1][ok], off[1:][ok])]) if ok.any() else []
    o2 = np.concatenate([[0], np.cumsum(np.diff(off)[ok] + 1)])
    if ok.any():
        out[ok] = shapely.from_ragged_array(shapely.GeometryType.POLYGON, xy[close].astype(float), (o2, np.arange(ok.sum() + 1)))
    return out


def open_courtyards(p, min_hole=30.):
    """Split a polygon through each large hole so that the courtyard stays open; small light wells are filled."""
    holes = [h for h in p.interiors if shapely.area(shapely.polygons(h)) > min_hole]
    p = shapely.Polygon(p.exterior, holes)
    if not holes:
        return [p]
    c = max(holes, key=lambda h: shapely.area(shapely.polygons(h))).centroid
    box = np.array(shapely.minimum_rotated_rectangle(p).exterior.coords)
    d = box[1] - box[0] if np.hypot(*(box[1] - box[0])) < np.hypot(*(box[2] - box[1])) else box[2] - box[1]
    d = d / np.hypot(*d) * 2000  # cut along the short side
    n = np.array([-d[1], d[0]])
    c = np.array([c.x, c.y])
    half = shapely.Polygon([c - d, c + d, c + d + n, c - d + n])
    parts = [q for g in (shapely.intersection(p, half), shapely.difference(p, half)) for q in shapely.get_parts(g)
             if q.geom_type == "Polygon" and q.area > 4]
    return [r for q in parts for r in open_courtyards(q, min_hole)]


def rnd(ids, salt):
    """Repeatable random number in 0..1 per id."""
    h = (ids.astype(np.uint64) * np.uint64(0x9E3779B97F4A7C15) + np.uint64(salt) * np.uint64(0xC2B2AE3D27D4EB4F))
    h ^= h >> np.uint64(29)
    h *= np.uint64(0xBF58476D1CE4E5B9)
    return (h >> np.uint64(40)).astype(float) / (1 << 24)


def footprints():
    """One row per simple polygon with the PLUTO attributes of its lot."""
    t = pq.read_table(f"{CACHE}/bld.parquet").to_pandas()
    g = shapely.from_wkb(t.pop("g").to_numpy())
    parts, row = shapely.get_parts(g, return_index=True)
    bad = ~shapely.is_valid(parts)
    parts[bad] = [max(shapely.get_parts(shapely.buffer(p, 0)), key=shapely.area, default=p) for p in parts[bad]]
    fc = t.feature_code.to_numpy()[row]
    keep = (shapely.area(parts) >= np.where(fc == "5110", 25, 20)) & ~np.isin(fc, ["1005", "1003", "1006"])
    parts, row = parts[keep], row[keep]
    holed = np.nonzero(shapely.get_num_interior_rings(parts) > 0)[0]
    extra, xrow = [], []
    for i in holed:
        q = open_courtyards(parts[i])
        parts[i] = q[0]
        extra += q[1:]
        xrow += [row[i]] * (len(q) - 1)
    parts = np.concatenate([parts, np.array(extra, object)])
    row = np.concatenate([row, np.array(xrow, row.dtype)])
    t = t.iloc[row].reset_index(drop=True)
    num = lambda c: np.nan_to_num(t[c].astype(float).to_numpy())
    b = {"poly": parts, "bin": num("bin").astype(np.int64), "fc": num("feature_code").astype(int),
         "h": num("height_roof") * FT, "year": num("construction_year").astype(int)}
    for k, v in HEIGHT_FIX.items():
        b["h"][b["bin"] == k] = v
    b["block"] = np.nan_to_num(t.base_bbl.astype(float).to_numpy()).astype(np.int64) // 10000
    p = pq.read_table(f"{CACHE}/pluto.parquet").to_pandas()
    p["bbl"] = p.bbl.astype(float).astype(np.int64)
    p = p.drop_duplicates("bbl").set_index("bbl")
    lot = np.nan_to_num(t.mappluto_bbl.astype(float).to_numpy()).astype(np.int64)
    p = p.reindex(lot).reset_index(drop=True)
    for c in ("bldgclass", "ownername", "zipcode", "histdist"):
        b[c] = p[c].fillna("").astype(str).str.replace(r"\.0$", "", regex=True).to_numpy().astype(str)
    for c in ("yearbuilt", "numfloors", "retailarea", "comarea", "proxcode"):
        b[c] = np.nan_to_num(p[c].astype(float).to_numpy())
    b["area"] = shapely.area(parts)
    b["year"] = np.where(b["year"] > 1700, b["year"], np.where(b["yearbuilt"] > 1700, b["yearbuilt"], 1930)).astype(int)
    return b


def fill_heights(b):
    h, fl = b["h"], b["numfloors"]
    tall = pq.read_table(f"{CACHE}/ov_bld.parquet").to_pandas()
    tg = shapely.from_wkb(tall.g.to_numpy())
    pts = shapely.point_on_surface(b["poly"])
    i, j = shapely.STRtree(pts).query(tg, "contains")
    oh = np.zeros(len(h))
    np.maximum.at(oh, j, np.nan_to_num(tall.height.to_numpy(float))[i])
    big = (oh > 60) & (h < .6 * oh) & (b["area"] > 250) & (b["year"] >= 2005)  # finished after the last aerial survey
    print(f"heights from Overture: {big.sum()}")
    h[big] = oh[big]
    miss = h < 2
    med = {}
    o = np.argsort(b["block"][~miss], kind="stable")
    bl, hh = b["block"][~miss][o], h[~miss][o]
    u, s = np.unique(bl, return_index=True)
    for k, v in zip(u, np.split(hh, s[1:])):
        med[k] = np.median(v)
    h[miss] = np.where(b["fc"][miss] == 5110, 3., np.where(fl[miss] > 0, fl[miss] * 3.2 + .5, [med.get(k, 7.) for k in b["block"][miss]]))
    b["h"] = np.clip(h, 2.5, 480)


def styles(b):
    """Style, flags and floors from building class, year, height and neighbourhood."""
    n, h, year, area = len(b["h"]), b["h"], b["year"], b["area"]
    u, w = rnd(b["bin"] + b["fc"], 1), rnd(b["bin"] + b["fc"], 2)
    c1 = b["bldgclass"].astype("U1")
    boro = b["block"] // 100000
    has = lambda *s: np.logical_or.reduce([np.char.find(b["histdist"], x) >= 0 for x in s])
    loft_area = has("SoHo", "Tribeca", "NoHo", "Ladies' Mile", "Gansevoort") | np.isin(b["zipcode"], ["10013", "10012"])
    pre, war = year < 1940, year < 1947
    attached = (b["proxcode"] == 3) | ((b["proxcode"] != 1) & (boro == 1)) | np.isin(b["bldgclass"], ["A4", "A9"])
    brown = attached & (year < 1932) & (h < 20) & (area < 330) & (
        has("Park Slope", "Greenwich Village", "Upper West", "Brooklyn Heights", "Upper East", "Cobble", "Clinton Hill", "Lefferts",
            "Prospect Heights", "Stuyvesant", "Fort Greene", "Bedford", "Crown Heights", "Boerum", "Mount Morris", "Hamilton Heights",
            "Carroll", "Chelsea", "St. Nicholas", "Harlem", "Riverside", "West End", "Carnegie", "Treadwell", "Murray Hill",
            "Mott Haven", "Longwood", "Gramercy", "Dorrance", "Jumel") | np.isin(b["zipcode"], BROWNSTONE_ZIPS))
    glass = np.where(u < .68, 4, 13)
    apartments = np.select([war, year < 1985, h > 45], [2, 3, np.where(u < .6, 4, np.where(w < .5, 3, 13))], 3)
    offices = np.select([war & (h > 45), war, year < 1962, year < 1980], [np.where(u < .6, 5, 11), np.where(u < .5, 5, 11), 5,
                        np.where(u < .5, 5, np.where(w < .5, 13, 4))], np.where(h > 22, glass, np.where(u < .5, 5, 15)))
    low_any = np.select([(h > 24), boro == 1, h < 6], [apartments, 1, 14], np.where(attached, 8, 1))
    s = np.select(
        [b["fc"] == 5110,
         (np.char.find(b["ownername"], "HOUSING AUTHORITY") >= 0) & (h > 9),
         brown & np.isin(c1, ["A", "B", "C", "S", "R", "V", "O", "W", "M", "N", "D", "K"]) & ~loft_area,
         loft_area & pre & (h > 10) & (h < 42) & np.isin(c1, ["L", "O", "K", "R", "D", "H", "E", "F", "S", "G", "J"]),
         np.isin(c1, ["A", "B"]) & ((b["proxcode"] == 1) | ((b["proxcode"] == 2) & (boro >= 4) & (u < .45))) & (h < 16),
         np.isin(c1, ["A", "B"]) & (h < 20),
         (c1 == "C") & (h < 30),
         (c1 == "S") & (h < 30),
         np.isin(c1, ["C", "S", "D"]),
         (c1 == "R") & (h < 16) & (boro > 1),
         (c1 == "R") & (h < 22),
         (c1 == "R"),
         (c1 == "H"),
         (c1 == "O"),
         (c1 == "L") & (h > 42), c1 == "L",
         np.isin(c1, ["E", "F"]) & (h < 50),
         (c1 == "G") | (c1 == "T") | (c1 == "U"),
         (c1 == "K") & (h < 9),
         (c1 == "K"),
         (c1 == "M"),
         (c1 == "W"), c1 == "I",
         np.isin(c1, ["Y", "P", "J", "N"]),
         np.isin(c1, ["Z", "Q", "V"]) & (h < 9)],
        [np.full(n, 10), np.full(n, 12), np.zeros(n), np.full(n, 6), np.full(n, 9), np.full(n, 8), np.full(n, 1), np.full(n, 1),
         apartments, np.full(n, 8), np.where(year < 1985, 1, 3), apartments,
         np.where(war, 2, np.where(u < .5, 4, 3)), offices, np.full(n, 5), np.where(loft_area, 6, 7), np.full(n, 7),
         np.where((area < 150) & (h < 6), 10, np.where(h > 30, 15, 7)), np.full(n, 14), np.where(pre, 5, offices),
         np.full(n, 11), np.where(war, np.where(u < .6, 2, 11), np.where(h > 40, offices, 3)), np.where(war, 11, np.where(h > 30, glass, 15)),
         np.where(war, 11, np.where(h > 40, offices, 15)), np.full(n, 15)], low_any).astype(int)
    b["style"] = s
    per = h / np.maximum(b["numfloors"], .5)
    ok = (per > 2.6) & (per < 5.6) & (s != 10)
    b["floors"] = np.clip(np.where(ok, np.round(b["numfloors"]), np.round(h / STOREY[s])), 1, 200).astype(int)
    f = np.where(year < 1940, PREWAR, 0)
    f |= np.where((s == 9) & (h < 14) & (area < 320) & (w < .9), PITCHED, 0)
    f |= np.where((s == 8) & (b["proxcode"] == 2) & (area < 220) & (w < .3), PITCHED, 0)
    shop = ((b["retailarea"] > 0) | (c1 == "S") | (c1 == "K")) & (area > 45) & ~np.isin(s, [9, 10, 12, 7])
    f |= np.where(shop, SHOP, 0)
    f |= np.where((year < 1966) & (h > 19) & (b["floors"] >= 6) & (h < 130) & (area > 200) & np.isin(s, [1, 2, 3, 5, 6, 7, 11]) & (w < .75), TANK, 0)
    b["flags"] = f
    b["base"] = np.zeros(n)
    hang = np.isin(b["fc"], [1001, 2110])  # canopies and sky bridges
    b["base"][hang] = np.maximum(h[hang] - np.where(b["fc"][hang] == 1001, 1.2, 7), 3)
    b["h"][hang] = np.maximum(h[hang], b["base"][hang] + 1)
    f[hang] |= RAISED


def erode(p, d):
    """Shrink; keep only pieces of a useful size."""
    q = [x for x in shapely.get_parts(shapely.buffer(p, -d, join_style="mitre", mitre_limit=3)) if x.area > 40]
    a = max((x.area for x in q), default=0)
    return [x for x in q if x.area > .3 * a]


def no_double_volumes(parts):
    """parts: [poly, base, top]. Drop parts inside others, cut equal overlaps and stand towers on top of what fills their base."""
    parts = sorted(parts, key=lambda q: (-q[2], q[1]))
    out = []
    for p, b, t in parts:
        for q, qb, qt in out:  # all at least as tall as this one
            if qb <= b + .1 and p.intersects(q):
                p = shapely.difference(p, q)
        out += [[x, b, t] for x in shapely.get_parts(p) if x.geom_type == "Polygon" and x.area > 1.5 and shapely.buffer(x, -.25).area > 0]
    for a in out:
        under = [q for q in out if q is not a and q[1] <= a[1] + .1 and a[1] < q[2] < a[2] - .1 and q[0].intersects(a[0])]
        if under and (c := shapely.union_all([q[0] for q in under])).intersection(a[0]).area > .97 * a[0].area:
            a[1] = min(q[2] for q in under if q[0].intersection(a[0]).area > .02 * a[0].area)
    return out


CROWNS = {"pyramidal", "dome", "onion", "hipped", "round", "cone"}


def crown(p, b, t, shape, rh):
    """A pointed or domed roof as four shrinking steps."""
    rh = rh if rh and rh > 0 else min((t - b) * .5, .5 * p.area ** .5)
    if shape not in CROWNS or rh < 4 or p.area < 30:
        return [[p, b, t]]
    lo, r = max(t - rh, b), (p.area / np.pi) ** .5
    out = [[p, b, lo]] if lo > b + .5 else []
    for k in range(4):
        f = k / 4 if shape not in ("dome", "onion", "round") else 1 - (1 - (k / 4) ** 2) ** .5
        q = shapely.affinity.scale(p, 1 - f * .98 if f else 1, 1 - f * .98 if f else 1)
        out.append([q, lo + rh * k / 4, lo + rh * (k + 1) / 4])
    return out


def overture_parts(b):
    """{row of main footprint: parts}, rows replaced."""
    bt = pq.read_table(f"{CACHE}/ov_bld.parquet").to_pandas()
    bt = bt[bt.has_parts == True].reset_index(drop=True)
    bg = shapely.from_wkb(bt.g.to_numpy())
    pt = pq.read_table(f"{CACHE}/ov_part.parquet").to_pandas()
    pt = pt[(pt.height > 0) & (pt.is_underground != True)]
    pt["p"] = shapely.from_wkb(pt.g.to_numpy())
    groups = dict(tuple(pt.groupby("building_id")))
    pts = shapely.point_on_surface(b["poly"])
    bi, ri = shapely.STRtree(pts).query(bg, "contains")
    rows = {}
    for i, r in zip(bi, ri):
        rows.setdefault(i, []).append(r)
    done, gone = {}, set()
    for i, rr in rows.items():
        rr = [r for r in rr if r not in gone and b["fc"][r] != 5110]
        ps = groups.get(bt.id[i])
        if ps is None or not rr:
            continue
        top, h = ps.height.max(), max(b["h"][r] for r in rr)
        main = max(rr, key=lambda r: b["area"][r])
        raw = []
        for p, t, m, shape, rh in zip(ps.p, ps.height, ps.min_height.fillna(0), ps.roof_shape, ps.roof_height):
            for q in shapely.get_parts(shapely.make_valid(p)):
                if q.geom_type == "Polygon" and t > m + .3:
                    raw += [[c, m, t, shape, rh] for c in open_courtyards(q)]
        ground = shapely.union_all([q[0] for q in raw])
        cover = shapely.area(ground.intersection(shapely.union_all([b["poly"][r] for r in rr]))) / sum(b["area"][r] for r in rr)
        if h < 14 or cover < .75 or not .72 < top / h < 1.5 or min(q[1] for q in raw) > 6:
            continue
        solid = no_double_volumes([q[:3] for q in raw])
        shapes = [(q[0], q[2], q[3], q[4]) for q in raw if q[3] in CROWNS]
        out = []
        for p, lo, hi in solid:
            s = next((s for s in shapes if abs(s[1] - hi) < .1 and s[0].contains(p.representative_point())), None)
            out += crown(p, lo, hi, s[2], s[3]) if s else [[p, lo, hi]]
        done[main] = out
        gone.update(rr)
    return done, gone


def setbacks(p, h, style, year, r):
    """Believable massing for a tall building known only by its footprint and height."""
    a = p.area
    if h >= 60 and year < 1962 and style in (2, 5, 11, 3):  # the 1916 zoning envelope: street wall, steps, tower
        n = 1 + (h > 75) + (h > 110) + (h > 170)
        z = h * (.62 if n == 1 else .5 if n < 4 else .38) + r * 6
        out, cur = [[p, 0, z]], [p]
        for k in range(n):
            d = np.clip(.055 * cur[0].area ** .5 * (1.5 if n == 4 and k == 1 else 1), 1.8, 7)
            nxt = [q for c in cur for q in erode(c, d)]
            if not nxt or sum(q.area for q in nxt) < 130:
                break
            z2 = z + (h - z) * (1 / (n - k) if k < n - 1 else 1)
            out += [[q, z, z2] for q in nxt]
            z, cur = z2, nxt
        if z < h - 1:  # too slim to step back any further
            for q in out:
                if q[2] == z:
                    q[2] = h
        return out
    if h > 85 and a > 2400:  # modern tower on a podium
        tower = [p]
        while sum(q.area for q in tower) > max(1500, .5 * a):
            nxt = [q for c in tower for q in erode(c, 2)]
            if not nxt:
                break
            tower = nxt
        return [[p, 0, 16 + 12 * r]] + [[q, 16 + 12 * r, h] for q in tower]
    return [[p, 0, h]]


def load():
    cache = f"{CACHE}/buildings.npz"
    if os.path.exists(cache) and os.path.getmtime(cache) > os.path.getmtime(__file__) and os.path.getmtime(cache) > _marks():
        return dict(np.load(cache))
    b = footprints()
    print("footprints", len(b["h"]), flush=True)
    fill_heights(b)
    styles(b)
    keep = np.ones(len(b["h"]), bool)
    cx = shapely.centroid(b["poly"])
    cx = np.c_[shapely.get_x(cx), shapely.get_y(cx)]
    marks = json.load(open(f"{HERE}/landmarks.json"))["exclude"] if _marks() else []
    parts, gone = overture_parts(b)
    print("buildings with Overture parts", len(parts), flush=True)
    for m in marks:
        hit = (b["bin"] == int(m["bin"])) if m.get("bin") else np.zeros(len(keep), bool)
        if m.get("radius"):
            hit |= np.hypot(cx[:, 0] - m["x"], cx[:, 1] - m["z"]) < m["radius"]
        keep &= ~hit
    vols = []  # row, polygon, base, top
    for r in np.nonzero(keep & (b["h"] >= 38) & (b["base"] == 0))[0]:
        if r in gone:
            continue
        v = setbacks(b["poly"][r], b["h"][r], b["style"][r], b["year"][r], rnd(b["bin"][r:r + 1], 3)[0])
        top = max(v, key=lambda q: (q[2], q[0].area))
        side = top[0].area ** .5
        if b["style"][r] != 7 and side > 11:  # lift and plant room on the roof
            v += [[q, top[2], top[2] + (4 if b["h"][r] < 120 else 6)] for q in erode(top[0], side * .22)[:1]]
        if len(v) > 1:
            parts[r] = v
            gone.add(r)
    for r, v in parts.items():
        if keep[r]:
            vols += [(r, *q) for q in v]
    keep[list(gone)] = False
    rows = np.concatenate([np.nonzero(keep)[0], np.array([v[0] for v in vols], int)])
    poly = np.concatenate([b["poly"][keep], np.array([v[1] for v in vols], object)])
    base = np.concatenate([b["base"][keep], [v[2] for v in vols]])
    top = np.concatenate([b["h"][keep], [v[3] for v in vols]])
    o = {k: b[k][rows] for k in ("bin", "block", "style", "flags", "year", "fc")}
    fh = (b["h"] / b["floors"])[rows]
    o["floors"] = np.clip(np.round((top - base) / fh), 1, 255).astype(int)
    n0 = keep.sum()
    up = base > .05
    o["flags"][n0:] |= np.where(up[n0:], RAISED, 0)
    o["flags"][up] &= ~(SHOP | PITCHED)
    # a water tank only on the highest volume of a stepped building
    best = {}
    for i in range(n0, len(rows)):
        if rows[i] not in best or top[i] > top[best[rows[i]]]:
            best[rows[i]] = i
    notbest = np.ones(len(rows), bool)
    notbest[:n0] = False
    notbest[list(best.values())] = False
    o["flags"][notbest] &= ~TANK
    area = shapely.area(poly)
    tol = np.where(o["style"] == 9, .6, .4)
    tol = np.where(area < 60, .3, tol)
    tol[n0:] = np.where(area[n0:] < 40, .15, .3)
    poly = shapely.simplify(poly, tol * .5)
    xy, off = clean_rings(*rings_of(poly), tol)
    q = polys_from(xy, off)
    bad = np.nonzero(~shapely.is_valid(q) & (np.diff(off) > 0))[0]
    print("self-touching after simplification", len(bad))
    fixed = {}
    for i in bad:
        z = [x for x in shapely.get_parts(shapely.buffer(q[i], 0)) if x.area > 200]
        for _ in range(3):  # rounding can touch again: nibble the corner away
            if not z:
                break
            x, f = clean_rings(*rings_of(shapely.transform(
                np.array([max(z, key=lambda g: g.area)], object), lambda c: c / 10)), np.array([.4]))
            pz = polys_from(x, f)[0]
            if pz is not None and pz.is_valid:
                fixed[i] = x
                break
            z = [] if pz is None else [v for v in shapely.get_parts(shapely.buffer(shapely.buffer(pz, -2, join_style="mitre"), 2, join_style="mitre")) if v.area > 200]
    lens = np.diff(off)
    lens[bad] = 0
    for i, x in fixed.items():
        lens[i] = len(x)
    noff = np.concatenate([[0], np.cumsum(lens)])
    nxy = np.empty((noff[-1], 2), np.int32)
    good = np.repeat(~np.isin(np.arange(len(rows)), bad), np.diff(off))
    fixmask = np.repeat(np.isin(np.arange(len(rows)), bad), lens)
    nxy[~fixmask] = xy[good]
    for i, x in fixed.items():
        nxy[noff[i]:noff[i + 1]] = x
    ok = lens >= 3
    o.update(base=np.round(base * 10).astype(int), top=np.round(top * 10).astype(int))
    ok &= o["top"] > o["base"]
    o = {k: v[ok] for k, v in o.items()}
    sel = np.repeat(ok, lens)
    o["xy"] = nxy[sel]
    o["off"] = np.concatenate([[0], np.cumsum(lens[ok])])
    print(f"volumes {len(o['top'])}, vertices {len(o['xy'])}, raised {(o['base'] > 0).sum()}, dropped {(~ok).sum()}", flush=True)
    np.savez(cache, **o)
    return o


def _marks():
    f = f"{HERE}/landmarks.json"
    return os.path.getmtime(f) if os.path.exists(f) else 0


if __name__ == "__main__":
    o = load()
    print("style counts", dict(enumerate(np.bincount(o["style"], minlength=16))))
