# Architecture decisions

## Scope
Android, single-player, offline-first. Mixed assets means original code plus original and appropriately licensed third-party assets.

## Runtime layers
- Core: bootstrap and application lifecycle.
- Input: device-independent input reader and mobile UI bridge.
- Player: movement and camera.
- Future: Flight, Abilities, Combat, World, NPC, Missions, Progression, UI and Persistence.

## Rules
1. Gameplay logic must not depend directly on UI GameObjects.
2. Tunable gameplay values should move into ScriptableObjects as systems mature.
3. Use interfaces for cross-system communication.
4. Pool frequently spawned objects.
5. Avoid per-frame allocations in hot paths.
6. All persistent data must be versioned.
7. Third-party assets must have a recorded license and source.
8. Never import proprietary OverPeak assets or decompiled code.

## Phase 1 boundaries
Phase 1 is only a movement/camera/input foundation. It is not yet a complete game or a verified Android build.
