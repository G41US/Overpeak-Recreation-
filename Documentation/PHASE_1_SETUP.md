# Phase 1 — Unity setup and first playable scene

## 1. Create the scene

Create `Assets/Scenes/Bootstrap.unity` and save it.

## 2. Configure project settings

- Active Input Handling: Input System Package (New) or Both.
- Player > Active Input Handling must match the Input System package.
- Orientation: Landscape Left and Landscape Right.
- Scripting Backend: IL2CPP for Android release builds.
- API Compatibility: .NET Standard 2.1 (Unity default for this baseline).
- Minimum Android API: choose based on the oldest target device after compatibility testing.

## 3. Create the player

1. Create a Capsule named `Player`.
2. Add `CharacterController`.
3. Set Center to `(0, 1, 0)`, Height to `2`, Radius to `0.35`.
4. Add `PlayerInputReader`.
5. Add `ThirdPersonMotor`.
6. Create a child or separate camera rig with a Camera.
7. Add `ThirdPersonCamera` to the camera rig.
8. Assign the player Transform and PlayerInputReader references.
9. Assign the camera Transform to ThirdPersonMotor.

## 4. Create a test environment

- Add a Plane at `(0, 0, 0)`.
- Add a few Cubes as obstacles.
- Add directional light.
- Add an EventSystem with InputSystemUIInputModule.
- Add a Canvas set to Screen Space - Overlay.

## 5. Add Android touch controls

- Create a left-side joystick background and child handle.
- Add `VirtualJoystick` to the background and assign both RectTransforms.
- Create a transparent right-side UI panel and add `TouchLookArea`.
- Create a Jump UI button and add `JumpButton`.
- Ensure UI raycast targets do not block each other.

## 6. Test checklist

- [ ] Player moves forward/back/left/right.
- [ ] Movement is camera-relative.
- [ ] Player rotates toward movement direction.
- [ ] Player cannot jump repeatedly while airborne.
- [ ] Gravity and ground contact work.
- [ ] Camera follows and orbits the player.
- [ ] Touch joystick works on device.
- [ ] Touch look area rotates camera.
- [ ] Jump button works on device.
- [ ] No missing script references or console errors.

## 7. Android build

Use File > Build Profiles > Android, switch platform, configure package identifier (for example `com.independent.overpeakrecreation`), then build an APK for internal testing.

Do not mark Phase 1 complete until the scene has been opened in the pinned Unity Editor version, built for Android, installed on a physical device and the checklist passed.
