# Original Hero Art Brief — First Character

## Purpose
Create the first original hero asset for the OverPeak-inspired recreation. This is a production brief for a new model, not a claim that a model has already been delivered.

## Reference-grounded visual targets
The supplied gameplay footage shows:
- Adult male superhero presentation.
- Short dark hair and athletic/muscular body silhouette.
- Dark fitted superhero clothing/armor.
- A long dark cape that is highly visible in flight and from the rear camera.
- A separate outfit-selection screen with multiple costumes, including a dark armor/deep-red cloth design labelled CONQUEROR.

The footage does not establish exact facial identity, body measurements, material maps, topology, or the complete outfit catalogue. The new design must not copy a specific proprietary character mesh or texture.

## Proposed original design
- Adult male hero, approximately 1.8 m tall, athletic build.
- Distinct original face, short dark hairstyle, neutral expression.
- Charcoal/near-black fitted suit with layered torso panels, subtle seam work, gloves, and boots.
- Long dark cape attached at both shoulders, with a broad readable silhouette and enough segmentation to support cloth motion.
- Small restrained red accent details to echo the broad palette visible in the outfit reference without duplicating its exact costume.
- No logos, insignia, or copied trademarks.

## Required deliverables
1. High-quality source sculpt and retopologized game mesh.
2. Separate head/hair, body, suit, cape, gloves, and boots material assignments.
3. PBR texture set suitable for URP (base color, normal, metallic/smoothness packed as appropriate).
4. Unity Humanoid-compatible skeleton and validated Avatar.
5. Game-ready LOD chain and mobile texture variants.
6. Neutral A-pose/T-pose and front/side/back turnaround renders.
7. Separate cape geometry with two shoulder attachment points.
8. Clear license/provenance record for every external base mesh, texture, or animation used.

## Animation deliverables
- Idle, walk, run, jump start/loop/land.
- Hover idle, forward flight, boosted flight, flight turn, flight stop/land.
- Light attack, heavy/charge punch, hit reaction, knockdown/get-up.
- Ability poses for telekinesis and laser use.

## Acceptance tests
- Face and hair remain readable at close camera distance.
- Silhouette reads correctly from behind at flight distance.
- Cape follows motion and does not remain rigid or collapse into the torso.
- Humanoid Avatar validates in Unity.
- No missing materials or pink shaders in URP.
- LOD transitions are not conspicuous on the Android target.
- Android build sustains the project's chosen frame-rate target in a representative city scene.

## Asset provenance rule
Use original commissioned/created work or assets whose license explicitly permits the intended game use and redistribution. Do not import proprietary OverPeak APK assets into the recreation.
