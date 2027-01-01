# Peak 1.0.5: camera, navigation, peaceful roaming

Built on the published 1.0.4 main revision. NYC, recovered hero and flight animations, touch controls, traffic, wardrobe, progression, weather, destruction and rescue/pursuit/debris missions remain in place.

- **Camera:** the hero is closer in the default Normal profile, with distinct viewing distances for ground movement, hovering, cruising and turbo. Settings → Camera distance cycles Close / Normal / Far; stored in PlayerPrefs. Camera target eases independently of character heading and retains 1.0.4's collision solver. Original 0.72 Main Camera serialized an initial 80-degree FOV; the exact follow-distance tuning was not recoverable, so these profiles are intentionally tuned, not claimed identical.
- **Minimap:** north-up map with real NYC raster, cached local road geometry, legible directional arrow, water/park/road context, adaptive span and persistent waypoint bearing. Tap to open a larger map; drag to pan, use +/− to zoom, center on hero, tap to set a waypoint, or clear it. Bearing is straight-line guidance, not turn-by-turn GPS. No new map asset is required.
- **Free roam:** no ambient drone spawning/shooting, hostile shield loss, or recurring patrol wave. The boss remains a deliberate opt-in in the pause menu; challenge cancellation or completion returns to peaceful roaming. Police/emergency responding, civilians, traffic and ordinary free-roam powers continue. No story campaign.

Verification: separate camera/map/peaceful Unity test, existing city and hero regression tests, byte-exact recovered asset inspection, and real Android 15 package-manager fresh install and upgrade from the published 1.0.4. Actual physical-phone performance/visual preferences still need the player's feedback.
