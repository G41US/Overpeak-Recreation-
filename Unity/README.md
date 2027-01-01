See [RECOVERY-R4.md](RECOVERY-R4.md) for the latest recovered assets, controls, and verification limits.

# District Patrol • Unity source preview

This separate project uses recovered assets from the supplied OverPeak 0.72 Android build. The scene builder, controls, drone encounters, damage rules, lighting and shaders are new. No original C# source, saved games or signing keys are included.

## Play in Unity

1. Extract the ZIP into a writable folder. In Unity Hub, add the Project folder containing Assets, Packages and ProjectSettings. Use Unity 6000.3.20f1 with the built-in pipeline. Allow the initial import to finish.
2. Choose OverPeak → 1 Create patrol scene. The command generates Assets/Patrol.unity, the hero and the city. Save your own edits under another scene name before regenerating.
3. Press Play. Fly toward the drone marker, aim and hold the beam. Clear three encounters and keep buildings intact to protect your reputation. Restart the patrol from the result panel.
4. The controller uses the classic Unity input manager. If the editor asks, use Input Manager or Both for Active Input Handling.

| Action | Desktop |
|---|---|
| Move and aim | WASD / arrows and right mouse drag |
| Hover / flight toggle | T |
| Turbo (flight) / Boost | Space / Shift |
| Laser, attack, lift | E, Q, R |
| Reset preview | F9 |

Android uses a left stick, right drag and on-screen buttons.

## Android

Install Unity Android Build Support with SDK, NDK and OpenJDK. Switch the active Build Profile to Android and choose OverPeak → 2 Build Android APK. The output is Build/DistrictPatrol.apk. The new package ID com.g41us.districtpatrol keeps the test app separate from the original game.

Alternatively close the editor and run .\Build-Windows.ps1 in PowerShell from this folder. This requires an activated Unity editor. Pass -Editor with a full path if Unity is installed outside the default Hub location. Inspect Android.log for compiler or build failures. No Android build or Unity play test has been run in the preparation environment.

## Assets and limits

The four skinned parts share 65 bones. The hero uses flat substitute materials. The city builder uses 20 meshes, 927 building placements and 476 simplified props. Roads and materials are generated. No original traffic simulation, dialogue, crowd AI, suit editor, campaign, full powers, audio or original game menus are reproduced.

Motions.tsv lists 320 recovered sampled humanoid tracks. JSON frames store 95 muscle values followed by four orientation values. The controller selects idle 2045, hover 1907, front flight 2031, sprint 1729, landing 1903 and punch 1918. The other samples are for further work. The decoder interprets Unity's serialized binding layout. Timing, muscle mapping and avatar retargeting require visual checks. The controller handles body orientation and movement independently. Finger mapping, root motion, IK, facial shapes and cloth simulation are incomplete.

## Original package and further recovery

Tools/Install-OverPeak.ps1 is an optional Windows ADB installer for your own original XAPK. It installs the unchanged original app and may update an installed copy. It does not build the Unity project. Use its -VerifyOnly flag to check the two known APK hashes without installing anything.

Tools/Prepare-Assets.py is independent of the editor. With Python 3.9 or newer, run python Tools/Prepare-Assets.py "path-to-your.xapk" "../OverPeakData" using a fresh destination outside Assets. It checks the two APK hashes and prepares Android assets and native libraries for inspection. It does not execute the APKs. Keep the original XAPK. The compiled native library is not a source project.

For broader asset export, open the prepared folder in AssetRipper (https://github.com/AssetRipper/AssetRipper) and export to a separate directory. Confirm references and materials individually. Version support varies by asset type. Avoid overwriting this project with generated scripts. The preparation tool was tested against the supplied archive. AssetRipper export itself has not been tested.
