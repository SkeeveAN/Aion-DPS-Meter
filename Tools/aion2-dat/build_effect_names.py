"""Builds Client/assets/aion2/skills/effect_names_i18n.json: what the game itself calls an effect where that is another name than the one of the skill it comes from (a Ranger's Drill Bolt leaves "Bleed" on the boss).

python3 build_effect_names.py <decoded Table folder> <l10n folder> <skills asset folder>

{"<skill id>": {"<language>": name}} when every effect of the skill has the same name, {"<skill id>.<last digit of the effect id>": ...} when they differ (Steel Barrier and Restore HP).
"""
import collections, json, os, re, sys

LOCALES = {"en": "en-US", "de": "de-DE", "fr": "fr-FR", "es": "es-ES", "ru": "ru-RU", "pt": "pt-BR", "ja": "ja-JP", "ko": "ko-KR"}
ROUGH = re.compile(r"test|unused|not displayed|dummy|[_#]|\?\?\?|\[(player|npc)\]", re.I)  # what the makers wrote for themselves


def rows(node):
    if isinstance(node, list):
        for x in node:
            yield from rows(x)
    elif isinstance(node, dict):
        if isinstance(node.get("ID"), dict):
            yield node
        else:
            for x in node.values():
                yield from rows(x)


def texts(node, into):
    for k, v in node.items():
        if isinstance(v, dict):
            texts(v, into)
        elif k.startswith("SkillAbnormalString_"):
            into[k] = v.strip()
    return into


def main(tables, l10n, assets):
    language = {code: texts(json.load(open(os.path.join(l10n, f"l10n_{loc}.json"), encoding="utf-8")), {}) for code, loc in LOCALES.items()}
    skills = json.load(open(os.path.join(assets, "skill_names_i18n.json"), encoding="utf-8"))
    of = collections.defaultdict(dict)
    for r in rows(json.load(open(os.path.join(tables, "SkillAbnormal.json"), encoding="utf-8"))):
        key = f"SkillAbnormalString_{r['SkillAbnormalString_Key']}_desc_name"
        names = {code: t[key] for code, t in language.items() if t.get(key)}
        of[r["ID"]["Value"] // 10][r["ID"]["Value"] % 10] = names if names.get("en") and not ROUGH.search(names["en"]) else None
    out = {}
    for skill, parts in sorted(of.items()):
        shown = skills.get(str(skill)) or skills.get(str(skill // 10000 * 10000)) or {}
        same = len({(n or {}).get("en") for n in parts.values()}) == 1
        for part, names in sorted(list(parts.items())[:1] if same else parts.items()):
            if names and any(shown.get(code) != n for code, n in names.items()):
                out[str(skill) if same else f"{skill}.{part}"] = names
    with open(os.path.join(assets, "effect_names_i18n.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, ensure_ascii=False, separators=(",", ":"))
    print(len(out), "names of effects")


main(*sys.argv[1:])
