# New York City

The whole of New York (five boroughs) as a streamed world. Real building footprints and heights, real streets, parks and trees, flattened to sea level.

## World space

Unity metres, x = east, z = north, y = up. Origin is Times Square: lat0 40.7580, lon0 -73.9855.
`x = (lon-lon0)*111320*cos(lat0)`, `z = (lat-lat0)*110540`. Terrain is flat: street level y = 0, pavement/blocks y = 0.12, water y = -1.5.
Tiles are 512 m: `tx = floor(x/512)`, `tz = floor(z/512)`. Tile origin = `(tx*512, 0, tz*512)`.

## Unity/Assets/Resources/NYC/city.bytes (TextAsset, little endian)

Header: `char[4] "NYC1"`, `int32 tileCount`. Then `tileCount` table entries of 24 bytes:
`int16 tx, int16 tz, int32 detailOffset, int32 detailLength, int32 detailRawLength, int32 skylineOffset, int32 skylineLength` (offsets from file start).
Every block is raw DEFLATE (no zlib header) and a length of 0 means absent. Skyline raw length = first int32 inside the decompressed skyline block is not stored; just read to the end.

All positions are decimetres (0.1 m) relative to the tile origin. An object belongs to the tile holding its centroid (roads: midpoint) and may stick out of it.
`varint` = unsigned LEB128. `zz` = zigzag varint. A "point list" is `zz x, zz z` for the first point (absolute) and zigzag deltas for the rest.

DETAIL block:
1. `varint buildingCount`, each: `u8 vertexCount (3..255), u8 style, u8 flags, varint heightDm (top of roof), varint baseDm (bottom, 0 unless a raised part), u8 floors`, point list. Ring is counter-clockwise seen from above (x right, z up), not closed.
   flags: 1 = raised/stacked part of a bigger building, 2 = pitched (hip) roof, 4 = shopfront at street level, 8 = built before 1940, 16 = water tank on roof.
2. `varint roadCount`, each: `u8 class, u8 widthDm/2, u8 flags, varint nameIndex, u8 pointCount`, point list, then `pointCount` x `varint deckHeightDm` only if flags & 2.
   class: 0 street, 1 avenue/major, 2 highway, 3 ramp, 4 path. flags: 1 = one way (in point order), 2 = elevated or bridge (has deck heights).
   Width is kerb to kerb. Tunnels are left out.
3. `varint treeCount`, each: `zz dx, zz dz (delta from previous tree), u8 heightDm/2`.
4. `varint groundMeshCount`, each: `u8 kind, varint vertexCount`, point list, `varint triangleCount`, `triangleCount*3` x `varint index`. Triangles are clockwise seen from above so they face up in Unity.
   kind: 0 = asphalt base (land, y 0), 1 = pavement/block (y 0.12, has kerb), 2 = park grass (y 0.14), 3 = back gardens/lawns (y 0.13), 4 = water inside land (y 0.01, drawn as water).
   Ground is clipped to the tile so neighbouring tiles meet exactly.
   After the triangles: `varint kerbLoopCount`, each `varint n` + `n` x `varint vertexIndex` (kinds other than 1 write 0). Edges made by clipping at the tile border are not kerbs: split loops into open strips there.

