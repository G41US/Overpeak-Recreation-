"""Street network: classes, names, merged centrelines and bridge deck heights. load() -> list of road dicts in decimetres."""
import os, pickle, re
import numpy as np, pyarrow.parquet as pq, shapely
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components, dijkstra
from fetch import CACHE

STREET, AVENUE, HIGHWAY, RAMP, PATH = range(5)
ONEWAY, ELEVATED = 1, 2
SLOPE = .052
STEEP = .085  # limit after the two sides of a bridge are levelled
# deck height (m) over the water
BRIDGES = {"WASHINGTON BRG": 41, "WASHINGTON BRIDGE": 41, "BROOKLYN BRG": 41, "BROOKLYN BRIDGE": 41, "BROOKLYN BRDG": 41, "MANHATTAN BRG": 41, "MANHATTAN BRIDGE": 41, "WILLIAMSBURG BR": 41,
           "ED KOCH": 40, "QUEENSBORO": 40, "GEORGE WASHINGTON BR": 65, "VERRAZZANO": 69, "ROBERT F KENNEDY BRG": 42, "RFK BR": 42,
           "WHITESTONE BRG": 41, "THROGS NECK BRG": 43, "HENRY HUDSON BRG": 43, "GOETHALS BRG": 41, "BAYONNE BR": 65, "OUTERBRIDGE": 41,
           "KOSCIUSZKO": 27, "MARINE PKWY": 17, "GIL HODGES": 17, "CROSS BAY VET": 16, "PULASKI BR": 12, "ALEXANDER HAMILTON": 31,
           "HIGH BRG": 40, "ROOSEVELT ISLAND BR": 12, "WARDS ISLAND": 12}
SUFFIX = {"AVE": "Ave", "ST": "St", "BLVD": "Blvd", "PKWY": "Pkwy", "EXPY": "Expy", "RD": "Rd", "DR": "Dr", "PL": "Pl", "CT": "Ct", "LN": "Ln",
          "TER": "Ter", "SQ": "Sq", "BRG": "Bridge", "BR": "Bridge", "BRDG": "Bridge", "TPKE": "Tpke", "HWY": "Hwy", "CONC": "Concourse",
          "PLZ": "Plaza", "ALY": "Alley", "WLK": "Walk", "OPAS": "Overpass", "EN": "Entrance", "ET": "Exit", "RP": "Ramp", "EXT": "Extension",
          "FDR": "FDR", "RFK": "RFK", "JFK": "JFK", "NB": "NB", "SB": "SB", "EB": "EB", "WB": "WB", "II": "II", "III": "III", "AV": "Ave",
          "APPR": "Approach", "CIR": "Circle", "PED": "Pedestrian", "DY": "Driveway", "RY": "Roadway", "HARLEM": "Harlem", "RVR": "River"}


def clean_name(s):
    """'E  42 ST' -> 'E 42nd St', '5 AVE' -> '5th Ave'."""
    s = " ".join((s or "").split())
    if not s or "UNNAMED" in s or s in ("CONNECTOR", "ALLEY", "DRIVEWAY", "BOARDWALK", "PEDESTRIAN OPAS", "PED OPAS"):
        return ""
    s = s.replace("FRANKLIN D ROOSEVELT DR", "FDR DR").replace("AVE OF THE AMERICAS", "6 AVE").replace("AVENUE OF THE AMERICAS", "6 AVE")
    out = []
    for w in s.split(" "):
        if re.fullmatch(r"\d+", w):
            n = int(w)
            w = f"{n}" + ("th" if n % 100 in (11, 12, 13) else {1: "st", 2: "nd", 3: "rd"}.get(n % 10, "th"))
        elif w in SUFFIX:
            w = SUFFIX[w]
        else:
            w = re.sub(r"[A-Za-z]+('[A-Z]{2,})?", lambda m: m[0].capitalize(), w)
            w = re.sub(r"^Mc([a-z])", lambda m: "Mc" + m[1].upper(), w)
        out.append(w)
    name = " ".join(out)
    # exits, interstates and route numbers are not ordinals
    return re.sub(r"\b(Exit|Entrance|Pier|Route|I|Lot|Avenue)( \w+)? (\d+)(st|nd|rd|th)\b", lambda m: f"{m[1]}{m[2] or ''} {m[3]}", name)


