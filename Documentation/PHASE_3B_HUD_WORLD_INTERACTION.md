# Phase 3B — HUD, pickups, interactions and checkpoints

## Added

- `HeroHealthBarUI`: binds a Unity Slider and optional Text to HeroHealth events.
- `MissionObjectiveUI`: displays mission title, briefing and objective counts; all objective counts are read from MissionProgress.
- `Checkpoint`: trigger volume that records a player's checkpoint position and facing.
- `PlayerCheckpointSave`: persists checkpoint position and yaw locally and can respawn the player.
- `HeroRespawnController`: listens for HeroHealth death, disables movement/abilities briefly and respawns at the latest checkpoint or a safe fallback.
- `HealthPickup`: heals the player on trigger contact.
- `InteractableObject`: configurable UnityEvent interaction target with a range check.
- `PlayerInteractionController`: keyboard E raycast interaction.
- The generated test player now includes HeroRespawnController and PlayerInteractionController.

## Setup

### Health HUD
Create a Canvas with Slider and optional Text, then add HeroHealthBarUI and assign references. If the health component is not assigned, it searches for one on enable.

### Mission HUD
Create Text fields for title, briefing and objectives, add MissionObjectiveUI, and assign a MissionProgress component. Start a mission by calling StartMission with a MissionDefinition.

### Checkpoints
Place a trigger collider in the world and add Checkpoint. The Player must be tagged Player and have HeroHealth. The checkpoint component adds PlayerCheckpointSave when first activated.

### Pickups
Add a trigger collider and HealthPickup to a pickup prefab. Set heal amount and pickup behavior.

### Interactions
Add a collider and InteractableObject to an object, configure its prompt/range and UnityEvent actions, then ensure the Player has PlayerInteractionController. Keyboard E interacts with the object under the camera reticle.

## Known limitations

- The mission HUD uses legacy Unity UI Text and needs a production visual pass.
- Player interaction currently has keyboard input only; add a touch/gamepad interaction action before Android release.
- Checkpoint save data uses local PlayerPrefs, stores position and yaw only, and does not validate whether the saved location remains safe after world changes.
- The respawn controller is a prototype; no death animation, fade, revive prompt, lives, or mission fail flow.
- Pickups and interactions have no dedicated VFX/audio or localization.
- No Unity compilation or device test has been performed yet.
