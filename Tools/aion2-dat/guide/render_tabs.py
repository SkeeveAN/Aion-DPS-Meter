#!/usr/bin/env python3 -I
"""Tab pictures: a tab bar (Eigene, Wakayashi, cfnboost, Beispiel 1..N) above the six Daevanion boards of the chosen tab.
Eigene = a character of ours (player id); Wakayashi = the guide's endgame list; cfnboost = nodes that at least half of the 25 strongest Global
characters have open; Beispiel k = the k-th strongest character of the class/level (Combat Power of the official search, ties by item level).
One png per tab, the active tab highlighted. Usage: python3 -I render_tabs.py <class> <level> <n examples> <own player id> <out folder>"""
import gzip, json, pathlib, sqlite3, sys
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from PIL import Image, ImageDraw, ImageFont
import render_board_compare as R
R.CELL, R.GAP = 23, 16


def cjk(text, size, bold=False):
    return ImageFont.truetype("/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc", size) if any(ord(ch) > 0x2E80 for ch in text) else R.font(size, bold)


def boardmap(raw):
    return {b["board"]: set(map(str, b["nodes"])) for b in json.loads(gzip.decompress(raw))}


def main(cls, level, n, own_id, outdir):
    pre = R.CLASS_PREFIX[cls]
    ids = [int(pre + k) for k in "123456"]
    c = sqlite3.connect(f"file:{R.ROOT}/Backend/data/dpsmeter.sqlite?mode=ro", uri=True)
    q = """select p.name, s.display_name, nc.combat_power, nc.item_level, pp.daevanion_json, pp.updated_at
        from player_nc_character nc join players p on p.id=nc.player_id left join servers s on s.id=p.server_id
        join player_profiles pp on pp.player_id=p.id
        where %s and p.deleted_at is null and nc.combat_power is not null and length(pp.daevanion_json) > 20 %s"""
    own = c.execute(q % ("p.id=?", ""), (own_id,)).fetchone()
    ex = c.execute(q % ("nc.nc_class_id=? and nc.nc_level=?", "order by nc.combat_power desc, nc.item_level desc limit ?"), (int(pre), level, n)).fetchall()
    wk = R.GUIDES["wakayashi"][pre]
    cf = R.GUIDES["cfnboost"][cls]["boards"]

    def wk_set(b):
        k = b % 10
        t = wk["stages"]["endgame"].get(str(b)) if k <= 4 else (wk["arielStages"]["sixDungeons"].get(str(b)) if k == 5 else wk["boards"].get(str(b)))
        return set(t or [])

    tabs = [("Eigene", own[0], f"{cls.capitalize()}  ·  {own[1]}  ·  Kampfkraft {own[2]:,}".replace(",", ".") + f"  ·  Gegenstandsstufe {own[3]}  ·  Profilstand {own[5][:16]} UTC", boardmap(own[4])),
            ("Wakayashi", "wakayashi.gg", "kuratierte Empfehlung für das Endgame (Global Season 1), Ariel mit 6 Dungeons", {b: wk_set(b) for b in ids}),
            ("cfnboost", "cfnboost.com", "Knoten, die mindestens die Hälfte der 25 stärksten Global-Charaktere der Klasse offen haben (Stand 8.11.2026)",
             {b: {k for k, v in cf[str(b)]["share"].items() if v >= 0.5} for b in ids})]
    for i, (name, server, cp, il, raw, upd) in enumerate(ex, 1):
        tabs.append((f"Beispiel {i}", name, f"{cls.capitalize()}  ·  {server or '?'}  ·  Kampfkraft {cp:,}".replace(",", ".") + f"  ·  Gegenstandsstufe {il}  ·  Profilstand {upd[:16]} UTC", boardmap(raw)))

    out = pathlib.Path(outdir); out.mkdir(parents=True, exist_ok=True)
    tf = R.font(15, True)
    for ti, (label, title, sub, mine) in enumerate(tabs):
        img = Image.new("RGBA", (1920, 640), R.WINDOW); d = ImageDraw.Draw(img)
        d.rectangle([0, 0, 1920, 38], fill=R.TITLE); d.line([0, 38, 1920, 38], fill=R.BORDER)
        d.text((16, 9), "AionDPS", font=R.font(16, True), fill=R.ACCENT)
        d.text((100, 10), f"Daevanion-Bretter  ·  {cls.capitalize()} Stufe {level}", font=R.font(15), fill=R.TEXT)
        d.line([1840, 19, 1854, 19], fill=R.MUTED, width=2); d.rectangle([1868, 12, 1880, 25], outline=R.MUTED, width=2)
        d.line([1896, 12, 1908, 25], fill=R.MUTED, width=2); d.line([1896, 25, 1908, 12], fill=R.MUTED, width=2)
        # tab bar
        d.rectangle([0, 39, 1920, 82], fill=R.TITLE); d.line([0, 82, 1920, 82], fill=R.BORDER)
        x = 24
        for i, (tl, *_r) in enumerate(tabs):
            w = int(d.textlength(tl, font=tf)) + 36
            if i == ti:
                d.rectangle([x, 46, x + w, 82], fill=R.WINDOW, outline=R.BORDER); d.line([x + 1, 82, x + w - 1, 82], fill=R.WINDOW)
                d.line([x, 46, x + w, 46], fill=R.ACCENT, width=3); d.text((x + 18, 56), tl, font=tf, fill=R.TEXT)
            else:
                d.text((x + 18, 56), tl, font=tf, fill=R.MUTED)
            x += w + 6
        d.text((40, 98), title, font=cjk(title, 26, True), fill=R.TEXT)
        d.text((40, 136), sub, font=R.font(15), fill=R.MUTED)
        widths = [(max(v[2] for v in R.board_nodes(b).values()) - min(v[2] for v in R.board_nodes(b).values()) + 1) * R.CELL for b in ids]
        x = (1920 - (sum(widths) + R.GAP * 5)) // 2
        y = 176
        for bid, w in zip(ids, widths):
            m = mine.get(bid, set())
            have = len([k for k in m if R.NODES.get(k, [0, 0, 0, 0, ""])[4] != "Start"])
            d.text((x, y), R.BOARDS[str(bid)][0], font=R.font(16, True), fill=R.TEXT)
            d.text((x, y + 20), f"{have} von {len(R.board_nodes(bid)) - 1} Knoten", font=R.font(13), fill=R.MUTED)
            R.draw_board(img, d, x, y + 44, bid, m, set(), set(), cls)
            x += w + R.GAP
        d.rectangle([0, 596, 1920, 640], fill=R.PANEL); d.line([0, 596, 1920, 596], fill=R.BORDER)
        d.text((40, 610), "Helle Kachel = gesetzt bzw. empfohlen, dunkle = nicht. Beispiele: Stand der offiziellen Charaktersuche, das Profil kann älter sein als das Spiel.", font=R.font(13), fill=R.MUTED)
        img.convert("RGB").save(out / f"tab{ti + 1:02d}_{label.lower().replace(' ', '')}.png")
    print(len(tabs), "tabs")


if __name__ == "__main__":
    main(sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4]), sys.argv[5])
