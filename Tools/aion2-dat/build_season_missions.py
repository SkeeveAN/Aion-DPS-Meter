"""Builds the list of the season missions (their points fill the weekly reward) for the page "Week points" and the counters of the checklist. EVERY NEW SEASON has new ids:
without a new list the page and three rows of the checklist stay empty (so it was from 16 to 24 December 2026).

Usage:  python3 build_season_missions.py <decoded table dir> <l10n dir> <season number> <out.json>

- decoded table dir: .../AION2/Content/Data/Table of a decoded client (Achievement, AchievementStep, AchievementReward, AchievementGroup, NpcData, Item,
  EventSchedule as JSON, see decode in the update workflow).
- l10n dir: the folder with l10n_<language>.json (en-US, de-DE, ...), see decrypt_all_l10n.py.

A mission is an achievement of a Group_Season_G<season>_<L|D>_<tab> group; ResetCycleType tells the weekly ones from those that can be done once in the season. Both kinds
count for the week's points (checked on recordings of season 2): a step has a target count (AchievementStep) and points (AchievementReward.RewardPoint) that the game adds
when the step's reward is collected. The "Event" and "Unlock" groups give no points and are left out. The step's title and text key is
AchievementString_Archieve_STR_<group>_<step id>_<achievement_title|obj_desc>.

What else a season changes is in the file too, so that the next one needs no new client: "points" (the achievement that holds the week's points, one per side), "rewards"
(the steps of the weekly reward with their items) and "counters" (the runs of the week that the checklist shows). "format" is the layout: a change the client's reader
does not know needs a higher number here, in AssetStore.SupportedFormat and in DATA_FORMATS (Backend/src/dataPack.ts).
"""
import json
import os
import sys
from collections import defaultdict

import re
LANGS = {"en": "en-US", "de": "de-DE", "fr": "fr-FR", "es": "es-ES", "ru": "ru-RU", "pt": "pt-BR", "ja": "ja-JP", "ko": "ko-KR"}
TABS = ["Abyss", "Arena", "PartyChallenge", "Nightmare", "Thema"]  # the game's tabs in order: Abyss, Arena, Transcendence, Nightmare, Challenge

