# v0.9.0 city look
- Post Processing v2 on the built-in pipeline: ACES HDR grading (warm highlights, cool shadows), bloom, ambient occlusion (High only), vignette. Low turns post-processing off.
- Lower warm sun, sky/horizon/ground ambient, exponential haze, live reflection probe around the player so glass, cars and metal reflect the sky and city.
- New procedural facades (glass offices, brick apartments, stone offices) with per-window blinds and glass smoothness in albedo alpha; CC0 detailed buildings now fill about 90% of fitting plots.
- 15 cm kerbs. High graphics is the default for new installs (new preference key).
- Needs on-device check: frame rate on High, reflection refresh hitch, bloom strength.
- Street and park trees use alpha-tested leaf-card canopies instead of spheres. Civilians export at medium detail.
- Settings page (Pause → Settings) holds Graphics and Check for Updates.
- Hero names no longer use DC trademarks; the optional licensed hero model is now Assets/ExternalHero/Hero.fbx (prefab LicensedHero).
- Release signing: set repository secrets PEAK_KEYSTORE_BASE64 and PEAK_KEYSTORE_PASS (alias "peak"). Without them builds use a debug key and cannot update earlier installs.
