"""Builds Client/assets/aion2/tickets/tickets.json: the counted entry tickets / reward counts / energy of the account-status frames
(opcodes 0x0b61 list at login, 0x0c61 changes), and scrolls.json next to it.

Usage:  python3 build_tickets.py <l10n dir (extract_l10n.py output)> <decoded ContentsTicket.json (decode_all_tables.py)> <out.json>

Run it after EVERY patch: a season changes caps and refills (16 December 2026: Shugo Festival 3 -> 2 keys a day, the Ascension Trial counts per server).
Names, caps (plain and with the subscription), owner (character or server) and refills all come from the row of the game's own table; times are the game's
clock (Korean time). The caps were checked against the login lists of our own recordings (28/32 keys, 35/28 boss kills, 14 and 7 reward counts,
540 of 560 Odyle energy ...). Time-type tickets (access hours) have no count. The game's three test tickets (ChargeTest) are left out.
"""
import json
import re
import sys

l10n_dir, tickets_path, out = sys.argv[1:4]
LANGS = {"en": "en-US", "de": "de-DE", "fr": "fr-FR", "es": "es-ES", "ru": "ru-RU", "pt": "pt-BR", "ja": "ja-JP", "ko": "ko-KR"}
tables = {code: json.load(open(f"{l10n_dir}/l10n_{loc}.json", encoding="utf-8")) for code, loc in LANGS.items()}


def texts(key):
    return {code: re.sub(r"\s*\n\s*", " ", tables[code][key]) for code in LANGS if tables[code].get(key)}


# the short names of the content (the menu texts of the client): what the checklist's overview calls an instance or mini event
SHORT_KEYS = {
    1: "InputKeyMapping_UI_ShugoFesta_desc",
    7: "InputKeyMapping_UI_ShugoFesta_desc",
    8: "Post_10120101_sender_name",
    4: "String_UI_MENU_BUTTON_BOSSCHALLENGE_body",
    80000001: "String_UI_AWAKEN_TITLE_body",
    70000001: "String_STR_MATCHING_TYPE_SUPPRESSION_TITLE_body",
    101: "String_UI_DAILYDUNGEON_TITLE_body",  # the weekly entry count of the Unknown Fissure is the counter of the "Growth Dungeon" ("Daily Dungeon" before Season 2)
}


def clock(ticks):
    minutes = ticks["Ticks"] // 600_000_000
    return f"{minutes // 60:02d}:{minutes % 60:02d}"


result = []
for row in sorted(json.load(open(tickets_path, encoding="utf-8"))["Properties"]["Data"], key=lambda r: r["ID"]["Value"]):
    if "ChargeTest" in row["Name"]:
        continue
    tid = row["ID"]["Value"]
    entry = {
        "id": tid,
        "internal": row["Name"],
        "names": texts(f"String_{row['Desc']['Key']}_body"),
        "max": row["RechargeMaxCount"],
        "subscribeMax": row["SubscribeRechargeMaxCount"],
        "perServer": row["Unknown34_Name"] == "EContentsTicketOwnerType::Server",
        "time": row["TicketType"] == "ETicketType::Time",
    }
    if tid in SHORT_KEYS:
        entry["short"] = texts(SHORT_KEYS[tid])
    if row["DailyRechargeCount"]:
        entry["daily"] = {"at": clock(row["DailyRechargeTime"]), "count": row["DailyRechargeCount"]}
    if row["WeeklyRechargeCount"]:
        entry["weekly"] = {"at": clock(row["WeeklyRechargeTime"]), "count": row["WeeklyRechargeCount"], "day": row["WeeklyRechargeDay"].split("::")[1]}
    if not entry["names"].get("en"):
        sys.exit(f"ticket {tid} {row['Name']} has no English name")
    result.append(entry)

json.dump({"_comment": "built by Tools/aion2-dat/build_tickets.py; names = the game's own texts", "tickets": result}, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(len(result), "tickets ->", out)

# the two mandatory scrolls the NPC sells every week (the checklist counts the purchases by hand): the item names of the client in every language
SCROLLS = {
    "verteron": "String_STR_ITEM_QUESTSCROLL_DUTY_L1_VERTERON_01_body",
    "outer_elyos": "String_STR_ITEM_G_QUESTSCROLL_DUTY_L1_ABYSS_RARE_01_body",  # the Outer Abyss scroll merchant (16 Dec 2026): 12 a week, each side sells one scroll
    "outer_asmodian": "String_STR_ITEM_G_QUESTSCROLL_DUTY_D1_ABYSS_RARE_01_body",
    "middle_west": "String_STR_ITEM_QUESTSCROLL_DUTY_L1_ABYSS_B_RARE_01_03A_B_body",  # the Middle Abyss scroll merchants (30 Dec 2026): the scroll of the own base, 5 a week ...
    "middle_east": "String_STR_ITEM_QUESTSCROLL_DUTY_L1_ABYSS_B_RARE_02_03A_B_body",
    "middle_scar": "String_STR_ITEM_QUESTSCROLL_DUTY_L1_ABYSS_C_RARE_03_01A_B_body",  # ... and the Battlescar Abyss scroll, 2 a week
    "abyss": "String_STR_ITEM_QUESTSCROLL_DUTY_L1_ABYSS_COMMON_01_body",  # the four kinds (common to unique) are named "<name>", ": Veteran", ": Elite", ": Special Mission"
}
# the trailing "(Bound)" (in each language its own word) is left out: the checklist shows the scroll's name
scrolls = {kind: {code: re.sub(r"\s*\n\s*", " ", re.sub(r"\s*[(（][^()（）]*[)）]\s*$", "", tables[code][key])) for code in LANGS if key in tables[code]} for kind, key in SCROLLS.items()}
scroll_path = out.replace("tickets.json", "scrolls.json")
json.dump(scrolls, open(scroll_path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("scrolls ->", scroll_path)
