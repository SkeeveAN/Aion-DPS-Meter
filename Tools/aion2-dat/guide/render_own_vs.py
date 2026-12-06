#!/usr/bin/env python3 -I
"""Our character's Daevanion boards against a reference, in tabs: Wakayashi (endgame list), cfnboost (nodes that >= half of the 25 strongest Global
characters have open) and the Top N of the class (nodes that >= half of them have set). Red ring = too much (set by us, not in the reference),
green ring = missing (in the reference, not set by us). One png per tab.
Usage: python3 -I render_own_vs.py <class> <level> <n top> <own player id> <out folder>"""
import gzip, json, pathlib, sqlite3, sys
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from PIL import Image, ImageDraw
import render_board_compare as R
R.CELL, R.GAP = 23, 16
GREEN = "#4CD964"


def boardmap(raw):
    return {b["board"]: set(map(str, b["nodes"])) for b in json.loads(gzip.decompress(raw))}


def main(cls, level, n, own_id, outdir):
    pre = R.CLASS_PREFIX[cls]
    ids = [int(pre + k) for k in "123456"]
    c = sqlite3.connect(f"file:{R.ROOT}/Backend/data/dpsmeter.sqlite?mode=ro", uri=True)
    name, cp, il, raw, upd = c.execute("""select p.name, nc.combat_power, nc.item_level, pp.daevanion_json, pp.updated_at from players p
        join player_nc_character nc on nc.player_id=p.id join player_profiles pp on pp.player_id=p.id where p.id=?""", (own_id,)).fetchone()
    mine = boardmap(raw)
    top = [boardmap(r[0]) for r in c.execute("""select pp.daevanion_json from player_nc_character nc join players p on p.id=nc.player_id
        join player_profiles pp on pp.player_id=p.id where nc.nc_class_id=? and nc.nc_level=? and p.deleted_at is null and nc.combat_power is not null
        and length(pp.daevanion_json) > 20 order by nc.combat_power desc, nc.item_level desc limit ?""", (int(pre), level, n))]
    wk = R.GUIDES["wakayashi"][pre]
    cf = R.GUIDES["cfnboost"][cls]["boards"]

    def wk_set(b):
        k = b % 10
        t = wk["stages"]["endgame"].get(str(b)) if k <= 4 else (wk["arielStages"]["sixDungeons"].get(str(b)) if k == 5 else wk["boards"].get(str(b)))
        return set(t or [])

    def top_set(b):
        cnt = {}
        for t in top:
            for k in t.get(b, set()):
                cnt[k] = cnt.get(k, 0) + 1
        return {k for k, v in cnt.items() if v * 2 >= len(top) and R.NODES[k][4] != "Start"}

    refs = [("vs Wakayashi", "Wakayashi", "kuratierte Empfehlung für das Endgame (Global Season 1), Ariel mit 6 Dungeons", wk_set),
            ("vs cfnboost", "cfnboost", "Knoten, die mindestens die Hälfte der 25 stärksten Global-Charaktere der Klasse offen hat (Stand 8.11.2026)",
             lambda b: {k for k, v in cf[str(b)]["share"].items() if v >= 0.5}),
            (f"vs Top {n}", f"die Top {n}", f"Knoten, die mindestens die Hälfte der {n} stärksten {cls.capitalize()} der Stufe {level} gesetzt hat (Kampfkraft der offiziellen Suche)", top_set)]
    out = pathlib.Path(outdir); out.mkdir(parents=True, exist_ok=True)
    tf = R.font(15, True)
    for ti, (label, short, sub, refset) in enumerate(refs):
        img = Image.new("RGBA", (1920, 680), R.WINDOW); d = ImageDraw.Draw(img)
        d.rectangle([0, 0, 1920, 38], fill=R.TITLE); d.line([0, 38, 1920, 38], fill=R.BORDER)
        d.text((16, 9), "AionDPS", font=R.font(16, True), fill=R.ACCENT)
        d.text((100, 10), f"Daevanion-Bretter  ·  {name} gegen {short}", font=R.font(15), fill=R.TEXT)
        d.line([1840, 19, 1854, 19], fill=R.MUTED, width=2); d.rectangle([1868, 12, 1880, 25], outline=R.MUTED, width=2)
        d.line([1896, 12, 1908, 25], fill=R.MUTED, width=2); d.line([1896, 25, 1908, 12], fill=R.MUTED, width=2)
        d.rectangle([0, 39, 1920, 82], fill=R.TITLE); d.line([0, 82, 1920, 82], fill=R.BORDER)
        x = 24
        for i, (tl, *_r) in enumerate(refs):
            w = int(d.textlength(tl, font=tf)) + 36
            if i == ti:
                d.rectangle([x, 46, x + w, 82], fill=R.WINDOW, outline=R.BORDER); d.line([x + 1, 82, x + w - 1, 82], fill=R.WINDOW)
                d.line([x, 46, x + w, 46], fill=R.ACCENT, width=3); d.text((x + 18, 56), tl, font=tf, fill=R.TEXT)
            else:
                d.text((x + 18, 56), tl, font=tf, fill=R.MUTED)
            x += w + 6
        d.text((40, 98), f"{name}  ·  {cls.capitalize()}", font=R.font(26, True), fill=R.TEXT)
        d.text((40, 136), f"Kampfkraft {cp:,}".replace(",", ".") + f"  ·  Gegenstandsstufe {il}  ·  Profilstand {upd[:16]} UTC  ·  Referenz: {sub}", font=R.font(15), fill=R.MUTED)
        widths = [(max(v[2] for v in R.board_nodes(b).values()) - min(v[2] for v in R.board_nodes(b).values()) + 1) * R.CELL for b in ids]
        x = (1920 - (sum(widths) + R.GAP * 5)) // 2
        y = 176
        tz = tf_ = 0
        for bid, w in zip(ids, widths):
            m = {k for k in mine.get(bid, set()) if R.NODES[k][4] != "Start"}
            ref = refset(bid)
            too_much, missing = m - ref, ref - m
            tz += len(too_much); tf_ += len(missing)
            d.text((x, y), R.BOARDS[str(bid)][0], font=R.font(16, True), fill=R.TEXT)
            d.text((x, y + 20), f"gesetzt {len(m)} von {len(R.board_nodes(bid)) - 1}", font=R.font(13), fill=R.MUTED)
            d.text((x, y + 36), f"zu viel {len(too_much)}", font=R.font(13, True), fill=R.DANGER if too_much else R.MUTED)
            d.text((x + 80, y + 36), f"fehlt {len(missing)}", font=R.font(13, True), fill=GREEN if missing else R.MUTED)
            by = y + 60
            R.draw_board(img, d, x, by, bid, mine.get(bid, set()), set(), set(), cls)
            ns = R.board_nodes(bid)
            r0 = min(v[1] for v in ns.values()); c0 = min(v[2] for v in ns.values())
            for k, v in ns.items():
                colour = DANGER if k in too_much else (GREEN if k in missing else None)
                if colour:
                    px, py = x + (v[2] - c0) * R.CELL, by + (v[1] - r0) * R.CELL
                    d.ellipse([px - 1, py - 1, px + R.CELL, py + R.CELL], outline=colour, width=3)
            x += w + R.GAP
        d.rectangle([0, 636, 1920, 680], fill=R.PANEL); d.line([0, 636, 1920, 636], fill=R.BORDER)
        d.ellipse([40, 646, 60, 666], outline=DANGER, width=3)
        d.text((70, 648), "roter Ring: zu viel (bei dir gesetzt, in der Referenz nicht)", font=R.font(14), fill=R.TEXT)
        d.ellipse([520, 646, 540, 666], outline=GREEN, width=3)
        d.text((550, 648), "grüner Ring: fehlt (in der Referenz, bei dir nicht gesetzt)", font=R.font(14), fill=R.TEXT)
        d.text((1010, 648), f"Summe: zu viel {tz}  ·  fehlt {tf_}", font=R.font(14, True), fill=R.TEXT)
        d.text((1300, 649), "Orientierung, kein bewiesenes Optimum.", font=R.font(13), fill=R.MUTED)
        img.convert("RGB").save(out / f"vs{ti + 1}_{label.replace(' ', '_').lower()}.png")
    print(len(refs), "pictures")


DANGER = R.DANGER
if __name__ == "__main__":
    main(sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4]), sys.argv[5])
