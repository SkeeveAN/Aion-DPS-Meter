"""What a skill notice of the game stands for: Skill.json names every skill "Active" (the player uses it) or "System" (the game sets it off: the parts of a skill with several hits, an
aura that reports itself, an effect). Writes Client/assets/aion2/skills/skill_press_types.json as { "<skill id>": "g" | "s" }, only what the client cannot tell from the id alone:
  "g"  goes off by itself although its id looks like a pressed skill (class skills, last digit 0 to 5; "Instant" ones are the ticks of an area on the ground)
  "s"  pressed although it is no class skill (the skills of a transformation, 3 to 10 million)
Part of every patch, like build_skill_chains.py.
Usage: python3 -I Tools/aion2-dat/build_skill_press_types.py <decoded Skill.json> <out.json>"""
import json
import sys

rows = json.load(open(sys.argv[1], encoding="utf-8-sig"))["Properties"]["Data"]
types = {}
for r in rows:
    skill, kind, sub = r["ID"]["Value"], r["SkillType"].split("::")[-1], r["SkillSubType"].split("::")[-1]
    if 10_000_000 <= skill < 20_000_000 and skill % 10 < 6 and (kind == "System" or sub == "Instant"):
        types[skill] = "g"
    elif 3_000_000 <= skill < 10_000_000 and kind == "Active":
        types[skill] = "s"
json.dump({str(k): v for k, v in sorted(types.items())}, open(sys.argv[2], "w"), separators=(",", ":"))
print(sum(v == "g" for v in types.values()), "go off by themselves,", sum(v == "s" for v in types.values()), "pressed ones that are no class skill")
