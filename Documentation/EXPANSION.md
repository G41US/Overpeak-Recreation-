# Expansion milestone — unverified
- Original articulated superhero and armored enemy models, custom cape mesh, joint animation and distinct costume accessories.
- Procedural building facade meshes, park trees, non-colliding decorative traffic.
- Day/night toggle, synthesized sound effects and sound toggle.
- Repeatable aerial checkpoint objectives and destructible supply crates; bonuses persisted through the existing score system.
- Keyboard M toggles audio; H switches time of day. Equivalent touch buttons.
- All visual assets are original procedural geometry, not imported OverPeak art. Traffic is decorative, not a driving system. Checkpoint locations are generated, not original missions. Crate destruction resets on game restart.
- The prior CI run 49897384233 failed during Docker launch with "authentication required - incorrect username or password" (exit 125), before Unity could compile. The workflow must be able to access its Unity editor container before compilation can be verified.
- Build and device verification are pending; test both desktop and Android, including shader retention, joint hierarchy, controls, saves, and performance.
