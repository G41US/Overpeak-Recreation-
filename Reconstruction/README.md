# OverPeak 0.72 Reconstruction — Dot handoff
This branch is deliberately separate from the existing main Unity project. It includes both exact checkpoint packages used for the R5 browser preview and R6 editable source changes. No original APK, native library, audio, or video is bundled. The existing main tree is unchanged.

## Start here (Claude or a local developer)
1. Clone this branch, then run `python Reconstruction/hydrate.py` (or `python3`). This verifies SHA-256 checksums, assembles the complete asset packs, and installs recovered assets, preserving any existing editable Unity source. No additional download is needed.
2. Browser: run `python -m http.server 4173 --directory Reconstruction/Browser/dist`, then open http://localhost:4173. Edit `Browser/index.template.html` and rerun hydrate to build.
3. Android: open `Reconstruction/Unity` in Unity Hub with 6000.3.20f1, then choose OverPeak → 1 Create patrol scene. Test Play Mode before choosing OverPeak → 2 Build Android APK. A Unity build or device test is still required.
4. The exact R5 baseline is always available with `python Reconstruction/hydrate.py --r5`. It restores a separate untouched checkpoint.

## R6
Retains all R5 geometry, textures, controls and animation samples. Adds continuous original yaw blend-tree thresholds (0/.7/1), synced flight phase, hover-speed hysteresis and eased transitions in the web browser; Lite mode also blends its animation frames. Native Unity uses original muscle samples through HumanPoseHandler and corresponding continuous yaw blend. This is a reconstruction, not the original game source or a finished clone.

## Next work
Compare physical-device gameplay to the original supplied reference: avatar retargeting, directional hover/turbo additive layers, cape simulation, launch/braking/landing transition timing, chase camera, and collision. Improve the city and traffic then verify Android on Galaxy S21. Keep main unchanged unless the owner directs a merge. No paid tools or new assets required. The original package was user-supplied, not downloaded by this handoff. Do not add original recordings or music.
