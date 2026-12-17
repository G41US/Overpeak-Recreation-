# Living city milestone (0.7.0)
This branch builds a preview without publishing over the current main release.
- Seven selected CC0 building meshes from Mint's public catalog; build downloads GLB, converts with Blender, binds materials and attempts vertex-color preservation. Real downloaded assets are only confirmed once CI logs show successful imports.
- Detailed models fitted to suitable OSM plots; collision and fallback geometry kept; LOD switches to shell with distance.
- Three low-detail generated civilian character variants from the existing MakeHuman-based pipeline; sidewalk movement, fear reactions, distance and graphics-quality active limits. Not GTA V's character assets.
- Traffic same-segment following-distance braking. Not complete traffic signals, physics or police AI.
- External professionally authored Superman rig still requires obtaining an appropriately licensed asset; the original costume remains in this milestone.
- No paid source assets acquired; no ripped Rockstar or DC game assets. See Tools/prepare_environment.py for precise URLs and IDs.
Test: verify building conversion/import counts, texture/vertex color appearance, model fit, traffic and pedestrian behavior, mobile FPS/memory and existing powers/rescue. LOD is not full asynchronous world streaming.
