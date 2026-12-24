#!/usr/bin/env python3
"""Brings the list of the wearable pieces up to date with the decoded client table. Part of every patch, behind build_item_names.py.

Usage:  python3 -I Tools/aion2-dat/build_item_info.py <folder with Item.json and ImprintMagicStoneProb.json>

  item_info.json        item id -> [English name, slot, grade, tier, item level]   (client and backend, the same file)
  item_icons.json       item id -> picture, only the entries that were missing      (client and backend, the same file)
  item_names_i18n.json  English name -> the other languages                         (backend)
  stone_grades.json     mana stone -> grade of its lowest step (1 white, 2 green)   (client)

The reader of the game's messages leaves out a worn piece this list does not have: the Ancient Spirit Guard was "not read yet" until 2026-12-24.
Pieces the game no longer has stay in the list, old fights name them. The gear lent for the Abyss Outland ("_outland_") is left out: a piece in the list counts as
the character's own. Textures that have no picture yet are named at the end (Tools/aion2-icons: `Extract ... dump`, then convert_icons.py).
"""
import json
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
CLIENT = os.path.join(ROOT, "Client", "assets", "aion2", "items")
BACKEND = os.path.join(ROOT, "Backend", "src", "data", "aion2")
WEAPONS = {"Greatsword", "Sword", "Dagger", "Bow", "Magicbook", "Orb", "Mace", "Staff", "Gauntlet"}
GRADES = ["None", "Common", "Rare", "Legend", "Unique", "Epic"]
LANGS = ["de", "fr", "es", "ru", "pt", "ja", "ko"]  # as item_names.json has them behind the grade and the English name


def load(*path):
    with open(os.path.join(*path), encoding="utf-8") as f:
        return json.load(f)


def save(data, *path):
    with open(os.path.join(*path), "w", encoding="utf-8", newline="") as f:
        json.dump(data, f, ensure_ascii=False, separators=(",", ":"))


def slot(category):
    return "MainHand" if category in WEAPONS else "SubHand" if category == "Guarder" else "Arcana" if category.startswith("Arcana") else category


def main():
    info, icons, names = load(CLIENT, "item_info.json"), load(CLIENT, "item_icons.json"), load(CLIENT, "item_names.json")
    items, worn = load(sys.argv[1], "Item.json")["Properties"]["Data"], {}
    for row in items:
        category, item = row.get("EquipCategory", "None").split("::")[-1], str(row["ID"]["Value"])
        if category != "None" and "_outland_" not in row["Name"] and item in names:
            worn[item] = (category, row)

    texts = {}
    new, changed = [], []
    for item in sorted(worn, key=int):
        category, row = worn[item]
        grade, english, *others = names[item]
        entry = [english, slot(category), grade, int(row["ItemTier"][-1]), row["ItemLevel"]]
        if info.get(item) != entry:
            (changed if item in info else new).append(item)
        info[item] = entry
        texts.setdefault(english, {lang: text for lang, text in zip(LANGS, others) if text})

    picture = {row["IconRes"]: icons[item] for item, (_, row) in worn.items() if item in icons}  # a texture can go by another name than its picture
    files = {name[:-4].lower(): name[:-4] for name in os.listdir(os.path.join(CLIENT, "icons"))}
    missing = {}
    for item, (_, row) in worn.items():
        if item not in icons:
            if found := picture.get(row["IconRes"]) or files.get(row["IconRes"].lower()):
                icons[item] = found
            else:
                missing.setdefault(row["IconRes"], []).append(item)

    in_order = lambda table: {item: table[item] for item in sorted(table, key=int)}
    for folder in (CLIENT, BACKEND):
        save(in_order(info), folder, "item_info.json")
        save(in_order(icons), folder, "item_icons.json")
    save(load(BACKEND, "item_names_i18n.json") | texts, BACKEND, "item_names_i18n.json")

    # a stone comes out in one of three steps; which grades these are depends on the stone: white to blue for the small ones, green to gold from level 40 on
    lowest = {row["ImprintGroupName"]: GRADES.index(row["StatInfos"][0]["StatGrade"].split("::")[-1]) for row in load(sys.argv[1], "ImprintMagicStoneProb.json")["Properties"]["Data"]}
    stones = {str(row["ID"]["Value"]): lowest[row["UseEffectValues"][1]] for row in items if row.get("UseEffect", "").endswith("::ImprintMagicStone")}
    save(in_order(stones), CLIENT, "stone_grades.json")

    print(f"{len(worn)} pieces in the game, {len(info)} in the list: {len(new)} new, {len(changed)} changed")
    print(f"textures without a picture: {len(missing)}", *(f"{icon} ({', '.join(items)})" for icon, items in missing.items()), sep="\n  ")


if __name__ == "__main__":
    main()
