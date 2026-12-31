#!/usr/bin/env python3
"""Checks Client/assets/aion2/gear/gear_calc.json (run: python3 -I Tools/aion2-dat/test_gear_calc.py). Exit 1 on a failed check."""
import json
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
PATH = os.path.join(ROOT, "Client", "assets", "aion2", "gear", "gear_calc.json")
g = json.load(open(PATH, encoding="utf-8"))
fails, notes = [], []


def check(ok, msg):
    if not ok:
        fails.append(msg)


size = os.path.getsize(PATH)
check(size < 1_500_000, f"file too big: {size}")
items = g["items"]
check(items["210530053"]["lines"] == 4, "Nuakums gloves must have 4 lines")
check(items["210530053"]["kind"] == "drop" and items["210530053"]["level"] == 86, "Nuakums gloves: drop, level 86")
bad = [i for i, e in items.items() if sum(p[1] for p in e["pool"]) != 100000]
check(not bad, f"pool weights not 100000: {bad[:5]}")
check(g["best"]["light"]["gladiator"]["gloves"] in g["chains"]["light"]["gloves"][-1]["ids"], "best light gladiator gloves = end of the gloves chain")
levels = [s["level"] for s in g["chains"]["light"]["gloves"]]
check(levels[:6] == [62, 70, 78, 86, 94, 102] and levels == sorted(levels), f"gloves chain levels: {levels}")
for race in ("light", "dark"):
    for c, slots in g["best"][race].items():
        for slot, iid in slots.items():
            check(str(iid) in items, f"best {race}/{c}/{slot} {iid} not in items")
            check(items[str(iid)]["slot"] == slot, f"best {race}/{c}/{slot}: item slot is {items[str(iid)]['slot']}")
slot_tokens = {}
for e in items.values():
    slot_tokens.setdefault(e["slot"], set()).update(p[0] for p in e["pool"])
for slot, pr in g["prios"].items():
    wanted = list(pr["must"]) + [t for grp in pr["list"] for t in grp]
    for t in wanted:
        st = g["stats"].get(t)
        check(st is not None, f"prio token {t} ({slot}) has no stats entry")
        if st and not st.get("pseudo") and t not in slot_tokens.get(slot, ()):
            notes.append(f"prio token {t} of slot {slot} is in no item pool of that slot")
check(set(g["priosPvp"]) == set(g["prios"]), f"PvP: other slots than PvE: {sorted(set(g['priosPvp']) ^ set(g['prios']))}")
for slot, pr in g["priosPvp"].items():
    best = [items[str(s[slot])] for r in g["best"].values() for s in r.values() if slot in s]
    for t in pr["must"] + [t for grp in pr["list"] for t in grp]:
        check(g["stats"].get(t, {}).get("pseudo") or all(any(p[0] == t for p in e["pool"]) for e in best), f"PvP: {t} cannot come on {slot}")
check([(x["key"], x.get("pvp", False)) for x in g["guides"]] == [("top", False), ("aion2index", False), ("raidrelay", False), ("metabot", False), ("arthars", False), ("nirr", False), ("abyss", True), ("raidrelay", True)], "the guides to choose from")
for x in g["guides"]:
    check((x["url"].startswith("https://") or x["key"] in ("top", "abyss")) and len(x["date"]) == 10 and x["name"], f"guide {x['key']}: name, link and date")
    check(set(x["prios"]) == set(g["classes"]), f"guide {x['key']}: a class is missing")
    for c, slots in x["prios"].items():
        check(set(slots) == set(g["prios"]), f"guide {x['key']}, {c}: other slots: {sorted(set(slots) ^ set(g['prios']))}")
        check(slots["bracelet"] == {"must": ["Wisdom", "Illusion", "Destruction", "Death"], "list": [["Justice"]]}, f"guide {x['key']}, {c}: bracelet")
        for slot, pr in slots.items():
            keys = pr["must"] + [t for grp in pr["list"] for t in grp]
            skills = {str(s[0]) for s in g["classes"][c]["actives" if slot in ("ring", "weapon", "offhand") else "passives"]}
            best = [items[str(g["best"][r][c][slot])] for r in g["best"]]
            check(pr["must"] and all(pr["list"]) and len(set(keys)) == len(keys), f"guide {x['key']}, {c}/{slot}: an empty place or a line twice")
            check(all(t in skills if t.isdigit() else all(any(p[0] == t for p in e["pool"]) for e in best) for t in keys), f"guide {x['key']}, {c}/{slot}: a line cannot come there: {keys}")
heal = "AmplifyHpHealGet"  # not in the guide, wanted by the players before accuracy and critical hit; only a helmet can have it
check(g["prios"]["helm"]["list"][:3] == [[heal], ["WeaponAccuracy"], ["Critical"]], f"helmet: incoming healing before accuracy and critical hit: {g['prios']['helm']['list']}")
check([s for s, t in slot_tokens.items() if heal in t] == ["helm"], "incoming healing is in the pool of another slot too")
check(g["prios"]["bracelet"] == {"must": ["Wisdom", "Illusion", "Destruction", "Death"], "list": [["Justice"]], "passives": False}, f"bracelet: four required lines, Justice as the fifth: {g['prios']['bracelet']}")
for sid, tok in g["ids"].items():
    check(tok in g["stats"], f"id {sid} -> {tok} not in stats")
rolled = set().union(*slot_tokens.values())
check(rolled <= set(g["ids"].values()), f"stats of the pools without a stat id: {sorted(rolled - set(g['ids'].values()))}")
for tok, st in g["stats"].items():
    if not st.get("pseudo"):
        check(all(st["names"].values()), f"{tok}: a name is missing")
for c, cl in g["classes"].items():
    check(cl["offhand"] == ["guarder"] and all("offhand" in g["best"][r][c] for r in g["best"]), f"{c}: no off hand")
    check(len(cl["passives"]) == 10, f"{c}: passive pool size {len(cl['passives'])}")
    check(len(cl["best"]) == 2, f"{c}: best size")
    pool = [a[0] for a in cl["actives"]]
    wanted = cl["rings"]["20"] + cl["rings"]["16"]
    check(len(pool) == 12 and cl["rings"]["20"] and cl["rings"]["16"] and len(set(wanted)) == len(wanted) and set(wanted) <= set(pool), f"{c}: the skills for the rings: {cl['rings']}")
check(len(g["fixed"]) >= 22 and 110530047 in g["fixed"] and not any(str(i) in items for i in g["fixed"]), f"spirit-forged pieces have fixed lines: {len(g['fixed'])}")
check(any(i["level"] < 45 for i in items.values()), "gold pieces under level 45 are there")
check(set(g["meta"]["caps"]) == {"WeaponAccuracy", "Critical"} and all(500 < v < 10000 for v in g["meta"]["caps"].values()), f"guide's caps: {g['meta']['caps']}")
check(sorted(g["reset"]) == ["1", "2", "3", "4", "5"] and all(k > 0 and n > 0 for k, n in g["reset"].values()), f"reset cost: {g['reset']}")
print(f"{size} bytes, {len(items)} items, {len(g['stats'])} stats")
for n in sorted(set(notes)):
    print("NOTE:", n)
for f in fails:
    print("FAIL:", f)
sys.exit(1 if fails else 0)
