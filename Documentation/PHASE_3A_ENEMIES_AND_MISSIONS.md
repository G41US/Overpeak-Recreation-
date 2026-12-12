# Phase 3A — Combat, enemies and mission framework

## Added systems

- `HeroHealth`: player health with damage/heal/restore methods and health/death events.
- `EnemyChaseController`: prototype target acquisition, chase, facing and melee damage.
- `MissionObjective` and `MissionDefinition`: ScriptableObject data for mission and objective content.
- `MissionProgress`: tracks objective counts and raises mission/objective completion events.
- `MissionProgressTrigger`: world trigger that advances a configured objective when the Player enters.
- The generated prototype scene now tags the player, adds HeroHealth and spawns a capsule enemy with SimpleDamageable and EnemyChaseController.

## Quick setup

1. Add `HeroHealth` to the player.
2. Create `MissionObjective` assets with unique IDs and required counts.
3. Create a `MissionDefinition` asset and assign its objectives.
4. Add `MissionProgress` to a mission manager object and call `StartMission(definition)`.
5. Add trigger colliders to world objectives, enable Is Trigger and assign MissionProgress + objective ID.
6. Call `AddProgress(objectiveId)` from combat, pickups or scripted events.

## Current limitations

- Enemy movement is direct transform movement, not NavMesh pathfinding; it can walk into obstacles and is a greybox prototype.
- Enemy attack is simple contact-range damage; no animation, telegraph, stagger, ranged attacks, perception cones or squad coordination yet.
- Enemy health uses the existing `SimpleDamageable`; it destroys its GameObject at zero by default.
- Mission progress is runtime-only and does not yet persist or support branching, rewards, checkpoints, objective fail states or save/load.
- Hero death currently raises an event; respawn/game-over UI is not implemented.
- Generated scene is source code only until the Unity Editor menu is run.

## Next production work

Add NavMesh-based enemy navigation, combat state machine and telegraphed attacks; mission HUD and objective markers; save slots/checkpoints; interaction/pickup framework; world streaming and Android performance budgets. All final art, animations, audio and VFX remain separate production deliverables.