# The client has no Chinese texts (eight languages only), so the Chinese titles and texts are ours: a title by its English name without the Roman numeral of the step,
# a text by its English wording with the numbers cut out ({0}, {1}, ... in the order they stand in the English text). Names of places and of the bosses stay as the game
# writes them in Latin letters (Kaira, Argo, Nahma, Altgard, Verteron, Daeva, Arcana).
ZH_TITLES = {
    "Hometown of My Heart": ("我心之乡", "我心之鄉"), "Bare Minimum Morality": ("最低限度的道德", "最低限度的道德"), "Purify Reshanta": ("净化 Reshanta", "淨化 Reshanta"),
    "Watcher Kaira": ("监视者 Kaira", "監視者 Kaira"), "Argo, the Spirit King": ("灵魂之王 Argo", "靈魂之王 Argo"), "Guardian Lord Nahma": ("守护之神 Nahma", "守護之神 Nahma"),
    "Land Grabs": ("领土争夺", "領土爭奪"), "Down to the Last One": ("直到最后一人", "直到最後一人"), "Dominator of Lower Abyss": ("下层深渊的支配者", "下層深淵的支配者"),
    "Dominator of Middle Abyss": ("中层深渊的支配者", "中層深淵的支配者"),
    "Steady Efforts": ("持之以恒", "持之以恆"), "Me, Beyond Myself": ("超越自我", "超越自我"), "Way of the Transcended": ("超越者之路", "超越者之路"),
    "Transforms Upon Death": ("死亡时变异", "死亡時變異"), "Transcendence Speed Run": ("超越速通", "超越速通"), "Time to Go Home": ("该回家了", "該回家了"),
    "Toward Greater Power": ("迈向更强大的力量", "邁向更強大的力量"), "Friends With a Story": ("有故事的朋友", "有故事的朋友"), "Collecting Dream Shards": ("收集梦之碎片", "收集夢之碎片"),
    "3 Minutes of Nightmare": ("三分钟噩梦", "三分鐘惡夢"), "Nightmare Buster": ("噩梦克星", "惡夢剋星"), "Eternal Rest": ("永恒安息", "永恆安息"),
    "Hatched Bird": ("破壳而出", "破殼而出"), "Shooting for the Stars": ("追逐星辰", "追逐星辰"), "Baptism of Fire": ("火的洗礼", "火的洗禮"),
    "Pride of Elysea": ("天族的骄傲", "天族的驕傲"), "Marching Beneath the Elyos Banner": ("在天族旗帜下前进", "在天族旗幟下前進"),
    "Daeva of Enduring Deeds": ("持久功绩的 Daeva", "持久功績的 Daeva"), "Daeva of Glorious Deeds": ("辉煌功绩的 Daeva", "輝煌功績的 Daeva"),
    "Daeva of Extraordinary Deeds": ("非凡功绩的 Daeva", "非凡功績的 Daeva"), "Daeva's Book": ("Daeva 之书", "Daeva 之書"),
    "Peering into the Abyss": ("窥视深渊", "窺視深淵"), "All I Have Is Two Wings": ("我只有一双翅膀", "我只有一雙翅膀"),
    "Wandering Wraith of the Floating Island": ("浮空岛的游荡亡灵", "浮空島的遊蕩亡靈"), "Street Fighter": ("街头斗士", "街頭鬥士"), "Scars of Glory": ("荣耀的伤痕", "榮耀的傷痕"),
    "Coins to Make Me Shine": ("让我闪耀的硬币", "讓我閃耀的硬幣"), "No Time to Rest": ("无暇休息", "無暇休息"), "Artifact Assault": ("神器突袭", "神器突襲"),
    "Gambler's Path": ("赌徒之路", "賭徒之路"), "Reaper of the Arena": ("竞技场死神", "競技場死神"), "Piercing the Enemy's Heart": ("刺穿敌人的心脏", "刺穿敵人的心臟"),
    "Missed by a Hair": ("毫厘之差", "毫釐之差"), "I Don't Fear Death": ("不惧死亡", "不懼死亡"), "Strength of the Transcended": ("超越者的力量", "超越者的力量"),
    "Waltzing with Commanders": ("与司令官的对决", "與司令官的對決"), "Waltzing with Generals": ("与将军的对决", "與將軍的對決"),
    "Waltzing with Officers": ("与军官的对决", "與軍官的對決"), "Hand-To-Hand Combat": ("白刃战", "白刃戰"), "Waltzing with the Mighty": ("与强者的对决", "與強者的對決"),
    "Pride of Asmodae": ("魔族的骄傲", "魔族的驕傲"), "Marching Beneath the Asmodian Banner": ("在魔族旗帜下前进", "在魔族旗幟下前進"),
}
ZH_TEXTS = {
    "Spend N hour in Abyss": ("在深渊停留{0}小时", "在深淵停留{0}小時"),
    "Kill N opposing camp players": ("击败{0}名敌对阵营玩家", "擊敗{0}名敵對陣營玩家"),
    "Hunt N monsters in Abyss": ("在深渊狩猎{0}只怪物", "在深淵狩獵{0}隻怪物"),
    "Defeat the boss Watcher Kaira N time": ("击败首领监视者 Kaira {0}次", "擊敗首領監視者 Kaira {0}次"),
    "Defeat the boss Argo, the Spirit King N time": ("击败首领灵魂之王 Argo {0}次", "擊敗首領靈魂之王 Argo {0}次"),
    "Defeat the boss Guardian Lord Nahma N time": ("击败首领守护之神 Nahma {0}次", "擊敗首領守護之神 Nahma {0}次"),
    "Participate in Artifact Siege N time by its end": ("参加神器攻城战直至结束{0}次", "參加神器攻城戰直至結束{0}次"),
    "Win Artifact Siege N time": ("赢得神器攻城战{0}次", "贏得神器攻城戰{0}次"),
    "Defeat N Dominator of Lower Abyss after Artifact Siege": ("神器攻城战后击败{0}名下层深渊的支配者", "神器攻城戰後擊敗{0}名下層深淵的支配者"),
    "Defeat N Dominator of Middle Abyss after Artifact Siege": ("神器攻城战后击败{0}名中层深渊的支配者", "神器攻城戰後擊敗{0}名中層深淵的支配者"),
    "Participate in Arena N time": ("参加竞技场{0}次", "參加競技場{0}次"),
    "Win N time in Arena": ("在竞技场获胜{0}次", "在競技場獲勝{0}次"),
    "Clear Transcendence Dungeon N time": ("通关超越地下城{0}次", "通關超越地城{0}次"),
    "Clear Transcendence Dungeon N time without dying": ("不死亡通关超越地下城{0}次", "不死亡通關超越地城{0}次"),
    "Clear Transcendence Dungeon within N minute": ("在{0}分钟内通关超越地下城", "在{0}分鐘內通關超越地城"),
    "Defeat N Mini-Bosses in Transcendence Dungeon": ("在超越地下城击败{0}个中型首领", "在超越地城擊敗{0}個中型首領"),
    "Extract N Arcana": ("提取{0}个 Arcana", "提取{0}個 Arcana"),
    "Transmute N Arcana": ("转化{0}个 Arcana", "轉化{0}個 Arcana"),
    "Defeat Nightmare Boss N time": ("击败噩梦首领{0}次", "擊敗惡夢首領{0}次"),
    "Obtain N Phantasmal Fragments": ("获得{0}个幻影碎片", "獲得{0}個幻影碎片"),
    "Defeat Nightmare Boss within N minute": ("在{0}分钟内击败噩梦首领", "在{0}分鐘內擊敗惡夢首領"),
    "Clear Ascension Trial N time": ("通关飞升试炼{0}次", "通關飛升試煉{0}次"),
    "Kill [N-N Star Officer] N time": ("击杀[{0}至{1}星军官]{2}次", "擊殺[{0}至{1}星軍官]{2}次"),
    "Kill [First-Class to Ninth-Class Soldier] N time": ("击杀[一等至九等士兵]{0}次", "擊殺[一等至九等士兵]{0}次"),
    "Kill N Asmodian players in Altgard": ("在 Altgard 击败{0}名魔族玩家", "在 Altgard 擊敗{0}名魔族玩家"),
    "Kill N Asmodian players in Verteron": ("在 Verteron 击败{0}名魔族玩家", "在 Verteron 擊敗{0}名魔族玩家"),
    "Kill N Elyos players in Verteron": ("在 Verteron 击败{0}名天族玩家", "在 Verteron 擊敗{0}名天族玩家"),
    "Kill N Elyos players in Altgard": ("在 Altgard 击败{0}名天族玩家", "在 Altgard 擊敗{0}名天族玩家"),
    "Gather N Odyle in Abyss": ("在深渊采集{0}个奥迪尔", "在深淵採集{0}個奧迪爾"),
    "Complete N Abyss commands": ("完成{0}个深渊指令", "完成{0}個深淵指令"),
    "Defeat N Abyss boss monster": ("击败{0}只深渊首领怪物", "擊敗{0}隻深淵首領怪物"),
    "Fly for N minute in total": ("累计飞行{0}分钟", "累計飛行{0}分鐘"),
    "Hunt N monsters in Reshanta": ("在 Reshanta 狩猎{0}只怪物", "在 Reshanta 狩獵{0}隻怪物"),
    "Be killed by an opposing camp player N time": ("被敌对阵营玩家击杀{0}次", "被敵對陣營玩家擊殺{0}次"),
    "Collect N Abyss Points": ("收集{0}深渊点数", "收集{0}深淵點數"),
    "Defeat an opponent N time in Arena": ("在竞技场击败对手{0}次", "在競技場擊敗對手{0}次"),
    "Secure N assists in Arena of Cooperation": ("在协力竞技场获得{0}次助攻", "在協力競技場獲得{0}次助攻"),
    "Die N time in Arena": ("在竞技场阵亡{0}次", "在競技場陣亡{0}次"),
    "Kill [Commander, Supreme Commander] N time": ("击杀[司令官、总司令官]{0}次", "擊殺[司令官、總司令官]{0}次"),
    "Kill [General, Marshal] N time": ("击杀[将军、大将军]{0}次", "擊殺[將軍、大將軍]{0}次"),
    "Defeat Unique Field Boss N time": ("击败野外命名首领{0}次", "擊敗野外命名首領{0}次"),
    "Participate in Battlefield N time": ("参加战场{0}次", "參加戰場{0}次"),
}
# "Clear <boss or dungeon> Level|Stage 3 [within 1 minute | without losing a single party member]"
ZH_CLEAR = re.compile(r"^Clear (?P<name>.+?)(?: (?:Level|Stage) (?P<n>\d+))?(?: within (?P<min>\d+) minutes?)?(?P<alive> without losing a single party member)?$")
ZH_TABS = {"Abyss": ("深渊", "深淵"), "Arena": ("竞技场", "競技場"), "PartyChallenge": ("超越", "超越"), "Nightmare": ("噩梦", "惡夢"), "Thema": ("挑战", "挑戰")}
ROMAN = re.compile(r"\s*([Ⅰ-Ⅻ]+|[IVX]+)$")
NUMBER = re.compile(r"\d[\d,.]*")


