"""Builds the names of the skills and effects in Client/assets/aion2/skills from the client's own texts and tables. Run it after every patch.

Usage:  python3 build_skill_i18n.py <l10n dir from extract_l10n.py> <decoded Data/Table dir> <Client/assets/aion2/skills>

- skill_names_i18n.json {"<skill id>": {de, en, es, fr, ja, ko, pt, ru}}: every skill with a text of its own, SkillString_STR_SKILL_PC_<CLASS>_<id>_skill_name (players) and
  SkillString_SkillString_<NPC|ETC|ITEM|Polymorph|...>_<id>_skill_name. The game's text replaces ours (until 2026-12-24 only new ids were added, so the Brawler had no name but the
  Japanese and Korean one and renamed skills kept their old name). Ids the game has no text for stay as they are: they were named by hand (Ludra's attacks).
  The name the game shows is the one its row points to (Skill.SkillString_Key), often the text of another skill: the variants of a boss's skills do so by the hundred. Until 2026-12-28 we went by the
  skill's own id only: such a skill had just its English name ("Refracting Spear" of Rahu, said in the middle of a German sentence) or the shape of its area, and the spirits' strikes 16001309-12
  (earth) and 16001313-16 (wind) had each other's name. Two things go before the row: a name of the skill's own where the row only says "Attack" (that says more), and the name of the skill's own
  effect ("Crimson Flames", 14060037, of the Griffon Arrow).
- The same file also names the effects no skill explains. An effect (SkillAbnormal) is the skill id and a level digit; the tool shows it by the skill id. When neither that id nor its rank
  base (id rounded down to 10,000) is a skill with a name, the effect's own text (SkillAbnormalString_<key>_desc_name) is taken ("Holiday Blessing", 2700503). Texts of the developers' tests are left out.
- abnormal_names_en.json {"<effect id>": English name}: the same effects for the client's English name (Aion2SkillNames.NameOf, the name in uploads).
- skill_names.json, skill_names_de.json {"<skill id>": name}: ids that are missing are added, and a skill whose row points to another name gets that one. The English names are what uploads are
  grouped by, a renamed skill keeps its old one there.
- effect_types.json {"<effect id>": "B"|"D"|"P"}: SkillAbnormal.AbnormalType (buff, debuff, passive or item passive).
Copy skill_names.json and skill_names_i18n.json to Backend/src/data/aion2 afterwards (assetCopies.test.ts checks it).
"""
import json
import os
import re
import sys

LOCALES = {"de": "de-DE", "en": "en-US", "es": "es-ES", "fr": "fr-FR", "ja": "ja-JP", "ko": "ko-KR", "pt": "pt-BR", "ru": "ru-RU"}
PATTERN = re.compile(r"^SkillString_(?:SkillString_)?(?:STR_SKILL_PC_[A-Z]+|NPC|ETC|ITEM|Polymorph|GuardianGeneral|FE_Polymorph)_(\d+)_skill_name$")
TYPES = {"Buff": "B", "DeBuff": "D", "Passive": "P", "ItemPassive": "P"}
TEST = re.compile(r"test|unused|not displayed|dummy", re.I)


