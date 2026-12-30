#!/usr/bin/env python3
"""Builds Client/assets/aion2/gear/gear_calc.json (data of the gear calculator) from the decoded client tables
and a snapshot of the community soul-binding guide.

Usage:  python3 -I Tools/aion2-dat/build_gear_calc.py [--fetch] [--tables DIR] [--l10n DIR]

  --fetch   download https://wakayashi.gg/aion2 again and rewrite the guide snapshot
            (Tools/aion2-dat/guide/wakayashi_soulbinding_<date>.json); without it the newest snapshot is used.

What comes from where (names ONLY from the client, never from the guide):
  Item.json                  items: slot, level, race, soul-binding pool (SubStats: weight, min, max), lines, slots, source kind
  ItemEquipSubstatSkill.json passive pool per class (Group Passive_EnchantEffect: armour and jewellery), active pool (Active_EnchantEffect: weapons and rings)
  CraftRecipe.json           craft chains, craft category, mastery levels
  PcData.json / TradeRecommend.json  main weapon per class (EWeaponType / EquipCategory, they agree)
  item_names.json            item names, item_details.json + l10n   stat names, skill_names_*.json  skill names
  SoulBindCost.json          what a reset of the soul binding costs per item grade
  soul_guides.py             the other guides a player can choose (its own snapshot in Tools/aion2-dat/guide)
  the guide snapshot         priorities per slot (option keys -> EStat tokens below), the ranked passives per class, the skills it wants on level 20 and 16, and its note
                             on how much accuracy and critical hit are enough
Stat ids (Aion2RolledStat.StatId in the packet stream): build_species.py STATS, Client stat_sheet.json, Aion2AttributeTable
(main attributes / lords) and value-range matching of saved equipment; a2meter StatMapping.cs has no licence and is NOT used.
"""
import argparse
import ast
import glob
import json
import os
import re
import sys
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)   # python3 -I leaves it out
import soul_guides  # noqa: E402
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Client", "assets", "aion2", "gear", "gear_calc.json")
GUIDE_DIR = os.path.join(HERE, "guide")
LANGS = ["de", "en", "fr", "es", "ru", "pt", "ja", "ko"]
LOCALES = {"de": "de-DE", "en": "en-US", "fr": "fr-FR", "es": "es-ES", "ru": "ru-RU", "pt": "pt-BR", "ja": "ja-JP", "ko": "ko-KR"}
GUIDE_URL = "https://wakayashi.gg/aion2"

# ---- slots: key -> (group, stream slot indexes). Indexes checked against saved characters (Equipment[].Slot):
# 1 MainHand, 2 SubHand, 3 Helmet, 4 Shoulder, 5 Torso, 6 Pants, 7 Gloves, 8 Boots, 10 Necklace, 11/12 Earring, 13/14 Ring, 15/16 Bracelet, 19 Cape.
SLOTS = [
    ("weapon", "weapons", [1]), ("offhand", "weapons", [2]),
    ("helm", "armor", [3]), ("shoulder", "armor", [4]), ("torso", "armor", [5]), ("pants", "armor", [6]),
    ("gloves", "armor", [7]), ("cape", "armor", [19]), ("boots", "armor", [8]),
    ("earring", "jewelry", [11, 12]), ("necklace", "jewelry", [10]), ("ring", "jewelry", [13, 14]), ("bracelet", "jewelry", [15, 16]),
]
CATEGORY_SLOT = {
    "Greatsword": "weapon", "Sword": "weapon", "Dagger": "weapon", "Bow": "weapon", "Magicbook": "weapon", "Orb": "weapon",
    "Mace": "weapon", "Staff": "weapon", "Gauntlet": "weapon", "Guarder": "offhand",
    "Helmet": "helm", "Shoulder": "shoulder", "Torso": "torso", "Pants": "pants", "Gloves": "gloves", "Cape": "cape", "Boots": "boots",
    "Earring": "earring", "Necklace": "necklace", "Ring": "ring", "Bracelet": "bracelet",
}
CLASSES = ["gladiator", "templar", "assassin", "ranger", "sorcerer", "elementalist", "cleric", "chanter", "fighter"]
# Every class wears a Guarder, the casters too (2026-12-30: 870 of 902 Sorcerers and 565 of 593 Spiritmasters among Korea's top players, cielui.com; before, the calculator had none for them).

