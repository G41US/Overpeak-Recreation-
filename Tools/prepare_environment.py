"""Download optional CC0 city artwork from its publishers and convert GLBs using Blender."""
import io, shutil, subprocess, urllib.request, urllib.parse, zipfile, time, json, struct, posixpath
from pathlib import Path
ROOT=Path("Assets/Resources/Environment")
SRC=ROOT/"Sources"
def get(url):
    for attempt in range(3):
        try:
            with urllib.request.urlopen(urllib.request.Request(url,headers={"User-Agent":"PeakSandbox/0.3 (GitHub CI)"}),timeout=40) as r:
                data=r.read(35*1024*1024+1)
            if len(data)>35*1024*1024: raise RuntimeError("Asset too large")
            return zipfile.ZipFile(io.BytesIO(data))
        except Exception:
            if attempt==2: raise
            time.sleep(2**attempt)
def material(asset,label):
    root=ROOT/"Surfaces";root.mkdir(parents=True,exist_ok=True)
    with get("https://ambientcg.com/get?file="+asset+"_1K-JPG.zip") as z:
        for token,suffix in [("_Color.","Color"),("_NormalGL.","Normal")]:
            files=[n for n in z.namelist() if token.lower() in n.lower()]
            if not files: raise RuntimeError(asset+" missing "+suffix)
            ext=Path(files[0]).suffix.lower()
            (root/(label+suffix+ext)).write_bytes(z.read(files[0]))
    print("Licensed CC0 surface ready:",asset,flush=True)
def vehicles():
    with get("https://opengameart.org/sites/default/files/kenney_car-kit_3.1.zip") as z:
        files=[n for n in z.namelist() if n.lower().endswith(".glb") and not n.endswith("/")]
        if not files: raise RuntimeError("Car Kit archive has no GLB models")
        chosen=[]
        for term in ["sedan","taxi","suv","truck","van","hatchback","delivery","police"]:
            name=next((n for n in files if term in Path(n).stem.lower() and "wheel" not in n.lower() and "debris" not in n.lower()),None)
            if name and name not in chosen:chosen.append(name)
        if not chosen:chosen=[n for n in files if "wheel" not in n.lower() and "debris" not in n.lower()][:4]
        for i,name in enumerate(chosen[:6]):
            folder=SRC/("Car"+str(i));folder.mkdir(parents=True,exist_ok=True)
            source=folder/"source.glb";raw=z.read(name);source.write_bytes(raw)
            size=struct.unpack_from("<I",raw,12)[0]
            doc=json.loads(raw[20:20+size])
            # The Kenney GLBs refer to an external shared color atlas.
            for im in doc.get("images",[]):
                uri=urllib.parse.unquote(im.get("uri",""))
                if not uri or uri.startswith("data:"):continue
                relative=Path(uri)
                if relative.is_absolute() or ".." in relative.parts:raise RuntimeError("Unsafe image URI")
                exact=posixpath.normpath(posixpath.join(posixpath.dirname(name),uri))
                candidates=[n for n in z.namelist() if n.lower()==exact.lower()]
                if not candidates:candidates=[n for n in z.namelist() if n.lower().endswith("/"+uri.lower())]
                if not candidates:candidates=[n for n in z.namelist() if Path(n).name.lower()==relative.name.lower()]
                if not candidates:raise RuntimeError("Missing external texture "+uri)
                dest=folder/relative;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(z.read(candidates[0]))
                print("Vehicle external texture restored:",uri,flush=True)
            target=folder/"Car.fbx"
            subprocess.run([shutil.which("blender") or "blender","-b","--python-exit-code","1","--python","Tools/blender_reexport.py","--",str(source),str(target),"static"],check=True)
            source.unlink()
            print("CC0 vehicle prepared:",name,flush=True)
        licenses=[n for n in z.namelist() if "license" in Path(n).name.lower() and n.lower().endswith(".txt")]
        if licenses:(ROOT/"KenneyLicense.txt").write_bytes(z.read(licenses[0]))
def detailed_vehicles():
    models=[
      ("BlackSedan","781544459e0c069e93fd903d4bcb32cbbcd73169a61dc66e90f6a8bc2fb5a1e6"),
      ("CompactSUV","c0118492f69ae7890372491a5e76ec428b89544a44a9edd22d7e6d52285fdd39"),
      ("SilverSedan","f25096fa940b1ece067017b70fff6d9dff65aa610aabb08c3015b545d4a9c379"),
      ("YellowTaxi","6b6203883c279bfad13d080cf069b777eb0ae4cc70e04533f9e52360c744ad91"),
      ("TaxiVan","a39f68026f666a03216181bf42196238ec7949e3db6b2d17e5d78650990c49bf")]
    for name,digest in models:
        folder=SRC/("HD"+name);folder.mkdir(parents=True,exist_ok=True)
        source=folder/"source.glb"
        try:
            with urllib.request.urlopen(urllib.request.Request("https://cdn.mint.gg/owned-artifacts/"+digest,headers={"User-Agent":"PeakSandbox/0.5"}),timeout=50) as response:
                data=response.read(20*1024*1024+1)
            if data[:4]!=b"glTF" or len(data)>20*1024*1024:raise RuntimeError("Invalid GLB")
            source.write_bytes(data)
            subprocess.run([shutil.which("blender") or "blender","-b","--python-exit-code","1","--python","Tools/blender_reexport.py","--",str(source),str(folder/"Car.fbx"),"static"],check=True)
            print("Detailed CC0 vehicle prepared:",name,flush=True)
        except Exception as ex:print("Detailed vehicle skipped:",name,ex,flush=True)
        finally:source.unlink(missing_ok=True)
