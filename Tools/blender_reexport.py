"""Blender batch: re-export the original glTF animations to an Autodesk-compatible FBX."""
import bpy
import sys
import json, struct, re, base64, zlib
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
# Tailored superhero fabric on the existing skinned mesh. Preserve the original
# face/hands; use rest-pose geometry and hand weights to distinguish the suit.
if not static and src.stem in ("Hero","Hero0"):
    suit=bpy.data.materials.new("PeakSuitFabric")
    suit.diffuse_color=(.035,.13,.48,1)
    skin_objects=[]
    for ob in bpy.context.scene.objects:
        if ob.type!="MESH":continue
        if any(m and m.name.lower() in ("skin","skin details") for m in ob.data.materials):skin_objects.append(ob)
    if not skin_objects:raise RuntimeError("No skinned body for fitted costume")
    points=[ob.matrix_world@v.co for ob in skin_objects for v in ob.data.vertices]
    low=min(p.z for p in points);high=max(p.z for p in points)
    cutoff=low+(high-low)*.83
    covered=0
    for ob in skin_objects:
        mesh=ob.data
        skin_slots={i for i,m in enumerate(mesh.materials) if m and m.name.lower() in ("skin","skin details")}
        groups={g.index for g in ob.vertex_groups if any(token in g.name.lower() for token in ("hand","thumb","index","middle","ring","pinky"))}
        mesh.materials.append(suit);index=len(mesh.materials)-1
        for poly in mesh.polygons:
            if poly.material_index not in skin_slots:continue
            pos=ob.matrix_world@poly.center
            hand_weight=sum(sum(g.weight for g in mesh.vertices[v].groups if g.group in groups) for v in poly.vertices)/max(1,len(poly.vertices))
            if pos.z<cutoff and hand_weight<.55:
                poly.material_index=index;covered+=1
    if covered<100:raise RuntimeError("Fitted suit did not cover the body")
    # Tiny woven detail texture, original artwork, no external dependencies.
    def png_chunk(tag,data):
        return struct.pack(">I",len(data))+tag+data+struct.pack(">I",zlib.crc32(tag+data)&0xffffffff)
    w=h=128
    rgb=bytearray()
    for y in range(h):
        rgb.append(0)
        for x in range(w):
            grain=3*((x+y)%2)+4*(x%4==0 or y%4==0)
            rgb.extend((22+grain,55+grain,137+grain))
    png=b"\x89PNG\r\n\x1a\n"+png_chunk(b"IHDR",struct.pack(">IIBBBBB",w,h,8,2,0,0,0))+png_chunk(b"IDAT",zlib.compress(rgb))+png_chunk(b"IEND",b"")
    (texdir/"suit_fabric.png").write_bytes(png)
    print("Fitted superhero suit faces:",covered,flush=True)
manifest=[]
for idx, material in enumerate(list(bpy.data.materials)):
    original=material.name
    source=next((m for m in source_materials if m.get("name")==original),None)
    if source is None:
        short=re.sub(r"\.\d{3}$","",original)
        source=next((m for m in source_materials if m.get("name")==short),None)
    if source is None and len(source_materials)==1 and len(bpy.data.materials)==1:
        source=source_materials[0]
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
      "doubleSided":source.get("doubleSided",False),
      "vertexColors":static and any(ob.type=="MESH" and any(m==material for m in ob.data.materials) and len(ob.data.color_attributes)>0 for ob in bpy.context.scene.objects)})
    if not static and src.stem in ("Hero","Hero0") and any(term in original.lower() for term in ("boot","shoe")):
        manifest[-1].update({"color":[.5,.025,.045,1],"albedo":"","roughness":.48,"metallic":0})
    if original=="PeakSuitFabric":
        manifest[-1].update({"original":"Fitted superhero suit","color":[1,1,1,1],"albedo":"Textures/suit_fabric.png","roughness":.72,"metallic":0})
    if not static and src.stem in ("Hero","Hero0") and ("underwear" in original.lower() or "boxer" in original.lower()):
        manifest[-1].update({"color":[.035,.12,.42,1],"albedo":"","roughness":.78})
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
