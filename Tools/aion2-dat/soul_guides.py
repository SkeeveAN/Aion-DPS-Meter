#!/usr/bin/env python3
"""The guides a player can choose in the gear calculator beside the community guide (wakayashi.gg) and our own PvP list. build_gear_calc.py turns them into "guides" of gear_calc.json.

Usage:  python3 -I Tools/aion2-dat/soul_guides.py --pages DIR [--shares DIR]     rewrites the snapshot guide/soul_guides_<date>.json
        python3 -I Tools/aion2-dat/soul_guides.py --abyss FILE --date DATE       rewrites guide/abyss_lines_<date>.json
        python3 -I Tools/aion2-dat/soul_guides.py --pve FILE --date DATE         rewrites guide/pve_lines_<date>.json

  --pages   one saved page per class (<class>.html) of aion2index.com: the English "/upgrades" page of any character of that class. robots.txt allows these pages without parameters,
            5 seconds apart; the PvP tab (?meta=) and the API are NOT allowed, so its PvP list is not read. Only the lists are kept, never a character.
  --shares  saved answers of cielui.com (<class>_pve.json); without it they are fetched (its robots.txt allows everything).
  --abyss   what the best of the game's own Abyss ranking wear, one line of JSON per player ({"cls", "rank", "kills", "pieces": [{"slot", "stats": [[id, value, extra]], "skills": [[id, ...]]}]}),
            without names: the ranking list is in the client's recording (0x558d), the pieces are on the players' official pages. Only the shares go into the file.
  --pve     the same for the best of the Nightmare and the Transcendence ranking (a player counts with the better of the two ranks).

aion2index.com: its own order per class and slot, best first, with the share of Korea's top players who wear a line. A page only lists pieces that can still improve; lines the character
already has are missing in the numbered list and stand under "Your lines". Slots a page does not list come from the shares, which are the same numbers (2026-12-30: 331 values, at most 0.5 apart).
The PvP list per class is the Abyss ranking of Global (Europe, Elyos; 2026-12-31): what Korea's top players wear is no guide for Global (the user, 2026-12-31). Players with fewer than 50
kills are not counted: they made their points without fighting players. The list "top players" for PvE comes from the same source: the Nightmare and Transcendence rankings of Global.
cielui.com: what Korea's top players wear in PvE, only for the slots an aion2index.com page does not list. It leaves out the same lines for all classes, each gets the share the class has of it on the slot beside it (HOLES, 2026-12-30:
checked in PvE against aion2index.com).
The others are written guides, read by hand on 2026-12-30: facts only (which line in which place), with their name and link in the calculator.
"""
import argparse
import datetime
import glob
import html
import json
import os
import re
import sys
import time
import urllib.parse
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
GUIDE_DIR = os.path.join(HERE, "guide")
CLASSES = {"gladiator": "검성", "templar": "수호성", "assassin": "살성", "ranger": "궁성", "sorcerer": "마도성", "elementalist": "정령성", "cleric": "치유성", "chanter": "호법성", "fighter": "권성"}
INDEX_SLOT = {"Main hand": "weapon", "Off hand": "offhand", "Helmet": "helm", "Shoulders": "shoulder", "Torso": "torso", "Pants": "pants", "Gloves": "gloves", "Cape": "cape", "Boots": "boots",
              "Earring": "earring", "Necklace": "necklace", "Ring": "ring", "Bracelet": "bracelet"}
SHARE_SLOT = {"MainHand": "weapon", "SubHand": "offhand", "Helmet": "helm", "Shoulder": "shoulder", "Torso": "torso", "Pants": "pants", "Gloves": "gloves", "Cape": "cape", "Boots": "boots",
              "Earring": "earring", "Necklace": "necklace", "Ring": "ring", "Bracelet": "bracelet"}
HOLES = [("torso", "Perfect", "boots"), ("shoulder", "HardHit", "cape"), ("necklace", "CombatSpeed", "gloves"), ("necklace", "STR", "weapon"), ("necklace", "AGI", "weapon"),
         ("earring", "MoveSpeed", "boots"), ("earring", "STR", "weapon"), ("earring", "AGI", "weapon"), ("ring", "STR", "weapon"), ("ring", "AGI", "weapon")]