def segments():
    t = pq.read_table(f"{CACHE}/center.parquet").to_pandas()
    g = shapely.line_merge(shapely.from_wkb(t.pop("g").to_numpy()))
    rt = t.rw_type.astype(int).to_numpy()
    w = np.nan_to_num(t.streetwidth.astype(float).to_numpy()) * .3048
    lanes = np.nan_to_num(t.number_travel_lanes.astype(float).to_numpy())
    name = t.full_street_name.fillna("").to_numpy().astype(str)
    lf, lt = (np.nan_to_num(t[c].astype(float).to_numpy(), nan=13).astype(int) for c in ("from_level_code", "to_level_code"))
    lf[lf == 99], lt[lt == 99] = 13, 13
    foot = np.isin(rt, [5, 6, 7]) | (np.char.find(name, " PATH") >= 0) | (np.char.find(name, "PED") >= 0) | (t.nonped.to_numpy() == "D") & (w < 7)
    fast = (rt == 2) | (rt == 3) & (t.nonped.to_numpy() == "V")
    big = (w >= 15.2) | (lanes >= 4) | np.isin(name, ["BROADWAY"]) | (w >= 13) & np.char.endswith(name, " AVE")
    cls = np.select([foot, rt == 9, fast, big], [PATH, RAMP, HIGHWAY, AVENUE], STREET)
    w = np.where(w < 2.5, np.select([cls == PATH, cls == RAMP, cls == HIGHWAY], [3.5, 6, 10], 8), w)
    w = np.where(cls == PATH, np.minimum(w, 5), w)
    ok = ~np.isin(rt, [4, 12, 14]) & ~((lf < 9) & (lt < 9)) & np.isin(shapely.get_type_id(g), [1]) & (shapely.length(g) > 1)
    ok &= (name != "HELL GATE BRG") & (name != "HELL GATE BRIDGE")
    return dict(g=g[ok], rt=rt[ok], cls=cls[ok], w=w[ok], name=name[ok], lf=lf[ok], lt=lt[ok], dir=t.trafdir.to_numpy()[ok])


