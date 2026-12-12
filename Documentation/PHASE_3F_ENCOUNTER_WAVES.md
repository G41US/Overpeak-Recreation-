# Phase 3F — Enemy Encounter Waves

## Added
- EnemyWaveDefinition assets configure wave name, enemy count and spawn interval.
- EnemyWaveDirector spawns an ordered set of waves at authored spawn points and waits for each wave to be defeated.
- EnemyWaveHUD displays current wave, wave clear and encounter completion messages.

## Setup
1. Create assets through **Assets > Create > OverPeak > Combat > Enemy Wave**.
2. Assign an enemy prefab with a SimpleDamageable component to EnemyWaveDirector.
3. Create child transforms as spawn points and assign them in order.
4. Assign wave assets and optionally enable Start On Play. Otherwise call BeginEncounter from a trigger or mission event.
5. Add EnemyWaveHUD to a Canvas and assign its Text label.

## Limits
This is a basic encounter loop, not a full enemy director. It has no pooling, difficulty scaling, spawn telegraphs, navmesh validation, save/resume, or cinematic transitions. The enemy prefab needs a valid damage component; enemies without one cannot signal their defeat and will leave the encounter waiting.