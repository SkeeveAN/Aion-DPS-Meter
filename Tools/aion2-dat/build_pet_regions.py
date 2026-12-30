"""Writes Client/assets/aion2/pets/regions.json: the named regions of the three world maps (Verteron, Altgard, Abyss) and the pets that
have a spawn point in each, for the "Region" tab of the pet settings.

Usage: build_pet_regions.py <Subzone.bin> <WorldMapUIRegion.bin> <unpacked AION2/Content/Data/Map> <l10n dir> <pets.json> <spawns.json> <out.json> [soul_places.json]
(the two tables decrypted with dectable.py, the map folder and l10n as for build_spawns.py / extract_l10n.py; soul_places.json from build_soul_routes.py)

With soul_places.json every pet whose soul has places in the client's own "Fundorte" list (ItemGetRoute) is set to exactly those places (2026-10-11);
only the pets without any (chests, shop, quests) keep the regions derived from their spawn points below.

How it works (2026-10-10): every MapData.dat holds the area volumes as text-named `Points` (Vector2D, x and y as the upper five bytes of a
little-endian double, 16 bytes per point) preceded by the volume's name `<Name>_Subzone`. `Subzone.dat` pairs that name with a text key
`STR_Subzone_<Name>`; `WorldMapUIRegion.dat` lists the keys the world map shows as regions (`Region_Rank1`; `Region_Rank2` are the small
places: camps, outposts). A spawn point belongs to the smallest Rank1 area around it, else the smallest Rank2 area, else the smallest
named area at all. The region's name is `String_<key>_body` in every language.
"""
import collections
import json
import os
import re
import struct
import sys

from build_spawns import parse as spawn_groups

XOR = bytes([0x25, 0x00, 0xA8, 0x00, 0x7E, 0x00, 0x91, 0x00])
LANGS = {"en": "en-US", "de": "de-DE", "fr": "fr-FR", "es": "es-ES", "ru": "ru-RU", "pt": "pt-BR", "ja": "ja-JP", "ko": "ko-KR"}
MAPS = {
    "verteron": ["World/World_L/World_L_A"],
    "altgard": ["World/World_D/World_D_A"],
    "abyss": ["Intersever/Abyss/Abyss_Reshanta_A"],  # Lower Abyss
    "abyss_middle": ["Intersever/Abyss/Abyss_Reshanta_C"],  # Middle Abyss: open since 30 December 2026, no client "Fundorte" yet, so only the spawn points count
    "abyss_outer": ["Intersever/Abyss/Abyss_Reshanta_D"],  # Outer Abyss (not the "Abyss Outland", which is the solo battle on map 190): out since 24 November 2026, no client "Fundorte" yet, so only the spawn points count
}

ONLY_SPAWNS = ("abyss_middle", "abyss_outer")  # groups without places in the client's own list


def strings(b):
    """FStrings of a data table: i32 negative length, UTF-16 XOR-ed from the start of each string."""
    i, out = 0, []
    while i < len(b) - 4:
        n = struct.unpack_from("<i", b, i)[0]
        if -6000 < n < -1:
            raw = b[i + 4:i + 4 - 2 * n]
            if len(raw) == -2 * n:
                try:
                    t = bytes(c ^ XOR[k % 8] for k, c in enumerate(raw)).decode("utf-16-le")
                    if all(32 <= ord(c) < 0x3000 for c in t.rstrip("\0")) and len(t) > 1:
                        out.append(re.sub(r"[^A-Za-z0-9_:]+$", "", t))
                        i += 4 + 2 * -n
                        continue
                except UnicodeDecodeError:
                    pass
        i += 1
    return out


def dbl(raw):
    return struct.unpack("<d", raw)[0]


