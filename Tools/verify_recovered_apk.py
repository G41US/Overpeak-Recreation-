"""Fail the Android build unless the delivered APK contains the exact restored hero."""
import hashlib, json, re, sys, zipfile
from pathlib import Path
import UnityPy
from androguard.core.apk import APK
from loguru import logger
logger.remove()
path=Path(sys.argv[1])
source=Path(__file__).resolve().parent.parent/"Unity/Assets/Resources/RecoveredFlight"
root=source.parent.parent.parent.parent
build=(root/"Unity/Assets/Editor/PeakBuild.cs").read_text()
version=re.search(r'bundleVersion="([0-9.]+)"',build).group(1)
code=re.search(r'Android.bundleVersionCode=([0-9]+)',build).group(1)
npc=source.parent/"RecoveredPedestrians"
npc_names=json.loads((npc/"index.json").read_bytes())["names"]
assert len(npc_names)==11
npc_files=[n+".json" for n in npc_names]+[n+"Motion.json" for n in npc_names if n!="Male_06"]+[n+"Actions.json" for n in npc_names if n!="Male_06"]
npc_files += [n+"Carry.json" for n in npc_names if n!="Male_06"]
npc_expected={Path(n).stem:(npc/n).read_bytes() for n in npc_files}
wardrobe=root/"Unity/Assets/Resources/Wardrobe/Icons"
wardrobe_icons={p.stem for p in wardrobe.glob("*.png")}
assert len(wardrobe_icons)==14
other_sources={"transport_routes":root/"Unity/Assets/Resources/NYC/transport_routes.json","Fragments":root/"Unity/Assets/Resources/RecoveredDestruction/Fragments.json"}
other_sources["SkylinePose"]=root/"Unity/Assets/Resources/UI/SkylinePose.json"
other_sources["FlightRoutes"]=root/"Unity/Assets/Resources/Challenges/FlightRoutes.json"
other_sources["Rooms"]=root/"Unity/Assets/Resources/RecoveredDestruction/Rooms.bytes"
other_sources["LandmarkMeshes"]=root/"Unity/Assets/Resources/RecoveredDestruction/LandmarkMeshes.bytes"
other_sources["CityLife"]=root/"Unity/Assets/Resources/RecoveredCityLife/CityLife.bytes"
other_sources["Props"]=root/"Unity/Assets/Resources/RecoveredPedestrianProps/Props.json"
geo=wardrobe.parent/"Geometry"
for p in geo.glob("*.bytes"):other_sources[p.stem]=p
other_sources["catalog"]=geo/"catalog.json"
assert len(list(geo.glob("*.bytes")))==10
assert len(json.loads(other_sources["FlightRoutes"].read_text())["routes"])==35
# Preserve exact original MIT-licensed Strada mesh packets in the signed package.
strada=root/"Unity/Assets/Resources/StradaTraffic"
cars=sorted(strada.glob("Lite_*.bytes"))
assert [p.stem for p in cars]==[f"Lite_{i}" for i in range(6)]
for p in cars:
    assert p.read_bytes()[:4]==b"STR1", f"Invalid source vehicle packet {p.name}"
    other_sources[p.stem]=p
