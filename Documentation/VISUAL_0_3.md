# v0.3.0 visual overhaul
- Export medium-resolution hero geometry, retain low-resolution enemies; extract original embedded glTF color/normal textures and bind them explicitly to each imported FBX material. Build fails if character material bindings are incomplete. Runtime scaling uses the skinned geometry rather than animation bounds and hides static rig helpers.
- Fix inward-facing walls and split roof and facade submeshes; three facade styles, separate roof material.
- Add optional official CC0 ambientCG asphalt/concrete textures and Kenney low-poly vehicle models; assets fall back if unavailable. Vehicles use simple road-segment movement, not a connected traffic simulation.
- Closer camera, non-solid checkpoint ring, pooled particle impact effects, existing punch-combo animation, selection and pause menus, low/medium/high settings, sky and shadows, batched road/sidewalk meshes.
- Retains the working built-in mobile render setup; a fully tuned URP migration, original custom superhero models/outfits, more diverse authored architecture and advanced traffic AI remain future work.
- Android compilation and real-device graphics/performance testing required. The asset download step is optional; see logs to confirm external assets actually arrived.
