"""Adds the Large Hidden Cubes (new 2026-12-02, five keys to open) to Client/assets/aion2/maps/gather.json: one object "cubebig" (kind Cube) with the places of
every `EnvObj_<Region>_HiddenCubeBig_*` spawn group of the world map (like build_hidden_cubes.py does for the small ones).

Usage: build_large_cubes.py <unpacked AION2/Content/Data/Map> <l10n dir> <gather.json>

The env object ids come from the EnvObjData table of client 2.0.14 (Tools/aion2-dat/decrypt_all_tables.py reads it): E_L1_Global_HiddenCube_Big 1201756 (Verteron, five keys; all 79
spawn groups of World_L_A name it, and it is the id the game announced in the capture of 2026-12-02 10:05, opened with five keys, 66 -> 61), E_D1_Global_HiddenCube_Big 1301466 (Altgard, five keys;
the groups of World_D_A are named `E_D1_HiddenCube_Big_<Region>_HiddenBox_<n>`, not `EnvObj_...`; 57 groups), and four more with ten keys and no spawn group in the world maps (the server places
them): E_L1_HiddenCube_Big 1201754, E_L2_HiddenCube_Big 1201755, E_D1_HiddenCube_Big 1301464, E_D2_HiddenCube_Big 1301465.
"""
import json
import os
import re
import sys

import build_hidden_cubes as hc

LARGE = {"World/World_L/World_L_A": 1201756, "World/World_D/World_D_A": 1301466}
KEY = "EnvObjData_E_L1_HiddenCube_Big_desc"
# the group names of the world maps: EnvObj_<Region>_HiddenCube..., and in Altgard for the large ones E_D1_HiddenCube_Big_<Region>_HiddenBox_<n>
hc.GROUP = re.compile(rb"(?:EnvObj_|E_)[A-Za-z0-9_]*(?:HiddenCube|HiddenBox)[A-Za-z0-9_]*")


def main():
    map_dir, l10n_dir, out = sys.argv[1:4]
    l10n = {lang: json.load(open(os.path.join(l10n_dir, f"l10n_{code}.json"), encoding="utf-8")) for lang, code in hc.LANGS.items()}
    names = {lang: t[KEY] for lang, t in l10n.items()}
    per_map = {}
    for table, large_id in LARGE.items():
        path = os.path.join(map_dir, table, "MapData.dat")
        seen, points = set(), []
        for name, env_id, pts in hc.groups(path, {large_id: "large"}):
            if "Big" not in name and "BIg" not in name:
                continue
            unique = list(dict.fromkeys(pts))
            if (name, tuple(unique)) in seen:
                continue
            seen.add((name, tuple(unique)))
            points.extend([list(p) for p in unique])
        per_map[table] = [list(p) for p in dict.fromkeys(tuple(p) for p in points)]
    raw = open(out, encoding="utf-8").read()
    data = json.loads(raw)
    data["objects"]["cubebig"] = {"kind": "Cube", "names": names, "count": sum(len(p) for p in per_map.values())}
    for table, points in per_map.items():
        data["maps"].setdefault(table, {})["cubebig"] = points
    open(out, "w", encoding="utf-8").write(json.dumps(data, ensure_ascii=False, separators=(",", ":")) + ("\n" if raw.endswith("\n") else ""))
    print("large cubes:", {t: len(p) for t, p in per_map.items()}, "places;", names["en"], "/", names["de"])


if __name__ == "__main__":
    main()