def polygons(path):
    """{volume name: [(x, y), ...]} of one MapData.dat (the whole file is XOR-ed with 25 a8 7e 91)."""
    key = (0x25, 0xA8, 0x7E, 0x91)
    d = bytes(c ^ key[i % 4] for i, c in enumerate(open(path, "rb").read()))
    out = {}
    for m in re.finditer(rb"Points\x00", d):
        j = d.find(b"Vector2D\x00", m.start(), m.start() + 80)
        if j < 0:
            continue
        best, end = [], 0
        for o in range(48):
            pts, p = [], j + 9 + o
            while p + 16 <= len(d):
                x, y = dbl(d[p:p + 8]), dbl(d[p + 8:p + 16])
                if not (abs(x) < 6e5 and abs(y) < 6e5 and x and y and d[p:p + 3] == b"\0\0\0" and d[p + 8:p + 11] == b"\0\0\0"):
                    break
                pts.append((x, y))
                p += 16
            if len(pts) > len(best):
                best, end = pts, p
        # the volume's name stands BEFORE its Points (name twice, then `Points`); the name after the points is the next volume's
        names = re.findall(rb"([A-Za-z0-9_]*[Ss]ubzone[A-Za-z0-9_]*)\x00", d[max(0, m.start() - 160):m.start()])
        if names and len(best) >= 3:
            out[names[-1].decode()] = best
    return out


def inside(x, y, poly):
    c = False
    for (x1, y1), (x2, y2) in zip(poly, poly[1:] + poly[:1]):
        if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1) + x1:
            c = not c
    return c


def area(p):
    return abs(sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(p, p[1:] + p[:1]))) / 2


# The island zones have no usable area volumes of their own: Eternity Island's spawns sit inside the "Kraka Footpath" volume, the Immortality and
# Spirit islands' inside other big boxes. The spawn groups are named after their island, so those spawn points are assigned by that tag instead.
ISLANDS = {
    "World/World_L/World_L_A": {"IoE": "STR_IslandOfEternity_Subzone4", "IoC": "STR_IslandofCrimson_Subzone"},
    "World/World_D/World_D_A": {"IoI": "STR_Subzone_IslandofImmortality", "IOS": "STR_IslandOfSpirit_Subzone"},
}


def island_points(map_dir, map_name):
    """{(npc id, x, y): region key} of the spawn points whose group is tagged with an island (`M_FE_IoE_...`, `M_D1_IoI_...`)."""
    tags = ISLANDS.get(map_name)
    out = {}
    if not tags:
        return out
    for name, ids, pos in spawn_groups(os.path.join(map_dir, map_name, "MapData.dat")):
        tag = next((t for t in tags if re.search(rf"_{t}_", name)), None)
        if tag:
            for npc in ids:
                out[(str(npc), round(pos[0]), round(pos[1]))] = tags[tag]
    return out


EVENTS = "_events"  # pets that only spawn in the event and quest phases of the maps
EVENT_NAMES = {"en": "Events", "de": "Events", "fr": "Événements", "es": "Eventos", "ru": "События", "pt": "Eventos", "ja": "イベント", "ko": "이벤트"}
# pets the client lists in a region although the game data has no spawn point there (patrolling monsters): region key -> pet ids
EXTRA = {
    "STR_Subzone_TolbasForest_Southern": [1004, 1123],  # Patrouillierende Fossa (St. 25); Junges-Hornursus (St. 25)
    "STR_Subzone_TolbasForest_NightlyDewCave": [1123],  # Junges-Hornursus (St. 25), Abendtauhöhle
    "STR_Subzone_KrakaFootPath": [1123],  # Ursusjunges (Hügel) (St. 39)
}  # the three Young Ursus places are what the pet's own "Fundorte" page in the client lists; the NPCs have no spawn point in the map data
OTHER = "_other"  # pets that spawn outside every named area; the client names it


