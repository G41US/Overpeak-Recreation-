import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path("Assets/Resources/RealWorld")
VERSION = "0.9.0"

def models():
    # Clothed fictional adult presets; no external portraits or proprietary game art.
    for role, preset, age in [
        ("Hero0","The Soldier",30), ("Civilian0","The Adventurer",26), ("Civilian1","The Adventurer",43), ("Civilian2","The Soldier",31)
    ]:
        out=ROOT/"Generated"/role
        out.mkdir(parents=True,exist_ok=True)
        target=out/(role+".fbx")
        if target.exists(): continue
        work=Path("asset-export")/role
        work.mkdir(parents=True,exist_ok=True)
        params=work/"character.json"
        colors={"Hero":"#153d91","Hero0":"#153d91","Hero1":"#252b3b","Hero2":"#8c1729","Hero3":"#08705f"}
        custom={"name":role,"ageYears":age}
        if role in ("Hero","Hero0"):
            custom.update({"gender":1,"muscle":.95,"weight":.45})
        if role!="Enemy" and not role.startswith("Civilian"):
            # Use validated clothing identifiers from the exported source presets.
            color=colors[role]
            custom.update({"muscle":.95 if role in ("Hero","Hero0") else .78,"top":"fatigue_shirt","bottom":"fatigue_pants","shoes":"combat_boots",
                "garmentStyles":{"fatigue_shirt":{"pattern":"solid","color":color},"fatigue_pants":{"pattern":"solid","color":"#252b37"}}})
        if role in ("Hero","Hero0"):
            # Generate a full underlying skinned mesh, then apply the opaque fitted suit
            # in Blender before the FBX reaches Unity. No unclothed model is used in game.
            custom.update({"gender":1,"muscle":.95,"weight":.48,"height":.68,"hair":"short02","hairTint":"#17151a",
                "facialHair":"none","outfit":"none","top":"none","bottom":"none","shoes":"combat_boots",
                "accessories":[],"carry":"none","garmentStyles":{}})
        if role=="Civilian2":
            # the soldier's body in plain street clothes
            custom.update({"top":"fatigue_shirt","bottom":"fatigue_pants","shoes":"combat_boots","garmentStyles":{"fatigue_shirt":{"pattern":"solid","color":"#70808c"},"fatigue_pants":{"pattern":"solid","color":"#2b3038"}}})
        if role.startswith("Civilian"):
            custom.update({"gender":0 if role=="Civilian1" else 1,"muscle":.3 if role=="Civilian1" else .48,"weight":.42 if role=="Civilian0" else .6,"accessories":[],"carry":"none"})
        params.write_text(json.dumps({"kind":"ara-character","version":1,"preset":preset,"params":custom}),encoding="utf-8")
        subprocess.run(["npx","--yes","ara3d@"+VERSION,"export","--params",str(params),"--formats","fbx,zip","--detail",("low" if role=="Enemy" else "medium"),"--animations","idle,walk,run,jump,punch,punch_combo,skydive","--out",str(work)],check=True)
        candidates=list(work.rglob("*.fbx"))
        if len(candidates)!=1: raise RuntimeError(f"Expected one FBX for {role}, found {len(candidates)}")
        fbx=candidates[0]
        if fbx.stat().st_size<1024: raise RuntimeError("Invalid FBX")
        # Preserve external textures/materials and the export license bundle.
        for item in fbx.parent.iterdir():
            if item==fbx:continue
            if item.suffix.lower() in (".json",".zip",".glb",".fbx"):continue
            if item.is_dir():shutil.copytree(item,out/item.name,dirs_exist_ok=True)
            elif item.suffix.lower() in (".png",".jpg",".jpeg",".tga",".txt",".md"):shutil.copy2(item,out/item.name)
        shutil.copy2(fbx,target)
        zips=list(work.rglob("*.zip"))
        if zips:shutil.copy2(zips[0],out/"SourceAndLicense.zip")
        (out/"AssetSource.txt").write_text("Ara 3D Gen "+VERSION+"; MakeHuman CC0 assets; CMU Graphics Lab Motion Capture Database, NSF EIA-0196217. https://github.com/olatunde85/3d-gen\n",encoding="utf-8")
        print(role,target.stat().st_size,"bytes")
if __name__=="__main__":models()
