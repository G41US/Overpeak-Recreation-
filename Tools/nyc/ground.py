"""Ground of one tile: land, pavement blocks, parks, lawns, beaches and lakes as triangle meshes, plus its trees."""
import numpy as np, pyarrow.parquet as pq, shapely, mapbox_earcut
from fetch import CACHE, KX, KZ, LAT0, LON0

T = 512
BASE, PAVE, PARK, LAWN, WATER, SAND = range(6)
SEA, REST, GREEN, PARKS, COURT, BEACH, LAKE, ROAD, ISLAND, VERGE = range(10)  # face labels, later ones win


class Layer:
    """Polygons or lines with a spatial index."""
    def __init__(self, g, attr=None):
        keep = ~shapely.is_empty(g) & ~shapely.is_missing(g)
        self.g, self.attr = g[keep], None if attr is None else attr[keep]
        self.tree = shapely.STRtree(self.g)

    def near(self, box):
        i = np.sort(self.tree.query(box, "intersects"))
        return self.g[i] if self.attr is None else (self.g[i], self.attr[i])


def read(name, where=None, tol=.06):
    t = pq.read_table(f"{CACHE}/{name}.parquet").to_pandas()
    t = t[where(t)] if where else t
    g = shapely.get_parts(shapely.from_wkb(t.g.to_numpy()))
    g = shapely.simplify(g[shapely.get_dimensions(g) == 2], tol)
    bad = ~shapely.is_valid(g)
    g[bad] = shapely.buffer(g[bad], 0)
    return g


def layers(roads, buildings):
    """Everything the tiles need, loaded once and shared by the workers."""
    sub = lambda *c: lambda t: t.sub_code.isin([str(x) for x in c])
    cls = lambda *c: lambda t: t["class"].isin(c)
    big = lambda g, a: g[shapely.area(g) > a]
    no_park = list(range(491000, 491070, 10)) + [497000]
    parks = np.concatenate([read("openp", lambda t: ~t.sub_code.astype(int).isin(no_park)), read("openo", sub(250000)),
                            read("ov_use", cls("cemetery", "golf_course"))])
    boro = read("boro")
    parks = parks[np.unique(shapely.STRtree(shapely.point_on_surface(parks)).query(boro, "contains")[1])]  # Overture reaches into New Jersey
    L = {
        "land": np.concatenate([boro, big(read("pier"), 120)]),
        "green": np.concatenate([read("openo", sub(251000, 252000)), read("hydro", sub(264000)),
                                 big(read("ov_land", cls("wood", "forest", "scrub", "wetland", "grassland", "grass", "heath"), .2), 200),
                                 big(read("ov_use", cls("grass", "garden", "meadow", "village_green", "greenfield", "nature_reserve"), .2), 250)]),
        "park": parks,
        "court": read("openp", lambda t: t.sub_code.astype(int).isin(no_park)),
        "beach": np.concatenate([read("hydro", sub(265000)), read("ov_land", cls("beach", "sand"), .2)]),
        "lake": big(read("hydro", sub(260000, 261000, 263000)), 60),
        "road": read("road"),
        "island": read("median", sub(360080, 360050, 360060)),
        "verge": big(read("median", sub(360020)), 12),
        # where no tree grows, and where many do
        "clear": np.concatenate([read("ov_use", cls("pitch", "playground", "fairway", "green", "tee", "bunker", "grass", "meadow", "track",
                                                    "garden", "driving_range", "dog_park"), .5),
                                 read("openp", sub(490000, 490010, 490020, 492000, 493000), .5)]),
        "wood": read("ov_land", cls("wood", "forest"), .5),
    }
    out = {k: Layer(v) for k, v in L.items()}
    paths = [shapely.LineString(r[4] / 10) for r in roads if r[0] == 4 and not r[2] & 2]
    out["path"] = Layer(np.array(paths, object))
    deck = [(shapely.LineString(r[4] / 10), r[1] / 10 + 4) for r in roads if r[2] & 2]
    out["deck"] = Layer(np.array([d[0] for d in deck], object), np.array([d[1] for d in deck]))
    low = [(shapely.LineString(r[4] / 10), r[1] / 10 + 8) for r in roads if not r[2] & 2]
    out["low"] = Layer(np.array([d[0] for d in low], object), np.array([d[1] for d in low]))
    t = pq.read_table(f"{CACHE}/ov_land.parquet").to_pandas()
    p = shapely.from_wkb(t[t["class"] == "tree"].g.to_numpy())
    out["ovtree"] = Layer(p[shapely.get_dimensions(p) == 0])
    s = pq.read_table(f"{CACHE}/tree.parquet", columns=["latitude", "longitude", "tree_dbh"]).to_pandas().astype(float)
    xz = np.c_[(s.longitude - LON0) * KX, (s.latitude - LAT0) * KZ]
    o = np.argsort(np.floor(xz[:, 0] / T) * 1000 + np.floor(xz[:, 1] / T), kind="stable")
    out["street"] = (xz[o], np.nan_to_num(s.tree_dbh.to_numpy())[o], (np.floor(xz[:, 0] / T) * 1000 + np.floor(xz[:, 1] / T))[o])
    out["bld"] = buildings
    return out


