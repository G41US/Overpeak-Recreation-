# Phase 1 — Test scene and Android verification

## Generate the scene

In Unity, select OverPeak > Phase 1 > Create Playable Test Scene. This generates Assets/Scenes/Bootstrap.unity with a player capsule, CharacterController, third-person camera, ground, obstacles, directional light, EventSystem and touch controls.

## Controls

Editor: WASD to move, mouse to orbit camera, Space to jump.

Android: left virtual joystick to move, drag the right-side area to orbit, Jump button to jump.

## Verification checklist

- [ ] Unity opens the project without package errors.
- [ ] Scene generator completes without console errors.
- [ ] Player moves in all directions and faces movement direction.
- [ ] Camera follows and orbits smoothly.
- [ ] Jump works only while grounded; mid-air presses are not queued.
- [ ] Obstacles collide with the player.
- [ ] Android joystick, look area and jump button work.
- [ ] APK installs and runs on a physical Android device.
- [ ] No missing scripts, unassigned references or recurring runtime exceptions.

A Unity Editor compile, Android build and physical-device test are required before Phase 1 is considered complete.
