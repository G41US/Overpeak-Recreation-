"""Generate an original stylized superhero base mesh and costume variants in Blender.

Run: blender --background --python Tools/Blender/generate_original_hero.py
This creates a low-poly blockout suitable for art iteration, NOT a finished game-ready hero.
"""
import bpy
import math
from mathutils import Vector

# Clean scene
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)

def material(name, color, metallic=0.0, roughness=0.55):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*color, 1.0)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return m

suit = material("Suit | Graphite", (0.035, 0.045, 0.06), 0.25)
armor = material("Armor | Gunmetal", (0.12, 0.15, 0.19), 0.65)
red = material("Accent | Crimson", (0.32, 0.018, 0.035), 0.2)
skin = material("Skin | Neutral", (0.42, 0.27, 0.20), 0.0)
cape_mat = material("Cape | Deep Red", (0.16, 0.008, 0.02), 0.05)

parts = []
def uv(name, loc, scale, mat, segments=16, rings=12):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, location=loc)
    o = bpy.context.object
    o.name = name
    o.scale = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    o.data.materials.append(mat)
    parts.append(o)
    return o

def cube(name, loc, scale, mat, bevel=0.08):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc)
    o = bpy.context.object
    o.name = name
    o.dimensions = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    o.data.materials.append(mat)
    if bevel:
        mod = o.modifiers.new("Soft armor edges", "BEVEL")
        mod.width = bevel
        mod.segments = 2
        o.modifiers.new("Weighted corner normals", "WEIGHTED_NORMAL")
    parts.append(o)
    return o

def limb(name, a, b, radius, mat):
    mid = (Vector(a) + Vector(b)) / 2
    direction = Vector(b) - Vector(a)
    bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=radius, depth=direction.length, location=mid)
    o = bpy.context.object
    o.name = name
    o.rotation_mode = 'QUATERNION'
    o.rotation_quaternion = direction.to_track_quat('Z', 'Y')
    o.data.materials.append(mat)
    parts.append(o)
    return o

# Character faces +Y; standing height ~1.85m, origin at ground.
uv("Pelvis", (0, 0, 0.98), (0.25, 0.17, 0.20), suit)
uv("Torso", (0, 0, 1.30), (0.34, 0.19, 0.34), suit)
uv("Chest armor", (0, -0.005, 1.43), (0.36, 0.195, 0.18), armor)
uv("Head", (0, 0, 1.76), (0.145, 0.14, 0.19), skin)
uv("Hair", (0, 0.015, 1.88), (0.15, 0.145, 0.075), suit)
for side in (-1, 1):
    x = side
    uv("Shoulder armor", (x*0.39, 0, 1.48), (0.16, 0.18, 0.15), armor)
    limb("Upper arm", (x*0.40, 0, 1.43), (x*0.48, 0, 1.12), 0.095, suit)
    uv("Forearm armor", (x*0.49, 0, 1.05), (0.105, 0.12, 0.19), armor)
    uv("Glove", (x*0.50, 0, 0.88), (0.09, 0.10, 0.10), suit)
    limb("Thigh", (x*0.14, 0, 0.94), (x*0.16, 0, 0.55), 0.13, suit)
    uv("Knee plate", (x*0.16, -0.015, 0.53), (0.12, 0.14, 0.10), armor)
    limb("Shin", (x*0.16, 0, 0.49), (x*0.17, 0, 0.13), 0.095, suit)
    cube("Boot", (x*0.17, 0.045, 0.09), (0.20, 0.34, 0.17), armor)

# Original crimson chest insignia and cape blockout.
cube("Chest insignia", (0, -0.198, 1.40), (0.13, 0.025, 0.19), red, 0.025)
cape = cube("Cape blockout", (0, 0.22, 1.18), (0.62, 0.08, 0.92), cape_mat, 0.03)
cape.rotation_euler[0] = math.radians(-8)

# Join into a single blockout mesh while retaining material slots.
bpy.ops.object.select_all(action='DESELECT')
for p in parts:
    p.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
hero = bpy.context.object
hero.name = "Hero_Blockout"

# Simple humanoid armature; automatic weights are a starting point for cleanup.
arm_data = bpy.data.armatures.new("Hero_Rig")
arm = bpy.data.objects.new("Hero_Rig", arm_data)
bpy.context.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
bones = [
    ("Root", (0,0,0), (0,0,0.95), None),
    ("Hips", (0,0,0.95), (0,0,1.08), "Root"),
    ("Spine", (0,0,1.08), (0,0,1.42), "Hips"),
    ("Chest", (0,0,1.42), (0,0,1.58), "Spine"),
    ("Neck", (0,0,1.58), (0,0,1.67), "Chest"),
    ("Head", (0,0,1.67), (0,0,1.90), "Neck"),
]
for side, suffix in ((-1,"L"), (1,"R")):
    bones += [
        ("UpperArm."+suffix, (side*0.30,0,1.48), (side*0.47,0,1.18), "Chest"),
        ("LowerArm."+suffix, (side*0.47,0,1.18), (side*0.50,0,0.96), "UpperArm."+suffix),
        ("Hand."+suffix, (side*0.50,0,0.96), (side*0.50,0,0.84), "LowerArm."+suffix),
        ("UpperLeg."+suffix, (side*0.13,0,1.00), (side*0.16,0,0.55), "Hips"),
        ("LowerLeg."+suffix, (side*0.16,0,0.55), (side*0.17,0,0.14), "UpperLeg."+suffix),
        ("Foot."+suffix, (side*0.17,0,0.14), (side*0.17,0.25,0.08), "LowerLeg."+suffix),
    ]
for name, head, tail, parent in bones:
    b = arm_data.edit_bones.new(name)
    b.head, b.tail = head, tail
    if parent:
        b.parent = arm_data.edit_bones.get(parent)
bpy.ops.object.mode_set(mode='OBJECT')

# Parent with automatic weights; if Blender cannot solve a weight, keep the mesh for manual binding.
bpy.ops.object.select_all(action='DESELECT')
hero.select_set(True)
arm.select_set(True)
bpy.context.view_layer.objects.active = arm
try:
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')
except RuntimeError:
    hero.parent = arm
    print("Automatic weights failed; perform weight painting before production use.")

# Export selected model + rig.
bpy.ops.object.select_all(action='DESELECT')
hero.select_set(True)
arm.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.wm.save_as_mainfile(filepath="//OriginalHero_Blockout.blend")
bpy.ops.export_scene.fbx(filepath="//OriginalHero_Blockout.fbx", use_selection=True, apply_unit_scale=True, bake_space_transform=False, add_leaf_bones=False)
print("Generated original hero blockout. Refine topology, weights, face, cape cloth and costume parts before shipping.")
