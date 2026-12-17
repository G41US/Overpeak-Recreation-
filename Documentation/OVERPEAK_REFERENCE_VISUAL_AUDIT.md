# OverPeak Reference Visual Audit — Phase 2

## Scope and evidence

This audit is based on the user-provided OverPeak gameplay recordings and screenshots. It records only details visible in those references. It is not a claim that every game system or APK asset has been fully reverse engineered.

The supplied APK contains Unity runtime data files (including `assets/bin/Data/data.unity3d` and `global-metadata.dat`). The package listing alone does not expose a verified inventory of character meshes, textures, rigs, or animations. Those assets are not copied into this project.

## Character observations from the recordings

- The playable character is presented as a human male superhero with short, dark hair and an athletic, muscular build.
- The visible default gameplay outfit is a dark, close-fitting superhero suit with a long, flowing dark cape.
- The outfit selection screen shows multiple suit choices. One visible selection is named **CONQUEROR**; its description refers to dark armor and deep-red cloth. A modal says that this suit is unlocked through the Lucky Draw in the Main Menu.
- A separate tutorial preview shows a muscular male character wearing a brown/dark suit with a red cape while performing a forward flight/punch pose.
- The cape is a prominent part of the character silhouette and needs to deform and trail during movement rather than behave like a rigid accessory.
- The recordings show the character from close third-person, distant flight, and ground-combat camera distances. The model must remain readable at all three scales.

## Visible animation and ability requirements

The tutorial menu explicitly lists:
- Movement
- Hover
- Flight
- Flight Turbo
- Combat
- Telekinesis
- Charge Punch
- Laser
- Laser Selection
- Reputation System

The gameplay footage also visibly includes flight through a city, a high-speed/boosted flight presentation, ground movement, combat encounters, and a laser-like attack. These are reference observations, not a complete specification of each mechanic.

## Visual direction for the recreation

Build an original character that captures the reference's broad visual language without copying proprietary meshes, textures, animation clips, or extracted game assets:

1. Realistic/stylized-realistic human proportions; athletic adult male silhouette.
2. Short dark hairstyle and a fully modeled face with authored materials (not a capsule or featureless mannequin).
3. Dark fitted base suit with layered material response, seams, gloves, boots, and restrained red accents.
4. A separate cape mesh with a skeletal or cloth-style deformation setup and a mobile-friendly fallback.
5. Modular outfit slots so alternate armor and cloth designs can be added without replacing the locomotion rig.
6. A humanoid rig with retargetable locomotion, hover, flight, landing, combat, and ability animation states.
7. LODs and material/texture budgets suitable for Android; keep the hero higher detail than distant NPCs.

## Character implementation sequence

### Phase 2A — Visual rig and asset contract
- Establish the humanoid prefab contract and named attachment points.
- Define base body, head/hair, suit, cape, and accessory slots.
- Define animation parameters and state names shared by gameplay code and imported animation assets.
- Add an appearance definition asset so a real model can be plugged in without rewriting player movement.

### Phase 2B — First hero model
- Create or commission an original hero model and textures.
- Rig and validate it as a Unity Humanoid.
- Add a cape rig/deformation solution with a low-cost mobile fallback.
- Import idle, walk/run, jump, hover, flight, landing, and basic combat clips.

### Phase 2C — In-game validation
- Replace the test capsule in the generated scene with the hero prefab.
- Validate scale, camera framing, animation transitions, cape clipping, touch controls, and Android frame time.
- Only then expand to additional outfits and NPC models.

## Evidence gaps

The recordings do not provide a reliable front/side/back turnaround, exact face measurements, complete outfit catalog, model topology, rig hierarchy, animation names, or source texture maps. Do not invent those as facts. Capture additional close-up views or inspect more of the APK's Unity data before locking detailed likeness specifications.

## Asset provenance

All recreation assets must be original or properly licensed. The original APK is a visual/mechanical reference only; do not redistribute extracted proprietary game assets or decompiled source in this repository.
