# Phase 2B — Cape rig and mobile simulation

## What is implemented

`CapeClothSimulation` creates a small runtime cloth grid and simulates it with Verlet integration and distance constraints. The upper edge is pinned between left/right shoulder anchors. Flight state can increase the trailing wind force through `SetFlightState(isFlying, boosted)`.

This is a stylized secondary-motion solution intended as a first mobile-friendly pass. It is not a production cloth solver and currently has no body collision, self-collision, tearing, or artist-authored skin weights.

## Unity setup

1. On the character rig, create a cape object behind the torso.
2. Add a MeshFilter, MeshRenderer, and `CapeClothSimulation` (the script adds the required components if absent).
3. Assign a URP-compatible cape material to the MeshRenderer.
4. Create two empty transforms at the left and right cape attachment points and assign them as shoulder anchors.
5. Start with 7 columns, 10 rows, length 1.25, width 0.9, and 4 constraint iterations. Adjust dimensions to the imported character scale.
6. Keep the cape object parented under the character root/rig and align its local forward axis so `-transform.forward` points in the direction the cape should trail.

## Gameplay integration

When the flight controller changes state, call:

```csharp
cape.SetFlightState(isFlying, isBoosted);
```

The method adjusts the wind force for idle/ground, flight, and boosted flight. The current movement system does not yet call this automatically; wire it when the flight controller is implemented.

## Performance and limitations

- The grid is deliberately small; avoid increasing rows/columns without profiling.
- Constraint iterations trade CPU cost for stiffness.
- The current implementation recalculates mesh normals and bounds each LateUpdate. Profile on the target Android device and reduce resolution/update frequency if needed.
- There is no collision handling yet. Use conservative cape length and shoulder placement to reduce body clipping until collision constraints are added.
- A baked/skinned cape animation can be used as a lower-cost fallback on weaker devices.

## Validation status

Source-level review only. Unity compilation, visual tuning with a real hero mesh, and Android profiling remain outstanding.
