# Playable sandbox milestone (unverified)
Original C# implementation, not an exact copy. The Phase 1 scripts are retained. No proprietary game assets or extracted code are included.

## Open and build
Use Unity 6000.0.32f1 with Android Build Support, SDK/NDK and OpenJDK. Open the repository in Unity Hub. In Project Settings > Player > Active Input Handling choose Input System Package (New) or Both and restart if requested. If the project has a URP asset configured, use compatible shaders; the prototype also supports the built-in renderer.
Choose OverPeak > Create Playable Sandbox, then press Play. That command replaces the generated scene, so save personal scenes under a different name first. Use OverPeak > Build Android APK for Build/Android/PeakSandbox.apk.
Batch mode: Unity -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod OverPeak.EditorTools.SandboxBuild.BuildAndroid -logFile build.log

## Controls
WASD move; mouse orbit; Space jump/ascend; F flight; Ctrl descend; Shift boost; Q punch; E beam; C suit; Escape pause. Android touch joystick, drag camera, and labeled buttons.
The sandbox generates a seeded city, primitive hero with procedural limb movement, four color schemes, flight, combat, hostile waves, HUD, autosave and manual save. Modify the SandboxGame inspector fields to tune the city and movement. Geometry is generated on start and is not yet a hand-authored scene. Local save persists position, health, score, wave and costume, not individual enemy health. No ads/network/server.
## Verification checklist
- Open scene and confirm zero compile errors; ensure Input System is active.
- Verify movement, jump, flight, boost, landing and camera on desktop and Android.
- Check multi-touch joystick plus look and action buttons; pause/resume and app background.
- Defeat a wave; verify score, enemy respawn and save persistence.
- Build ARM64 APK and install on a physical Android device; profile CPU/GPU/memory.
## Remaining work
Exact original gameplay parity is not established. Original character rigs, outfits, motion clips, environments, audio, narrative missions, physics/destruction, polish, accessibility, tests and device performance validation are incomplete. The sandbox is a functional design candidate, not a verified build.
