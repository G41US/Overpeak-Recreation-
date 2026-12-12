# OverPeak-Recreation

An independent, single-player Android superhero open-world prototype. This project uses original code and original or properly licensed assets. It is not affiliated with the original game's developer and does not include proprietary game assets or source code.

## Current milestone: Phase 1 — Foundation

Included:
- Unity 6 project baseline using URP and the Input System.
- CharacterController-based third-person motor.
- Camera-relative movement, gravity, jumping and ground detection.
- Input abstraction with keyboard/gamepad actions and touch controls.
- Virtual movement joystick and drag-to-look UI components.
- Bootstrap scene setup guide and test checklist.

Not yet included:
- Flight, combat, city streaming, NPCs, destruction, missions, progression or production save system.

## Requirements

- Unity 6 (6000.0 LTS line), Android Build Support, Android SDK/NDK tools and OpenJDK installed through Unity Hub.
- Android device with developer options and USB debugging enabled for device testing.

## Open the project

1. Open Unity Hub.
2. Add this folder as a project.
3. Allow Package Manager to resolve packages.
4. Create a scene at `Assets/Scenes/Bootstrap.unity`.
5. Follow `Documentation/PHASE_1_SETUP.md`.
6. Set Android as the active build platform.

## Controls

Editor:
- WASD: move
- Mouse: look (click the Game view first)
- Space: jump
- Escape: release cursor

Android:
- Left virtual joystick: move
- Drag the right look area: rotate camera
- Jump button: jump

## Architecture

- `PlayerInputReader`: input abstraction and action lifecycle.
- `MobileInputBridge`: shared touch input state.
- `VirtualJoystick`: pointer-driven movement input.
- `TouchLookArea`: pointer-driven camera look input.
- `ThirdPersonMotor`: movement, gravity, jump and facing.
- `ThirdPersonCamera`: follow/orbit camera.

## Build status

This source scaffold has not yet been opened or compiled in the Unity Editor. A successful Android build and on-device test are required before Phase 1 can be marked complete.