# The share of the players from which a line is required, then the priorities 2 to 6; below the last one it is not wanted.
BANDS = [95, 80, 60, 45, 30, 15]

# ---- the written guides: slot -> (required, then the priorities). PASSIVES: the class's two best passives; ACTIVES: the skills it wants on level 20, ACTIVES16: on level 16.
PASSIVES, ACTIVES, ACTIVES16 = "*passives", "*actives", "*actives16"
HIT = ["WeaponAccuracy", "Critical"]   # "while you still need more"
RAIDRELAY = {
    "weapon": (["CombatSpeed"], [["AmplifyWeaponDamage"], ["AmplifyAllDamage"], ["STR"], ["AdditionalHitRate", "AGI", "WeaponFixingDamage"], HIT]),
    "helm": (["HardHit"], [["DamageRatio"], ["WeaponFixingDamage"], HIT]),
    "shoulder": (["HardHit"], [["AmplifyCriticalDamage"], ["WeaponFixingDamage"], HIT]),
    "torso": (["AmplifyAllDamage"], [["Perfect"], ["WeaponFixingDamage"], HIT]),
    "pants": (["DamageRatio"], [["Perfect"], ["WeaponFixingDamage"], HIT]),
    "gloves": (["CombatSpeed"], [["Perfect"], ["WeaponFixingDamage"], HIT]),
    "cape": (["HardHit"], [["DamageRatio"], ["WeaponFixingDamage"], HIT]),
    "boots": (["MoveSpeed"], [["WeaponFixingDamage"], ["Perfect"], HIT]),
    "necklace": (["CombatSpeed"], [["STR"], ["AGI"], ["WeaponFixingDamage"], [PASSIVES], HIT]),
    "earring": (["MoveSpeed"], [["STR"], ["AGI"], ["WeaponFixingDamage"], [PASSIVES], HIT]),
    "ring": (["STR"], [["AGI"], ["WeaponFixingDamage"], [ACTIVES], [ACTIVES16], HIT]),
}
# its tank table (Templar): the lines that protect first, Combat Speed "goes first wherever it rolls", the damage lines behind them
RAIDRELAY_TANK = {
    "pants": (["DecreaseDamage"], [["IronWall"], ["DamageRatio"], ["Perfect"], ["WeaponFixingDamage"]]),
    "helm": (["IronWall"], [["HardHit"], ["DamageRatio"], ["AmplifyHpHealGet"], ["WeaponFixingDamage"]]),
    "cape": (["IronWall"], [["HardHit"], ["DamageRatio"], ["WeaponFixingDamage"]]),
    "torso": (["DefenseRatio"], [["AmplifyAllDamage"], ["Perfect"], ["WeaponFixingDamage"]]),
    "shoulder": (["DefenseRatio"], [["HardHit"], ["AmplifyCriticalDamage"], ["WeaponFixingDamage"]]),
    "gloves": (["CombatSpeed"], [["DefenseRatio"], ["Perfect"], ["WeaponFixingDamage"]]),
    "boots": (["MoveSpeed"], [["DefenseRatio"], ["WeaponFixingDamage"], ["Perfect"]]),
    "necklace": (["CombatSpeed"], [["HPMax"], ["STR"], ["AGI"], ["WeaponFixingDamage"], [PASSIVES]]),
    "earring": (["HPMax"], [["MoveSpeed"], ["STR"], ["AGI"], ["WeaponFixingDamage"], [PASSIVES]]),
    "ring": (["HPMax"], [["STR"], ["AGI"], ["WeaponFixingDamage"], [ACTIVES], [ACTIVES16]]),
}
# its healer table (Cleric and Chanter): armour only, weapons and jewellery are those for damage
RAIDRELAY_HEALER = {
    "pants": (["DecreaseDamage"], [["IronWall"], ["DamageRatio"], ["WeaponFixingDamage"], ["Perfect"]]),
    "helm": (["IronWall"], [["AmplifyHpHealGet"], ["DamageRatio"], ["HardHit"], ["WeaponFixingDamage"]]),
    "cape": (["IronWall"], [["DamageRatio"], ["HardHit"], ["WeaponFixingDamage"]]),
    "torso": (["DefenseRatio"], [["WeaponFixingDamage"], ["Perfect"]]),
    "shoulder": (["DefenseRatio"], [["HardHit"], ["WeaponFixingDamage"]]),
    "gloves": (["CombatSpeed"], [["DefenseRatio"], ["WeaponFixingDamage"], ["Perfect"]]),
    "boots": (["MoveSpeed"], [["DefenseRatio"], ["WeaponFixingDamage"], ["Perfect"]]),
}
RAIDRELAY_PVP = {
    "weapon": (["CombatSpeed"], [["AmplifyWeaponDamage"], ["AmplifyAllDamage"], ["AbnormalAccuracy"]]),
    "helm": (["HardHit"], [["DecreaseWeaponDamage"], ["IronWall"], ["AbnormalResistance"], ["DamageRatio"]]),
    "shoulder": (["HardHit"], [["IgnoreIronWall"], ["AbnormalResistance"], ["AmplifyCriticalDamage"]]),
    "torso": (["AmplifyAllDamage"], [["DecreaseWeaponDamage"], ["AbnormalResistance"], ["Perfect"]]),
    "gloves": (["CombatSpeed"], [["IgnoreIronWall"], ["AbnormalResistance"], ["Perfect"]]),
    "pants": (["DecreaseDamage"], [["IronWall"], ["AbnormalResistance"], ["DamageRatio"], ["Perfect"]]),
    "boots": (["MoveSpeed"], [["IgnoreIronWall"], ["AbnormalResistance"], ["Perfect"]]),
    # "the five to end on", then the two to swap in
    "cape": (["HardHit"], [["DecreaseWeaponDamage"], ["IronWall"], ["DamageRatio"], ["DecreaseCriticalDamage"], ["IgnoreIronWall", "AbnormalResistance"]]),
    "necklace": (["CombatSpeed"], [["STR"], ["AGI"], ["WeaponFixingDamage"], [PASSIVES]]),
    "earring": (["MoveSpeed"], [["STR"], ["AGI"], ["WeaponFixingDamage"], [PASSIVES]]),
    "ring": (["STR"], [["AGI"], ["WeaponFixingDamage"], [ACTIVES]]),
}
# the cloak only has a PvP list there: it is the community guide's
ARTHARS = {
    "weapon": (["AmplifyWeaponDamage", "CombatSpeed"], [["AmplifyAllDamage", "STR", "AdditionalHitRate"]]),
    "helm": (["HardHit", "DamageRatio"], [["AmplifyHpHealGet"]]),
    "shoulder": (["AmplifyCriticalDamage", "HardHit"], []),
    "torso": (["AmplifyAllDamage", "Perfect"], []),
    "gloves": (["CombatSpeed"], [["Perfect"]]),
    "pants": (["DecreaseDamage", "Perfect", "DamageRatio"], []),
    "boots": (["MoveSpeed"], [["Perfect"]]),
    "earring": (["MoveSpeed", "STR"], []),
    "necklace": (["CombatSpeed", "STR"], [[PASSIVES]]),
    "ring": ([ACTIVES], [[ACTIVES16]]),
}
# its tiers SS (required), S, A and B
NIRR = {
    "weapon": (["CombatSpeed"], [["AmplifyWeaponDamage", "STR", "AGI"], ["AmplifyAllDamage", "AdditionalHitRate"], ["WeaponAccuracy", "WeaponFixingDamage"]]),
    "helm": (["DamageRatio"], [[PASSIVES, "HardHit"], ["WeaponAccuracy", "AmplifyHpHealGet"], ["WeaponFixingDamage", "Critical"]]),
    "shoulder": (["AmplifyCriticalDamage"], [[PASSIVES], ["WeaponAccuracy"], ["WeaponFixingDamage", "Critical"]]),
    "torso": (["AmplifyAllDamage"], [[PASSIVES], ["WeaponAccuracy"], ["WeaponFixingDamage", "Critical"]]),
    "pants": (["DamageRatio", "DecreaseDamage"], [[PASSIVES], ["WeaponAccuracy"], ["WeaponFixingDamage", "Critical"]]),
    "gloves": (["CombatSpeed"], [[PASSIVES], ["WeaponAccuracy"], ["WeaponFixingDamage", "Critical"]]),
    "cape": (["DamageRatio"], [["HardHit"], ["DecreaseCriticalDamage", "WeaponAccuracy"], [PASSIVES, "WeaponFixingDamage", "Critical"]]),
    "boots": (["MoveSpeed"], [[PASSIVES], ["WeaponAccuracy"], ["WeaponFixingDamage", "Critical"]]),
    "earring": ([PASSIVES], [["WeaponAccuracy"], ["WeaponFixingDamage", "Critical"]]),
    "necklace": ([PASSIVES], [["WeaponAccuracy"], ["WeaponFixingDamage", "Critical"]]),
    "ring": ([ACTIVES, ACTIVES16], [["WeaponAccuracy"], ["WeaponFixingDamage", "Critical"]]),
}
# shares over all classes: the stats of its table, then attack (about 60 %) and perfect (37 to 42 %) as the usual second lines of the armour
METABOT = {
    "weapon": (["CombatSpeed", "STR", "AmplifyWeaponDamage"], [["AmplifyAllDamage"], ["AdditionalHitRate"]]),
    "helm": (["HardHit", "DamageRatio"], [["WeaponFixingDamage"], [PASSIVES]]),
    "shoulder": (["AmplifyCriticalDamage"], [["WeaponFixingDamage"], [PASSIVES]]),
    "torso": (["AmplifyAllDamage"], [["WeaponFixingDamage"], [PASSIVES], ["Perfect"]]),
    "pants": (["DecreaseDamage", "DamageRatio"], [["WeaponFixingDamage"], [PASSIVES], ["Perfect"]]),
    "gloves": (["CombatSpeed"], [["WeaponFixingDamage"], [PASSIVES], ["Perfect"]]),
    "cape": (["HardHit", "DamageRatio"], [["WeaponFixingDamage"], [PASSIVES]]),
    "boots": (["MoveSpeed"], [["WeaponFixingDamage"], [PASSIVES], ["Perfect"]]),
    "necklace": (["CombatSpeed"], [["WeaponFixingDamage"], [PASSIVES]]),
    "earring": (["WeaponFixingDamage"], [["STR", "MoveSpeed"], [PASSIVES]]),
    "ring": ([ACTIVES, "WeaponFixingDamage", "STR"], []),
}
METABOT_SKILLS = {   # the two passives and the two ring skills most often kept; the Brawler is not in it
    "gladiator": (["Attack Preparation", "Experienced Counterstrike"], ["Overhead Slam", "Rending Blow"]), "templar": (["Fury", "Impact Hit"], ["Judgment", "Punishment"]),
    "assassin": (["Rear Smite", "Assault Stance"], ["Heart Gore", "Insignia Explosion"]), "ranger": (["Focused Eye", "Hunter's Resolve"], ["Deadshot", "Gale Arrow"]),
    "sorcerer": (["Robe of Flame", "Fire Mark"], ["Wish of Concentration", "Hellfire"]), "elementalist": (["Spirit Strike", "Mental Focus"], ["Elemental Fusion", "Combustion"]),
    "cleric": (["Empyrean Lord's Grace", "Earth's Grace"], ["Condemnation", "Radiant Recovery"]), "chanter": (["Attack Preparation", "Wind's Promise"], ["Dark Crush", "Spinning Strike"]),
}


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


