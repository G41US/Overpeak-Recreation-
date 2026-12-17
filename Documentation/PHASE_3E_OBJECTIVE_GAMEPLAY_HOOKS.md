# Phase 3E — Objective Gameplay Hooks

## Added
- SimpleDamageable now raises a one-time death event when its health reaches zero.
- EnemyObjectiveReporter listens for that event and increments a configured mission objective ID.
- RescueObjectiveTrigger increments a configured objective when the player enters its trigger volume.

## Setup
- Add EnemyObjectiveReporter beside SimpleDamageable and set the same objective ID used by the active mission (default: `defeat-enemies`).
- Add RescueObjectiveTrigger to a trigger collider and set its objective ID (default: `rescue-civilians`).
- Ensure the scene has a MissionProgress component accessible to the reporter/trigger.

## Limits
Objective reporters only update the currently active mission. Enemy death reporting is local and event-driven; no enemy spawn director, civilian AI, escort behavior, or mission scripting graph exists yet.