SKYLINE block (buildings at least 14 m tall, shown when the tile's detail is not loaded):
`varint count`, each: `zz cx, zz cz (delta from previous), varint widthDm, varint depthDm, u8 angle (angle*pi/256 rad, counter-clockwise from +x), varint heightDm, varint baseDm, u8 style`.

## Unity/Assets/Resources/NYC/ other files

- `names.txt` street names, one per line, index = `nameIndex` (line 0 is empty).
- `land.bytes` whole-city low detail ground: `varint meshCount`, each `u8 kind (0 land, 2 park), varint vertexCount`, `zz x, zz z` point list in METRES relative to the world origin, `varint triangleCount`, indices as above. Drawn at y -0.6 under everything.
- `map.png` 2048x2048 north-up map for the in-game map. `map.txt` holds `minX minZ maxX maxZ` in metres (square).
- `landmarks.bytes` see "landmarks.bytes" below.
- `facades/` painted by `Tools/nyc/make_facades.py`: `facade_albedo.png` (4 x 7 sheet of 1024 px layers, a = takes the wall colour) and `facade_detail.png` (512 px layers: normal xy, glass, night light), ground, leaf, water and grime textures. `CitySetup.Prepare()` imports the sheets as texture arrays and writes `Materials/`.
- Landmarks come from `Tools/nyc/make_landmarks.py`, which reads the real footprints and `roads.pkl`: run it again whenever the roads change. It warns when a tower or cable would stand in a traffic lane. Styles 16 (Art Deco stone) and 17 (square concrete grid) are for landmarks only.

## Styles

0 brownstone, 1 red brick walk-up, 2 pre-war apartment tower (brick + stone trim), 3 post-war white/grey brick apartments, 4 blue glass curtain wall, 5 mid-century stone/steel office grid, 6 cast-iron loft, 7 warehouse/industrial, 8 outer-borough brick row house, 9 detached house (siding), 10 garage/utility, 11 limestone civic/landmark, 12 public housing red brick tower, 13 dark bronze glass, 14 low retail strip, 15 concrete/other.

## Mesh vertex layout for the city material (shader "Peak/City")

- position float3, normal float3, uv0 float2 = (metres along the wall, metres above street), uv1 float4 = (wall length m, building height m, floor height m, style + flags/256 where flag 4 means shopfront)
- color unorm8x4 = tint rgb, a = random seed per building.
- Roofs: style = 32 in uv1.w, uv0 = world xz metres. Skyline boxes use the same layout.

## Unity/Assets/Resources/NYC/landmarks.bytes

Little endian, `varint` = unsigned LEB128. Two materials per landmark and two levels of detail.

`char[4] "NYL2"`, `varint count`, then each landmark:
- `u8 nameLength, ascii name`, `float32 x, y, z` (world metres), `float32 radius` (metres, for culling), `u8 collide` (1 = give the NEAR meshes a MeshCollider when the player is within about 300 m of the radius)
- NEAR plain part, NEAR city part, FAR plain part, FAR city part. Any part may have 0 vertices. Every part has fewer than 65536 vertices.
- plain part (material `Materials/landmark`): `varint vertexCount`, vertices of 19 bytes `float32 x,y,z` (relative to the landmark), `u8 r,g,b,a`, `sbyte nx,ny,nz` (/127); `varint triangleCount`, `triangleCount*3` x `varint index`, clockwise front faces.
  Alpha 0..199 = smoothness (a/199). Alpha 200..255 = light that shines at night (crown lights, lamps), strength (a-200)/55; above about 0.7 it is dark glass by day. The shader does this, the loader just copies the bytes.
- city part (material `Materials/city`): `varint vertexCount`, vertices of 43 bytes `float32 x,y,z`, `float32 u0,v0` (uv0), `float32 x,y,z,w` (uv1), `u8 r,g,b,a` (colour), `sbyte nx,ny,nz`; `varint triangleCount`, indices as above.

Draw NEAR while the camera is within `radius + 900 m` of the landmark (on low quality `radius + 450`), FAR at any greater distance, never culled by distance (they are the skyline seen from 7+ km). Landmarks are never on both levels at once.

## Exact rules for the city material (buildings and landmarks)

- uv0.x is metres along the wall and GROWS TO THE RIGHT when you stand outside and look at the wall. With the ring counter-clockwise seen from above this is simply the distance walked along the edge from its first vertex. Starts at 0 and ends at uv1.x. (Otherwise shop names come out mirrored.)
- uv0.y is metres above the street (not above the part's base). uv1.y is the height of the roof edge above the street. uv1.z is the real floor height (about 3 homes, 3.9 offices, 4.3 lofts); the shader fits whole floors itself, so no rounding is needed.
- uv1.w = style + flags/256. Flags: 4 = shopfront on the ground floor of this wall, 8 = party wall: blank wall without windows (set it on long walls that touch or nearly touch a neighbour; that bare brick side wall above a lower neighbour is very New York).
- Walls are flat shaded: normal = outward wall normal, horizontal. Roofs: style 32, normal up, uv0 = world x,z. Pitched roofs: style 32 with the slope's own normal (the shader draws shingles when the normal leans).
- Styles 40..55 are lit advertising screens (only landmarks use them): uv0 = 0..1 over the screen.
- No tangents are needed.
- Vertex colour rgb is the WALL COLOUR as it should look, in sRGB bytes (Color32). Glass, stone trim and metal ignore it. a = random per building, the same on every wall and the roof of that building.

Good wall colours (pick one per building, then vary brightness by +-8 %):
0 brownstone 6E4A3A 7A5443 5F4036 8A6650 | 1 walk-up 8C4B38 9A5A42 7A4234 A9785C B59A7E 6F3B30 | 2 pre-war A98A6C B79D80 9C6B52 C4B49A 8B5A45 | 3 post-war D2CDC0 C3B9A6 B98F74 A8A49A DAD6CC | 4 blue glass (frame colour) 9AA3AA 7E8A94 B4BBC0 | 5 stone/steel grid BDB5A4 A9A294 CBC4B4 8F9295 | 6 cast iron D8D0BE C9C4B8 A7AFAE B9A58C E2DDD0 | 7 warehouse 8A5040 9B6650 77706A A08F7C | 8 row house 93523F A4684E B3815F 7E4A3C C2A180 | 9 siding E4E0D4 C8CFD2 B9C4B2 D9CDB0 A8B4BC EFEDE6 B58F7A | 10 garage 8D8A84 A39C90 9A6250 B8B2A6 | 11 limestone CFC6B2 D8D0BF C2B8A3 | 12 public housing 96523D 8A4A38 A3604A | 13 bronze glass (frame) 3A322B 2C2A28 4A4038 | 14 retail strip C9C0AE B7AFA2 A5674F D5D0C6 | 15 concrete A7A39A B5B0A6 989590

## Globals and keywords

- `Shader.SetGlobalFloat("_CityNight", 0..1)` drives every window, sign and lamp.
- Material keyword `CITY_LOW` on `city` (material.EnableKeyword) = cheap path for low quality.

## Streaming rules

Ring 1 (near, every direction): detail + props + colliders. Ring 2 (far, in front of the camera): detail only. Behind the camera ring 2 shrinks to a small safety margin and the meshes are destroyed. Any tile without detail shows its skyline mesh, out to several kilometres, so there is never a hole.