def deck_heights(s):
    """Smooth deck height for every point of every segment: level codes and bridge clearances, limited to SLOPE from the ground."""
    bridge = np.zeros(len(s["g"]))
    for k, v in BRIDGES.items():
        bridge[(s["rt"] == 3) & (np.char.find(s["name"], k) >= 0)] = v
    for k, v in BRIDGES.items():  # bike and foot paths and upper-deck ramps carry other road types
        bridge[(np.char.find(s["name"], k) >= 0) & (np.char.find(s["name"], "PATH") >= 0)] = v
    lift = (s["lf"] > 13) | (s["lt"] > 13) | (bridge > 0) | np.isin(s["rt"], [2, 3, 9])
    idx = {}
    # centrelines are split where they cross, even on different levels, so the level is part of the key
    node = lambda x, z, lv: idx.setdefault((round(x * 2), round(z * 2), lv), len(idx))
    line = [None] * len(lift)
    A, B, L, T, G = [], [], [], {}, set()
    for i in np.nonzero(lift)[0]:
        c = shapely.get_coordinates(shapely.segmentize(shapely.simplify(s["g"][i], .4), 25.))
        d = np.r_[0, np.cumsum(np.hypot(*np.diff(c, axis=0).T))]
        ids = [node(*c[0], s["lf"][i])] + [idx.setdefault(("mid", i, k), len(idx)) for k in range(1, len(c) - 1)] + [node(*c[-1], s["lt"][i])]
        line[i] = (c, ids)
        A += ids[:-1]
        B += ids[1:]
        L += list(np.diff(d))
        f = d / d[-1]
        level = np.maximum(0, (s["lf"][i] + (s["lt"][i] - s["lf"][i]) * f - 13) / 4 * 6.5)
        level = np.maximum(level, bridge[i])
        for n, h in zip(ids, level):
            T[n] = max(T.get(n, 0), h)
    grounded = ~lift
    for i in np.nonzero(grounded & (s["cls"] != PATH))[0]:
        c = shapely.get_coordinates(s["g"][i])
        for p, lv in ((c[0], s["lf"][i]), (c[-1], s["lt"][i])):
            G.add(idx.get((round(p[0] * 2), round(p[1] * 2), lv), -1))
    # lifted segments whose end is at grade and touches nothing else (path ends) also come down, unless it is the city limit
    deg = np.bincount(np.r_[A, B], minlength=len(idx))
    for i in np.nonzero(lift)[0]:
        for n, lv in ((line[i][1][0], s["lf"][i]), (line[i][1][-1], s["lt"][i])):
            if lv <= 13 and deg[n] == 1 and (s["cls"][i] == PATH or bridge[i] == 0):
                G.add(n)
    G.discard(-1)
    n = len(idx)
    L = np.maximum(L, .05)
    m = coo_matrix((np.r_[L, L], (np.r_[A, B], np.r_[B, A])), (n, n)).tocsr()
    t = np.zeros(n)
    t[list(T)] = list(T.values())
    ground = np.zeros(n, bool)
    ground[list(G)] = True
    t[ground] = 0
    dg = dijkstra(m, indices=np.nonzero(ground)[0], min_only=True)
    # let each height fade out along the network instead of stopping dead: highest neighbour minus slope * distance
    for h in sorted(set(np.round(t[t > 0], 1))):
        src = np.nonzero(np.round(t, 1) >= h)[0]
        t = np.maximum(t, h - SLOPE * .8 * dijkstra(m, indices=src, min_only=True, limit=h / SLOPE / .8 + 1))
    t[~np.isfinite(t)] = 0
    u = np.where(t > 0, np.minimum(1, dg * SLOPE / (np.maximum(t, .01) * 1.3)), 0)
    h = t * np.sin(u * np.pi / 2)
    # an overpass too short to climb over anything in a flat world is drawn at street level
    hi = h > .25
    a, b = np.array(A), np.array(B)
    e = hi[a] | hi[b]
    _, lab = connected_components(coo_matrix((np.ones(e.sum()), (a[e], b[e])), (n, n)), directed=False)
    peak = np.zeros(lab.max() + 1)
    np.maximum.at(peak, lab, h)
    h[peak[lab] < 4.5] = 0
    # Both carriageways and the paths of one bridge share the highest profile. Raised nodes pull their ramps up with them:
    # taking the highest neighbour minus slope * distance everywhere keeps every deck within STEEP, and dg keeps the ground at 0.
    xy = np.zeros((n, 2))
    for c, ids in filter(None, line):
        xy[ids] = c
    up = h.copy()
    for k in BRIDGES:
        on = np.unique(np.concatenate([line[i][1] for i in np.nonzero(bridge > 0)[0] if k in s["name"][i]] or [[]]).astype(int))
        if len(on) < 3:
            continue
        q = xy[on] - xy[on].mean(0)
        along = q @ np.linalg.svd(q, full_matrices=False)[2][0]
        up[on] = np.maximum(up[on], [h[on][np.abs(along - x) < 30].max() for x in along])
    up = np.minimum(up, np.where(np.isfinite(dg), dg, 1e9) * STEEP)
    for v in np.arange(.5, up.max() + .3, .3):
        src = np.nonzero(up >= v)[0]
        up = np.maximum(up, v - STEEP * dijkstra(m, indices=src, min_only=True, limit=v / STEEP + 1))
    up[ground] = 0
    h = up
    return {i: (line[i][0], h[line[i][1]]) for i in np.nonzero(lift)[0] if h[line[i][1]].max() > .25}