# ---- guide option key -> EStat token. Pseudo tokens (no client stat) are flagged "pseudo".
OPTION_TOKEN = {
    "weaponDamageBoost": "AmplifyWeaponDamage", "damageBoost": "AmplifyAllDamage", "combatSpeed": "CombatSpeed", "might": "STR",
    "attack": "WeaponFixingDamage", "attackIncrease": "DamageRatio", "doubleChance": "HardHit", "perfection": "Perfect",
    "critDamageBoost": "AmplifyCriticalDamage", "critical": "Critical", "accuracy": "WeaponAccuracy", "precision": "AGI",
    "multiHit": "AdditionalHitRate", "moveSpeed": "MoveSpeed", "time": "Time", "wisdom": "Wisdom", "destruction": "Destruction",
    "illusion": "Illusion", "justice": "Justice", "death": "Death", "skillsLevel20": "SkillsLevel20", "skillsLevel16": "SkillsLevel16",
}
# Wishes the guide does not have, slot -> tokens, each a priority of its own right behind the required stats. Incoming healing: only a helmet can have it, and it is worth
# more there than accuracy and critical hit, which come from nearly every other piece (aion2vault.com and cfnboost.com put it in the same place).
OWN_WISHES = {"helm": ["AmplifyHpHealGet"]}
# Slots where our own list (required, then the priorities) replaces the guide's: a bracelet has four lines and these four belong on it, Justice is for the fifth line (2026-12-30).
# The guide has Wisdom, then Illusion, Destruction, Justice and Death.
OWN_PRIOS = {"bracelet": (["Wisdom", "Illusion", "Destruction", "Death"], [["Justice"]])}
PSEUDO = {"SkillsLevel20", "SkillsLevel16"}
# The same for fights against players: slot -> (required, then the priorities, whether the class's two best passives follow). The guide above is for PvE only, so this list is our own, made on
# 2026-12-30 from what several sources agree on: every piece keeps its best damage line; Weapon Damage Tolerance, Damage Tolerance, Endurance (IronWall), its penetration and Status Effect Resist
# come before the plain stats, Status Effect Chance on weapon and guard (raidrelay.com/aion-2-pvp-soul-binding-guide of 2026-12-16, gameple.co.kr 214690, inven.co.kr aion2/6493/75);
# Intelligence on the accessories raises the Status Effect Chance (client table PcStatSecond, ggwtb.com). The limits of accuracy and critical hit are Ludra's and do not count here.
PVP_PRIOS = {
    "weapon": (["CombatSpeed"], [["AmplifyWeaponDamage"], ["AmplifyAllDamage"], ["AbnormalAccuracy"], ["STR"], ["WeaponFixingDamage", "AGI"]], False),
    "offhand": (["CombatSpeed"], [["AmplifyWeaponDamage"], ["AmplifyAllDamage"], ["AbnormalAccuracy"], ["STR"], ["WeaponFixingDamage", "AGI"]], False),
    "helm": (["HardHit", "DecreaseWeaponDamage"], [["IronWall", "AbnormalResistance"], ["DamageRatio"], ["AmplifyHpHealGet"], ["WeaponFixingDamage"]], True),
    "shoulder": (["HardHit", "AmplifyCriticalDamage"], [["IgnoreIronWall", "AbnormalResistance"], ["WeaponFixingDamage"]], True),
    "torso": (["AmplifyAllDamage", "DecreaseWeaponDamage"], [["AbnormalResistance"], ["HardHitResist"], ["Perfect"], ["WeaponFixingDamage"]], True),
    "pants": (["DecreaseDamage", "DamageRatio"], [["IronWall", "AbnormalResistance"], ["HardHitResist"], ["Perfect"], ["WeaponFixingDamage"]], True),
    "gloves": (["CombatSpeed"], [["IgnoreIronWall", "AbnormalResistance"], ["Perfect"], ["WeaponFixingDamage"]], True),
    "cape": (["HardHit", "DecreaseWeaponDamage"], [["IronWall", "DamageRatio", "DecreaseCriticalDamage"], ["AbnormalResistance", "IgnoreIronWall"], ["WeaponFixingDamage"]], True),
    "boots": (["MoveSpeed"], [["IgnoreIronWall", "AbnormalResistance"], ["Perfect"], ["WeaponFixingDamage"]], True),
    "earring": (["MoveSpeed", "STR"], [["AGI", "INT"], ["WeaponFixingDamage"], ["WeaponAccuracy"]], True),
    "necklace": (["CombatSpeed", "STR"], [["AGI", "INT"], ["WeaponFixingDamage"], ["WeaponAccuracy"]], True),
    "ring": (["SkillsLevel20"], [["SkillsLevel16"], ["STR"], ["AGI"], ["WeaponFixingDamage"]], False),
}
PVP_DATE = "2026-12-30"
GUIDE_SLOT = {"Weapon": "weapon", "Guard": "offhand", "Helm": "helm", "Shoulder": "shoulder", "Chest": "torso", "Leg": "pants",
              "Glove": "gloves", "Cloak": "cape", "Boots": "boots", "Earring": "earring", "Necklace": "necklace", "Ring": "ring", "Bracelet": "bracelet"}

