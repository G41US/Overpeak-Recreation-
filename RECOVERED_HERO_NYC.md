# New York + recovered OverPeak hero
This integration is based on Claude's New York branch (dab8e9c). The world, road network,
streaming, parks, landmarks, traffic, pedestrians, missions, lighting, camera, HUD menus, and movement physics are unchanged. Touch input layout and artwork are restored to the R6 browser design. The generated player model and procedural air poses are no
longer instantiated; generated civilians still use Claude's rigging and animation pipeline.

## Restore hero (no external asset downloads)
Run `python Tools/restore_recovered_hero.py` from the repository root before opening Unity or building.
This assembles and SHA-256 checks the already committed R5 asset pack, extracts the original
four-part skinned hero, original suit and eye textures, and all 13 R6 preview tracks (237 frames).
Additional walk (1888) and punch (1918) samples are derived from the original saved clips with the
same avatar muscle retarget mapping, checked against all 13 R6 track first frames.
The isolated `RecoveredFlight` resource directory never overwrites New York content.
`python hydrate.py` also builds the unchanged original browser preview; `python hydrate.py --r5`
restores the original checkpoint separately.

The runtime selects these 0.72 state sources: hover 1907, takeoff 1897, flight 1891 with turn 1904
and hard turn 1913 at 0/.7/1 yaw blend thresholds, turbo 1875, brake 1912 / heavy brake 2203,
launch 1867, fall 1728, land 1903, idle 1911, run 1729, walk 1888, punch 1918.
It drives the original 65-bone rig using the already recovered quaternion samples rather than
hand-coded limb angles. It maintains R6 motion transition easing, speed hysteresis, synchronized
flight phase, root and cape deformation. The original cape mesh trails with the browser-equivalent
deformation; the native shader provides dark exterior/red lining. The old generated hero isn't
used. Flight tuning and true original additive/cloth solver remain approximate.

## Build
Unity 6000.3.20f1, open Unity and use OverPeak → Prepare New York scene, then Play Mode or Build
Android APK. GitHub Actions on this branch stage the recovered assets before building and verify
that the actual recovered 65-bone player is active. Native flight smoke test logs the original
hover/cruise/turbo clip IDs and saves front/side screenshots, plus Claude's city viewpoints.
Touch controls use the identical recovered R6 PNGs: 150-unit ring and 64-unit knob, 250×243 stick
area with a 65-unit radius and 9% deadzone, 62-unit hover icon, 40-unit flight-lock button,
100-unit context attack/turbo hit area and 55-unit laser/telekinesis hit areas. Icon sizes and
offsets match the R6 browser. Mouse or touch can use the stick and buttons; drag the world to
look, retain WASD/arrows, T, Space, Shift, Q, E and R shortcuts, and clear held input on pause/focus loss.
The same native city map and pause/settings menus remain. No release is published from this integration branch. Android install and Galaxy S21 gameplay
require separate verification; the branch is not an exact finished recreation.
