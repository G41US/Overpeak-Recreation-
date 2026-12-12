# Phase 3C — NPC Dialogue

## Added
- DialogueSequence ScriptableObject stores a speaker name and ordered dialogue lines.
- DialogueUI displays a sequence in a supplied Canvas panel and advances/closes through a supplied Button.
- NPCDialogueInteractable opens its assigned sequence when the player interacts within range.
- PlayerInteractionController checks NPC dialogue targets before generic InteractableObject targets.

## Unity setup
1. Create a dialogue asset with **Assets > Create > OverPeak > NPC > Dialogue Sequence**.
2. Add a Canvas panel with speaker Text, body Text and a Button. Keep the panel inactive initially.
3. Add DialogueUI to a scene object and assign the panel and UI references.
4. Add a Collider and NPCDialogueInteractable to an NPC; assign the dialogue asset and DialogueUI.
5. Ensure the player has the PlayerInteractionController and its view camera is assigned.

## Current limits
This is a lightweight first-pass conversation system. It does not yet include branching choices, voice-over, localization, quest-state conditions, saveable conversation history, or NPC navigation/animation. UI layout and touch interaction need to be authored and tested in Unity.