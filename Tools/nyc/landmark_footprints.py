"""True footprints of famous buildings and the big bridges' centrelines, for whoever models them by hand.
Writes CACHE/landmark_footprints.json."""
import json
import numpy as np, pyarrow.parquet as pq, shapely
from fetch import CACHE, KX, KZ, LAT0, LON0

POINTS = {  # lat, lon inside the building
    "Empire State Building": (40.74844, -73.98566), "Chrysler Building": (40.75162, -73.97550),
    "One World Trade Center": (40.71300, -74.01317), "Flatiron Building": (40.74106, -73.98970),
    "30 Rockefeller Plaza": (40.75898, -73.97935), "UN Secretariat": (40.74890, -73.96800),
    "MetLife Building": (40.75352, -73.97662), "432 Park Avenue": (40.76165, -73.97180),
    "111 West 57th Street": (40.76472, -73.97755), "Central Park Tower": (40.76636, -73.98095),
    "One Vanderbilt": (40.75297, -73.97857), "Woolworth Building": (40.71242, -74.00815),
    "Statue of Liberty": (40.68925, -74.04450), "Citigroup Center": (40.75845, -73.97027),
    "30 Hudson Yards": (40.75395, -74.00075), "Yankee Stadium": (40.82920, -73.92640),
    "Citi Field": (40.75710, -73.84580), "Barclays Center": (40.68265, -73.97540),
    "Madison Square Garden": (40.75050, -73.99340), "Grand Central Terminal": (40.75272, -73.97722),
    "St Patrick's Cathedral": (40.75850, -73.97600), "New York Public Library": (40.75318, -73.98225),
    "Solomon R. Guggenheim Museum": (40.78300, -73.95900)}
BRIDGES = ["BROOKLYN BRG", "MANHATTAN BRG", "WILLIAMSBURG BRG", "QUEENSBORO BRG", "GEORGE WASHINGTON BRG", "VERRAZZANO BRG",
           "VERRAZANO", "ROBERT F KENNEDY", "RFK", "TRIBOROUGH", "WHITESTONE BRG", "THROGS NECK BRG", "HENRY HUDSON BRG", "GOETHALS",
           "BAYONNE", "OUTERBRIDGE", "KOSCIUSZKO", "HELL GATE", "MARINE PARKWAY", "CROSS BAY", "PULASKI BRG"]


def main():
    t = pq.read_table(f"{CACHE}/bld.parquet").to_pandas()
    t["name"] = t.name.fillna("")
    g = shapely.from_wkb(t.g)
    tree = shapely.STRtree(g)
    h = t.height_roof.astype(float).fillna(0).to_numpy() * .3048
    h[t.bin == "1085630"] = 246.3  # MetLife: the dataset holds its podium height
    out = {"buildings": [], "bridges": []}
    for name, (lat, lon) in POINTS.items():
        p = shapely.Point((lon - LON0) * KX, (lat - LAT0) * KZ)
        near = tree.query(p, "dwithin", 45)
        # the tallest-largest building within 45 m, strongly preferring the one under the point
        i = max(near, key=lambda i: shapely.area(g[i]) ** .5 * (h[i] + 5) * (20 if shapely.distance(g[i], p) < 1 else 1))
        c = shapely.centroid(g[i])
        out["buildings"].append({"name": name, "bin": int(t.bin[i]), "height": round(h[i], 2), "dataset_name": t.name[i],
                                 "x": round(c.x, 2), "z": round(c.y, 2), "area": round(shapely.area(g[i]), 1),
                                 "rings": [[[round(a, 2), round(b, 2)] for a, b in r.coords]
                                           for part in g[i].geoms for r in (part.exterior, *part.interiors)]})
        print(f"{name:30} {t.bin[i]} {h[i]:6.1f} m {shapely.area(g[i]):8.0f} m2 ({c.x:.0f},{c.y:.0f}) {t.name[i]}")
    c = pq.read_table(f"{CACHE}/center.parquet").to_pandas()
    cg = shapely.from_wkb(c.g)
    names = c.full_street_name.fillna("")
    for n in sorted(set(x for x in names if any(b in x for b in BRIDGES))):
        m = ((names == n) & c.rw_type.isin(["3"])).to_numpy()
        if not m.any():
            continue
        merged = shapely.line_merge(shapely.union_all(cg[m]))
        lines = [[[round(a, 2), round(b, 2)] for a, b in l.coords] for l in shapely.get_parts(merged)]
        out["bridges"].append({"name": n, "width": float(c.streetwidth[m].astype(float).median() or 0) * .3048, "lines": lines})
        print(n, len(lines), round(shapely.length(merged)))
    json.dump(out, open(f"{CACHE}/landmark_footprints.json", "w"))


if __name__ == "__main__":
    main()
