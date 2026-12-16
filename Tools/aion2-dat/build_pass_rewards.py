"""Builds Client/assets/aion2/tickets/pass_rewards.json: what every level of the global Daeva passes (battle and event passes) gives.

Usage:  python3 build_pass_rewards.py <decoded Table dir> <battlepass.json (rows of BattlePass.bin)> <out.json>

BattlePass.bin itself cannot be read by the generic table decoder; its rows (name, group, unlock level, price, unlock bonus, the
achievement id "expAch") are in the battlepass json of the pass work. The reward of every level of a track is not in that table but in
AchievementReward: the rows of the track's expAch achievement, one per level (Step = level).
Per pass (key = the id of the BattlePassGroup, 10xxx Elyos / 20xxx Asmodian, same as passes.json):
  free / pay = [[level, [[item id, count], ...]], ...]      the track for everybody / the paid track
  price      = [currency, amount] of the paid track, bonus = [[item id, count]] given on buying it
Item ids resolve through items/item_names.json.
"""
import json
import sys

table_dir, battlepass_path, out = sys.argv[1:4]
tables = lambda n: json.load(open(f"{table_dir}/{n}.json", encoding="utf-8"))["Properties"]["Data"]
item_id = {r["Name"]: r["ID"]["Value"] for r in tables("Item")}
groups = {r["Name"]: r["ID"]["Value"] for r in tables("BattlePassGroup")}
rewards = {}
for r in tables("AchievementReward"):
    rewards.setdefault(r["AchievementId"], []).append(r)
unknown = set()

def items(lst):
    result = []
    for entry in lst:
        name, count = (entry["Item"], entry["Count"]) if isinstance(entry, dict) else entry
        if name not in item_id:
            unknown.add(name)
            continue
        result.append([item_id[name], count])
    return result

passes = {}
for row in json.load(open(battlepass_path, encoding="utf-8")):
    if not row["group"].startswith("Global_"):
        continue
    gid = groups[row["group"]]
    entry = passes.setdefault(gid, {"name": row["group"]})
    track = "pay" if row["name"].endswith("_Pay") else "free"
    steps = sorted(rewards.get(row["expAch"], []), key=lambda r: r["Step"])
    entry[track] = [[r["Step"], items(r["ItemRewards"])] for r in steps]
    if track == "pay":
        entry["price"] = [row["cost"].split("::")[-1], row["costCount"]]
        entry["bonus"] = items(row["items"])
json.dump({"_readme": "built by Tools/aion2-dat/build_pass_rewards.py", "passes": passes}, open(out, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
print(len(passes), "passes;", "unknown items:", sorted(unknown))
for gid, p in sorted(passes.items()):
    print(gid, p["name"], "free", len(p.get("free", [])), "pay", len(p.get("pay", [])))
