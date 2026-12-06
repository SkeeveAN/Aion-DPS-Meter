#!/usr/bin/env python3 -I
"""Top N characters of a class (by Combat Power of the official character search, ties by item level) and how many of them have each
Daevanion node: one picture. Same look as render_board_compare.py.
Usage: python3 -I render_top_boards.py <class name lower-case> <level> <n> <out.png>"""
import gzip, json, pathlib, sqlite3, sys
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from PIL import Image, ImageDraw, ImageFont
import render_board_compare as R

ROOT, NODES, BOARDS = R.ROOT, R.NODES, R.BOARDS


def main(cls, level, n, out):
    pre = R.CLASS_PREFIX[cls]
    c = sqlite3.connect(f"file:{ROOT}/Backend/data/dpsmeter.sqlite?mode=ro", uri=True)
    rows = c.execute("""select p.name, s.display_name, nc.combat_power, nc.item_level, pp.daevanion_json, pp.updated_at
        from player_nc_character nc join players p on p.id=nc.player_id left join servers s on s.id=p.server_id
        join player_profiles pp on pp.player_id=p.id
        where nc.nc_class_id=? and nc.nc_level=? and p.deleted_at is null and nc.combat_power is not null and length(pp.daevanion_json) > 20
        order by nc.combat_power desc, nc.item_level desc limit ?""", (int(pre), level, n)).fetchall()
    chars = []
    for name, server, cp, il, raw, upd in rows:
        boards = {b["board"]: set(map(str, b["nodes"])) for b in json.loads(gzip.decompress(raw))}
        chars.append((name, server or "", cp, il, boards, upd))
    ids = [int(pre + k) for k in "123456"]

    img = Image.new("RGBA", (1920, 1080), R.WINDOW); d = ImageDraw.Draw(img)
    d.rectangle([0, 0, 1920, 38], fill=R.TITLE); d.line([0, 38, 1920, 38], fill=R.BORDER)
    d.text((16, 9), "AionDPS", font=R.font(16, True), fill=R.ACCENT)
    d.text((100, 10), f"Daevanion-Bretter der Top {n}  ·  {cls.capitalize()}  ·  Stufe {level}", font=R.font(15), fill=R.TEXT)
    d.line([1840, 19, 1854, 19], fill=R.MUTED, width=2); d.rectangle([1868, 12, 1880, 25], outline=R.MUTED, width=2)
    d.line([1896, 12, 1908, 25], fill=R.MUTED, width=2); d.line([1896, 25, 1908, 12], fill=R.MUTED, width=2)
    d.text((40, 52), f"Die {n} stärksten {cls.capitalize()} der Stufe {level}", font=R.font(26, True), fill=R.TEXT)
    d.text((40, 88), "Rangfolge nach Kampfkraft der offiziellen Charaktersuche (bei Gleichstand nach Gegenstandsstufe). Zahlen: gesetzte Knoten je Brett, ohne Startknoten.", font=R.font(15), fill=R.MUTED)

    # table
    cols = [("#", 40, 28), ("Name", 72, 190), ("Server", 270, 200), ("Kampfkraft", 480, 110), ("Gegenstandsstufe", 600, 150)]
    for k, bid in enumerate(ids):
        cols.append((BOARDS[str(bid)][0], 770 + k * 105, 90))
    cols.append(("Profilstand (UTC)", 1420, 160))
    y = 120
    d.rectangle([32, y - 4, 1888, y + 20], fill=R.PANEL)
    for t, x, w in cols:
        d.text((x, y), t, font=R.font(13, True), fill=R.MUTED)
    for i, (name, server, cp, il, boards, upd) in enumerate(chars):
        yy = y + 28 + i * 21
        vals = [str(i + 1), name, server, f"{cp:,}".replace(",", "."), str(il)]
        for bid in ids:
            b = boards.get(bid, set())
            vals.append(str(max(len(b) - 1, 0)))
        vals.append(upd[:16])
        for (t, x, w), v in zip(cols, vals):
            f = R.font(14, t == "Name")
            if t == "Name" and any(ord(ch) > 0x2E80 for ch in v):
                f = ImageFont.truetype("/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc", 14)  # CJK names
            d.text((x, yy), v, font=f, fill=R.TEXT if t in ("Name", "#") else (R.ACCENT if t == "Kampfkraft" else R.TEXT))
        d.line([32, yy + 19, 1888, yy + 19], fill="#16222d")

    # heat boards
    by = y + 28 + n * 21 + 18
    d.text((40, by), f"Wie viele der {n} den Knoten gesetzt haben", font=R.font(19, True), fill=R.ACCENT)
    by += 34
    widths = []
    for bid in ids:
        ns = R.board_nodes(bid); widths.append((max(v[2] for v in ns.values()) - min(v[2] for v in ns.values()) + 1) * R.CELL)
    x = (1920 - (sum(widths) + R.GAP * 5)) // 2
    for bid, w in zip(ids, widths):
        ns = R.board_nodes(bid)
        r0 = min(v[1] for v in ns.values()); c0 = min(v[2] for v in ns.values())
        avg = sum(max(len(ch[4].get(bid, set())) - 1, 0) for ch in chars) / max(len(chars), 1)
        d.text((x, by), BOARDS[str(bid)][0], font=R.font(16, True), fill=R.TEXT)
        d.text((x, by + 20), f"im Schnitt {avg:.0f} von {len(ns) - 1}", font=R.font(13), fill=R.MUTED)
        for k, v in ns.items():
            cnt = sum(1 for ch in chars if k in ch[4].get(bid, set()))
            px, py = x + (v[2] - c0) * R.CELL, by + 42 + (v[1] - r0) * R.CELL
            if v[4] == "Start":
                img.alpha_composite(R.tile(f"start-{cls}"), (px, py)); continue
            grade = {"Rare": "rare", "Legend": "legend", "Unique": "unique"}.get(v[3], "common")
            if cnt == 0:
                img.alpha_composite(R.tile(grade + "-off"), (px, py))
            else:
                t = R.tile(grade).copy(); a = t.getchannel("A").point(lambda p, s=cnt / len(chars): int(p * (0.3 + 0.7 * s))); t.putalpha(a)
                img.alpha_composite(R.tile(grade + "-off"), (px, py)); img.alpha_composite(t, (px, py))
            if cnt == len(chars):
                d.ellipse([px - 1, py - 1, px + R.CELL, py + R.CELL], outline=R.ACCENT, width=2)
        x += w + R.GAP

    ly = 1028
    d.rectangle([0, ly - 12, 1920, 1080], fill=R.PANEL); d.line([0, ly - 12, 1920, ly - 12], fill=R.BORDER)
    d.ellipse([40, ly + 4, 62, ly + 26], outline=R.ACCENT, width=2)
    d.text((72, ly + 6), f"goldener Ring: alle {n} haben den Knoten gesetzt", font=R.font(14), fill=R.TEXT)
    d.text((470, ly + 6), "helle Kachel: je mehr der Top-Charaktere ihn haben, desto heller  ·  dunkle Kachel: keiner von ihnen", font=R.font(14), fill=R.TEXT)
    d.text((40, ly + 30), "Stichprobe klein; Profile unterschiedlich alt. Eine Orientierung, kein bewiesenes Optimum.", font=R.font(12), fill=R.MUTED)
    img.convert("RGB").save(out)


if __name__ == "__main__":
    main(sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4])