def city_buildings():
    models=[["BrickApartment","brick-apartment-building","35536cb38fec89f572411ad234812675a5af7ce3b8b6b0b5d7a3993dc7bb48bd"],["ArtDecoApartment","art-deco-apartment-building","24aa5a7486e8cb05ebcf73a4b4458ac4a71cf18079bd342b8222380a3417ca5f"],["ModernApartment","modern-apartment-building","6023ae2d514a445951aad8bdb6e796e9c606302a8f38ab305e0a274d6867666a"],["ModernCommercial","modern-commercial-building","3094f93bea5b77c8ff2e29b1de8067310a795b3e6d4f00b5cfbdd3475c5809e5"],["NewYorkBuilding","new-york-city-building","d3bd550b20db24b164ee55b184ad4f99bcd696eb2b3b4254844e94b5ccbd6201"],["RealisticCity","realistic-city-building","45dece1a5ddba598c2d931ff6c5715c9efe5457bd4642381aed5af4e02e15aed"],["VictorianCommercial","victorian-commercial-building","101cf0bd903789d5fe7be449337ad544d6786aa6c120a293e69b263509f41d93"]]
    for name,slug,digest in models:
        folder=SRC/("Building"+name);folder.mkdir(parents=True,exist_ok=True)
        source=folder/"source.glb"
        try:
            with urllib.request.urlopen(urllib.request.Request("https://cdn.mint.gg/owned-artifacts/"+digest,headers={"User-Agent":"PeakSandbox/0.7"}),timeout=50) as response:
                data=response.read(20*1024*1024+1)
            if data[:4]!=b"glTF" or len(data)>20*1024*1024:raise RuntimeError("Invalid building GLB")
            source.write_bytes(data)
            subprocess.run([shutil.which("blender") or "blender","-b","--python-exit-code","1","--python","Tools/blender_reexport.py","--",str(source),str(folder/"Building.fbx"),"static"],check=True)
            (folder/"AssetSource.txt").write_text("CC0: https://mint.gg/free-3d-models/"+slug+"\nGLB SHA identifier: "+digest+"\n")
            print("CC0 detailed building ready:",name,flush=True)
        except Exception as ex:
            print("Building skipped:",name,ex,flush=True)
            shutil.rmtree(folder,ignore_errors=True)
        finally:source.unlink(missing_ok=True)
def service_assets():
    for name,slug,digest,kind in [["ResponsePolice","black-and-white-police-car","4ca9977517ee4cd3c8c1a12a44be9796942fc34b1e3f9334f9b6e0ca58af716c","Car"],["ResponseAmbulance","white-ambulance","cfcac5c511c1bbb21b9449bbd56a5256b29c31762946c5b8ced3b1f7339da50b","Car"],["ResponseFire","red-fire-truck","26d6ce9c917f14b4446d813b0c01326609af064a4d34baee122c195d93793c7a","Car"],["PropHydrant","red-fire-hydrant","7c7b0f2647f055e59b4324bd599a8e9888d602ce231110942cea69c320cd277a","Prop"],["PropBusStop","bus-stop-shelter","135ca8f584c8edbf710d5bb8fcd0940e06cf64cc5926019d4fe48b31e63e1e63","Prop"],["PropDumpster","green-metal-dumpster","ff1b25abc37cfe440878de4a4a06695f2f9c311c59664eb63d0ebc66a59f9b96","Prop"]]:
        folder=SRC/name;folder.mkdir(parents=True,exist_ok=True)
        source=folder/"source.glb"
        try:
            with urllib.request.urlopen(urllib.request.Request("https://cdn.mint.gg/owned-artifacts/"+digest,headers={"User-Agent":"PeakSandbox/0.8"}),timeout=50) as response:
                data=response.read(20*1024*1024+1)
            if data[:4]!=b"glTF" or len(data)>20*1024*1024:raise RuntimeError("Invalid service GLB")
            source.write_bytes(data)
            subprocess.run([shutil.which("blender") or "blender","-b","--python-exit-code","1","--python","Tools/blender_reexport.py","--",str(source),str(folder/(kind+".fbx")),"static"],check=True)
            (folder/"AssetSource.txt").write_text("CC0: https://mint.gg/free-3d-models/"+slug+"\n")
            print("CC0 service asset ready:",name,flush=True)
        except Exception as ex:
            print("Optional service asset skipped:",name,ex,flush=True);shutil.rmtree(folder,ignore_errors=True)
        finally:source.unlink(missing_ok=True)
ROOT.mkdir(parents=True,exist_ok=True)
for asset,label in [("Asphalt001","Asphalt"),("Concrete005","Concrete"),("Bricks059","Brick")]:
    try:material(asset,label)
    except Exception as ex:print("Optional surface unavailable:",ex,flush=True)
try:vehicles()
except Exception as ex:print("Optional vehicles unavailable:",ex,flush=True)
detailed_vehicles()
city_buildings()
service_assets()
(ROOT/"ArtCredits.txt").write_text("ambientCG Asphalt001 and Concrete005 (CC0): https://ambientcg.com/\nKenney Car Kit 3.1 (CC0): https://kenney.nl/assets/car-kit\nMint CC0 models: https://github.com/mintdotgg/free-3d-models\n",encoding="utf-8")