# ---- stat ids in the packet stream, token -> id, beyond build_species.py STATS (evidence in the comments)
EXTRA_IDS = {
    # main attributes and lords: Client/Aion2/Aion2AttributeTable.cs (node ids); value matching of saved equipment agrees (1 STR, 2 DEX, 4 CON, 5 AGI, 6 WIS)
    "STR": 1, "DEX": 2, "INT": 3, "CON": 4, "AGI": 5, "WIS": 6, "Justice": 7, "Freedom": 8, "Illusion": 9, "Life": 10, "Time": 11,
    "Destruction": 13, "Death": 14, "Wisdom": 15, "Destiny": 16, "Space": 17,
    # saved equipment (Equipment[].Stats) matched against the value ranges of the item pools, unique candidates:
    "WeaponAccuracy": 318, "AdditionalHitRate": 146, "MoveSpeed": 205, "ArmorDefense": 307, "MPRegen": 200, "HPRegen": 194,
    # Client stat_sheet.json (sums of the stat page): Ausweichen = 116 + 312, Verteidigung/Praezision/... multipliers 426-432
    "ArmorEvasion": 312, "DefenseRatio": 426,
    "CombatSpeed": 282, "WeaponFixingDamage": 317, "DamageRatio": 425, "AmplifyWeaponDamage": 32,
    "AdditionalHitResistRate": 147,   # stat_sheet "Widerstand (Mehrfachtreffer)" = 147, same client name as the token
    "FPMax": 298,                     # stat_sheet resource row "FP" (div 100); pool values 26640..30643 fit; ASSUMED, not proven
    "DecreaseWeaponDamage": 74, "AmplifyHpHealGet": 235,   # the same as in build_item_stats.py; rolled on a helm by Sync (16 Dec 2026: 689, 1664, 1702, all inside the ranges of the pool)
}

# percent stats come in hundredths (unit from item_details.json); lords are plain points
FLAT_TOKENS_OVERRIDE = {"Time", "Space", "Wisdom", "Destruction", "Illusion", "Death", "Life", "Justice", "Freedom", "Destiny"}


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def rows(path):
    return load(path)["Properties"]["Data"]


def enum(v):
    return v.split("::")[-1] if isinstance(v, str) else v