def main():
    l10n_dir, table_dir, out_dir = sys.argv[1:4]
    texts = {code: json.load(open(os.path.join(l10n_dir, f"l10n_{loc}.json"), encoding="utf-8")) for code, loc in LOCALES.items()}

    def rows(name):
        return json.load(open(os.path.join(table_dir, name + ".json"), encoding="utf-8"))["Properties"]["Data"]

    def load(name):
        return json.load(open(os.path.join(out_dir, name), encoding="utf-8"))

    def save(name, data, newline="\n", **layout):
        with open(os.path.join(out_dir, name), "w", encoding="utf-8", newline=newline) as f:
            json.dump(data, f, ensure_ascii=False, **(layout or {"separators": (",", ":")}))

    def names_of(key):
        got = {code: t.get(key, "").strip() for code, t in texts.items()}
        return {code: n for code, n in sorted(got.items()) if n and n != "???"}

    localized, english, german = load("skill_names_i18n.json"), load("skill_names.json"), load("skill_names_de.json")
    effect_names, types = load("abnormal_names_en.json"), load("effect_types.json")
    skills = {str(r["ID"]["Value"]) for r in rows("Skill")}
    before = {k: dict(v) for k, v in localized.items()}
    own = set()  # the skills with a text of their own
    for key in texts["en"]:
        m = PATTERN.match(key)
        names = names_of(key) if m else None
        if names:
            own.add(m.group(1))
            localized[m.group(1)] = dict(sorted({**localized.get(m.group(1), {}), **names}.items()))

    def by_name():
        """English name -> the names the tool finds for it: those of the lowest id of a class skill under that name, else of any skill (Aion2SkillNames.LocalizedIdsByName)."""
        found = {}
        for k in sorted((k for k in english if k in localized), key=lambda k: (not 11_000_000 <= int(k) < 20_000_000, int(k))):
            found.setdefault(english[k], localized[k])
        return found

    effects_of = {}  # skill id -> the English names of its own effects
    for r in rows("SkillAbnormal"):
        effects_of.setdefault(str(r["ID"]["Value"] // 10), set()).add(names_of(f"SkillAbnormalString_{r['SkillAbnormalString_Key']}_desc_name").get("en"))
    shown = {str(r["ID"]["Value"]): names_of(f"SkillString_{r['SkillString_Key']}_skill_name") for r in rows("Skill")}
    shown = {k: names for k, names in shown.items() if names.get("en") not in (None, "Attack")}  # "Attack" is what the game calls a skill without a name
    pointed = {k: names for k, names in shown.items() if k in localized and localized[k] != names and localized[k].get("en") not in effects_of.get(k, ())}
    localized.update(pointed)
    for k in pointed.keys() & english.keys():
        english[k], german[k] = pointed[k]["en"], pointed[k].get("de", pointed[k]["en"])
    print("another name than the text of their own id:", ", ".join(pointed))
    known = by_name()
    borrowed = {k: names for k, names in shown.items() if k not in localized and (len(k) < 8 or known.get(english.get(k) or english.get(str(int(k) // 10000 * 10000))) != names)}
    localized.update(borrowed)
    # lists look a name up by the English one: a borrowed name another skill already has with another text would take that skill's place there ("Firebomb" of the Sorcerer)
    own |= {k for k, names in borrowed.items() if known.get(names["en"], names) == names}
    known, texts_en = by_name(), {n["en"]: n for n in reversed(list(localized.values())) if n.get("en")}
    same = {k: texts_en[name] for k, name in english.items() if k not in localized and name not in known and name in texts_en}
    localized.update(same)  # our English name has no skill with a text, but the game has the same text elsewhere
    print(f"names of other skills: {len(borrowed)} borrowed, {len(same)} through the same English text")
    added = [k for k in localized if k not in before]
    changed = [k for k in before if localized[k] != before[k]]
    print(f"skill_names_i18n: {len(added)} skills added, {len(changed)} changed")

    new_english = [k for k in skills & own if k not in english and localized[k].get("en")]
    for k in new_english:
        english[k] = localized[k]["en"]
        german.setdefault(k, localized[k].get("de", localized[k]["en"]))
    print(f"skill_names: {len(new_english)} added")

    # an effect a basic attack sets off is no attack (the Assassin's Insignia and Bloodlust): it has its own name
    for r in rows("SkillAbnormal"):
        k = str(r["ID"]["Value"] // 10)
        names = names_of(f"SkillAbnormalString_{r['SkillAbnormalString_Key']}_desc_name")
        if k not in skills and english.get(k) in ("Basic Attack", names.get("en")) and len(k) == 8 and int(k) % 10000 and k[2:4] == "00" and names.get("en"):
            english[k], german[k], localized[k] = names["en"], names.get("de", names["en"]), names

    named = typed = translated = 0
    for r in rows("SkillAbnormal"):
        effect, skill = r["ID"]["Value"], r["ID"]["Value"] // 10
        kind = TYPES[r["AbnormalType"].split("::")[1]]
        typed += types.get(str(effect)) != kind
        types[str(effect)] = kind
        if str(skill) in english or str(skill // 10000 * 10000) in english:
            continue
        names = names_of(f"SkillAbnormalString_{r['SkillAbnormalString_Key']}_desc_name")
        if not names.get("en") or TEST.search(names["en"]):
            continue
        named += effect_names.get(str(effect)) != names["en"]
        effect_names[str(effect)] = names["en"]
        if str(skill) not in localized:
            translated += 1
            localized[str(skill)] = names
    print(f"effects: {named} English names new or changed, {translated} with their names in every language, {typed} types new or changed")

    def by_id(table):
        return dict(sorted(table.items(), key=lambda kv: int(kv[0])))

    save("skill_names_i18n.json", by_id(localized))
    save("skill_names.json", by_id(english), "\r\n", indent=2)
    save("skill_names_de.json", by_id(german), "\r\n", indent=2)
    save("abnormal_names_en.json", by_id(effect_names))
    save("effect_types.json", by_id(types))
    print(len(localized), "names in all languages,", len(english), "English,", len(effect_names), "effects named,", len(types), "typed")


if __name__ == "__main__":
    main()
