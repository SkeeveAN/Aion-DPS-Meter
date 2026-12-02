# AION 2 world maps

`build_maptiles.py [Verteron|Altgard|Abyss ...]` assembles the game's own world maps (`UI/Map/WorldMap/<map>/Res/<map>_<RR>_<CC>`; dumped
with `Tools/aion2-icons` Extract: `dump <out> "WorldMap/World_L_A/Res/World_L_A_0"`) into tiles with a transparent background.

- **Layout:** in the file names RR is the **column** and CC the **row** (the other way round looks like a jigsaw with wrong edges).
- **Tiles:** 8x8 for the two continents (`World_L_A` = Verteron/Elyos, `World_D_A` = Altgard/Asmodian), 4x4 for `Abyss_Reshanta_A`. Verteron keeps
  2048 px per tile in the client; for Altgard and Abyss the client only ships the 1024 px mip (data in the `.ubulk`, 696,320 bytes = 1024..128).
- **Transparency:** land = saturated or dark pixels; thin lines, text and the compass are removed by an opening, holes in the land are filled, small
  pieces dropped; the blue-grey sea mist is removed per map (hue / value ranges in the `cfg` line, a coastal band for the continents).
- **Output:** `Karte_<Name>.png` (4096, transparent) and `<Name>_tiles/<col>_<row>.webp` (native resolution, alpha) next to the old pictures.
- **World coordinates -> map:** not calibrated yet with the right tile layout (the first fit used the wrong layout); fit again with the spawn points
  in `Client/assets/aion2/pets/spawns.json` before the maps are used for positions.

## Calibration (2026-10-08)
`calibration.json`: Verteron (`World_L_A`) is fitted - image px = offset + scale x world coordinate, no flip or rotation (see the file). Altgard and
Abyss still need two or three known places (position of the player from a recording + the same place in the map) before they can be fitted.

## Instance maps (2026-10-18)
`build_instance_maps.py` builds the maps of the instances (`Client/assets/aion2/maps/<Map>/` + `instances.json`); the header of the script says what goes in
and how the world -> map mapping was found (UI scale 0.0196 per world unit, centre at UI 2c of the UMap's `WorldMapBounds`, checked against ~4,000 spawn
points). Dump the inputs with `Tools/aion2-icons` Extract (`export <out> UI/Map/WorldMap/<folder>/Res/`, `json <out> WorldMap/<folder>/WorldMap_<Map>.umap` or
`SharedMap_<Map>.umap`; the `json` mode needs `AION_USMAP` and the `.umap` filter of the build on D:). 49 maps; not built: the non-square ones
(Dungeon_L_0004, Dungeon_D_0011, Dungeon_0005, ReforgedAbyss) and RootCellar (spawn points do not fit its map).

## Roads (2026-11-15)
The game lays a road layer over its world maps (`UI/Map/WorldMap/<Map>/Res/<Map>_TransparentMapPath_<col>_<row>`, 2048 px DXT5, the yellow roads in the alpha).
`build_road_tiles.py <dump dir> <assets/aion2/maps>` (reading with `path_tiles.py`) writes `<key>/<col>_<row>_p.png` for the tiles that have roads (Verteron 2048 px,
Altgard and Abyss 1024 px like their ground tiles). The ground tiles are untouched: the pet map draws the road layer as a layer of its own, and the setting "Show the roads on the map" turns it off.

## Land mask from the game (2026-12-02)
The game ships a black-and-white land mask next to every world map (`UI/Map/WorldMap/<Map>/Res/<Map>_Masked_<RR>_<CC>`, 2048 px, white = land). `build_maptiles.py` guessed the land from the colours and
cut away real land that looks grey-blue (Altgard: 77 % of its 5,221 spawn points lay on "sea"). `build_masked_tiles.py <key> <base dump> <base prefix> <masked dump> <masked prefix> <grid> <out maps dir>`
writes the client tiles with the game's own mask: Altgard 94.5 % of the spawn points on land. Verteron (96.5 % -> 96.8 %) and Abyss (95.9 % -> 93.8 %) were left as they were.