# ------------------------------------------------------------------ the snapshot
def text_of(page):
    b = re.sub(r"(?s)<(script|style|svg)[^>]*>.*?</\1>", "", page)
    b = html.unescape(re.sub(r"<[^>]+>", " ", re.sub(r"</(tr|p|li|h\d|div)>|<br[^>]*>", "\n", b)))
    return [re.sub(r"\s+", " ", x).strip() for x in b.split("\n")]


def index_lists(page):
    """slot -> [[name, share], …], best first."""
    pieces, slot, own, aim = {}, None, [], {}

    def close():
        if slot is None:
            return
        rest, lines, place = sorted(own, key=lambda o: -o[1]), [], 1
        while rest or any(k >= place for k in aim):
            if place not in aim and not rest:
                raise SystemExit(f"aion2index: place {place} of {slot} is missing, the page reads differently now")
            lines.append(aim[place] if place in aim else rest.pop(0))
            place += 1
        pieces.setdefault(slot, []).append(lines)

    for x in text_of(page):
        if m := re.match(r"\d+ .*?(" + "|".join(INDEX_SLOT) + r") ·", x):
            close()
            slot, own, aim = INDEX_SLOT[m[1]], [], {}
        elif slot and (m := re.match(r"([★☆]) (.+?) (\d+) % ?\d? ?(?:Keep|Replace)", x)):
            if m[1] == "★":
                own.append([re.sub(r"( Used| [\d.,]+ ?%?| \[\w+\])+$", "", m[2]), int(m[3])])
        elif slot and (m := re.match(r"(\d+) ★ (?:Best|Good|Fine|Passive|Active) (.+?) (\d+) %", x)):
            aim[int(m[1])] = [re.sub(r" \[\w+\]$", "", m[2]), int(m[3])]
    close()
    out = {}
    for s, lists in pieces.items():   # two rings: the longer list, with what only the other one has behind it
        lists.sort(key=len, reverse=True)
        out[s] = lists[0] + sorted((l for l in sum(lists[1:], []) if l[0] not in {x[0] for x in lists[0]}), key=lambda l: -l[1])
    return out


