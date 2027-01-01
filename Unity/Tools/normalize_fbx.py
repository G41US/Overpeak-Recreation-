"""Extract GLB from preserved source ZIP and normalize each FBX with Blender."""
import shutil
import subprocess
import tempfile
import zipfile
from pathlib import Path

root=Path("Assets/Resources/RealWorld/Generated")
blender=shutil.which("blender")
if not blender: raise RuntimeError("Blender executable is required")
for folder in sorted(root.iterdir()):
    if not folder.is_dir(): continue
    role=folder.name
    archive=folder/"SourceAndLicense.zip"
    target=folder/(role+".fbx")
    if not archive.exists(): raise RuntimeError(f"Missing source archive for {role}")
    with tempfile.TemporaryDirectory() as tmp:
        tmp=Path(tmp)
        with zipfile.ZipFile(archive) as z:
            names=[n for n in z.namelist() if n.lower().endswith(".glb")]
            if len(names)!=1: raise RuntimeError(f"Expected a single source GLB for {role}")
            glb=tmp/(role+".glb")
            glb.write_bytes(z.read(names[0]))
        output=tmp/(role+".fbx")
        subprocess.run([blender,"-b","--python-exit-code","1","--python","Tools/blender_reexport.py","--",str(glb),str(output)],check=True)
        shutil.copy2(output,target)
        shutil.copy2(tmp/'MaterialManifest.json',folder/'MaterialManifest.json')
        # Preserve any externalized textures next to the FBX.
        for item in tmp.iterdir():
            if item.is_dir(): shutil.copytree(item,folder/item.name,dirs_exist_ok=True)
    print("Normalized",role,target.stat().st_size,flush=True)
