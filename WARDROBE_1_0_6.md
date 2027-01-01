# 1.0.6 original outfit geometry and paint studio
Source: owner-provided OverPeak 0.72 XAPK. Exported only selected mesh geometry and five visual cape colour masks. No executables, original shader code, audio or video. Re-run: hydrate classic hero with `python Tools/restore_recovered_hero.py`, then `python Tools/export_wardrobe_geometry.py <owner XAPK>` with UnityPy 1.26.3, numpy and scipy; `python Tools/verify_wardrobe_geometry.py` validates the committed geometry/manifest.

14 original SuitTemplate references (resources.assets component #32253–32266; prefab roots #6810–6823) are represented. Four use the classic geometry (Default, Blank, Bleak, Cosmic) with distinct reconstructive material colors. Ten have recovered original renderer geometry, replacing the corresponding default body/hair/cape parts rather than overlaying the default torso:

| Suit | Prefab GO ID | Mesh IDs |
|---|---:|---|
| Conqueror (PeakGlory) | 6822 | 920,1049,817 |
| Doomed | 6821 |1099,1096 |
| JFieldway | 6816 |974 |
| MightyPeak | 6815 |857 |
| Outlander | 6813 |787,909 |
| Peak2099 | 6820 |910,953 |
| PeakBurn | 6817 |778,1052,777 |
| PeakClause |6810|1063 |
| PeakUnit01 |6823|910,1090 |
| Rogue |6819|927,834 |

19 renderer records / 18 distinct mesh IDs / 110,838 vertices. Source rigs contain 52, 65 or 78 renderer entries. Every positive bone weight maps to a name in the existing 65-bone rig, and the exported rest mesh is evaluated using source bind matrices against that canonical rig. Runtime skinning uses canonical bind matrices and the existing hero animation joints. All positive weights, bounds, indices, normalized normals and checksums pass the offline verification. One outfit is instantiated at a time, default original body and full original cape simulation remain unchanged. Alternate capes use a bounded secondary bend/sway reconstruction, not original MagicaCloth physics. Actual material program/runtime parameters are unavailable – reconstructed colors and specularity, five original cape RGB masks (#577,650,654,731,739); no claim of pixel-exact original rendering or original cloth fidelity. Blank, Bleak and Cosmic use original classic renderer shapes and reconstructed palettes/skin rather than unique meshes; source has no separate geometry for them.

Integration: `PeakPaintStudio.Open(wardrobe, c, onClose)` where c is the existing paused wardrobe page RectTransform. This overlays the existing page with a 560×420 UV editor featuring actual selected outfit UV guide, freehand continuous brush, RGB color sliders, color eyedropper, size, eraser, mirror, fill, reset, body/cape selection, live preview and Save/Back. Paint is an independent transparent 256×256 PNG per suit/surface in app persistent storage; Save commits, Back discards unsaved edits. A locked outfit preview does not unlock it; use GameHud's existing equip/unlock policy. For best UX, enable Paint Studio only for unlocked/equipped suits. Default shader variants preserve existing hero shading and add paint blend; all new shaders live in Resources to ensure build inclusion. Existing progression keys remain unchanged.

Under PEAK_AUTOTEST call `game.Player.GetComponent<PeakWardrobe>().VerifyOriginalOutfits()` to load all 14 templates, assert 19 renderer records and 65-bone bindings, restore prior outfit, and run deterministic brush/mirror/erase/fill test. Static validation/tree-sitter passes; native Unity rendering, cape movement and touch responsiveness still require CI/device test.
