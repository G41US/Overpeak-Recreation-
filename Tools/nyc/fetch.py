"""Download the NYC Open Data and Overture sources into the cache and convert them to parquet in world metres.
Usage: python3 fetch.py   (safe to rerun: finished pages are kept)"""
import glob, json, os, time, urllib.parse, urllib.request
from concurrent.futures import ThreadPoolExecutor
import duckdb, numpy as np, pyarrow as pa, pyarrow.parquet as pq, shapely

CACHE = os.environ.get("NYC_CACHE", os.path.expanduser("~/nyc-cache"))
LAT0, LON0 = 40.7580, -73.9855
KX, KZ = 111320 * np.cos(np.radians(LAT0)), 110540.0
SOCRATA = "https://data.cityofnewyork.us/resource/"
# name: (dataset, columns, filter, page size)
JOBS = {
    "boro": ("gthc-hcne", "the_geom,boroname", "", 10),
    "parks": ("enfh-gkve", "multipolygon as the_geom,signname,typecategory", "", 500),
    "hydro": ("pjs3-c3z5", "the_geom,name,sub_code", "", 500),
    "pier": ("6hbv-tek4", "the_geom,sub_code", "", 2000),
    "plaza": ("ue2e-9jm2", "the_geom,sub_code", "", 5000),
    "openp": ("y6ja-fw4f", "the_geom,park_name,sub_code", "", 10000),
    "openo": ("b7j8-z8a7", "the_geom,name,sub_featur as sub_code", "", 5000),
    "median": ("ees7-4ufv", "the_geom,sub_code", "", 10000),
    "tstruct": ("r9cu-9r7b", "the_geom,sub_code", "", 5000),
    "center": ("inkn-q76z", "the_geom,physicalid,rw_type,trafdir,streetwidth,from_level_code,to_level_code,"
               "full_street_name,number_travel_lanes,boroughcode,nonped", "", 20000),
    "road": ("i36f-5ih7", "the_geom,sub_code", "", 10000),
    "bld": ("5zhs-2jue", "the_geom,name,bin,base_bbl,mappluto_bbl,construction_year,feature_code,height_roof", "", 40000),
    "tree": ("uvpi-gqnh", "latitude,longitude,tree_dbh", "status='Alive'", 50000),
    "pluto": ("64uk-42ks", "bbl,bldgclass,landuse,yearbuilt,numfloors,ownertype,ownername,comarea,resarea,"
              "officearea,retailarea,zipcode,histdist,landmark,numbldgs,proxcode", "", 50000),
}


def url(ds, ext, **q):
    return f"{SOCRATA}{ds}.{ext}?" + urllib.parse.urlencode({f"${k}": v for k, v in q.items() if v != ""})


def page(job):
    path, u = job
    if os.path.exists(path):
        return
    for attempt in range(8):
        try:
            data = urllib.request.urlopen(u, timeout=600).read()
            break
        except OSError as e:
            if attempt == 7:
                raise
            print("retry", path, e, flush=True)
            time.sleep(3 * attempt + 2)
    with open(path + ".tmp", "wb") as f:
        f.write(data)
    os.replace(path + ".tmp", path)


def project(wkt):
    g = shapely.from_wkt(wkt, on_invalid="ignore")
    return shapely.transform(g, lambda p: (p - (LON0, LAT0)) * (KX, KZ))


def socrata():
    todo = []
    for n, (ds, sel, wh, size) in JOBS.items():
        if os.path.exists(f"{CACHE}/{n}.parquet"):
            continue
        total = int(json.load(urllib.request.urlopen(url(ds, "json", select="count(*) as n", where=wh)))[0]["n"])
        todo += [(f"{CACHE}/raw/{n}_{o:08d}.csv", url(ds, "csv", select=sel, where=wh, limit=size, offset=o, order=":id"))
                 for o in range(0, total, size)]
    with ThreadPoolExecutor(6) as ex:
        list(ex.map(page, todo))
    db = duckdb.connect()
    db.execute("set threads=1")
    for n in JOBS:
        if os.path.exists(f"{CACHE}/{n}.parquet"):
            continue
        out = None
        for f in sorted(glob.glob(f"{CACHE}/raw/{n}_*.csv")):
            t = db.sql(f"select * from read_csv('{f}', header=true, all_varchar=true, max_line_size=90000000, parallel=false)").to_arrow_table()
            if "the_geom" in t.column_names:
                g = project(t["the_geom"].to_numpy(zero_copy_only=False))
                t = t.drop(["the_geom"]).append_column("g", pa.array(shapely.to_wkb(g), pa.binary()))
            t = t.cast(pa.schema([(c, pa.binary() if c == "g" else pa.string()) for c in t.column_names]))
            out = out or pq.ParquetWriter(f"{CACHE}/{n}.tmp", t.schema)
            out.write_table(t)
        out.close()
        os.replace(f"{CACHE}/{n}.tmp", f"{CACHE}/{n}.parquet")
        print(n, pq.read_metadata(f"{CACHE}/{n}.parquet").num_rows, flush=True)


def overture():
    db = duckdb.connect()
    db.execute("install httpfs; load httpfs; install spatial; load spatial; set s3_region='us-west-2'; set memory_limit='1500MB'")
    root = "s3://overturemaps-us-west-2/release/2026-12-16.0/"
    box = "bbox.xmin<-73.69 and bbox.xmax>-74.27 and bbox.ymin<40.93 and bbox.ymax>40.48"
    for out, src, cols, extra in [
            ("ov_part", "theme=buildings/type=building_part", "building_id,height,min_height,roof_shape,roof_height,is_underground", ""),
            ("ov_bld", "theme=buildings/type=building", "id,height,num_floors,has_parts,names.primary as name", "and (has_parts or height>60)"),
            ("ov_water", "theme=base/type=water", "subtype,class,names.primary as name", ""),
            ("ov_path", "theme=transportation/type=segment", "class,subclass",
             "and class in ('footway','path','steps','pedestrian','cycleway','track') and coalesce(subclass,'') not in ('sidewalk','crosswalk')"),
            ("ov_land", "theme=base/type=land", "subtype,class", "and class<>'land'"),
            ("ov_use", "theme=base/type=land_use", "subtype,class,names.primary as name", "")]:
        if os.path.exists(f"{CACHE}/{out}.parquet"):
            continue
        t = db.sql(f"select {cols}, st_aswkb(geometry) g from read_parquet('{root}{src}/*') where {box} {extra}").to_arrow_table()
        g = shapely.transform(shapely.from_wkb(t["g"].to_numpy(zero_copy_only=False)), lambda p: (p - (LON0, LAT0)) * (KX, KZ))
        pq.write_table(t.drop(["g"]).append_column("g", pa.array(shapely.to_wkb(g), pa.binary())), f"{CACHE}/{out}.parquet")
        print(out, len(t), flush=True)


if __name__ == "__main__":
    os.makedirs(f"{CACHE}/raw", exist_ok=True)
    socrata()
    overture()
