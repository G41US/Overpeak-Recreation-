# New York + recovered OverPeak hero
This branch combines the streamed New York world with the recovered hero, original motion samples, and the same touch controls as the R6 browser. See [RECOVERED_HERO_NYC.md](RECOVERED_HERO_NYC.md).

1. From the repo root run `python Tools/restore_recovered_hero.py`. This verifies the existing asset checkpoint and restores only the recovered hero and controls into Unity.
2. Open the `Unity` project in Unity 6000.3.20f1, prepare city assets and select OverPeak → Prepare New York scene. The included CI workflows prepare NPC/vehicle assets and build/test the native project. Use OverPeak → Build Android APK for a local build after the NPC/vehicle preparation.
3. `python hydrate.py` restores the hero and rebuilds the *unchanged R6 district browser preview* in `Browser/dist` (serve it with `python -m http.server 4173 --directory Browser/dist`).
4. `python hydrate.py --r5` restores the exact R5 checkpoint in a separate folder.
5. See [NEW_YORK.md](NEW_YORK.md) for the city data format and streaming notes. See [the recovered hero guide](RECOVERED_HERO_NYC.md) for the animation source IDs and test limitations.

Android installation and physical-device play require verification. No original APK, music, video or game native library is bundled.
