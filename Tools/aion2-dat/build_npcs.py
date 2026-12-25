"""Brings the names of the monsters and people up to date with the decoded client table: Client/assets/aion2/npcs/npc_names.json, NPC id -> {language: name}.

Usage:  python3 build_npcs.py <decoded NpcData.json> <dir with l10n_<locale>.json> <npc_names.json>

A row's `Desc` names the text (String_<key>_body). Some keys do not start with STR_ (the client has typos: SRT_M_PD_ReforgedAbyss_..., the monsters of the Ludra raid).
The file is merged: an NPC the game no longer has keeps its name, old fights have it."""
import json
import os
import sys

LANGS = {"en": "en-US", "de": "de-DE", "fr": "fr-FR", "es": "es-ES", "ru": "ru-RU", "pt": "pt-BR", "ja": "ja-JP", "ko": "ko-KR"}


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def main():
    table, l10n, path = sys.argv[1:4]
    texts = {code: load(os.path.join(l10n, f"l10n_{locale}.json")) for code, locale in LANGS.items()}
    old, found = load(path), {}
    for row in load(table)["Properties"]["Data"]:
        key = f"String_{row['Desc']['Key']}_body"
        names = {code: text[key] for code, text in texts.items() if text.get(key) and text[key] != "???"}
        if names.get("en"):
            found[str(row["ID"]["Value"])] = names
    out = old | found
    with open(path, "w", encoding="utf-8") as f:
        json.dump({npc: out[npc] for npc in sorted(out, key=int)}, f, ensure_ascii=False, separators=(",", ":"))
    new, changed = [n for n in found if n not in old], [n for n in found if n in old and old[n] != found[n]]
    print(f"{len(found)} named in the game, {len(out)} in the list: {len(new)} new, {len(changed)} changed")


if __name__ == "__main__":
    main()
