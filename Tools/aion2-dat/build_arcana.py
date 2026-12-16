"""Builds Client/assets/aion2/items/arcana.json: the experience each arcana grade needs per enchant level (decrypted
ArcanaEnchant table), the arcana sets (name and set effects, 8 client languages) from the l10n JSON files.

Usage:  python3 build_arcana.py <ArcanaEnchant.bin from dectable.py> <dir with l10n_<locale>.json> <out.json> [<item_info.json> <item_names_i18n.json>]

With the last two files the names of the arcana items ("Heiliger Gral der Lebenskraft") are added to the site's item name table: the Item table has no
arcana, their names are String_STR_ARCANA_<CARD>_A_SET_<n>_B_body, matched by the English name of the item.

ArcanaEnchant rows: [FString "Arcana_Enchant_<Grade>"][u8 level][i32 exp to the next level]...; a grade's last level carries 0
(Unique: 3000 6000 12000 24000 48000 0 - the +2 and +3 caps 12.000 / 24.000 match the in-game window). Set effects: ItemSetEffect lists sets 001 and 002 with a 2 and a 4 piece effect each; the texts are
SkillAbnormalString_<40001011 ...> (set 001 = 40001011 for 2 pieces, 40002011 for 4 pieces, checked against the in-game
tooltip of a complete "Primal Vigor" set: +60 / +150 PvE Attack at HP >= 70 %). Set 002 ("Mage Armor", the "of Magic" pieces, ids ending
0002) continues the numbering (40003011 / 40004011: MP restore, PvE defense at MP >= 50 %). Only 001 and 002 are taken: for the others the
mapping is not verified.
"""
import json
import os
import re
import struct
import sys

XOR = bytes.fromhex("2500a8007e009100")
body = open(sys.argv[1], "rb").read()
l10n_dir, out_path = sys.argv[2], sys.argv[3]
locales = {"de": "de-DE", "en": "en-US", "es": "es-ES", "fr": "fr-FR", "ja": "ja-JP", "ko": "ko-KR", "pt": "pt-BR", "ru": "ru-RU"}
texts = {code: json.load(open(os.path.join(l10n_dir, f"l10n_{loc}.json"), encoding="utf-8")) for code, loc in locales.items()}

GRADES = {"Common": 1, "Rare": 2, "Legend": 3, "Unique": 4}
caps = {}
for m in re.finditer(rb"[\x80-\xff]\xff\xff\xff", body):
    p = m.start()
    n = -struct.unpack_from("<i", body, p)[0]
    if not 10 < n < 40 or p + 4 + 2 * n > len(body):
        continue
    name = bytes(c ^ XOR[i % 8] for i, c in enumerate(body[p + 4:p + 4 + 2 * n])).decode("utf-16le", "replace")[:-1]
    g = re.fullmatch(r"Arcana_Enchant_(Common|Rare|Legend|Unique)", name)   # the Libra / S3 / S4 tables are other card types, not taken
    if g:
        q = p + 4 + 2 * n   # level u8, then the experience needed to reach the next level (i32), 0 on the last level
        caps.setdefault(str(GRADES[g.group(1)]), {})[body[q]] = struct.unpack_from("<i", body, q + 1)[0]
caps = {g: [v for _, v in sorted(r.items())] for g, r in caps.items()}

def name(code, key):
    return texts[code].get(key)

sets = {}
ABN = "SkillAbnormalString_SkillAbnormalString_{}_desc_{}"


def abnormal_key(set_name_en: str, pieces: int):
    """The SkillAbnormalString number of a set's 2 or 4 piece effect, found by its English title ("Punishing Overture [4 Set]"): the numbering
    of the effects does not follow the numbering of the sets (Pure Blood, set 004, comes before Frenzy, set 003)."""
    wanted = f"{set_name_en} [{pieces} Set]"
    for key, value in texts["en"].items():
        if value == wanted and key.startswith("SkillAbnormalString_SkillAbnormalString_") and key.endswith("_desc_name"):
            return key.split("_")[2]
    return None


for number in ("001", "002", "003", "004", "005", "006", "007"):
    en_name = name("en", f"String_STR_ARCANA_A_SET_{number}_body")
    if not en_name:
        continue
    effects = []
    for pieces in (2, 4):
        key = abnormal_key(en_name, pieces)
        if key:
            effects.append({"pieces": pieces, "text": {c: name(c, ABN.format(key, "effect")) for c in locales}})
    sets[number] = {"name": {c: name(c, f"String_STR_ARCANA_A_SET_{number}_body") for c in locales}, "effects": effects}

json.dump({"expPerLevel": caps, "sets": sets}, open(out_path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(caps)

if len(sys.argv) > 5:
    info = json.load(open(sys.argv[4], encoding="utf-8"))
    names_path = sys.argv[5]
    table = json.load(open(names_path, encoding="utf-8"))
    by_text = {}
    for key, value in texts["en"].items():
        if key.startswith("String_STR_ARCANA_") and key.endswith("_body"):
            by_text.setdefault(value, key)
    added = 0
    for english in sorted({v[0] for v in info.values() if v[1] == "Arcana"}):
        key = by_text.get(english)
        if key and english not in table:
            table[english] = {c: texts[c][key] for c in locales if c != "en" and texts[c].get(key) and texts[c][key] != english}
            added += 1
    open(names_path, "w", encoding="utf-8").write(json.dumps(table, ensure_ascii=False, separators=(",", ":")))
    print("arcana item names added:", added)
