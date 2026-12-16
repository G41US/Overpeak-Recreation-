"""Blender batch: re-export the original glTF animations to an Autodesk-compatible FBX."""
import bpy
import sys
from pathlib import Path

src, dst = map(Path, sys.argv[sys.argv.index("--")+1:])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(src.resolve()))
rigs=[o for o in bpy.context.scene.objects if o.type=="ARMATURE"]
if len(rigs)!=1: raise RuntimeError(f"Expected one armature, got {len(rigs)}")
actions=list(bpy.data.actions)
print("GLB imported actions:", [a.name for a in actions], flush=True)
if not actions: raise RuntimeError("GLB animations missing")
bpy.context.scene.render.fps=30
bpy.ops.export_scene.fbx(filepath=str(dst.resolve()), object_types={'ARMATURE','MESH','EMPTY'},
    add_leaf_bones=False, use_armature_deform_only=False, bake_anim=True,
    bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
    bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True,
    bake_anim_step=1.0,bake_anim_simplify_factor=0.0,
    path_mode='COPY',embed_textures=True,axis_forward='-Z',axis_up='Y')
if not dst.is_file() or dst.stat().st_size<1024: raise RuntimeError("FBX export failed")
print("Converted FBX:",dst,dst.stat().st_size,flush=True)
