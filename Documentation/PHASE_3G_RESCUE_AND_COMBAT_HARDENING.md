# Phase 3G — Combat Readability, Civilian Rescue and Runtime Hardening

## Added
- Enemy melee combat now has explicit chase, wind-up, attack and recovery phases.
- Optional Animator hooks expose an `AttackWindup` bool and `Attack` trigger. The enemy rechecks range before applying damage so moving away during the tell avoids the hit.
- Civilian escort controller supports interaction, follow behavior and rescue completion.
- Civilian extraction trigger reports completed rescues to the active mission objective (default ID: `rescue-civilians`).
- Player interaction exposes `InteractNow()` for a mobile UI button and routes interactions to civilian rescue targets.
- Mission progress rejects malformed missions, duplicate objective IDs and starting a second mission while one is active. Completion can be cleared explicitly.
- Wallet credit addition uses 64-bit intermediate arithmetic to avoid integer overflow.
- Wave encounters validate their prefab and spawn configuration before starting, and detach event listeners when disabled.

## Unity setup
1. Add `CivilianRescueController` to a civilian with a collider. Ensure its collider is not a trigger if it should be hit by the player's raycast.
2. Add `CivilianExtractionZone` to a GameObject with a trigger collider at the safe zone.
3. Configure the active mission with an objective ID matching the civilian's `rescueObjectiveId` and a required count.
4. Connect a mobile UI button to `PlayerInteractionController.InteractNow()`.
5. If enemy attack animations exist, add the optional Animator parameters named in `EnemyChaseController`.

## Known limitations
- Civilian following is direct transform movement; it does not avoid obstacles or use NavMesh.
- Civilian interaction currently begins escort immediately; no dialogue or accept/decline prompt is included.
- Enemy movement is still direct transform movement and can pass through obstacles.
- Animator hooks are optional and no animation controller or clips are included.
- These systems have not been compiled or exercised in Unity Play Mode or on Android.