def chinese(title_en, text_en):
    """({zh, zh-TW} title, {zh, zh-TW} text) of a step; fails when a title or wording has no translation (a new mission of a new season needs one)."""
    m = ROMAN.search(title_en)
    base, numeral = (title_en[:m.start()].strip(), m.group(1)) if m else (title_en, "")
    base = base.lstrip("ⅠⅡⅢⅣⅤⅥⅦⅧⅨⅩ")  # "ⅢDaeva of Enduring Deeds III": the client's own slip
    pattern = re.sub(r"\s+", " ", NUMBER.sub("N", text_en)).strip()
    # singular and plural share one key: "N times"/"N time", "N minutes"/"N minute", "N hours", "boss monsters"
    pattern = pattern.replace(" times", " time").replace(" minutes", " minute").replace(" hours", " hour").replace("boss monsters", "boss monster")
    numbers = NUMBER.findall(text_en)
    clear = None if pattern in ZH_TEXTS else ZH_CLEAR.match(text_en)
    names = ZH_TITLES.get(base) or ((base, base) if clear else ZH_TITLES[base])  # the mission of a boss or a dungeon has its name as the title
    title = {c: names[i] + (" " + numeral if numeral else "") for i, c in enumerate(("zh", "zh-TW"))}
    if clear:
        stage = [f" 第{clear['n']}{word}" if clear["n"] else "" for word in ("阶段", "階段")]
        text = {
            "zh": (f"在{clear['min']}分钟内" if clear["min"] else "") + f"通关 {clear['name']}{stage[0]}" + ("，且无队员阵亡" if clear["alive"] else ""),
            "zh-TW": (f"在{clear['min']}分鐘內" if clear["min"] else "") + f"通關 {clear['name']}{stage[1]}" + ("，且無隊員陣亡" if clear["alive"] else ""),
        }
    else:
        text = {c: ZH_TEXTS[pattern][i].format(*numbers) for i, c in enumerate(("zh", "zh-TW"))}
    return title, text


