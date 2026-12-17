# GitHub Actions — Unity Android build

The workflow `.github/workflows/unity-android.yml` validates the project metadata and, when a Unity license is available, builds an ARM64 IL2CPP Android APK using Unity `6000.0.32f1`.

## Required repository secret

In GitHub, open **Settings → Secrets and variables → Actions → New repository secret** and create:

- Name: `UNITY_LICENSE`
- Value: the complete Unity license file contents (the XML/license text exported for the Unity license activation workflow).

The workflow never prints the secret. Do not put license text in the repository, a workflow variable, an issue, or a commit. If your existing secret uses a different name or contains a different credential format, rename/configure it as `UNITY_LICENSE` or adapt the workflow to that exact supported format. This pipeline intentionally does not use Unity account passwords.

## Running it

- Push to `feature/phase-2-character-foundation`, open/update a PR to `main`, or run **Actions → Unity Android CI → Run workflow**.
- When the license is present, the workflow builds `Build/Android/OverPeak.apk` and uploads it as the `OverPeak-Android-APK` artifact for 14 days.
- Without the secret, project metadata validation still runs and the summary explains why the Unity build was skipped.

## What this build does

The CI build entry point generates the existing prototype scene with `PhaseOneSceneBuilder`, sets it as the only enabled build scene, selects Android ARM64 and IL2CPP, and packages an APK. This is a prototype smoke build, not evidence of a production-ready game.

## Notes

- GitHub-hosted runners consume Actions minutes and Unity licensing must permit CI activation.
- Android SDK/NDK/JDK modules are supplied by the GameCI Unity builder image.
- The first build may take several minutes while Unity imports packages and compiles.
- A successful APK build does not replace Play Mode, gameplay, performance, or physical Android-device testing.
