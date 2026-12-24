"""Builds the client table values of the Kinah/AP ledger (WalletTables in Client/Aion2/WalletEngine.cs).

Usage:  python3 build_wallet_tables.py <decoded table dir> <client data date> <out.json>

- shop:      GameShopGoods and BMShopGoods (the shop with purchase limits, message 0x8C56), goods id -> [bundle count, Kinah price, AP price, item id]
- decompose: Item.DecomposeCostGold, item id -> Kinah
- redraw:    DutyQuestRedrawCost, the Kinah steps of drawing a duty quest again
- rewards:   AchievementReward, [bound Kinah, unbound Kinah, AP, [achievement id * 1000 + step, ...]] (the rewards the messages 0x23E3 and 0x8A56 name by achievement and step)
- quests:    Quest + QuestReward, [kind (m duty mission, s duty scroll, q other), bound Kinah, unbound Kinah, AP, [quest id, ...]] (the fixed part of a quest's reward)
Weekly AP reset: Wednesday 16:00 KST (CurrencyLimitSchedule).
"""
import json
import sys
from collections import defaultdict

CURRENCIES = ("Gold", "GoldNonbinding", "AbyssPoint")  # bound, unbound, AP


def main(tables, date, out):
    def data(name):
        with open(f"{tables}/{name}.json", encoding="utf-8") as f:
            return json.load(f)["Properties"]["Data"]

    items = data("Item")
    ids = {i["Name"]: i["ID"]["Value"] for i in items}

    shop = {}
    for g in data("GameShopGoods"):
        price = defaultdict(int)
        for p in g["ItemPriceList"]:
            price[p["ItemCurrencyType"].split("::")[1]] += p["ItemPrice"]
        kinah, ap = price["GoldCombined"] + price["Gold"] + price["GoldNonbinding"], price["AbyssPoint"]
        if kinah or ap:
            shop[g["ID"]["Value"]] = [g["ItemBundleCount"], kinah, ap, ids.get(g["ItemName"], 0)]

    limited = {}
    for g in data("BMShopGoods"):
        currency = g["SaleCurrencyType"].split("::")[1]
        if currency in ("GoldCombined", "Gold", "GoldNonbinding", "AbyssPoint") and g["SaleCurrencyPrice"]:
            ap = currency == "AbyssPoint"
            limited[g["ID"]["Value"]] = [1, 0 if ap else g["SaleCurrencyPrice"], g["SaleCurrencyPrice"] if ap else 0, ids.get(g["ItemName"], 0)]
    assert not limited.keys() & {g["ID"]["Value"] for g in data("GameShopGoods")}
    shop |= limited

    def grouped(rows):
        """Equal amounts share one row: {(…amounts): [ids]} -> [[…amounts, [ids]], …]."""
        groups = defaultdict(list)
        for key, value in rows:
            groups[key].append(value)
        return [[*key, sorted(v)] for key, v in sorted(groups.items())]

    def amounts(rewards):
        return tuple(sum(r["Count"] for r in rewards if r["Item"] == c) for c in CURRENCIES)

    paid = [(amounts(r["ItemRewards"]), r["AchievementId"] * 1000 + r["Step"]) for r in data("AchievementReward")]
    assert all(r["Step"] < 1000 for r in data("AchievementReward"))
    base = {str(r["Group"]): amounts(r["ItemRewards"]) for r in data("QuestReward")}
    kinds = {"DutyMission": "m", "DutyScroll": "s"}
    quests = [((kinds.get(q["Type"].split("::")[1], "q"), *base.get(str(q["ID"]["Value"]), (0, 0, 0))), q["ID"]["Value"]) for q in data("Quest")]

    # the tab of a supply request (0x3FE2) is read from its group number: tens digit 1 = daily, 2 = weekly
    for g in data("PeriodItemCollection"):
        tab = int(g["TabType"][-2:])
        assert (tab == 1) == (g["ID"]["Value"] // 10 % 10 == 1) and (tab == 2) == (g["ID"]["Value"] // 10 % 10 == 2), g["ID"]

    redraw = sorted({c["Count"] for r in data("DutyQuestRedrawCost") for c in r["CostList"]})
    result = {
        "_note": f"Client table values for the Kinah/AP ledger, built by Tools/aion2-dat/build_wallet_tables.py from the client data of {date}.",
        "shop": dict(sorted(shop.items())),
        "decompose": {i["ID"]["Value"]: i["DecomposeCostGold"] for i in items if i.get("DecomposeCostGold")},
        "redraw": redraw,
        "rewards": grouped(r for r in paid if any(r[0])),
        "quests": grouped(quests),
    }
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(result, f, separators=(",", ":"), ensure_ascii=False)
    print({k: len(v) for k, v in result.items()})


if __name__ == "__main__":
    main(*sys.argv[1:4])
