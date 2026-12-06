#!/usr/bin/env python3 -I
"""Reads the Daevanion board guides of other sites for all classes and writes them as node ids of our own table
(Client/assets/aion2/daevanion/nodes.json), so a player's board can be held against them.

  wakayashi.gg/aion2   curated node lists per class and stage (early, mid, endgame) - in the page source (Next.js payload)
  cfnboost.com         per node the share of the 25 strongest GLOBAL characters of the class who have it open (same node ids as ours);
                       "open" = how many nodes of the board those players have open on average (Global crystal budget)
  (aion2-meta.com is NOT used: its numbers are from Korean top players, and KR/TW have more Daevanion crystals than Global)

Output: Tools/aion2-dat/guide/board_guides_<date>.json . Usage: python3 -I fetch_board_guides.py
"""
import datetime, html, json, pathlib, re, urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[3]
NODES = json.loads((ROOT / "Client/assets/aion2/daevanion/nodes.json").read_text("utf8"))
BOARDS = NODES["boards"]
CLASS_PREFIX = {name.lower(): bid[0] for bid, (nm, name) in BOARDS.items() if bid.endswith("1")}
UA = {"User-Agent": "Mozilla/5.0"}


def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60).read().decode("utf8", "replace")


def cfnboost(slug):
    d = json.loads(get(f"https://cfnboost.com/assets/tools/data/daevanion/{slug}.json"))
    return {"date": d["date"], "players": d["players"],
            "boards": {str(b["id"]): {"open": b["open"], "total": b["total"], "share": {str(n["id"]): n["share"] for n in b["nodes"] if n["type"] != "Start"}}
                       for b in d["boards"]}}


def wakayashi():
    s = get("https://wakayashi.gg/aion2")
    chunks = re.findall(r'self\.__next_f\.push\(\[1,"(.*?)"\]\)</script>', s, re.S)
    t = "".join(json.loads('"' + c + '"') for c in chunks)
    res, pos = [], 0
    while True:
        i = t.find('"daevanion":{"stages"', pos)
        if i < 0:
            break
        j, depth = i + len('"daevanion":'), 0
        for k in range(j, len(t)):
            depth += (t[k] == "{") - (t[k] == "}")
            if depth == 0:
                break
        res.append(json.loads(t[j:k + 1]))
        pos = k
    return res


if __name__ == "__main__":
    out = {"fetched": datetime.date.today().isoformat(), "wakayashi": {}, "cfnboost": {}}
    for slug in ["gladiator", "templar", "ranger", "assassin", "spiritmaster", "sorcerer", "cleric", "chanter"]:
        try:
            out["cfnboost"][slug] = cfnboost(slug)
        except Exception as e:  # keep going, report which class failed
            out["cfnboost"][slug] = {"error": repr(e)}
    for g in wakayashi():
        first = next(iter(g["stages"]["early"]))
        out["wakayashi"][first[0]] = g
    p = pathlib.Path(__file__).parent / f"board_guides_{out['fetched']}.json"
    p.write_text(json.dumps(out, separators=(",", ":")), "utf8")
    print("cfnboost:", {k: (v.get("players", v) if "error" in v or True else 0) for k, v in out["cfnboost"].items()})
    print("wakayashi classes (board prefix):", sorted(out["wakayashi"]))