def main():
    sub_path, ui_path, map_dir, l10n_dir, pets_path, spawns_path, out_path = sys.argv[1:8]
    places = json.load(open(sys.argv[8])) if len(sys.argv) > 8 else {}  # {pet id: [[map id, zone id, STR key, npc id]]}
    map_group = {1010: "verteron", 1110: "altgard", 20: "abyss"}
    unnamed = set()
    rows, cur = [], None
    for t in strings(open(ui_path, "rb").read())[1:]:
        if t.startswith("STR_") and not t.endswith("_Desc"):
            cur = [t]
            rows.append(cur)
        elif cur is not None:
            cur.append(t)
    rank1 = [r[0] for r in rows if "EWorldMapInfoType::Region_Rank1" in r]
    rank2 = [r[0] for r in rows if "EWorldMapInfoType::Region_Rank2" in r]
    sub = strings(open(sub_path, "rb").read())
    str2sub = collections.defaultdict(set)
    for i, t in enumerate(sub):
        if t.startswith("STR_") and i > 0 and "ubzone" in sub[i - 1]:
            str2sub[t].add(sub[i - 1])
    l10n = {lang: json.load(open(os.path.join(l10n_dir, f"l10n_{loc}.json"), encoding="utf-8")) for lang, loc in LANGS.items()}

    def names(key):
        n = {lang: l10n[lang].get(f"String_{key}_body") for lang in LANGS}
        return {lang: v or n["en"] for lang, v in n.items()} if n["en"] else None

    pets = json.load(open(pets_path, encoding="utf-8"))
    monsters = pets["monsters"]
    known = {int(k) for k in pets["pets"]}
    spawns = json.load(open(spawns_path))["maps"]
    others = [k for k in str2sub if k not in rank1 and k not in rank2 and names(k)]
    groups = []
    for gid, maps in MAPS.items():
        found = collections.defaultdict(set)
        layer_pets = set()
        for map_name in maps:
            poly = polygons(os.path.join(map_dir, map_name, "MapData.dat"))
            # on the open world maps a box 20 times the size of the next volume is a catch-all that covers the whole map (Verteron: "Destroyed Abyss Gate", Altgard: "Amunta's Hideout"), not a region; the Abyss maps are one named zone each (Black Fragments), which stays
            sizes = sorted(area(p) for p in poly.values())
            catch_all = {n for n, p in poly.items() if map_name.startswith("World/") and len(sizes) > 1 and area(p) > 20 * sizes[-2]}
            poly = {n: p for n, p in poly.items() if n not in catch_all}
            if catch_all:
                print(map_name, "catch-all volume left out:", ", ".join(sorted(catch_all)))
            tiers = [[(k, area(poly[sn]), poly[sn]) for k in ks for sn in str2sub.get(k, ()) if sn in poly] for ks in (rank1, rank2, others)]
            islands = island_points(map_dir, map_name)
            for key, npcs in spawns.items():
                if key.startswith(map_name + "/InstanceLayer"):
                    # event and quest phases of the same map: not where a pet lives, but the only place of some pets
                    for npc in npcs:
                        ids = monsters.get(npc)
                        layer_pets.update((ids if isinstance(ids, list) else [ids]) if ids else ())
                    continue
                if key != map_name:
                    continue
                for npc, points in npcs.items():
                    ids = monsters.get(npc)
                    for x, y, _ in points if ids else ():
                        island = islands.get((npc, x, y))
                        if island:
                            found[island].update(ids if isinstance(ids, list) else [ids])
                            continue
                        for tier in tiers:
                            hit = [(a, k) for k, a, p in tier if inside(x, y, p)]
                            if hit:
                                found[min(hit)[1]].update(ids if isinstance(ids, list) else [ids])
                                break
                        else:
                            found[OTHER].update(ids if isinstance(ids, list) else [ids])  # in no named area at all
        regions, other = [], None
        if gid == "verteron":
            for key, extra_ids in EXTRA.items():
                found[key].update(extra_ids)
        # the client's own places win for every pet that has some
        for pet in map(int, places if gid not in ONLY_SPAWNS else ()):
            for ids in found.values():
                ids.discard(pet)
            layer_pets.discard(pet)
        for pet, entries in places.items() if gid not in ONLY_SPAWNS else ():
            for map_id, zone_id, key, npc in entries:
                if map_group.get(map_id) != gid:
                    continue
                if key and names(key):
                    found[key].add(int(pet))
                else:
                    unnamed.add((gid, zone_id, key))
        for key, ids in found.items():
            ids = sorted(i for i in ids if i in known)
            if ids and key == OTHER:
                other = {"key": OTHER, "names": {}, "pets": ids}
            elif ids and names(key):
                regions.append({"key": key, "names": names(key), "pets": ids})
        regions.sort(key=lambda r: r["names"]["en"].casefold())
        only_events = sorted(i for i in layer_pets if i in known and not any(i in r["pets"] for r in regions) and not (other and i in other["pets"]))
        if only_events:
            regions.append({"key": EVENTS, "names": EVENT_NAMES, "pets": only_events})
        if other:
            regions.append(other)
        groups.append({"id": gid, "regions": regions})
        print(gid, len(regions), "regions")
    if unnamed:
        print("client places without a text, left out:", sorted(unnamed))
    json.dump({"groups": groups}, open(out_path, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))


main()
