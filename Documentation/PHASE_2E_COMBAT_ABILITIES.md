# Phase 2E — Combat and superpower prototype

## Implemented

### Charge punch
- Camera-aimed sphere cast with a short range.
- Cooldown and damage value.
- Optional impulse on a hit Rigidbody.
- Calls the Animator attack trigger with ability index 1.

### Laser
- Camera-aimed raycast.
- LineRenderer beam from the configured ability origin.
- Damage applied over time to objects implementing `IDamageable`.
- Finite energy pool that recharges while the laser is inactive.
- Animator attack trigger with ability index 2.

### Telekinesis
- Camera-aimed sphere cast to find a Rigidbody.
- Only non-kinematic bodies under the configured mass limit can be held.
- A spring-like force moves the object in front of the camera.
- Toggle again to release, or use throw to apply an impulse.
- Animator attack trigger with ability index 3.

### Test damage receiver
`SimpleDamageable` provides a reusable health component for prototype targets and props.

## Controls

Keyboard:
- 1: charge punch (also mouse left button).
- 2: toggle laser.
- 3: grab/release telekinesis target.
- 4: throw held target.

Touch:
- PUNCH
- LASER
- GRAB
- THROW

The generated test scene creates an ability target and connects the touch buttons to the player ability controller. Regenerate it with **OverPeak → Phase 1 → Create Playable Test Scene**.

## Unity scene wiring

The scene builder adds a HeroAbilityController to the player, assigns the main camera and a LineRenderer, creates a target with SimpleDamageable, and connects the ability buttons. For a real character, assign the model's CharacterAnimationDriver and position the beam origin at the eye/hand socket as appropriate.

## Important limitations

- These are prototype mechanics and not a measured recreation of OverPeak's damage, range, energy, or physics values.
- No production laser shader, muzzle/impact VFX, sound, hit reactions, enemy AI, targeting UI, or telekinesis animation clips exist yet.
- Telekinesis uses a simple spring force and has no obstruction/occlusion handling once an object is held.
- Punch is a short-range sphere cast, not a complete combo/charge mechanic.
- Unity compilation, Play Mode, Android build, and device tests remain outstanding.