def symbol(tab, kind, values):
    """The game's own symbol of the content (assets/aion2/season/<name>.png, from the client's guide of contents)."""
    if kind.startswith("Arcana"):
        return "arcana"
    if tab in ("Arena", "PartyChallenge", "Nightmare"):
        return {"Arena": "arena", "PartyChallenge": "transcendence", "Nightmare": "nightmare"}[tab]
    if kind == "ElapsedTime":
        return "wing" if any("Fly" in v for v in values) else "abyss"
    if kind.startswith("AbyssArtifact"):
        return "artifact"
    if kind.startswith("KillPC") or kind == "DieFromPC":
        return "players"
    return {"KillNpcAll": "monsters", "KillNpc": "boss", "GatherCategorySuccess": "gather", "ClearQuest": "duty", "ClearDungeon": "battlefield"}.get(kind, "abyss")


def rows(directory, name):
    return json.load(open(os.path.join(directory, name + ".json"), encoding="utf-8"))["Properties"]["Data"]


def main():
    table_dir, l10n_dir, season, out_path = sys.argv[1:5]
    l10n = {code: json.load(open(os.path.join(l10n_dir, f"l10n_{file}.json"), encoding="utf-8")) for code, file in LANGS.items()}

    achievements = {a["AchievementId"]["Value"]: a for a in rows(table_dir, "Achievement")}
    steps = defaultdict(list)
    for s in rows(table_dir, "AchievementStep"):
        steps[s["AchievementId"]].append(s)
    rewards = defaultdict(dict)
    for r in rows(table_dir, "AchievementReward"):
        rewards[r["AchievementId"]][r["Step"]] = r
    npc_by_name = {n["Name"]: n["ID"]["Value"] for n in rows(table_dir, "NpcData")}
    item_by_name = {i["Name"]: i for i in rows(table_dir, "Item")}
    groups = {g["Name"]: g for g in rows(table_dir, "AchievementGroup")}

    def text(key):
        return {code: re.sub(r"[ \u3000]*\n\s*", " ", t[key]) for code, t in l10n.items() if key in t}  # some Spanish names carry a line break of the game's own window

    def points(achievement, step):
        return rewards[achievement].get(step, {}).get("RewardPoint", 0)

    def ordered(achievement):
        return sorted(steps[achievement], key=lambda s: s["Step"])

    def step_entry(s, group, achievement):
        title = text(f"AchievementString_Archieve_STR_{group}_{s['DataId']['Value']}_achievement_title")
        desc = text(f"AchievementString_Archieve_STR_{group}_{s['DataId']['Value']}_obj_desc")
        zh_title, zh_text = chinese(title["en"], desc["en"])
        return {"step": s["Step"], "count": s["Count"], "points": points(achievement, s["Step"]), "title": {**title, **zh_title}, "text": {**desc, **zh_text}}

    def values_of(a):
        return [v.strip() for joined in a["ObjValues"] for v in joined.split(",") if v.strip()]

    def kind_of(a):
        """What has to be done. A mission that counts other achievements ("stage 3 of a Nightmare boss") is what these are, when they are all of one sort."""
        kind = a["ObjType"].split("::")[1]
        if kind == "ClearAchievement":
            parts = {achievements[int(v)]["ObjType"].split("::")[1] for v in values_of(a)}
            kind = parts.pop() if len(parts) == 1 else "ArcanaExtract" if all(p.startswith("Arcana") for p in parts) else kind
        return kind

    missions, counters, prefix = [], {"transcendence": [0, 0, 0], "shugofestival": [0, 0, 0], "fieldbosses": [0, 0, 0], "abyssodyle": [0, 0, 0], "abyssmonsters": [0, 0, 0]}, f"Group_Season_G{season}_"
    for achievement, a in achievements.items():
        group = a["GroupName"]
        if not group.startswith(prefix) or group[len(prefix) + 2:] not in TABS:
            continue
        race, tab, weekly, kind, values = group[len(prefix)], group[len(prefix) + 2:], "Weekly" in a["ResetCycleType"], kind_of(a), values_of(a)
        if not ordered(achievement):
            continue
        counter = "transcendence" if (tab, kind) == ("PartyChallenge", "ClearDungeon") else "shugofestival" if values == ["ShugoFesta"] \
            else {("Thema", "GatherCategorySuccess"): "abyssodyle", ("Abyss", "KillNpcAll"): "abyssmonsters"}.get((tab, kind)) or ("fieldbosses" if (tab, kind) == ("Thema", "KillNpc") and len(ordered(achievement)) == 5 else None)  # the Abyss bosses beside it have three steps
        if weekly and counter:
            counters[counter]["LD".index(race)], counters[counter][2] = achievement, ordered(achievement)[-1]["Count"]
        if not any(points(achievement, s["Step"]) for s in ordered(achievement)):
            continue
        entry = {"id": achievement, "race": race, "tab": tab, "weekly": weekly, "kind": kind, "symbol": symbol(tab, kind, values), "steps": [step_entry(s, group, achievement) for s in ordered(achievement)]}
        if kind == "KillNpc":
            entry["npcs"] = sorted({npc_by_name[v] for v in values if v in npc_by_name})
        elif kind.startswith("AbyssArtifactEvent"):
            entry["event"] = values[0] if values else "abyss_ar1_artifactwar"
        missions.append(entry)

    # the achievement that holds the week's points: season 1 has no number in its group's name
    number = "" if season == "1" else season + "_"
    week = [next(i for i, a in achievements.items() if a["GroupName"] == f"Group_Season_{number}{race}_Weekly" and a["ObjValues"] == ["SeasonMission"]) for race in "LD"]
    weekly_reward = []
    for s in ordered(week[0]):
        items = []
        for r in rewards[week[0]][s["Step"]]["ItemRewards"]:
            item = item_by_name[r["Item"]]
            times = int(item["UseEffectValues"][1]) if item.get("UseEffect", "").endswith("::AddContentsTicket") else 1  # one piece holds 40 Odyle energy
            items.append([item["ID"]["Value"], r["Count"] * times])
        weekly_reward.append({"points": s["Count"], "items": items})

    events = {}
    for r in rows(table_dir, "EventSchedule"):
        for e in r["EventList"]:
            if e["Key"].endswith("_artifactwar"):
                days = [i for i, k in enumerate(["bSunday", "bMonday", "bTuesday", "bWednesday", "bThursday", "bFriday", "bSaturday"]) if r.get(k)]
                events[e["Key"]] = {"days": days, "at": [round(t["Ticks"] / 36e9, 2) for t in r["ActiveTimeList"]]}

    tab_names = {}
    for tab in TABS:
        key = f"String_{groups[f'{prefix}L_{tab}']['Title']['Key']}_body"
        tab_names[tab] = {c: t[key] for c, t in l10n.items() if key in t}
        tab_names[tab]["zh"], tab_names[tab]["zh-TW"] = ZH_TABS[tab]

    assert all(all(c) for c in counters.values()) and all(s["points"] > 0 for s in weekly_reward), (counters, weekly_reward)
    head = {"format": 2, "season": int(season), "points": week, "rewards": weekly_reward, "counters": counters, "tabs": TABS, "tabNames": tab_names, "events": events}
    pack = lambda value: json.dumps(value, ensure_ascii=False, separators=(",", ":"))
    with open(out_path, "w", encoding="utf-8", newline="") as f:  # one mission a line
        f.write(pack(head)[:-1] + ',"missions":[\n' + ",\n".join(pack(m) for m in missions) + "\n]}\n")
    for race in "LD":
        for weekly in (True, False):
            mine = [m for m in missions if m["race"] == race and m["weekly"] == weekly]
            print(race, "weekly" if weekly else "once a season", len(mine), "missions,", sum(s["points"] for m in mine for s in m["steps"]), "points")
    print("week's points", week, "| counters", counters, "| rewards", weekly_reward)


if __name__ == "__main__":
    main()