def noise(x, z, cell):
    """Smooth value noise in 0..1, the same for every tile."""
    def h(i, j):
        v = np.sin(i * 127.1 + j * 311.7 + cell) * 43758.5453
        return v - np.floor(v)
    i, j = np.floor(x / cell), np.floor(z / cell)
    u, v = x / cell - i, z / cell - j
    u, v = u * u * (3 - 2 * u), v * v * (3 - 2 * v)
    return (h(i, j) * (1 - u) + h(i + 1, j) * u) * (1 - v) + (h(i, j + 1) * (1 - u) + h(i + 1, j + 1) * u) * v


def polygons(g):
    p = shapely.get_parts(shapely.get_parts(np.atleast_1d(np.asarray(g, object))))
    return p[(shapely.get_type_id(p) == 3) & (shapely.area(p) > 0)]


def faces(W, L, tx, tz):
    """Split the tile along every outline and label each piece; returns {label: polygons} sharing exact borders."""
    off = np.array([tx * T, tz * T])
    loc = {}
    M = shapely.buffer(W, 12, join_style="mitre")
    for k in ("land", "green", "park", "court", "beach", "lake", "road", "island", "verge"):
        g = shapely.intersection(L[k].near(M), M)
        loc[k] = polygons(shapely.transform(g, lambda c: c - off))
    box = shapely.box(0, 0, T, T)
    dg, dw = L["deck"].near(M)
    deck = shapely.union_all(shapely.transform(shapely.buffer(dg, dw, quad_segs=2), lambda c: c - off)) if len(dg) else shapely.Polygon()
    lg, lw = L["low"].near(M)
    low = shapely.union_all(shapely.transform(shapely.buffer(lg, lw, quad_segs=2), lambda c: c - off)) if len(lg) else shapely.Polygon()
    edge = [shapely.boundary(box)] + [shapely.intersection(shapely.boundary(v), box) for v in loc.values()]
    net = shapely.union_all(np.concatenate([np.atleast_1d(e) for e in edge]), grid_size=.05)
    f = polygons(shapely.polygonize([net]))
    p = shapely.point_on_surface(f)
    lab = np.zeros(len(f), int)
    for k, v in (("land", REST), ("green", GREEN), ("park", PARKS), ("court", COURT), ("beach", BEACH), ("lake", LAKE),
                 ("road", ROAD), ("island", ISLAND), ("verge", VERGE)):
        if not len(loc[k]):
            continue
        hit = np.zeros(len(f), bool)
        hit[shapely.STRtree(loc[k]).query(p, "within")[0]] = True
        if v == ROAD:  # a bridge at street level needs ground of its own; decks with their own height and tunnels do not
            hit &= (lab != SEA) | ~shapely.contains(deck, p) & shapely.contains(low, p)
        elif v != REST:
            hit &= lab != SEA
        lab[hit] = v
    thin = (lab != SEA) & (shapely.area(f) < np.minimum(3, .12 * shapely.length(f)))
    lab[thin] = ROAD  # slivers between neighbouring road polygons
    u = [x for x in range(1, 10) if (lab == x).any()]
    cov, who = [], []
    for x in [SEA] + u if (lab == SEA).any() else u:
        q = polygons(shapely.coverage_union_all(f[lab == x]))
        cov += list(q)
        who += [x] * len(q)
    who = np.array(who, int)
    cov = np.array(cov, object)
    s = shapely.coverage_simplify(cov, .75, simplify_boundary=False)
    if not shapely.is_valid(s).all():
        s = cov
    return {x: s[who == x] for x in u}, loc["road"]


