# AION 2 text tables

A reader for the localisation tables of an installed AION 2 client (`L10NString.dat`, one per language),
written from the public description of the format (the CUE4Parse project documents it). It reads local
files only; nothing from it is shipped with the meter or the website.

## What the format is
1. The game's `.pak` files are AES-256 encrypted with the community-documented Unreal key
   (not stored here). `repak` (`cargo install --git https://github.com/trumank/repak repak_cli`) unpacks
   single files: `repak --aes-key 0x<key> unpack -i '<path>' -o <out> <pak>`.
2. `L10NString.dat` is a second layer: `i32 2`, a 16 byte XOR-ed header (packed/encryption type/aligned/raw
   size), then AES-256-ECB data (key looked up by a seed in `key_manifest.dat`, which itself is encrypted),
   whose decrypted block holds a 0x20 byte prefix and an LZ4 block. The result is `i32 1`, an FString
   namespace and a map of FString key -> FString value. `aion2dat.py` implements all of it, including the
   small BLAKE3 needed for the key derivation (self-checked against the official test vectors).

## Local, not committed
`constants.local.json`:
```
{ "manifest_hash_key_hex": "<32 byte constant of the format, hex>", "header_xor_constant": "0x<u64>" }
```
Both constants are in the public CUE4Parse sources (`FAion2KeyManifestFile._manifestHashKey`,
`Aion2DatFileEncryption.HeaderXorConstant`). The file is in `.gitignore`.

## Where the files are
- `key_manifest.dat`: `Aion2/Content/StartUpData/Table/` inside `pakchunk0-Windows.pak`.
- `L10NString.dat`: `AION2/Content/L10N/Text/<locale>/` inside the per-language paks under `Paks/L10N/Text/`.
  The EU client ships de-DE, en-US, es-ES, fr-FR, ja-JP, ko-KR, pt-BR, ru-RU.

## How the names were matched (2026-10-02)
String keys do not follow our internal names, so instances and bosses are matched by their English text:
the key whose en-US value equals our English name gives the translations at the same key in every language.
Skills are `SkillString_STR_SKILL_<CLASS>_<id>_skill_name` and match by id. Texts the client has no value for
(`???`, content not in the EU client) are left out. Skill icons are textures in the IoStore containers
(`.utoc/.ucas`) and are not read by this tool.

