# Character models and costume production

## What is implemented

The project now has a modular costume data model:
- `CharacterCostumeDefinition` describes torso, legs, arms, boots and cape prefabs plus material overrides.
- `CharacterCostumeController` validates the hero's named sockets and swaps costume pieces without replacing the gameplay root.
- `CharacterCostumeCatalog` stores selectable costumes and supports lookup by stable costume ID.
- Existing `CharacterAppearanceDefinition` remains responsible for the base character prefab and Animator Controller.

## Required hero prefab contract

Create an original or properly licensed humanoid model in Blender (or another DCC tool), rig it to a Unity Humanoid-compatible armature, and export FBX with:
- A root object and an Animator with a valid Humanoid Avatar.
- Named attachment transforms: `TorsoCostumeSocket`, `LegsCostumeSocket`, `ArmsCostumeSocket`, `BootsCostumeSocket`, `CapeSocket`, and `BackAccessorySocket`.
- Consistent bind pose, scale (1 Unity unit = 1 metre), forward axis and bone names across all modular costume meshes.
- Costume meshes skinned to the same skeleton. Do not parent independently skinned meshes to sockets unless they are rigid accessories.
- LOD0/LOD1/LOD2, sensible mobile material counts, packed PBR maps and a documented texture budget.

## First original costume lineup

These are new design briefs, not copies of the reference game's proprietary meshes:
1. **Vanguard** — charcoal technical suit, subtle graphite panels, restrained crimson piping, compact shoulder armour.
2. **Aegis** — heavier gunmetal chest and forearm plating, reinforced boots, muted red energy accents.
3. **Spectre** — streamlined near-black suit, low-profile armour, dark cape and minimal emissive details.
4. **Conqueror-inspired original variant** — dark plated armour with deep-red cloth accents; distinct silhouette, panel layout, insignia and surface detailing.

Each costume should be delivered as separate torso, legs, arms, boots and cape FBX assets, plus preview renders, source project, texture maps and license/creation record.

## Import and hookup checklist

1. Import the base hero FBX into `Assets/Art/Characters/Hero/Base/`.
2. Set Rig > Animation Type to Humanoid and configure the Avatar.
3. Import modular costume FBXs into `Assets/Art/Characters/Hero/Costumes/<CostumeId>/`; use the same skeleton/bind pose.
4. Create prefabs for each modular piece and assign them to a `CharacterCostumeDefinition`.
5. Add all definitions to a `CharacterCostumeCatalog`.
6. Assign the loaded hero and catalog to the in-game wardrobe UI when that UI is implemented.
7. Validate sockets, avatar mapping, skin weights, material count and Android performance.

## Important status

No finished human character mesh, face, hair, skinned costume mesh, texture set, animation clips or Animator Controller has been imported yet. The scripts above are the integration framework; they do not magically create production 3D art. The reference APK is not used as an asset source. Use original commissioned work or assets whose license explicitly permits this project's intended distribution.
