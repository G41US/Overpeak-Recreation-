"""Blender batch: re-export the original glTF animations to an Autodesk-compatible FBX."""
import bpy
import sys
import json, struct, re, base64
from urllib.parse import unquote
from pathlib import Path

args=sys.argv[sys.argv.index("--")+1:]
src,dst=map(Path,args[:2])
static=len(args)>2 and args[2]=="static"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(src.resolve()))
rigs=[o for o in bpy.context.scene.objects if o.type=="ARMATURE"]
if not static and len(rigs)!=1: raise RuntimeError(f"Expected one armature, got {len(rigs)}")
actions=list(bpy.data.actions)
print("GLB imported actions:", [a.name for a in actions], flush=True)
if not static and not actions: raise RuntimeError("GLB animations missing")
# Extract original glTF textures directly, rather than relying on FBX embedded images.
raw=src.read_bytes()
json_size=struct.unpack_from("<I",raw,12)[0]
gltf=json.loads(raw[20:20+json_size])
binary=raw[28+json_size:]
texdir=dst.parent/"Textures"
texdir.mkdir(exist_ok=True)
def image_file(texture_info, normal=False):
    if not texture_info: return ""
    index=gltf["textures"][texture_info["index"]]["source"]
    im=gltf["images"][index]
    if "bufferView" in im:
        bv=gltf["bufferViews"][im["bufferView"]]
        start=bv.get("byteOffset",0)
        data=binary[start:start+bv["byteLength"]]
    elif im.get("uri","").startswith("data:"):
        data=base64.b64decode(im["uri"].split(",",1)[1])
    else:
        local=(src.parent/unquote(im["uri"])).resolve()
        if not local.is_relative_to(src.parent.resolve()):raise RuntimeError("External texture escapes asset folder")
        data=local.read_bytes()
    ext=".png" if data.startswith(b"\x89PNG") else ".jpg"
    name=("normal_" if normal else "color_")+str(index)+ext
    (texdir/name).write_bytes(data)
    return "Textures/"+name
source_materials=gltf.get("materials",[])
manifest=[]
for idx, material in enumerate(list(bpy.data.materials)):
    original=material.name
    source=next((m for m in source_materials if m.get("name")==original),None)
    if source is None:
        short=re.sub(r"\.\d{3}$","",original)
        source=next((m for m in source_materials if m.get("name")==short),None)
    if source is None:
        # glTF importer can normalize duplicate names. Retain a useful explicit color.
        source={}
    pbr=source.get("pbrMetallicRoughness",{})
    stable="PeakMaterial_"+str(idx).zfill(3)
    material.name=stable
    color=pbr.get("baseColorFactor",list(material.diffuse_color))
    manifest.append({"name":stable,"original":source.get("name",original),
      "color":color,"albedo":image_file(pbr.get("baseColorTexture")),
      "normal":image_file(source.get("normalTexture"),True),
      "metallic":pbr.get("metallicFactor",0),"roughness":pbr.get("roughnessFactor",.65),
      "alpha":source.get("alphaMode","OPAQUE"),"cutoff":source.get("alphaCutoff",.5),
      "doubleSided":source.get("doubleSided",False)})
if not static and not any(m["albedo"] for m in manifest):
    raise RuntimeError("No original color textures matched the imported materials")
mesh_slots=[]
for i,obj in enumerate([o for o in bpy.context.scene.objects if o.type=="MESH"]):
    stable="PeakMesh_"+str(i).zfill(3)
    obj.name=stable
    obj.data.name=stable
    slots=[s.material.name if s.material else "" for s in obj.material_slots]
    mesh_slots.append({"name":stable,"slots":slots})
(dst.parent/"MaterialManifest.json").write_text(json.dumps({"materials":manifest,"meshes":mesh_slots},indent=2))
print("Explicit texture materials:",[(m["original"],m["albedo"]) for m in manifest],flush=True)
bpy.context.scene.render.fps=30
bpy.ops.export_scene.fbx(filepath=str(dst.resolve()), object_types={'ARMATURE','MESH','EMPTY'},
    add_leaf_bones=False, use_armature_deform_only=False, bake_anim=not static,
    bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
    bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True,
    bake_anim_step=1.0,bake_anim_simplify_factor=0.0,
    path_mode='COPY',embed_textures=True,axis_forward='-Z',axis_up='Y')
if not dst.is_file() or dst.stat().st_size<1024: raise RuntimeError("FBX export failed")
print("Converted FBX:",dst,dst.stat().st_size,flush=True)
