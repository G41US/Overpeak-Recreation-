#!/usr/bin/env python3
"""Install only the R5/R6 recovered hero and flight samples into Claude's NYC project."""
from pathlib import Path
import hashlib, json, tempfile, zipfile, math
from recovered_pose_extras import add_extra_tracks

ROOT = Path(__file__).resolve().parent.parent
PACKS = ROOT / "AssetPacks"
TARGET = ROOT / "Unity/Assets/Resources/RecoveredFlight"
REQUIRED = {"idle":1911,"run":1729,"hover":1907,"takeoff":1897,"flight":1891,
            "turn":1904,"hardturn":1913,"turbo":1875,"brake":1912,"heavybrake":2203,
            "land":1903,"fall":1728,"boost":1867}
name = "Unity-R5.zip"
hashes = {filename: digest for digest,filename in (line.split() for line in (PACKS/"SHA256SUMS").read_text().splitlines())}
parts = sorted(PACKS.glob(name+".part-*"))
if not parts: raise RuntimeError("Missing checkpoint chunks")
with tempfile.TemporaryDirectory() as tmp:
    archive = Path(tmp)/name
    h=hashlib.sha256()
    with archive.open("wb") as out:
        for part in parts:
            data=part.read_bytes(); h.update(data); out.write(data)
    if h.hexdigest() != hashes[name]: raise RuntimeError("Checkpoint SHA-256 mismatch")
    with zipfile.ZipFile(archive) as z:
        hero = z.read("Project/Assets/Resources/RecoveredHero.json")
        model=json.loads(hero)
        if len(model["rig"])!=65 or {p["name"] for p in model["parts"]}!={"Skin","Hair","Torso","HeroCape"}:
            raise RuntimeError("Unexpected recovered hero")
        for i,bone in enumerate(model["rig"]):
            if not -1 <= bone["parent"] < i or len(bone["p"])!=3 or len(bone["r"])!=4: raise RuntimeError("Invalid rig")
        for p in model["parts"]:
            n=len(p["pos"])//3
            if len(p["norm"])!=n*3 or len(p["uv"])!=n*2 or len(p["weights"])!=n*4 or len(p["bones"])!=n*4 or sum(p["cuts"])!=len(p["tri"]) or max(p["tri"])>=n or max(p["bones"])>=65:
                raise RuntimeError("Invalid recovered geometry "+p["name"])
        tracks=json.loads(z.read("Project/ReferenceAssets/FlightTracks.json"))
        if set(tracks)!=set(REQUIRED): raise RuntimeError("Incorrect pose tracks")
        for k,t in tracks.items():
            if t["source"]!=REQUIRED[k] or t["frames"]<2 or t["duration"]<=0 or len(t["rotations"])!=t["frames"]*66*4: raise RuntimeError("Incorrect track "+k)
            for i in range(0,len(t["rotations"]),4):
                if abs(sum(x*x for x in t["rotations"][i:i+4])-1)>.01: raise RuntimeError("Invalid sampled quaternion")
        tracks=add_extra_tracks(z,model,tracks)
        TARGET.mkdir(parents=True,exist_ok=True)
        (TARGET/"Hero.json").write_bytes(hero)
        (TARGET/"Tracks.json").write_text(json.dumps({"tracks":[{"name":k,**t} for k,t in tracks.items()]},separators=(",",":")),encoding="utf-8")
        for filename in ("Suit_Alt.png","Eye.png"):
            (TARGET/filename).write_bytes(z.read("Project/Assets/Resources/OriginalTextures/"+filename))
        controls=TARGET/"Controls";controls.mkdir(exist_ok=True)
        for filename in ("Button_Hover.png","Button_Attack.png","Button_Boost.png","Button_Laser.png","Button_Force.png","Tutorial_Button_FlightLock.png","Knob.png","Circle_Low.png"):
            (controls/filename).write_bytes(z.read("Project/Assets/Resources/Controls/"+filename))
        print("Recovered original touch sprites:",len(list(controls.glob("*.png"))))
        print("Recovered original mesh:",len(model["rig"]),"bones,",sum(len(p["pos"])//3 for p in model["parts"]),"vertices;",len(tracks),"tracks,",sum(t["frames"] for t in tracks.values()),"sampled frames; suit and eyes restored.")
        print("Source clips:",", ".join(f"{k}={t['source']}" for k,t in tracks.items()))
