#!/usr/bin/env python3 -I
"""All six boards against the Wakayashi target, one picture per board: green ring = node missing, red ring = node wrong (set, but not in the target). Derived from render_new_build.py.
A new Daevanion build for one character, one picture per board (tab bar on top): the Wakayashi endgame list as target, every node numbered in the
order to set it (nearest to the start first, skill nodes before stat nodes). Boards that already equal the target are left out; a board that is only
partly off (here Azphel) is shown as a change: green = to add, red = to take away.
The own board is read from the LIVE file of the running client (%AppData%/Aion DPS Meter/characters/<server>_<name>.json), not from the online copy.
Usage: python3 -I render_new_build.py <class> <own player id> <live json file> <out folder>"""
import gzip, json, pathlib, sqlite3, sys
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from PIL import Image, ImageDraw, ImageFont
import render_board_compare as R
CELL = 40
R.CELL = CELL
GREEN, AMBER = "#4CD964", R.ACCENT
POINTS = {"Common": 1, "Rare": 2, "Legend": 3, "Unique": 4}
ATT = json.loads((R.ROOT / "Client/assets/aion2/stats/attributes.json").read_text("utf8"))
SK = json.loads((R.ROOT / "Client/assets/aion2/skills/skill_names_de.json").read_text("utf8"))


def label(k):
    v = R.NODES[k]
    if v[4] == "SkillLevel":
        return f"{SK.get(str(v[5]), v[5])} +{v[6]}"
    return f"{ATT.get('stat.' + v[5], {}).get('de', v[5])} +{v[6]}"


def cost(ids): return sum(POINTS.get(R.NODES[k][3], 1) for k in ids if R.NODES[k][4] != "Start")


def order(bid, target):
    ns = R.board_nodes(bid)
    pos = {(v[1], v[2]): k for k, v in ns.items()}
    start = next(k for k, v in ns.items() if v[4] == "Start")
    dist, queue = {start: 0}, [start]
    while queue:
        k = queue.pop(0); r, c = ns[k][1], ns[k][2]
        for dr, dc in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            n = pos.get((r + dr, c + dc))
            if n and n in target and n not in dist:
                dist[n] = dist[k] + 1; queue.append(n)
    unreachable = [k for k in target if k not in dist and k != start]
    seq = sorted((k for k in dist if k != start), key=lambda k: (dist[k], R.NODES[k][4] != "SkillLevel", -POINTS.get(R.NODES[k][3], 1), k))
    return seq, unreachable


