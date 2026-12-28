"""Brings the names of the monsters and people up to date with the decoded client table: Client/assets/aion2/npcs/npc_names.json, NPC id -> {language: name}.

Usage:  python3 build_npcs.py <decoded NpcData.json> <dir with l10n_<locale>.json> <npc_names.json>

A row's `Desc` names the text (String_<key>_body). Some keys do not start with STR_ (the client has typos: SRT_M_PD_ReforgedAbyss_..., the monsters of the Ludra raid).
The file is merged: an NPC the game no longer has keeps its name, old fights have it.
Next to it goes player_summon_npcs.json: the ids of the game's player summons (RelationshipEntity PC_Summon), merged the same way."""
import json
import os
import sys

SUMMONS_README = ("NPC ids of the player summons (pets, traps, auras, spirits): NpcData rows whose RelationshipEntity is PC_Summon, written by Tools/aion2-dat/build_npcs.py. "
                  "Only these belong to a player. Any other spawn that names a player names its target (a Blazing Totem, the objects of many bosses).")
LANGS = {"en": "en-US", "de": "de-DE", "fr": "fr-FR", "es": "es-ES", "ru": "ru-RU", "pt": "pt-BR", "ja": "ja-JP", "ko": "ko-KR"}


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def main():
    table, l10n, path = sys.argv[1:4]
    texts = {code: load(os.path.join(l10n, f"l10n_{locale}.json")) for code, locale in LANGS.items()}
    rows = load(table)["Properties"]["Data"]
    old, found = load(path), {}
    for row in rows:
        key = f"String_{row['Desc']['Key']}_body"
        names = {code: text[key] for code, text in texts.items() if text.get(key) and text[key] != "???"}
        if names.get("en"):
            found[str(row["ID"]["Value"])] = names
    out = old | found
    with open(path, "w", encoding="utf-8") as f:
        json.dump({npc: out[npc] for npc in sorted(out, key=int)}, f, ensure_ascii=False, separators=(",", ":"))
    new, changed = [n for n in found if n not in old], [n for n in found if n in old and old[n] != found[n]]
    print(f"{len(found)} named in the game, {len(out)} in the list: {len(new)} new, {len(changed)} changed")

    summons_path = os.path.join(os.path.dirname(path), "player_summon_npcs.json")
    before = set(load(summons_path)["npcs"])
    summons = before | {row["ID"]["Value"] for row in rows if row["RelationshipEntity"] == "ERelationshipEntity::PC_Summon"}
    with open(summons_path, "w", encoding="utf-8") as f:
        json.dump({"_readme": SUMMONS_README, "npcs": sorted(summons)}, f, ensure_ascii=False)
        f.write("\n")
    print(f"{len(summons)} player summons: {len(summons - before)} new")


if __name__ == "__main__":
    main()
