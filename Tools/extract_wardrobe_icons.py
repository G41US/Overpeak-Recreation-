"""Export only original suit reference icons from an owner-supplied 0.72 XAPK.
Requires UnityPy==1.26.3 and pillow. No game audio/video/code is extracted."""
import argparse, hashlib, io, zipfile
from pathlib import Path
import UnityPy

ICONS={
    "default":(3136,"Classic_Icon"),"blank":(3124,"Blank_Icon"),"bleak":(3094,"Bleak_Icon"),
    "conqueror":(3104,"Conqueror_Icon"),"cosmic":(3141,"Cosmic_Icon"),"doomed":(3102,"Doomed_Icon"),
    "jfieldway":(3122,"JFieldway_Icon"),"mightypeak":(3130,"MightyPeak_Icon"),"outlander":(3121,"Outlander_Icon"),
    "peak2099":(3118,"Peak2099_Icon"),"peakburn":(3133,"PeakBurn_Icon"),"peakclause":(3112,"PeakClause_Icon"),
    "peakunit01":(3079,"PeakUnit01_Icon"),"rogue":(3131,"Rogue_Icon"),
}
def main():
    p=argparse.ArgumentParser();p.add_argument("xapk",type=Path);p.add_argument("--out",type=Path,default=Path(__file__).resolve().parent.parent/"Unity/Assets/Resources/Wardrobe/Icons");a=p.parse_args()
    with zipfile.ZipFile(a.xapk) as x:
        with zipfile.ZipFile(io.BytesIO(x.read("com.rusergames.overpeak.apk"))) as z:
            e=UnityPy.load(z.read("assets/bin/Data/data.unity3d"))
    objects={x.path_id:x for x in e.objects if x.assets_file.name=="resources.assets" and x.type.name=="Sprite"}
    a.out.mkdir(parents=True,exist_ok=True)
    checks=[]
    for id,(objid,name) in ICONS.items():
        o=objects[objid].read()
        assert o.m_Name==name,(id,o.m_Name,name)
        img=o.image.convert("RGBA")
        img.thumbnail((192,192));path=a.out/(id+".png");img.save(path)
        checks.append(f"{hashlib.sha256(path.read_bytes()).hexdigest()}  {path.name}")
        print(name,objid,img.size)
    # Keep checksum outside imported icon folder; Unity doesn't need the manifest at runtime.
    (a.out.parent/"IconSHA256.txt").write_text("\n".join(checks)+"\n")
if __name__=="__main__":main()
