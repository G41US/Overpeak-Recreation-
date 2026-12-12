# Phase 2C — Hero integration progress

## Implemented in the Phase 2 branch

- Appearance ScriptableObject and runtime prefab loader.
- Runtime loader assigns the selected Animator Controller and attaches the animation driver to the imported Animator.
- Player motor now sends locomotion speed, grounded state, and vertical velocity to the animation driver.
- Lightweight cape mesh simulation with shoulder pins, gravity, wind, and boosted-flight tuning.
- Unity Editor menu command to validate a selected hero prefab's Humanoid Avatar and basic skinned-mesh setup.

## Hooking up the first model

1. Import an original/licensed model as a Unity Humanoid.
2. Make a prefab with the model facing local +Z and feet at local ground level.
3. Add an Animator Controller using the parameter contract in `PHASE_2A_CHARACTER_INTEGRATION.md`.
4. Create a Character Appearance Definition asset and assign the prefab/controller.
5. Add a child transform called `VisualAnchor` to the player root. Add `CharacterAppearanceLoader` to the player root and assign the anchor and appearance asset.
6. Select the model prefab and run **OverPeak → Phase 2 → Validate Selected Hero Prefab**.
7. Add a cape mesh/material, assign shoulder anchors, and tune simulation with the character moving.
8. Run in Unity, then build to Android and profile.

## Not yet delivered

- No finished human hero mesh, face, hair, suit textures, or outfit variants.
- No authored locomotion/flight/combat animation clips or Animator Controller asset.
- No cape/body collision.
- No Unity compile, Editor play-mode, Android build, or device performance test has been run in this environment.

Do not treat the code integration layer as a completed playable hero. The next dependency is a game-ready original character asset and animation set.