def load():
    cache = f"{CACHE}/roads.pkl"
    if os.path.exists(cache) and os.path.getmtime(cache) > os.path.getmtime(__file__):
        return pickle.load(open(cache, "rb"))
    s = segments()
    deck = deck_heights(s)
    names = [clean_name(x) for x in s["name"]]
    roads = []
    for i in range(len(names)):
        c, h = deck.get(i, (None, None))
        if c is None:
            c = shapely.get_coordinates(shapely.simplify(s["g"][i], .35))
        c = np.round(c * 10).astype(int)
        if len(c) > 2:  # no repeated points
            k = np.r_[True, np.any(np.diff(c, axis=0) != 0, axis=1)]
            k[-1] = True
            c, h = c[k], None if h is None else h[k]
        flip = s["dir"][i] == "TF"
        roads.append([int(s["cls"][i]), round(s["w"][i] * 5), int(s["dir"][i] in ("TF", "FT")) | (ELEVATED if h is not None else 0), names[i],
                      c[::-1] if flip else c, h if h is None else np.maximum(0, np.round((h[::-1] if flip else h) * 10)).astype(int),
                      (s["lt"][i], s["lf"][i]) if flip else (s["lf"][i], s["lt"][i])])
    # merge through nodes where exactly two alike segments meet
    ends = {}
    for i, r in enumerate(roads):
        for e in (0, -1):
            ends.setdefault((*r[4][e], r[6][e]), []).append(i)
    alive = [True] * len(roads)
    for p, ids in ends.items():
        if len(ids) != 2 or ids[0] == ids[1]:
            continue
        i, j = ids
        a, b = roads[i], roads[j]
        if a[:4] != b[:4] or len(a[4]) + len(b[4]) > 200:
            continue
        rev = lambda r: [*r[:4], r[4][::-1], None if r[5] is None else r[5][::-1], r[6][::-1]]
        if (*a[4][-1], a[6][-1]) != p:
            a = rev(a) if not a[2] & 1 else None
        if a is None:  # one way: try the other order
            a, b, i, j = b, roads[i], j, i
            if (*a[4][-1], a[6][-1]) != p:
                continue
        if (*b[4][0], b[6][0]) != p:
            if b[2] & 1:
                continue
            b = rev(b)
        if a[2] & 2 and abs(a[5][-1] - b[5][0]) > 2:
            continue
        new = [*a[:4], np.r_[a[4], b[4][1:]], None if a[5] is None else np.r_[a[5], b[5][1:]], (a[6][0], b[6][1])]
        roads[i], alive[j] = new, False
        q = (*new[4][-1], new[6][1])
        ends[q] = [i if k == j else k for k in ends[q]]
    roads = [r for r, a in zip(roads, alive) if a]
    print(f"roads {len(names)} -> {len(roads)}, elevated {sum(r[2] >> 1 for r in roads)}, points {sum(len(r[4]) for r in roads)}", flush=True)
    pickle.dump(roads, open(cache, "wb"))
    return roads


if __name__ == "__main__":
    r = load()
    print(np.bincount([x[0] for x in r]), sorted({x[3] for x in r})[::400])
    up = {}
    for x in r:
        if x[2] & 2:
            d = np.maximum(np.hypot(*np.diff(x[4], axis=0).T), 1)
            a = up.setdefault(x[3], [0, 0, 0])
            a[0], a[1], a[2] = max(a[0], x[5].max() / 10), max(a[1], (abs(np.diff(x[5])) / d).max()), a[2] + d.sum() / 10
    for k, v in sorted(up.items(), key=lambda q: -q[1][2])[:70]:
        print(f"{k:40} max {v[0]:5.1f} m  slope {v[1]:.3f}  {v[2]:7.0f} m")