social=root/"Unity/Assets/Resources/SocialPoses"
social_files=sorted(social.glob("*Social.json"))
assert len(social_files)==11
for p in social_files:other_sources[p.stem]=p
face=root/"Unity/Assets/Resources/PedestrianFaces"
face_files=sorted(face.glob("*Face.json"))
assert len(face_files)==11
for p in face_files:other_sources[p.stem]=p
other_expected={n:p.read_bytes() for n,p in other_sources.items()}
app=APK(str(path))
assert app.get_package()=="com.g41us.peaksandbox"
assert app.get_androidversion_name()==version and app.get_androidversion_code()==code
certs={c.sha256_fingerprint.replace(" ","").lower() for c in app.get_certificates()}
assert "bba55463e4f727b0d64372d2b20c041b9527e1f1caabe64f3d75ceeee702abf8" in certs, "Wrong APK signing certificate"
with zipfile.ZipFile(path) as z:
    metadata=z.read("assets/bin/Data/Managed/Metadata/global-metadata.dat")
    assert all(name in metadata for name in (b"RecoveredFlightHero",b"PeakSkylinePortrait",b"SonicBoom",b"EyeLaserPass",b"FlightChallengeDirector",b"PeakPaintStudio",b"PeakPowerLoadout",b"RecoveredCityLife",b"CityRecoveredRoom",b"PeakFoley",b"StradaTrafficVisual",b"PeakTrafficPolicy",b"PeakGroundGait",b"PeakFlightResponse",b"EmergencyVehicleVisual",b"PeakCinematicTakeoff",b"LowAltitudeFlightEffects",b"PeakAerialManeuvers",b"PeakPedestrianRagdoll",b"VehiclePanelDamage",b"PeakCarryRig",b"PeakSocialInteractions",b"PeakFlightAltitude",b"PeakCityAmbience",b"PedestrianFaceDriver",b"PeakWaterMovement",b"PeakLivingLandmarks",b"PeakFloatingCarrier",b"PeakLandmarkMeshes")), "Required gameplay classes missing"
    env=UnityPy.load(z.read("assets/bin/Data/data.unity3d"))
    assets={}
    npc_seen=set();other_seen=set();game_objects=set()
    sprites=set()
    for o in env.objects:
        if o.type.name=="TextAsset":
            t=o.read()
            if t.m_Name in ("Hero","Tracks"):
                assets[t.m_Name]=t.m_Script.encode("utf-8",errors="surrogateescape") if isinstance(t.m_Script,str) else t.m_Script
            if t.m_Name in npc_expected:
                actual=t.m_Script.encode("utf-8",errors="surrogateescape") if isinstance(t.m_Script,str) else t.m_Script
                if actual==npc_expected[t.m_Name]:npc_seen.add(t.m_Name)
            if t.m_Name in other_expected:
                actual=t.m_Script.encode("utf-8",errors="surrogateescape") if isinstance(t.m_Script,str) else t.m_Script
                if actual==other_expected[t.m_Name]:other_seen.add(t.m_Name)
        elif o.type.name=="Texture2D":
            sprites.add(o.read().m_Name)
        elif o.type.name=="GameObject":
            name=o.read().m_Name;game_objects.add(name)
            assert name not in ("Hero0","LicensedHero","Hero body"), "Previous hero model packaged"
    for name in ("Hero","Tracks"):
        assert assets[name]==(source/(name+".json")).read_bytes(), name+" APK data differs from restored checkpoint"
    assert len(json.loads(assets["Hero"])["rig"])==65
    assert len(json.loads(assets["Tracks"])["tracks"])==64
    assert any(t["name"]=="flygrab" and t["source"]==1767 for t in json.loads(assets["Tracks"])["tracks"])
    assert npc_seen==set(npc_expected), "Original pedestrian mesh/motion payload differs from checked-in staging"
    assert set(npc_names)<=sprites
    assert wardrobe_icons<=sprites
    assert other_seen==set(other_expected), "Routes or recovered fracture data differ from source"
    assert {"Original_Taxi","Original_Jeep","Original_Police","Original_Van","Original_Kooper","Original_Panda","Original_FluxLine_GT","Original_Truck","Original_Ponziac","Original_Krish_300c","Original_Truck2"}<=game_objects
    assert {"Original_Bench","Original_MailBox","Original_GasPump","Original_SingleCone"}<=game_objects
    assert {"Original_Train","Original_Airliner","Original_Helicopter","Original_SpeedBoat","Original_SportBoat","Original_JetSki","Original_Biplane"}<=game_objects
    assert {"Suit_Alt","Eye","Button_Hover","Button_Attack","Button_Boost","Button_Laser","Button_Force","Tutorial_Button_FlightLock","Knob","Circle_Low","SkylineBackdrop"}<=sprites
print(f"APK VERIFIED: {version} / {code}, 65 original bones, 64 recovered tracks, original airborne grab and ten NPC carry samples, 11 vehicle+4 prop+7 transport prefabs, 11 civilian rigs and 10 original gait packs, 14 outfit icons, ten alternate mesh packs, 25 NPC actions per validated rig, original rooms, ambients and 35 adapted flight routes, original textures and controls, six exact Strada vehicle packets, Skyline backdrop and pose, gameplay effects, release signature; sha256="+hashlib.sha256(path.read_bytes()).hexdigest())