# ------------------------------------------------------------------ guide
def fetch_guide():
    req = urllib.request.Request(GUIDE_URL, headers={"User-Agent": "Mozilla/5.0"})
    html = urllib.request.urlopen(req, timeout=60).read().decode("utf-8")
    parts = re.findall(r'self\.__next_f\.push\(\[1,"(.*?)"\]\)</script>', html, flags=re.S)
    s = "".join(json.loads('"' + p + '"') for p in parts)   # each chunk is a JS string literal: real unicode, no mojibake
    i = s.index('"blockType":"soulBinding"')
    start = s.rfind("{", 0, i)
    block, _ = json.JSONDecoder().raw_decode(s, start)
    classes = None
    for m in re.finditer(r'"classes":\[\{"key":"gladiator"', s):
        cl, _ = json.JSONDecoder().raw_decode(s, m.end() - len('[{"key":"gladiator"'))
        if "passives" in cl[0]:
            classes = cl
    if classes is None:
        raise SystemExit("guide: class passives not found, the page layout changed")
    snap = {
        "source": GUIDE_URL,
        "block": block,
        "classes": [{"key": c["key"], "name": c["name"], "nameEn": c["nameEn"],
                     "passives": [{"rank": p["rank"], "name": p["name"], "nameEn": p["nameEn"], "kind": p["kind"], "unlockLevel": p["unlockLevel"]}
                                  for p in c["passives"]],
                     "skills": {level: [{"name": s["name"], "nameEn": s["nameEn"]} for s in v] for level, v in c["skillsByTargetLevel"].items()}} for c in classes],
    }
    os.makedirs(GUIDE_DIR, exist_ok=True)
    path = os.path.join(GUIDE_DIR, f"wakayashi_soulbinding_{block['updated']}.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(snap, f, ensure_ascii=False, indent=1, sort_keys=True)
    print("guide snapshot", path)
    return snap


def newest_guide():
    files = sorted(glob.glob(os.path.join(GUIDE_DIR, "wakayashi_soulbinding_*.json")))
    if not files:
        raise SystemExit("no guide snapshot, run with --fetch")
    return load(files[-1])


# ------------------------------------------------------------------ main
def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--fetch", action="store_true")
    ap.add_argument("--tables", default=os.path.expanduser("~/aion2-data/decoded/AION2/Content/Data/Table"))
    ap.add_argument("--l10n", default=os.path.expanduser("~/aion2-data/dec/l10n"))
    args = ap.parse_args()

    guide = fetch_guide() if args.fetch else newest_guide()
    T = args.tables
    items_raw = rows(os.path.join(T, "Item.json"))
    by_name = {r["Name"]: r for r in items_raw}
    names = load(os.path.join(ROOT, "Client", "assets", "aion2", "items", "item_names.json"))
    details = load(os.path.join(ROOT, "Backend", "src", "data", "aion2", "item_details.json"))
    l10n = {code: load(os.path.join(args.l10n, f"l10n_{loc}.json")) for code, loc in LOCALES.items()}
    skill_de = load(os.path.join(ROOT, "Client", "assets", "aion2", "skills", "skill_names_de.json"))
    skill_en = load(os.path.join(ROOT, "Client", "assets", "aion2", "skills", "skill_names.json"))

    # ---- classes: main weapon (PcData EWeaponType, TradeRecommend agrees), passives
    pc = {}
    for r in rows(os.path.join(T, "PcData.json")):
        pc.setdefault(enum(r["Class"]).lower(), enum(r["Unknown6_Name"]).lower())
    trade = {enum(r["Class"]).lower(): enum(r["EquipCategory"]).lower() for r in rows(os.path.join(T, "TradeRecommend.json")) if r["Class"] != "ECharacterClass::None"}
    for c in CLASSES:
        assert pc.get(c) == trade.get(c), (c, pc.get(c), trade.get(c))
    passive_pool, active_pool = {}, {}
    for r in rows(os.path.join(T, "ItemEquipSubstatSkill.json")):
        if r["Group"] == "Passive_EnchantEffect":
            passive_pool.setdefault(enum(r["Class"]).lower(), []).append((r["SkillId"]["Value"], r["SkillRandomProb"]))
        elif r["Group"] == "Active_EnchantEffect":
            active_pool.setdefault(enum(r["Class"]).lower(), []).append((r["SkillId"]["Value"], r["SkillRandomProb"]))
    guide_passives = {{"brawler": "fighter"}.get(c["key"], c["key"]): c for c in guide["classes"]}
    classes = {}
    problems = []
    for c in CLASSES:
        pool = passive_pool.get(c, [])
        ids_de = {skill_de.get(str(sid)): sid for sid, _ in pool}
        ids_en = {skill_en.get(str(sid)): sid for sid, _ in pool}
        ranked = []
        for p in sorted((guide_passives.get(c) or {"passives": []})["passives"], key=lambda p: p["rank"]):
            sid = ids_de.get(p["name"]) or ids_en.get(p["nameEn"])
            if sid is None:
                problems.append(f"passive not found in the client pool: {c} {p['name']} / {p['nameEn']}")
            else:
                ranked.append(sid)
        rest = sorted(sid for sid, _ in pool if sid not in ranked)
        order = ranked + rest
        prob = dict(pool)
        actives = active_pool.get(c, [])
        act_de = {skill_de.get(str(sid)): sid for sid, _ in actives}
        act_en = {skill_en.get(str(sid)): sid for sid, _ in actives}
        rings = {}   # the level the guide wants a skill on -> the skills, in its order
        for level in ("20", "16"):
            rings[level] = []
            for s in (guide_passives.get(c) or {"skills": {}})["skills"].get(level, []):
                sid = act_de.get(s["name"]) or act_en.get(s["nameEn"])
                if sid is None:
                    problems.append(f"skill for level {level} not found in the client pool: {c} {s['name']} / {s['nameEn']}")
                else:
                    rings[level].append(sid)
        classes[c] = {
            "weapons": [pc[c]],
            "offhand": ["guarder"],
            "passives": [[sid, prob[sid]] for sid in order],
            "best": order[:2] if len(ranked) >= 2 else [],
            "actives": [list(a) for a in actives], "rings": rings,
        }

    # ---- items
    kind_of = lambda r: ("craft" if "craftdraconic" in r["Name"] else
                         "ludra" if "dropRaid" in r["Name"] and r["ItemLevel"] >= 102 else
                         "drop" if re.search(r"_drop[A-Za-z0-9]*_", r["Name"]) else "other")
    race_of = {"Light": "light", "Dark": "dark", "All": "all"}
    items = {}
    fixed = []   # gold pieces whose lines are fixed (the spirit-forged weapons and the bracelets of the ascension): a succession takes only the plus level
    used_tokens = set()
    for r in items_raw:
        if r.get("ItemType") != "EItemType::Equip" or not r.get("SubStats"):
            continue
        # gold pieces of every level (their lines can go on to a better piece), blue ones only from 45 up
        if enum(r.get("ItemGrade")) not in ("Unique", "Legend", "Epic") or (enum(r["ItemGrade"]) == "Legend" and (r.get("ItemLevel") or 0) < 45):
            continue
        cat = enum(r.get("EquipCategory") or "")
        slot = CATEGORY_SLOT.get(cat)
        if not slot:
            continue
        iid = r["ID"]["Value"]
        pool = [[enum(s["Key"]), s["Value"]["RandomWeight"], s["Value"]["MinValue"], s["Value"]["MaxValue"]] for s in r["SubStats"]]
        if sum(p[1] for p in pool) == 0:   # fixed stats (quest pieces), no random soul-binding pool
            if enum(r["ItemGrade"]) != "Legend":
                fixed.append(iid)
            continue
        assert enum(r["ItemGrade"]) == "Legend" or r["SuccessionGroup"] != "None", r["Name"]   # every gold piece with rolled lines can hand them on
        used_tokens.update(p[0] for p in pool)
        e = {"slot": slot, "level": r["ItemLevel"], "kind": kind_of(r), "race": race_of[enum(r["ItemRace"])],
             "lines": r.get("SoulbindRandomStatCount") or 0, "skills": r.get("SoulbindRandomSkillCountMax") or 0,
             "skillProb": r.get("SubStatSkillSelectProb") or 0, "mana": r.get("MagicStoneSlotCount") or 0,
             "god": r.get("GodStoneSlotCount") or 0, "pool": pool}
        if slot in ("weapon", "offhand"):
            e["cat"] = cat.lower()
            e["classes"] = sorted(c for c in CLASSES if (cat.lower() in classes[c]["weapons"] or cat.lower() in classes[c]["offhand"]))
        items[str(iid)] = e

    # ---- prios from the guide snapshot
    prios = {}
    for gs in guide["block"]["slots"]:
        key = GUIDE_SLOT[gs["nameEn"]]
        lst, passives = [[t] for t in OWN_WISHES.get(key, [])], False
        for pr in gs["priorities"]:
            opts = [o for o in pr["options"] if o not in ("passive1", "passive2")]
            if len(opts) != len(pr["options"]):
                passives = True
            if opts:
                lst.append([OPTION_TOKEN[o] for o in opts])
        prios[key] = {"must": [OPTION_TOKEN[o] for o in gs.get("mustHave", [])], "list": lst, "passives": passives}
        if key in OWN_PRIOS:
            must, lst = OWN_PRIOS[key]
            prios[key] = {"must": must, "list": lst, "passives": False}
        used_tokens.update(t for t in prios[key]["must"])
        used_tokens.update(t for grp in lst for t in grp)

    pvp = {slot: {"must": must, "list": lst, "passives": passives} for slot, (must, lst, passives) in PVP_PRIOS.items()}
    pvp["bracelet"] = prios["bracelet"]   # the divine stats are the same for both

    # ---- the other guides to choose from
    pools = {slot: {p[0] for e in items.values() if e["slot"] == slot for p in e["pool"]} for slot, _, _ in SLOTS}
    by_stat = {}
    for tok, st in details["stats"].items():
        by_stat.setdefault((st.get("names", {}).get("en") or "").lower(), []).append(tok)
    guides, wrong = soul_guides.build(classes, pools, by_stat, skill_en, prios["bracelet"], prios)
    problems += wrong

    # ---- stat ids and names
    src = open(os.path.join(HERE, "build_species.py"), encoding="utf-8").read()
    species = ast.literal_eval(re.sub(r"#.*", "", re.search(r"^STATS = (\{.*?^\})", src, re.S | re.M).group(1)))
    tok2id = {tok: sid for sid, tok in species.items()}
    tok2id.update(EXTRA_IDS)
    ids = {}
    for tok, sid in tok2id.items():
        if sid in ids and ids[sid] != tok:
            problems.append(f"stat id {sid} used twice: {ids[sid]} / {tok}")
        ids[sid] = tok
    stats = {}
    for tok in sorted(used_tokens):
        if tok in PSEUDO:
            stats[tok] = {"id": None, "names": None, "scale": 1, "percent": False, "pseudo": True}
            continue
        nm = dict(details["stats"].get(tok, {}).get("names", {}))
        for lang in LANGS:
            if not nm.get(lang):
                nm[lang] = l10n[lang].get(f"String_StatName_{tok}_body") or nm.get("en")
        unit = details["stats"].get(tok, {}).get("unit", "flat")
        pct = unit == "percent" and tok not in FLAT_TOKENS_OVERRIDE
        scale = 100 if unit in ("percent", "hundredths") and tok not in FLAT_TOKENS_OVERRIDE else 1   # "hundredths" = flat value in hundredths (FP)
        stats[tok] = {"id": tok2id.get(tok), "names": {lang: nm.get(lang) for lang in LANGS}, "scale": scale, "percent": pct}
        if any(not stats[tok]["names"][lang] for lang in LANGS):
            problems.append(f"stat name missing: {tok}")

    # ---- craft chains and best items
    craft_items = {iid: e for iid, e in items.items() if e["kind"] == "craft"}
    chains = {"light": {}, "dark": {}, "craft": {}, "comboMastery": {}}
    recipe_of = {}   # product item name -> recipe row
    for rr in rows(os.path.join(T, "CraftRecipe.json")):
        recipe_of.setdefault(rr["Product"], []).append(rr)
    id_to_name = {str(r["ID"]["Value"]): r["Name"] for r in items_raw}
    for race in ("light", "dark"):
        for iid, e in sorted(craft_items.items(), key=lambda kv: int(kv[0])):
            if e["race"] != race:
                continue
            key = e["cat"] if e["slot"] in ("weapon", "offhand") else e["slot"]
            shiny = "craftdraconicCombo" in id_to_name[iid]
            chains[race].setdefault(key, {}).setdefault(e["level"], {"shiny": shiny, "ids": []})["ids"].append(int(iid))
        for key, lv in chains[race].items():
            chains[race][key] = [{"id": v["ids"][0], "ids": v["ids"], "level": level, "shiny": v["shiny"]} for level, v in sorted(lv.items())]
    for race in ("light", "dark"):
        for key, seq in chains[race].items():
            first = recipe_of.get(id_to_name[str(seq[0]["id"])]) or []
            first = [r for r in first if enum(r["Unknown2_Name"]) == "Common"] or first
            if first and key not in chains["craft"]:
                chains["craft"][key] = {"category": enum(first[0]["Category"]), "firstMastery": first[0]["MasteryLevel"]}
            cm = {}
            for step in seq:
                if step["shiny"]:
                    for rr in recipe_of.get(id_to_name[str(step["id"])], []):
                        if rr.get("MasteryLevel"):
                            cm[str(step["level"])] = rr["MasteryLevel"]
            if cm and key not in chains["comboMastery"]:
                chains["comboMastery"][key] = cm
    categories = {}
    for cat in sorted({v["category"] for v in chains["craft"].values()}):
        categories[cat] = {lang: l10n[lang].get(f"String_STR_CraftCategory_{cat}_body") for lang in LANGS}

    best = {"light": {}, "dark": {}}
    for race in ("light", "dark"):
        for c in CLASSES:
            slots = {}
            for key, (_, _, _) in [(s[0], s) for s in SLOTS]:
                if key == "weapon":
                    key2 = classes[c]["weapons"][0]
                elif key == "offhand":
                    if not classes[c]["offhand"]:
                        continue
                    key2 = "guarder"
                else:
                    key2 = key
                seq = chains[race].get(key2)
                if key == "bracelet" or not seq:
                    cand = [(e["level"], -int(iid), iid) for iid, e in items.items() if e["slot"] == key and e["race"] in (race, "all") and e["kind"] != "other" and (key not in ("weapon", "offhand") or e.get("cat") == key2)]
                    if cand:
                        slots[key] = int(max(cand)[2])
                    continue
                top = [s for s in seq if s["shiny"]][-1]
                slots[key] = top["id"]
            best[race][c] = slots

    # ---- the notes of the guide the calculator uses, and the cost of a reset (grade as in item_names.json)
    notes = " ".join(n["text"] for n in guide["block"]["notes"])
    caps = re.search(r"Präzision ca\. \*\*([\d.]+)\*\*, Kritischer Treffer ca\. \*\*([\d.]+)\*\*", notes)
    if not caps:
        raise SystemExit("guide: the note on the caps reads differently now")
    reset = {}
    for r in rows(os.path.join(T, "SoulBindCost.json")):
        grade = {"Common": 1, "Rare": 2, "Legend": 3, "Unique": 4, "Epic": 5}.get(r["Name"].split("_")[0])
        if grade:
            assert enum(r["RerollCostCurrency"]) == "GoldCombined" and r["RerollCostItem"] == "Reroll_Soulbind_A_s_01a_b", r["Name"]
            reset[str(grade)] = [r["RerollCostCount"], r["RerollCostItemCount"]]

    meta = {"guide": "Community guide (wakayashi.gg)", "guideDate": guide["block"]["updated"], "pvpDate": PVP_DATE, "chanceNote": "weight/1000 = percent",
            "caps": {"WeaponAccuracy": int(caps[1].replace(".", "")), "Critical": int(caps[2].replace(".", ""))}}
    out = {
        "meta": meta, "stats": stats, "reset": reset,
        "slots": [{"key": k, "group": g, "indexes": ix} for k, g, ix in SLOTS],
        "classes": classes, "prios": prios, "priosPvp": pvp, "guides": guides, "items": items, "fixed": sorted(fixed), "best": best,
        "chains": chains, "craftCategories": categories,
        "ids": {str(k): v for k, v in sorted(ids.items()) if v in stats},
    }
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
    print("written", OUT, os.path.getsize(OUT), "bytes,", len(items), "items,", len(stats), "stats")
    nostat = sorted(t for t, s in stats.items() if s["id"] is None and not s.get("pseudo"))
    if nostat:
        print("stats without stream id:", nostat)
    for p in problems:
        print("PROBLEM:", p)


if __name__ == "__main__":
    sys.exit(main())
