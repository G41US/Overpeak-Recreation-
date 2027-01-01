# R5 — flight pose reconstruction
Supersedes the R4 motion selection. The user's OverPeak 0.72 package was the reference. The four source tutorial videos were inspected visually; no tutorial videos or audio are included.

| Original PeakController state | Original motion IDs |
|---|---|
| Air.Hover | 1907 |
| Air.Flight.FlyStart | 1897 |
| Air.Flight.Flight | 1891, 1904, 1913 (Yaw blend thresholds 0, 0.7, 1) |
| Air.Flight.Brake | 1912, 2203 |
| Air.LandBoost | 1867 |
| Additive.FlightTurbo | 1875 forward; 1878, 1874, 1877, 1876 directional |
| Hover additive candidates | 1908, 1906, 1905, 1910, 1909 |

Native source uses the original Avatar skeleton description and humanoid mapping in Assets/Resources/OriginalAvatarTpose.json; HeroMotion uses HumanPoseHandler to sample the extracted muscles and body rotations. Browser reference includes 13 sampled pose tracks (237 frames), with the original signed muscle limits and axes used for approximate offline retargeting. It also has 64 rendered sprite frames for devices without WebGL2. Browser visuals have been updated to show dark cape exterior/red lining and a much wider, speed-dependent chase-camera distance. Native source camera and cape shader also updated. State timing, multidirectional additive layers, cloth and precise flight physics are not yet a faithful port.

Static checks: C# syntax parse, sample dimensions and JS parse passed. Browser Lite mode loaded and normal/boost flight inputs responded. Unity editor, Android gameplay and 3D browser pose accuracy are not verified. Do not describe this as an exact or final replica.

Next: build the Avatar in Unity, play the original flight state sequence in parallel with this reconstruction, tune flight animations/transitions and physics until the on-device movement matches, then validate on the Galaxy S21. The original source tutorial clips should be used only as local reference.