## Data tables (`AION2/Content/Data/Table/*.dat`, added 2026-10-06)
`dectable.py <key_manifest.dat> <table.dat> <out.bin>` decrypts them (seed = hash of the table name). Two containers:
`i32 13` + header kind 1 (AES-ECB + LZ4, small tables) and header kind 2 + type 3 (AES-CTR style stream, big tables such as
`NpcData`, `Item`, `Skill`: keystream block n = AES(key, `u64 nonce | u64 n`), nonce = first 8 bytes of blake3(key + "nonc"),
as in CUE4Parse's `Aion2DatFileEncryption.DataTable.cs`). Rows are typed structs and need a `.usmap` to decode properly;
without one, strings (UTF-16, XOR `25 00 a8 00 7e 00 91 00` per string) can be scanned. `NpcData` rows are
`[i32 npcId][name FString][STR_ text key FString][subtitle key][MOB_ model]...` - the text key + `String_<key>_body` in
`L10NString.dat` gives the names. `WorldMapFieldNamed` lists the named field bosses by internal NPC name.

## NPC names (2026-10-08)
`build_npcs.py <decoded NpcData.json> <l10n dir> <npc_names.json>` brings `{npcId: {en, de, fr, es, ru, pt, ja, ko}}` up to date from the
decoded `NpcData` table (12,712 monsters on 2026-12-23); it merges, an NPC the game no longer has keeps its name. The meter ships English, German, French, Spanish and
Russian as `Client/assets/aion2/npcs/npc_names.json` and names a monster from the NPC id of its spawn frame.
It also writes `player_summon_npcs.json` next to it (188 on 2026-12-28): the NPC ids whose `RelationshipEntity` is `PC_Summon`. Only these belong to a player; their owner's id stands in the spawn
frame behind the list of their effects (`Aion2FrameDecoder.ReadSummonOwner`).

## Pets (2026-10-08)
`build_pets.py <VehicleList.bin> <NpcData.bin> <npc_names.json> <l10n dir> <out.json> [extra_pets.json] [Item.bin]` writes
`Client/assets/aion2/pets/pets.json` for the pet farming overlay: the 207 pets (`VehicleList` row = `[i32 petId][str_veh_<key>]`) with their
names in five languages (item text `STR_ITEM_VEHICLE_<KEY>_A_01_B`, "Pet: " prefix removed), the monsters that belong to each pet and the soul
item ids. A pet is named after the model of the monsters that drop its soul (`MOB_Cherubim_02` <- pet `Cherubim_02`); 59 of 63 souls seen in
real captures matched that rule, the rest are in `extra_pets.json`. The pet list of the login frame (opcode 144) is
`u32, varint n, n x (id, id, level 1-3), varint m, m x (id, progress)`; progress needed is 25 at level 1, 75 at level 2.

## Spawn points (MapData.dat, 2026-10-08)
`build_spawns.py <unpacked AION2/Content/Data/Map> <pets.json> <out.json>` reads the spawn points of the pet monsters out of every `MapData.dat`
(745 maps) into `Client/assets/aion2/pets/spawns.json` (`{"maps": {map: {npcId: [[x,y,z],...]}}}`, 246 maps, 20,791 points, 190 of 195 soul pets).
`MapData.dat` is *not* the table container: the whole file is XOR-ed with the 4 bytes `25 a8 7e 91`. Decoded, it is a list of spawn groups with
text-named properties (`NpcIdList` as u64 ids, `Positions` = x,y,z as the upper five bytes of a little-endian double + 3 zero bytes) in the same
world units as the position in the spawn frame 0x4136. Checked against 6,151 spawns from recordings: median distance to the nearest map point under
a metre in the open-world maps. Main maps: `World/World_L/World_L_A` (Elyos), `World_D_A` (Asmodian), `Abyss_Reshanta_*`.

## Collectibles (MapData.dat + EnvObjData, 2026-10-08)
`build_gather.py <unpacked AION2/Content/Data/Map> <EnvObjData.bin> <l10n dir> <out.json>` writes `Client/assets/aion2/maps/gather.json` for the
interactive map: the placements of gather sources and of the region "traces" on the three world maps. An `EnvObjData` row is `[i32 id][key]...`
with the usage string `EEnvObjectUsage::GatherSource` followed by `Gather_<Type>_...` (Od, Herb, Food, Ore, RareOre, Wood, Cotton, Gemstone);
the map files hold them as `EnvObjIdList` (u64 ids) followed by `Positions`, next to the spawn groups of `build_spawns.py`. Names come from the l10n
key `EnvObjData_<key>_desc`. Only about 740 placements exist in the map files (Verteron: Od 57, Ore 19, Herbs 13, Food 27, Gems 10, Wood 7, 559
"Empyrean traces"); Cotton, rare ores and the Od energy cubes have none there, so they are not offered.

## Field bosses and their timers (2026-10-09)
`build_field_bosses.py <NpcData.bin> <WorldMapFieldNamed.bin> <npc_names.json> <l10n dir> <unpacked AION2/Content/Data/Map> <out.json>` writes
`Client/assets/aion2/bosses/field_bosses.json`: the 85 named field bosses by map (Verteron, Eltnen, Altgard, Morheim, Chaotic Lower and Middle
Reshanta) in the order of their NPC ids, with their names (English, German, French, Spanish, Russian - the client has no more), their spawn point
and, for the Abyss bosses that come at a fixed time, that time (`PeriodSpawn`: Watcher Kaira every 180 minutes from 01:00; Nahma on Sunday and
Friday at 21:00; the named Abyss bosses on Monday, Thursday and Saturday at 21:30 - the days are from aion2.dev, the table keeps them in a column
this tool does not read; times are read as local time like the timetable's).
The server sends the list of the map the player is on as opcode `01 91` by itself, every 3 s and at once when a boss changes (a two-hour recording
without the in-game list ever being opened shows all 24 bosses of Verteron dying and coming back as it happened): `00 00 | map u32 | count u8 | count x { alive u8, place varint
(map x 100 + n), [alive: x y z f32], [one extra byte on some places], time i64 ms UTC }`. The time is when the living boss appeared or when the dead
one comes back (checked against the in-game list: Garshim 12:59:58, Lagta 22:07:12). Place n is the n-th boss of the map by NPC id (checked: the
living bosses of Verteron stand exactly on the spawn points of the NPC ids in that order). Map numbers seen: 1010 Verteron, 1110 Altgard; the
client learns the others from the positions of living bosses (`Aion2FieldBosses.LearnMap`). The layout was first documented by the open source
project cyberbadger6969/aion2-dps-meter (GPL-3.0); the reader here is written from the format and checked against our own recordings.

## Rare tab of the pet settings (2026-10-10)
`build_kibelisks.py <EnvObjData.bin> <unpacked Map dir> <l10n dir> <out.json>` writes `Client/assets/aion2/maps/kibelisks.json`: the Kibelisks (teleport artifacts, one per
named place; `EnvObjData` keys containing `TeleportArtifact`, named by `EnvObjData_<key>_desc`) of Verteron (60), Altgard (61) and the Abyss (2) with their world position
and name in eight languages. Player-built Kisks have no fixed place and are not in the map files.
`build_pet_instances.py <spawns.json> <backend instances.json> <l10n dir> <out.json>` writes `Client/assets/aion2/pets/instances.json`: a name (eight languages) for every map
file other than the three world maps on which pet monsters spawn (`String_STR_Map_<map name>_body`, else the backend's instance table, else none).
`Aion2PetRare` counts the pets' spawn points per map and instance from `spawns.json`; the world bosses among the pet mobs (`Aion2FieldBosses`) are listed on their own.

## Skill specialisation texts (2026-10-19)
`build_skill_spec.py <l10n dir> <out dir> <SkillEffect.bin> <SkillAbnormalEffect.bin>` writes `Web-Frontend/skill-spec/<lang>.json` (stone texts of active
skills and effect texts of stigmas, from the `..._specialized_skill_desc` keys). The numbers in those texts are placeholders into the two effect
tables; `skill_effect_tables.py` reads their value lists (row layout in its docstring) and fills them in: `{se:<row>:effect_valueNN:<fmt>}`,
`{abe:<row>:valueNN:<fmt>}`, `{se_abe:<se>:<abe>:valueNN:<fmt>}`; formats divide100 / divide10 / time (milliseconds, unit per language) / *abs.
Checked against the game's own tooltips (Keen Strike "Absorbiert 1 % LP", "[Verheerender Schlag]-Abklingzeit −1 Sek."; Zikel's Blessing "+10 %
PvE, +5 % PvP"): 472 of 473 placeholders resolve. The tables are decrypted by `dectable.py` or by the Extract tool of Tools/aion2-icons
(`table <out> SkillEffect SkillAbnormalEffect`).

## Pets 1021 / 1025 swapped (2026-11-15)
The pet window of the game: "Odspinnen-Abart" (soul only from chests) is pet 1021, level 2 5/75; "Mutierte Odspinnen-Abart" (its soul drops from the Odyle spiders, listed under Fundorte) is pet 1025, level 3 max. The server credits the soul
of the mutated spider to 1025 (progress messages of the kills). build_pets.py named them the other way round (by the model key), so `pets.json` (names/keys, souls, monsters) and `regions.json` were swapped for these two ids by hand.
Run build_pets.py again only with this swap in its extra.json, or the names go back.

## Pets 1021 / 1025 checked against the client tables (2026-12-18)
Names, souls and monsters above are right: VehicleList row 1025 (Name OdSpider_04_V01, text "Mutated Aberrant Odyle Spider") has the soul item 534660020, and ItemGetRoute gives that soul to the spiders (NPC 2100030, 2100663, 2100745, 2400744); the soul of row 1021 (534660024) has no monster route, only a chest. The keys (pictures) follow the table rows again: 1021 = OdSpider_04 (dark red), 1025 = OdSpider_04_V01 (yellow-orange); the 15 November swap had moved them along with the names.

## build_pets.py keeps the spider fix (2026-12-18)
`extra_pets.json` now holds `itemNames` (the two spiders take their name from each other's pet item), `souls` (soul 534660020 -> OdSpider_04_V01, 534660024 -> OdSpider_04, from ItemGetRoute) and the model rule OdSpider_04_V01 <- OdSpider_04. A rebuild with Item.bin and NpcLoot.bin gives pets, souls and shop identical to the live `pets.json`; only monster 2090446 (-> pet 1026 in the live file) is not produced by the script.
## Every table of 2.0.18 is readable (2026-12-30)
`layouts-2.0.18.json` adds the 34 tables that had no layout (the Abyss Outland, housing, combat info and damage log tables, QuestStep, SeasonSchedule, GlobalSetting and others); `decode_all_tables.py` now reads all 400 tables. They were solved from the column hashes in the file header: a field with the same name and type has the same hash in every table. CutsceneEvent and GlobalSetting use every byte, but some column borders are guesses, so they skip the column check; do not rely on their `Unknown*` / `New*` fields.