def snap(g):
    """Union on the decimetre grid, areas only."""
    g = polygons(g)
    return shapely.MultiPolygon(list(polygons(shapely.union_all(g, grid_size=.1)))) if len(g) else shapely.Polygon()


def cut(a, b):
    return shapely.MultiPolygon(list(polygons(shapely.difference(a, b, grid_size=.1))))


def mesh(g):
    """(points dm, triangles clockwise from above) of a polygon set."""
    pts, tri, n = [], [], 0
    for p in polygons(g):
        rings = [np.round(np.array(r.coords)[:-1] * 10).astype(np.int64) for r in (p.exterior, *p.interiors)]
        v = np.concatenate(rings)
        t = mapbox_earcut.triangulate_int64(v, np.cumsum([len(r) for r in rings]).astype(np.uint32)).astype(np.int64).reshape(-1, 3)
        a, b, c = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]
        cr = (b[:, 0] - a[:, 0]) * (c[:, 1] - a[:, 1]) - (b[:, 1] - a[:, 1]) * (c[:, 0] - a[:, 0])
        t = np.where((cr > 0)[:, None], t[:, [0, 2, 1]], t)[cr != 0]
        pts.append(v)
        tri.append(t + n)
        n += len(v)
    return (np.concatenate(pts), np.concatenate(tri)) if n else (np.zeros((0, 2), int), np.zeros((0, 3), int))


def tile(L, tx, tz):
    """-> ([(kind, points, triangles)], trees [[x, z, height]] in metres)."""
    W = shapely.box(tx * T, tz * T, tx * T + T, tz * T + T)
    F, rawroad = faces(W, L, tx, tz)
    if not F:
        return [], np.zeros((0, 3))
    box = shapely.box(0, 0, T, T)
    get = lambda *k: [q for x in k for q in F.get(x, [])]
    land = snap([q for v in F.values() for q in v])
    lake, road = snap(get(LAKE)), snap(get(ROAD))
    near_road = shapely.union_all(shapely.buffer(np.r_[rawroad, get(ROAD)], 3.7, quad_segs=2)) if len(rawroad) else shapely.Polygon()
    # back gardens: inside low residential blocks and housing estates
    B = L["bld"]
    pick = B["tiles"].get((tx, tz), np.zeros(0, int))
    rest = np.array(get(REST), object)
    garden = list(get(GREEN))
    if len(rest) and len(pick):
        i, j = shapely.STRtree(shapely.points(B["c"][pick] - (tx * T, tz * T))).query(rest, "contains")
        for k in np.unique(i):
            b = pick[j[i == k]]
            if np.average(B["homely"][b], weights=B["area"][b]) > .6:
                garden += [q for q in polygons(shapely.difference(rest[k], near_road)) if q.area > 40 and shapely.buffer(q, -1.5).area > 0]
    verge = [q for q in polygons(shapely.buffer(get(VERGE), -.6, join_style="mitre")) if q.area > 15] if get(VERGE) else []
    park = cut(snap(get(PARKS) + verge), snap([lake, road]))
    sand = cut(snap(get(BEACH)), snap([lake, road, park]))
    done = snap([lake, road, park, sand])
    lawn = cut(snap(garden), done)
    pave = cut(snap(get(REST, COURT, ISLAND, VERGE, GREEN, PARKS)), snap([done, lawn]))
    pave = [q for q in polygons(pave) if q.area > 1.5]
    out = [(BASE, cut(land, lake)), (PAVE, pave), (PARK, park), (LAWN, lawn), (SAND, sand), (WATER, lake)]
    meshes = [(k, *mesh(shapely.intersection(np.atleast_1d(np.asarray(g, object)), box))) for k, g in out]
    trees = plant(L, W, tx, tz, park, lawn, land, road, lake, verge)
    return [m for m in meshes if len(m[2])], trees


