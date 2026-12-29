"""build_zone_difficulty.py <Table folder> <l10n folder> <assets/aion2/zones>: writes difficulty.json, how hard the instance of a zone id is, in the game's own words.
Fire Temple exists three times (600021 to 600023) under one name: exploration, conquest and conquest (hard). A transcendence dungeon names its step only in its reward ("reward_Arkanis_G_04" for the zone
"Arkanis_G_09"); checked against uploaded fights, whose step comes from the boss's hit points (610012 = 2, 610062 = 4). The instances of the kind "Awaken" have the difficulty in their name already."""
import json, os, re, sys
table, l10n, out = sys.argv[1:4]
PARTY = {"Easy": "STR_DUNGEONDIFFICULTY_EASY", "Normal": "STR_DUNGEONDIFFICULTY_NORMAL", "Advanced": "STR_DUNGEONDIFFICULTY_ADVANCED", "Hard": "STR_DUNGEONDIFFICULTY_HARD"}
RAID = {d: f"UI_PARTYDUNGEON_RAID_DIFFICULTY_{d.upper()}" for d in ("Easy", "Normal", "Advanced")}
OTHER = {d: f"UI_AWAKEN_DIFFICULTY_{d.upper()}" for d in ("Easy", "Normal", "Hard", "Extreme", "Despair", "Hell")}
KINDS = {"Party": PARTY, "Raid": RAID, "Matching": OTHER}
LANGUAGES = {"en": "en-US", "de": "de-DE", "fr": "fr-FR", "es": "es-ES", "ru": "ru-RU", "pt": "pt-BR", "ja": "ja-JP", "ko": "ko-KR"}
# the game of this region has no Chinese texts
CHINESE = {"STR_DUNGEONDIFFICULTY_EASY": ("探索", "探索"), "STR_DUNGEONDIFFICULTY_NORMAL": ("征服", "征服"), "STR_DUNGEONDIFFICULTY_ADVANCED": ("征服[困难]", "征服[困難]"), "STR_DUNGEONDIFFICULTY_HARD": ("超越", "超越"),
           "EASY": ("简单", "簡單"), "NORMAL": ("普通", "普通"), "ADVANCED": ("困难", "困難"), "HARD": ("困难", "困難"), "EXTREME": ("极限", "極限"), "DESPAIR": ("绝望", "絕望"), "HELL": ("地狱", "地獄")}

def rows(o):
    if isinstance(o, dict):
        if "DungeonDifficulty" in o and "ID" in o: yield o
        else:
            for v in o.values(): yield from rows(v)
    elif isinstance(o, list):
        for v in o: yield from rows(v)

zones, used = {}, set()
for r in rows(json.load(open(os.path.join(table, "Dungeon.json"), encoding="utf-8"))):
    kind, difficulty = r["DungeonType"].split("::")[-1], r["DungeonDifficulty"].split("::")[-1]
    key = KINDS.get(kind, {}).get(difficulty)
    if not key: continue
    step = re.search(r"_G_(\d+)$", str(r.get("RewardOdEnergyCube"))) if key == PARTY["Hard"] else None
    zones[str(r["ID"]["Value"])] = {"word": key, **({"step": int(step[1])} if step else {})}
    used.add(key)
words = {}
for key in sorted(used):
    words[key] = {lang: json.load(open(os.path.join(l10n, f"l10n_{file}.json"), encoding="utf-8"))[f"String_{key}_body"] for lang, file in LANGUAGES.items()}
    words[key]["zh"], words[key]["zh-TW"] = CHINESE.get(key) or CHINESE[key.rsplit("_", 1)[1]]
json.dump({"_note": "Difficulty of the instances that share a name, by zone id, in the game's words (Tools/aion2-dat/build_zone_difficulty.py)", "words": words, "zones": dict(sorted(zones.items(), key=lambda z: int(z[0])))},
          open(os.path.join(out, "difficulty.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(len(zones), "zones", {k: v for k, v in zones.items() if k in ("600021", "600022", "600023", "610012", "610062", "600082")}); print(words["STR_DUNGEONDIFFICULTY_ADVANCED"])
