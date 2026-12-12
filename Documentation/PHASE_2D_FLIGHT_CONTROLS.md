# Phase 2D — Basic hover and flight controls

## Implemented controls

The player motor now supports a first-pass flight mode.

### Keyboard
- WASD: steer relative to the camera.
- Mouse: look.
- Space: jump while grounded; while flying, gives a short upward input.
- F: toggle flight on/off.
- Left Shift: hold for boosted flight.

### Gamepad
- Left stick: move/steer.
- Right stick: look.
- South face button: jump / short upward flight input.
- North face button: toggle flight.
- Right trigger: boost.

### Touch
The generated Phase 1 scene now includes:
- Existing movement joystick, look area and jump button.
- FLY button to toggle flight.
- BOOST button; hold while pressed.

Regenerate the test scene with **OverPeak → Phase 1 → Create Playable Test Scene** to create the added controls.

## Flight behavior

- Flight toggle enters a short upward launch.
- Directional flight follows camera forward/right vectors.
- The player rotates toward the current travel direction.
- Holding boost increases the target flight speed.
- Reaching the ground while descending exits flight.
- Animator parameters are updated for hover, flight and boost.
- Cape simulation receives flight/boost state so the trailing force changes.

## Current tuning defaults

- Normal flight speed: 10 units/s.
- Boost flight speed: 22 units/s.
- Flight vertical input speed contribution: directional input is normalized with camera direction.
- Flight acceleration: 5 × target speed per second.
- Flight turn speed: 8.

Tune these values against the actual hero model and camera. They are initial gameplay defaults, not values measured from OverPeak.

## Known limitations

- This is a first-pass free-flight controller, not a faithful reproduction of every OverPeak flight mechanic.
- Hover is currently an animation state when there is little directional input; there is no altitude-hold PID controller yet.
- There is no flight stamina, collision avoidance, boost VFX/audio, camera FOV response, or dedicated turbo animation clip.
- Flight controls have not been compiled or tested in Unity or on Android.