def main(cls, own_id, live, outdir):
    pre = R.CLASS_PREFIX[cls]
    ids = [int(pre + k) for k in "123456"]
    c = sqlite3.connect(f"file:{R.ROOT}/Backend/data/dpsmeter.sqlite?mode=ro", uri=True)
    name = c.execute("select name from players where id=?", (own_id,)).fetchone()[0]
    if live == "db":  # last good login state, from the database copy
        raw, u = c.execute("select daevanion_json, updated_at from player_profiles where player_id=?", (own_id,)).fetchone()
        mine = {b["board"]: set(map(str, b["nodes"])) for b in json.loads(gzip.decompress(raw))}
        upd = u[:16] + " UTC (letzter Login, Datenbank)"
    else:
        L = json.loads(pathlib.Path(live).read_text("utf8"))
        mine = {b["Board"]: set(map(str, b["Nodes"])) for b in L["Daevanion"]}
        upd = L["SavedAt"][:16].replace("T", " ") + " (Ortszeit, Live-Datei)"
    wk = R.GUIDES["wakayashi"][pre]
    # the largest variant Wakayashi lists for each board (stage or Ariel variant), never a smaller one
    target = {}
    for b in ids:
        options = [set(st[str(b)]) for st in list(wk["stages"].values()) + list(wk["arielStages"].values()) + [wk["boards"]] if str(b) in st]
        target[b] = max(options, key=len)
    shown = []
    for b in ids:
        have = {k for k in mine.get(b, set()) if R.NODES[k][4] != "Start"}
        shown.append(b)
    out = pathlib.Path(outdir); out.mkdir(parents=True, exist_ok=True)
    tf = R.font(15, True)
    for b in shown:
        have = {k for k in mine.get(b, set()) if R.NODES[k][4] != "Start"}
        tgt = target[b]
        diff_only = True  # every board: green = missing, red = wrong
        seq, bad = order(b, tgt)
        num = {k: i + 1 for i, k in enumerate(seq)}
        img = Image.new("RGBA", (1920, 880), R.WINDOW); d = ImageDraw.Draw(img)
        d.rectangle([0, 0, 1920, 38], fill=R.TITLE); d.line([0, 38, 1920, 38], fill=R.BORDER)
        d.text((16, 9), "AionDPS", font=R.font(16, True), fill=R.ACCENT)
        d.text((100, 10), f"Daevanion-Brett  ·  grün = fehlt, rot = falsch  ·  {name}  ·  {cls.capitalize()}", font=R.font(15), fill=R.TEXT)
        d.line([1840, 19, 1854, 19], fill=R.MUTED, width=2); d.rectangle([1868, 12, 1880, 25], outline=R.MUTED, width=2)
        d.line([1896, 12, 1908, 25], fill=R.MUTED, width=2); d.line([1896, 25, 1908, 12], fill=R.MUTED, width=2)
        d.rectangle([0, 39, 1920, 82], fill=R.TITLE); d.line([0, 82, 1920, 82], fill=R.BORDER)
        x = 24
        for sb in shown:
            tl = R.BOARDS[str(sb)][0] + ""
            w = int(d.textlength(tl, font=tf)) + 36
            if sb == b:
                d.rectangle([x, 46, x + w, 82], fill=R.WINDOW, outline=R.BORDER); d.line([x + 1, 82, x + w - 1, 82], fill=R.WINDOW)
                d.line([x, 46, x + w, 46], fill=R.ACCENT, width=3); d.text((x + 18, 56), tl, font=tf, fill=R.TEXT)
            else:
                d.text((x + 18, 56), tl, font=tf, fill=R.MUTED)
            x += w + 6
        ns = R.board_nodes(b)
        r0 = min(v[1] for v in ns.values()); c0 = min(v[2] for v in ns.values())
        d.text((40, 98), R.BOARDS[str(b)][0], font=R.font(28, True), fill=R.TEXT)
        sub = (f"Grün = fehlt ({len(tgt - have)})   ·   Rot = falsch ({len(have - tgt)})   ·   passt: {len(have & tgt)}" if diff_only
               else f"{len(tgt)} Knoten · {cost(tgt)} Kristalle · Zahl auf dem Knoten = Reihenfolge zum Setzen (nah am Start zuerst, Skill-Knoten vor Werten)")
        d.text((40, 138), sub, font=R.font(15), fill=R.MUTED)
        bx, by = 40, 178
        mark = have if diff_only else tgt
        for k, v in ns.items():
            on = k in tgt or v[4] == "Start"
            if diff_only: on = k in have or v[4] == "Start"
            art = f"start-{cls}" if v[4] == "Start" else {"Rare": "rare", "Legend": "legend", "Unique": "unique"}.get(v[3], "common") + ("" if (on or (not diff_only and k in tgt)) else "-off")
            px, py = bx + (v[2] - c0) * CELL, by + (v[1] - r0) * CELL
            t = Image.open(R.ART / f"{art}.png").convert("RGBA").resize((CELL, CELL), Image.LANCZOS)
            img.alpha_composite(t, (px, py))
            if diff_only and k in tgt - have: d.ellipse([px, py, px + CELL - 1, py + CELL - 1], outline=GREEN, width=4)
            if diff_only and k in have - tgt: d.ellipse([px, py, px + CELL - 1, py + CELL - 1], outline=R.DANGER, width=4)
            if not diff_only and k in num:
                s = str(num[k]); tw = d.textlength(s, font=R.font(12, True))
                d.rectangle([px + CELL - tw - 8, py + CELL - 17, px + CELL - 2, py + CELL - 2], fill="#000000AA")
                d.text((px + CELL - tw - 5, py + CELL - 16), s, font=R.font(12, True), fill=R.TEXT)
        # right panel
        rx = 40 + (max(v[2] for v in ns.values()) - c0 + 1) * CELL + 50
        d.text((rx, 178), "Skill-Knoten: grün + fehlt, rot – falsch" if diff_only else "Skill-Knoten in der Reihenfolge", font=R.font(18, True), fill=R.ACCENT)
        skills = [k for k in (seq if not diff_only else sorted(tgt, key=lambda k: R.NODES[k][3])) if R.NODES[k][4] == "SkillLevel"]
        if diff_only:
            skills = [k for k in tgt | have if R.NODES[k][4] == "SkillLevel" and ((k in tgt) != (k in have))]
        y = 210
        for k in skills[:26]:
            if diff_only:
                add = k in tgt
                d.text((rx, y), ("+ fehlt: " if add else "– falsch: ") + label(k), font=R.font(15), fill=GREEN if add else R.DANGER)
            else:
                d.text((rx, y), f"{num[k]:>3}.  {label(k)}", font=R.font(15), fill=R.TEXT)
            y += 22
        if not skills:
            d.text((rx, y), "keine", font=R.font(15), fill=R.MUTED)
        if not diff_only:
            y = max(y + 14, 640)
            d.text((rx, y), "Warnung" if bad else "Geprüft", font=R.font(14, True), fill=R.DANGER if bad else GREEN)
            d.text((rx + 90, y), "nicht erreichbar: %d" % len(bad) if bad else "jeder Knoten hängt am Startknoten (Reihenfolge ist lückenlos)", font=R.font(14), fill=R.MUTED)
        d.rectangle([0, 836, 1920, 880], fill=R.PANEL); d.line([0, 836, 1920, 836], fill=R.BORDER)
        d.text((40, 850), f"Ziel: Wakayashi-Endgame (Global){' mit 6 Dungeons' if b == ids[4] else ''}. Stand beim letzten Login: {upd}. Orientierung, kein bewiesenes Optimum.", font=R.font(13), fill=R.MUTED)
        img.convert("RGB").save(out / f"{b}_{R.BOARDS[str(b)][0].lower()}.png")
        print(b, R.BOARDS[str(b)][0], "diff" if diff_only else "neu", len(tgt), cost(tgt), "unreachable", len(bad))


if __name__ == "__main__":
    main(sys.argv[1], int(sys.argv[2]), sys.argv[3], sys.argv[4])