def shares_of(answer):
    out = {}
    for s in answer["slots"]:
        if s["slot"] in SHARE_SLOT and s["sample"]:
            out[SHARE_SLOT[s["slot"]]] = {x["sid"]: round(100 * x["count"] / s["sample"], 1) for x in s["engrave"] + s["skills"]}
    return out


def make_snapshot(pages, shares):
    snap = {"date": datetime.date.today().isoformat(), "index": {}, "shares": {}, "players": {}}
    for c, name in CLASSES.items():
        with open(os.path.join(pages, c + ".html"), encoding="utf-8") as f:
            snap["index"][c] = index_lists(f.read())
        for mode in ("pve",):
            if shares:
                answer = load(os.path.join(shares, f"{c}_{mode}.json"))
            else:
                url = "https://cielui.com/api/item-stats?" + urllib.parse.urlencode({"mode": mode, "job": name})
                answer = json.loads(urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"}), timeout=60).read())
                time.sleep(1.5)
            snap["shares"].setdefault(c, {})[mode] = shares_of(answer)
            snap["players"].setdefault(c, {})[mode] = answer["total"]
    path = os.path.join(GUIDE_DIR, f"soul_guides_{snap['date']}.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(snap, f, ensure_ascii=False, indent=1, sort_keys=True)
    print("snapshot", path)


# the class numbers of the game's rankings
RANK_CLASS = {2: "gladiator", 3: "templar", 4: "ranger", 5: "assassin", 6: "elementalist", 7: "sorcerer", 8: "cleric", 9: "chanter", 12: "fighter"}


def make_lines(path, date, name):
    worn, players = {c: {} for c in CLASSES}, dict.fromkeys(CLASSES, 0)
    with open(path, encoding="utf-8") as f:
        for p in map(json.loads, f):
            c = RANK_CLASS[p["cls"]]
            players[c] += 1
            for piece in p["pieces"]:
                pieces, lines = worn[c].setdefault(piece["slot"], [0, {}])
                worn[c][piece["slot"]][0] = pieces + 1
                for key in {str(x[0]) for x in piece["stats"] + piece["skills"]}:
                    lines[key] = lines.get(key, 0) + 1
    shares = {c: {s: {k: round(100 * n / pieces, 1) for k, n in lines.items()} for s, (pieces, lines) in slots.items()} for c, slots in worn.items()}
    out = os.path.join(GUIDE_DIR, f"{name}_lines_{date}.json")
    with open(out, "w", encoding="utf-8") as f:
        json.dump({"date": date, "players": players, "shares": shares}, f, indent=1, sort_keys=True)
    print("snapshot", out, players)


# ------------------------------------------------------------------ for build_gear_calc.py
def group(lines):
    """[(key, share), …] in the guide's order -> required and priorities. The order stays: a line is never in a better place than the one before it."""
    groups, at = [[] for _ in BANDS], 0
    for key, share in lines:
        at = max(at, next((i for i, least in enumerate(BANDS) if share >= least), len(BANDS)))
        if at == len(BANDS):
            break
        groups[at].append(key)
    return groups


def build(classes, pools, stat_names, skill_names, bracelet, base):
    """-> (the guides for gear_calc.json, problems). classes: the calculator's classes; pools: slot -> tokens that can come on it; stat_names / skill_names: English name -> token / skill id -> name;
    bracelet: the list for the bracelet, the same for every guide (2026-12-30); base: the community guide's lists, for a slot a guide says nothing about."""
    snap = load(sorted(glob.glob(os.path.join(GUIDE_DIR, "soul_guides_*.json")))[-1])
    abyss, top = (load(sorted(glob.glob(os.path.join(GUIDE_DIR, name + "_lines_*.json")))[-1]) for name in ("abyss", "pve"))
    problems = []

    def skill_ids(c):
        return {str(s[0]) for s in classes[c]["passives"] + classes[c]["actives"]}

    def entry(groups):
        groups = [g for g in groups if g]   # where nothing is required, the most wanted lines are
        return {"must": groups[0], "list": groups[1:]}

    def written(tables, own_skills=None):
        prios = {}
        for c in CLASSES:
            passives, actives = [str(i) for i in classes[c]["best"]], [str(i) for i in classes[c]["rings"]["20"]]
            if own_skills and c in own_skills:
                by_name = {skill_names[i]: i for i in skill_ids(c)}
                passives, actives = ([by_name[n] for n in names] for names in own_skills[c])
            put = {PASSIVES: passives, ACTIVES: actives, ACTIVES16: [str(i) for i in classes[c]["rings"]["16"] if str(i) not in actives]}
            table = tables(c)
            prios[c] = {}
            for slot in pools:
                if slot == "bracelet" or slot == "offhand" and not classes[c]["offhand"]:
                    continue
                must, rest = table.get("weapon" if slot == "offhand" else slot) or (base[slot]["must"], base[slot]["list"] + ([[PASSIVES]] if base[slot]["passives"] else []))
                prios[c][slot] = entry([[k for t in g for k in put.get(t, [t])] for g in [must] + rest])
        return prios

    def shares(c, mode):
        all_, out = snap["shares"][c][mode], {}
        for slot, lines in all_.items():
            lines = dict(lines)
            for hole, token, beside in HOLES:
                if hole == slot and token not in lines:
                    lines[token] = all_[beside].get(token, 0)
            out[slot] = sorted(((k, v) for k, v in lines.items() if k in pools[slot] or k in skill_ids(c)), key=lambda l: -l[1])
        return out

    def ranked(worn):
        return lambda c: {slot: sorted(((k, v) for k, v in lines.items() if k in pools[slot] or k in skill_ids(c)), key=lambda l: (-l[1], l[0])) for slot, lines in worn["shares"][c].items()}

    def index(c):
        by_name, out = {skill_names[i]: i for i in skill_ids(c)}, {}
        for slot, lines in snap["index"][c].items():
            if slot == "bracelet":
                continue
            out[slot] = []
            for name, share in lines:
                key = next((t for t in stat_names.get(name.lower(), []) if t in pools[slot]), None) or by_name.get(name)
                if key is None:
                    problems.append(f"aion2index: {name} on {slot} ({c}) is not known")
                else:
                    out[slot].append((key, share))
        return {**shares(c, "pve"), **out}

    def by_share(lists):
        return {c: {slot: entry(group(lines)) for slot, lines in lists(c).items() if slot != "bracelet" and (slot != "offhand" or classes[c]["offhand"])} for c in CLASSES}

    def relay(c):
        return {**RAIDRELAY, **(RAIDRELAY_TANK if c == "templar" else RAIDRELAY_HEALER if c in ("cleric", "chanter") else {})}

    guides = [
        {"key": "top", "name": "Top", "url": "", "date": top["date"], "players": top["players"], "prios": by_share(ranked(top))},
        {"key": "aion2index", "name": "aion2index", "url": "https://aion2index.com", "date": snap["date"], "prios": by_share(index)},
        {"key": "raidrelay", "name": "RaidRelay", "url": "https://raidrelay.com/aion-2-best-stats-guide", "date": "2026-12-16", "prios": written(relay)},
        {"key": "metabot", "name": "MetaBot", "url": "https://metabot.gg/en/aion-2/guides/soul-binding-guide", "date": "2026-12-23", "prios": written(lambda c: METABOT, METABOT_SKILLS)},
        {"key": "arthars", "name": "Arthars Gaming", "url": "https://aion2vault.com/builds/soul-binding/", "date": "2026-10-20", "prios": written(lambda c: ARTHARS)},
        {"key": "nirr", "name": "Inven (Nirr)", "url": "https://www.inven.co.kr/board/aion2/6444/1205", "date": "2026-01-22", "prios": written(lambda c: NIRR)},
        {"key": "abyss", "name": "Abyss", "url": "", "date": abyss["date"], "pvp": True, "players": abyss["players"], "prios": by_share(ranked(abyss))},
        {"key": "raidrelay", "name": "RaidRelay", "url": "https://raidrelay.com/aion-2-pvp-soul-binding-guide", "date": "2026-12-16", "pvp": True, "prios": written(lambda c: RAIDRELAY_PVP)},
    ]
    for g in guides:
        for c, slots in g["prios"].items():
            slots["bracelet"] = {"must": bracelet["must"], "list": bracelet["list"]}
            for slot, p in slots.items():
                keys = p["must"] + sum(p["list"], [])
                if wrong := [k for k in keys if k not in pools[slot] and k not in skill_ids(c)]:
                    problems.append(f"{g['key']}: {wrong} cannot come on {slot} ({c})")
                if len(set(keys)) != len(keys):
                    problems.append(f"{g['key']}: a line twice on {slot} ({c}): {keys}")
    # how good the stand-ins of HOLES are: PvE, against the lines aion2index lists itself
    apart = [abs(snap["shares"][c]["pve"][beside].get(t, 0) - dict(index(c)[slot])[t]) for c in CLASSES for slot, t, beside in HOLES
             if slot in snap["index"][c] and t in dict(index(c)[slot]) and t not in snap["shares"][c]["pve"][slot]]
    if apart and max(apart) > 10:
        problems.append(f"the stand-ins for the lines cielui.com leaves out are up to {max(apart):.0f} points off")
    print(f"guides: {len(guides)}, stand-ins checked: {len(apart)}, at most {max(apart, default=0):.1f} points off")
    return guides, problems


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--pages")
    ap.add_argument("--shares")
    ap.add_argument("--abyss")
    ap.add_argument("--pve")
    ap.add_argument("--date", default=datetime.date.today().isoformat())
    a = ap.parse_args()
    if a.abyss or a.pve:
        make_lines(a.abyss or a.pve, a.date, "abyss" if a.abyss else "pve")
    elif a.pages:
        make_snapshot(a.pages, a.shares)
    else:
        ap.error("--pages, --abyss or --pve")
    sys.exit(0)