def plant(L, W, tx, tz, park, lawn, land, road, lake, verge):
    off = np.array([tx * T, tz * T])
    out = []
    # street trees: the census positions, nudged off the carriageway
    xz, dbh, key = L["street"]
    a, b = np.searchsorted(key, [tx * 1000 + tz, tx * 1000 + tz + 1])
    p, d = xz[a:b] - off, dbh[a:b]
    if len(p):
        g = shapely.points(p)
        shapely.prepare([land, road, lake])
        on = shapely.contains(road, g)
        if on.any():
            curb = shapely.shortest_line(g[on], shapely.boundary(road))
            c = shapely.get_coordinates(curb).reshape(-1, 2, 2)
            v = c[:, 1] - c[:, 0]
            l = np.hypot(*v.T)
            p[on] = c[:, 1] + v / np.maximum(l, .01)[:, None] * .9
            far = np.zeros(len(p), bool)
            far[on] = l > 4
            g = shapely.points(p)
            on = far | shapely.contains(road, g)
        ok = shapely.contains(land, g) & ~on & ~shapely.contains(lake, g)
        out.append(np.c_[p, np.clip(4.5 + d * .55, 4.5, 20)][ok])
    # parks and gardens on a jittered grid that is the same in world space everywhere
    for area, step, kind in ((park, 9., "park"), (lawn, 9., "lawn")):
        if area.is_empty:
            continue
        i, j = np.meshgrid(np.arange(np.floor(off[0] / step) - 1, (off[0] + T) / step + 1), np.arange(np.floor(off[1] / step) - 1, (off[1] + T) / step + 1))
        i, j = i.ravel(), j.ravel()
        r = lambda s: (lambda v: v - np.floor(v))(np.sin(i * 12.9898 + j * 78.233 + s) * 43758.5453)
        w = np.c_[(i + .1 + .8 * r(1)) * step, (j + .1 + .8 * r(2)) * step]
        p = w - off
        shapely.prepare(area)
        g = shapely.points(p)
        inside = shapely.contains(area, g)
        w, p, g, u, hh = w[inside], p[inside], g[inside], r(3)[inside], r(4)[inside]
        if not len(w):
            continue
        gw = shapely.points(w)
        within = lambda k: np.isin(np.arange(len(gw)), L[k].tree.query(gw, "within")[0])
        wood, clear = within("wood"), within("clear")
        if kind == "park":
            keep = np.where(wood, .9, np.where(clear, .03, np.clip(1.35 * noise(w[:, 0], w[:, 1], 47.) - .1, 0, .85)))
        else:
            keep = np.where(wood, .8, np.where(clear, .03, .11))
        small = shapely.distance(g, shapely.boundary(area)) < (2. if kind == "park" else 1.)
        ok = (u < keep) & ~small
        for k, m in (("path", 2.6), ("ovtree", 6)):
            hit = L[k].tree.query(gw, "dwithin", m)[0]
            ok[hit] = False
        out.append(np.c_[p, 6 + 9 * hh + 5 * wood][ok])
    # single trees mapped in OpenStreetMap, parks only (the census covers the streets)
    q = L["ovtree"].near(W)
    if len(q) and not park.is_empty:
        p = shapely.get_coordinates(q) - off
        ok = shapely.contains(park, shapely.points(p))
        out.append(np.c_[p, 9 + 8 * (np.sin(p[:, 0] * 99.7 + p[:, 1] * 13.1) * .5 + .5)][ok])
    if verge:  # a row down planted medians
        c = np.concatenate([shapely.get_coordinates(shapely.line_interpolate_point(shapely.LineString(shapely.get_coordinates(shapely.minimum_rotated_rectangle(q))[[0, 2]]),
                                                                               np.arange(7, max(q.length / 2 - 4, 7.1), 14))) for q in verge])
        ok = shapely.dwithin(shapely.union_all(verge), shapely.points(c), .1)
        out.append(np.c_[c, np.full(len(c), 7.)][ok])
    t = np.concatenate(out) if out else np.zeros((0, 3))
    t = t[(t[:, 0] >= 0) & (t[:, 0] < T) & (t[:, 1] >= 0) & (t[:, 1] < T)]
    if len(t):
        g = shapely.points(t[:, :2] + off)
        t = np.delete(t, np.unique(L["bld"]["tree"].query(g, "dwithin", .9)[0]), 0)
        t = t[np.lexsort((t[:, 1], np.floor(t[:, 0] / 16)))]
    return t
