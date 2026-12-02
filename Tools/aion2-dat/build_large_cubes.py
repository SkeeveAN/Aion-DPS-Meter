"""Adds the Large Hidden Cubes (new 2026-12-02, five keys to open) to Client/assets/aion2/maps/gather.json: one object "cubebig" (kind Cube) with the places of
every `EnvObj_<Region>_HiddenCubeBig_*` spawn group of the world map (like build_hidden_cubes.py does for the small ones).

Usage: build_large_cubes.py <unpacked AION2/Content/Data/Map> <l10n dir> <gather.json>

The env object id of the Verteron ones (E_L1_HiddenCube_Big) is 1201756: all 79 groups of World_L_A name it, and it is the id the game announces
(seen in the capture of 2026-12-02 10:05: opened with five keys, 66 -> 61). The other new ones (E_L2_HiddenCube_Big, E_L1_Global_HiddenCube_Big, E_D1_Global_HiddenCube_Big) have no
spawn group in the world maps (the server places them); their ids are in the client's table, which could not be read yet.
"""
import json
import os
import sys

import build_hidden_cubes as hc

LARGE_ID = 1201756
KEY = "EnvObjData_E_L1_HiddenCube_Big_desc"


def main():
    map_dir, l10n_dir, out = sys.argv[1:4]
    l10n = {lang: json.load(open(os.path.join(l10n_dir, f"l10n_{code}.json"), encoding="utf-8")) for lang, code in hc.LANGS.items()}
    names = {lang: t[KEY] for lang, t in l10n.items()}
    path = os.path.join(map_dir, "World/World_L/World_L_A", "MapData.dat")
    seen, points = set(), []
    for name, env_id, pts in hc.groups(path, {LARGE_ID: "E_L1_HiddenCube_Big"}):
        if "HiddenCubeBig" not in name and "HiddenCubeBIg" not in name:
            continue
        unique = list(dict.fromkeys(pts))
        if (name, tuple(unique)) in seen:
            continue
        seen.add((name, tuple(unique)))
        points.extend([list(p) for p in unique])
    points = [list(p) for p in dict.fromkeys(tuple(p) for p in points)]
    raw = open(out, encoding="utf-8").read()
    data = json.loads(raw)
    data["objects"]["cubebig"] = {"kind": "Cube", "names": names, "count": len(points)}
    data["maps"].setdefault("World/World_L/World_L_A", {})["cubebig"] = points
    open(out, "w", encoding="utf-8").write(json.dumps(data, ensure_ascii=False, separators=(",", ":")) + ("\n" if raw.endswith("\n") else ""))
    print("large cubes:", len(points), "places;", names["en"], "/", names["de"])


if __name__ == "__main__":
    main()
