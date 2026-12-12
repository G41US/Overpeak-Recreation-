# Phase 2A — Character prefab integration

## Current status

The repository now has a data-driven character appearance definition, a runtime prefab loader, and a small animation-parameter adapter. These are integration foundations; they do not include a finished hero mesh, textures, cape simulation, or animation clips yet.

## Prefab contract

Create an original or properly licensed humanoid prefab with:
- A root at ground level, facing local +Z.
- A Unity Humanoid Animator on the rig.
- Consistent real-world scale (target approximately 1.8 m tall; adjust the model itself if needed).
- Optional child transforms named `CapeSocket` and `BackAccessorySocket`.
- Materials and textures authored for URP and Android.

The gameplay root should continue to own the CharacterController and movement scripts. Put the visual prefab beneath a dedicated child transform (for example, `VisualAnchor`) and assign that transform to `CharacterAppearanceLoader`. Do not put the CharacterController on the imported visual mesh.

## Creating an appearance

1. Import the model and set its Rig type to **Humanoid** in the Unity Model Importer.
2. Create an Animator Controller with the parameters below.
3. Create an asset through **Assets → Create → OverPeak → Character → Appearance Definition**.
4. Assign the model prefab and Animator Controller.
5. Add `CharacterAppearanceLoader` to the player root, assign `VisualAnchor`, and assign the appearance asset.

## Animator parameter contract

| Parameter | Type | Purpose |
|---|---|---|
| `MoveSpeed` | Float | 0 idle to 1 full locomotion |
| `Grounded` | Bool | Ground contact state |
| `VerticalSpeed` | Float | Up/down velocity for jump/fall blending |
| `Hovering` | Bool | Stationary airborne pose |
| `Flying` | Bool | Forward flight state |
| `FlightBoost` | Bool | Turbo flight state |
| `Attack` | Trigger | Starts an attack transition |
| `Ability` | Int | Selects the attack/ability variant |

The controller/animation clips must be authored separately; this script only supplies parameters and does not create animation assets.

## First model acceptance checklist

- [ ] Face, hair, hands, boots, and suit read clearly at gameplay camera distance.
- [ ] Cape silhouette is visible from behind and does not permanently clip through legs/body.
- [ ] Humanoid avatar validates without missing bone mappings.
- [ ] Idle, walk/run, jump, hover, flight, boost, landing, and attack transitions are present.
- [ ] Character root remains aligned with the CharacterController during movement.
- [ ] LODs and texture compression are configured for Android.
- [ ] Test on a real Android build before calling the model integrated.

## Important

No model asset has been included in this phase. The repository code is a plug-in point for the first authored character. Do not represent this phase as a finished OverPeak-like character.
