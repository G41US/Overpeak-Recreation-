"""Fail the Android build unless the delivered APK contains the exact restored hero."""
import hashlib, json, re, sys, zipfile
from pathlib import Path
import UnityPy
from androguard.core.apk import APK
from loguru import logger
logger.remove()
path=Path(sys.argv[1])
source=Path(__file__).resolve().parent.parent/"Unity/Assets/Resources/RecoveredFlight"
app=APK(str(path))
assert app.get_package()=="com.g41us.peaksandbox"
build=(Path(__file__).resolve().parent.parent/"Unity/Assets/Editor/PeakBuild.cs").read_text()
version,code=re.search(r'bundleVersion="([^"]+)";PlayerSettings\.Android\.bundleVersionCode=(\d+)',build).groups()
assert (app.get_androidversion_name(),app.get_androidversion_code())==(version,code), "Wrong version"
certs={c.sha256_fingerprint.replace(" ","").lower() for c in app.get_certificates()}
assert "bba55463e4f727b0d64372d2b20c041b9527e1f1caabe64f3d75ceeee702abf8" in certs, "Wrong APK signing certificate"
with zipfile.ZipFile(path) as z:
    assert b"RecoveredFlightHero" in z.read("assets/bin/Data/Managed/Metadata/global-metadata.dat")
    env=UnityPy.load(z.read("assets/bin/Data/data.unity3d"))
    assets={}
    sprites=set()
    for o in env.objects:
        if o.type.name=="TextAsset":
            t=o.read()
            if t.m_Name in ("Hero","Tracks"):
                assets[t.m_Name]=t.m_Script.encode("utf-8") if isinstance(t.m_Script,str) else t.m_Script
        elif o.type.name=="Texture2D":
            sprites.add(o.read().m_Name)
        elif o.type.name=="GameObject":
            assert o.read().m_Name not in ("Hero0","LicensedHero","Hero body"), "Previous hero model packaged"
    for name in ("Hero","Tracks"):
        assert assets[name]==(source/(name+".json")).read_bytes(), name+" APK data differs from restored checkpoint"
    assert len(json.loads(assets["Hero"])["rig"])==65
    assert len(json.loads(assets["Tracks"])["tracks"])==15
    assert {"Suit_Alt","Eye","Button_Hover","Button_Attack","Button_Boost","Button_Laser","Button_Force","Tutorial_Button_FlightLock","Knob","Circle_Low"}<=sprites
print("APK VERIFIED: "+version+" / "+code+", 65 original bones, 15 exact tracks, original textures and controls, release signature; sha256="+hashlib.sha256(path.read_bytes()).hexdigest())
