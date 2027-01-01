# Peak

A flying superhero over the whole of New York, for Android. Unity 6000.3.20f1, built-in render pipeline.

- `Unity/` the game. Open it in Unity and choose **OverPeak > 1 Prepare New York scene**, or let GitHub build it.
- `.github/workflows/android.yml` builds the signed APK from `main` and publishes it for the in-app update. Raise `bundleVersion` in `Unity/Assets/Editor/PeakBuild.cs` for every release.
- `.github/workflows/test-flight.yml` flies through the city in a real player and keeps the pictures as the `shots` artifact.
- `NEW_YORK.md` describes the city file and how it is streamed; `Tools/nyc/` rebuilds it from open data.

## Recovered OverPeak 0.72 reference

`AssetPacks/`, `Browser/` and `hydrate.py` hold the earlier reconstruction and are not part of the game. `python hydrate.py --r5` restores it into a separate `Checkpoint-R5` folder; do not run it without `--r5`, because files it puts into `Unity/Assets/Resources` stop the build on purpose.
