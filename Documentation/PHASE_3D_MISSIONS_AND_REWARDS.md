# Phase 3D — Mission Givers, Rewards and Offline Progression

## Added
- Mission definitions now carry a credit reward and optional costume unlock ID.
- MissionGiverInteractable starts its configured mission when the player interacts in range.
- PlayerProgressionSave stores credits and completed mission IDs in PlayerPrefs.
- MissionRewardHandler listens for completion and grants each mission's rewards once.
- Mission rewards can unlock costumes through CharacterWardrobeSaveData.

## Setup
1. Add MissionProgress, PlayerProgressionSave and MissionRewardHandler to the player or a persistent progression object. Assign references if they are not on the same object.
2. Create objectives and a mission asset using **Assets > Create > OverPeak > Missions**. Set a unique mission ID, objective list, credit reward and optional costume unlock ID.
3. Add a Collider and MissionGiverInteractable to an NPC/mission terminal. Assign the mission and MissionProgress.
4. Configure objective triggers with matching objective IDs.
5. Ensure the reward costume ID matches an entry in the wardrobe catalog.

## Current limits
- Progression is local PlayerPrefs only; no cloud sync, account system, anti-tamper or cross-device save.
- Replaying a completed mission is currently allowed, but its reward is one-time per mission ID.
- Mission giver activation is currently keyboard interaction through PlayerInteractionController; a dedicated touch prompt/mission acceptance screen is still needed.
- Mission chains, branching dialogue, timed challenges and mission fail states are not implemented yet.