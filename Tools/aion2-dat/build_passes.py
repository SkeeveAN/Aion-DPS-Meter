"""Builds Client/assets/aion2/tickets/passes.json: the Daeva passes (battle passes and event passes) of the global server.

Usage:  python3 build_passes.py <BattlePassGroup.json (decoded table)> <l10n dir (extract_l10n.py output)> <out.json> [first_id]

One entry per pass of the Elyos side (ids 10xxx) with its Asmodian twin (20xxx): the id of the entry in the pass frame 0x24e3 for both sides,
the weekly experience limit, the end (on the clock the game shows: US west coast time, 16:00 UTC = 09:00 in summer and 08:00 in winter) and the names in every language from the game's own text.
The ticket id (99000010 + position) is the id of our own ticket that holds the reading; the first two keep the ids they always had.
"costs" is what the levels cost, as [how many levels, experience each] one after the other, the last one repeating (after the last level every 5,000 experience bring a reward): the steps of
the pass' achievement (BattlePass.json -> AchievementStep.json, read from the folder of BattlePassGroup.json). Checked against every level seen in the game (13 to 16 and 82 of the first
pass, 4 to 51 of the second). "levels" is the older form, for clients up to 2.15.4: they refuse the whole list without its three fields where it is there.
Run this after every client patch (new passes show up in BattlePassGroup) and publish the file; clients take it without a release.
"""
import datetime
import itertools
import json
import os
import sys
import zoneinfo

table_path, l10n_dir, out = sys.argv[1:4]
first_id = int(sys.argv[4]) if len(sys.argv) > 4 else 10044
LANGS = {"en": "en-US", "de": "de-DE", "fr": "fr-FR", "es": "es-ES", "ru": "ru-RU", "pt": "pt-BR", "ja": "ja-JP", "ko": "ko-KR"}
tables = {}
for code, loc in LANGS.items():
    d = json.load(open(f"{l10n_dir}/l10n_{loc}.json", encoding="utf-8"))
    tables[code] = next(iter(d.values())) if isinstance(d, dict) and len(d) < 5 else d

rows = json.load(open(table_path, encoding="utf-8"))["Properties"]["Data"]
by_id = {r["ID"]["Value"]: r for r in rows}

def end_clock(row):
    utc = datetime.datetime(1, 1, 1) + datetime.timedelta(microseconds=row["EndTime"]["Ticks"] // 10)
    # the game shows the time of the US west coast: 7 hours behind in summer time, 8 in winter (Dec 16 2026 16:00 UTC = 08:00)
    local = utc.replace(tzinfo=datetime.timezone.utc).astimezone(zoneinfo.ZoneInfo("America/Los_Angeles"))
    return local.strftime("%Y-%m-%dT%H:%M")

def names(row):
    key = "String_" + row["Title"]["Key"] + "_body"
    return {code: tables[code].get(key) or tables["en"].get(key, "") for code in LANGS}

def table(name):
    return json.load(open(os.path.join(os.path.dirname(table_path), name + ".json"), encoding="utf-8"))["Properties"]["Data"]

# the pass (its free row) -> the achievement whose steps are the levels
ACHIEVEMENTS = {r["GroupName"]: r["Unknown15_Int"] for r in table("BattlePass") if r["Name"].endswith("_Free")}
STEPS = {}
for step in table("AchievementStep"):
    STEPS.setdefault(step["AchievementId"], []).append((step["Step"], step["Count"]))

def costs(row):
    counts = [0] + [count for _, count in sorted(STEPS.get(ACHIEVEMENTS.get(row["Name"]), []))]
    return [[len(list(same)), cost] for cost, same in itertools.groupby(b - a for a, b in zip(counts, counts[1:]))]

# for older clients: the levels whose cost was known (checked in the game): first level, cost of the next ones, experience below which the level is known
LEVELS = {10044: {"first": 400, "step": 1600, "known": 24400}, 10045: {"first": 700, "step": 700, "known": 10500}}

passes = []
for light_id in sorted(i for i in by_id if i >= first_id and i < 20000 and by_id[i]["ExpLimitType"].endswith("Weekly")):
    dark_id = light_id + 10000
    if dark_id not in by_id:
        continue
    light = by_id[light_id]
    entry = {
        "ticket": 99000010 + len(passes),
        "light": light_id,
        "dark": dark_id,
        "limit": light["ExpLimitValue"],
        "end": end_clock(light),
        "names": {"light": names(light), "dark": names(by_id[dark_id])},
    }
    entry["costs"] = costs(light)
    if light_id in LEVELS:
        entry["levels"] = LEVELS[light_id]
    passes.append(entry)

json.dump({"passes": passes}, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(len(passes), "passes ->", out)
