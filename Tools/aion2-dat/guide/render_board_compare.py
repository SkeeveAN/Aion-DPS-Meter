#!/usr/bin/env python3 -I
"""Draws a character's Daevanion boards against the two Global guides (cfnboost, wakayashi), one picture per character.
Tiles are the game's own node art (Client/assets/aion2/daevanion/art); colours are the app's Dark theme.
Reads the newest board_guides_*.json (fetch_board_guides.py) and the local database copy (Backend/data/dpsmeter.sqlite, read only).
Usage: python3 -I render_board_compare.py <player id> <class name lower-case> <out.png>"""
import glob, gzip, json, pathlib, sqlite3, sys
from PIL import Image, ImageDraw, ImageFont

ROOT = pathlib.Path(__file__).resolve().parents[3]
HERE = pathlib.Path(__file__).parent
ART = ROOT / "Client/assets/aion2/daevanion/art"
NO = json.loads((ROOT / "Client/assets/aion2/daevanion/nodes.json").read_text("utf8"))
NODES, BOARDS = NO["nodes"], NO["boards"]
CLASS_PREFIX = {name.lower(): bid[0] for bid, (nm, name) in BOARDS.items() if bid.endswith("1")}
GUIDES = json.loads(pathlib.Path(sorted(glob.glob(str(HERE / "board_guides_*.json")))[-1]).read_text("utf8"))
WINDOW, TITLE, PANEL, BORDER, TEXT, MUTED, ACCENT, DANGER = "#0E1820", "#0A1218", "#152532", "#294557", "#F2F5F7", "#71828D", "#FFBA42", "#FF5A4F"
F = "/usr/share/fonts/truetype/liberation/LiberationSans-%s.ttf"
def font(size, bold=False): return ImageFont.truetype(F % ("Bold" if bold else "Regular"), size)
CELL, GAP = 21, 16
_tiles = {}
def tile(name):
    if name not in _tiles:
        _tiles[name] = Image.open(ART / f"{name}.png").convert("RGBA").resize((CELL, CELL), Image.LANCZOS)
    return _tiles[name]


def board_nodes(bid):
    return {k: v for k, v in NODES.items() if v[0] == bid}


def draw_board(img, d, x, y, bid, mine, red, amber, cls):
    ns = board_nodes(bid)
    r0 = min(v[1] for v in ns.values()); c0 = min(v[2] for v in ns.values())
    for k, v in ns.items():
        on = k in mine or v[4] == "Start"
        art = f"start-{cls}" if v[4] == "Start" else {"Rare": "rare", "Legend": "legend", "Unique": "unique"}.get(v[3], "common") + ("" if on else "-off")
        px, py = x + (v[2] - c0) * CELL, y + (v[1] - r0) * CELL
        img.alpha_composite(tile(art), (px, py))
        for marks, colour in ((red, DANGER), (amber, ACCENT)):
            if k in marks:
                d.ellipse([px - 1, py - 1, px + CELL, py + CELL], outline=colour, width=3)
    return (max(v[2] for v in ns.values()) - c0 + 1) * CELL, (max(v[1] for v in ns.values()) - r0 + 1) * CELL


def source_row(img, d, y, title, sub, boards, mine, cls, mark):
    d.text((40, y), title, font=font(19, True), fill=ACCENT)
    d.text((40 + d.textlength(title, font=font(19, True)) + 14, y + 3), sub, font=font(15), fill=MUTED)
    y += 34
    widths = []
    for bid in boards:
        ns = board_nodes(bid); widths.append((max(v[2] for v in ns.values()) - min(v[2] for v in ns.values()) + 1) * CELL)
    x = (img.width - (sum(widths) + GAP * (len(boards) - 1))) // 2
    total_red = total_amber = 0
    for bid, w in zip(boards, widths):
        m = mine.get(bid, set())
        red, amber, note = mark(bid, m)
        total_red += len(red); total_amber += len(amber)
        have = len([k for k in m if NODES.get(k, [0, 0, 0, 0, ""])[4] != "Start"])
        total = len(board_nodes(bid)) - 1
        d.text((x, y), BOARDS[str(bid)][0], font=font(16, True), fill=TEXT)
        d.text((x, y + 20), f"gesetzt {have} von {total}", font=font(13), fill=MUTED)
        d.text((x, y + 36), note if note else f"Lücken {len(red)}  ·  auffällig {len(amber)}", font=font(13), fill=DANGER if red else MUTED)
        draw_board(img, d, x, y + 58, bid, m, red, amber, cls)
        x += w + GAP
    return y + 58 + 15 * CELL + 14


def main(pid, cls, out):
    c = sqlite3.connect(f"file:{ROOT}/Backend/data/dpsmeter.sqlite?mode=ro", uri=True)
    name, level, raw, upd = c.execute("select p.name, pp.level, pp.daevanion_json, pp.updated_at from players p join player_profiles pp on pp.player_id=p.id where p.id=?", (pid,)).fetchone()
    mine = {b["board"]: set(map(str, b["nodes"])) for b in json.loads(gzip.decompress(raw))}
    pre = CLASS_PREFIX[cls]
    boards = [int(pre + n) for n in "123456"]
    cf = GUIDES["cfnboost"][cls]["boards"]
    wk = GUIDES["wakayashi"][pre]

    def mark_cf(bid, m):
        sh = cf[str(bid)]["share"]
        return ({k for k, v in sh.items() if v >= 0.9 and k not in m}, {k for k, v in sh.items() if v <= 0.12 and k in m}, None)

    def mark_wk(bid, m):
        n = bid % 10
        if n <= 4: tgt = wk["stages"]["endgame"].get(str(bid))
        elif n == 5: tgt = wk["arielStages"]["sixDungeons"].get(str(bid))
        else: tgt = wk["boards"].get(str(bid))
        if tgt is None: return set(), set(), "keine Empfehlung"
        t = set(tgt)
        starts = {k for k in m if NODES[k][4] == "Start"}
        return t - m, m - t - starts, None

    H = 1080
    img = Image.new("RGBA", (1920, H), WINDOW); d = ImageDraw.Draw(img)
    d.rectangle([0, 0, 1920, 38], fill=TITLE); d.line([0, 38, 1920, 38], fill=BORDER)
    d.text((16, 9), "AionDPS", font=font(16, True), fill=ACCENT)
    d.text((100, 10), f"Daevanion-Vergleich  ·  {name}", font=font(15), fill=TEXT)
    for i, g in enumerate(("–", "□", "✕")):
        pass
    d.line([1840, 19, 1854, 19], fill=MUTED, width=2); d.rectangle([1868, 12, 1880, 25], outline=MUTED, width=2)
    d.line([1896, 12, 1908, 25], fill=MUTED, width=2); d.line([1896, 25, 1908, 12], fill=MUTED, width=2)
    d.text((40, 54), f"{name}  ·  {cls.capitalize()}  ·  Stufe {level}", font=font(26, True), fill=TEXT)
    d.text((40, 90), f"Dein Brett (Profilstand {upd[:16]} UTC) gegen zwei Global-Guides. Helle Kacheln = gesetzt, dunkle = nicht gesetzt.", font=font(15), fill=MUTED)
    y = 124
    y = source_row(img, d, y, "1  cfnboost.com", "die 25 stärksten Global-Charaktere der Klasse, Stand 8.11.2026", boards, mine, cls, mark_cf)
    y = source_row(img, d, y + 4, "2  wakayashi.gg", "kuratierte Empfehlung für das Endgame (Global Season 1), Ariel mit 6 Dungeons", boards, mine, cls, mark_wk)
    # legend
    ly = H - 52
    d.rectangle([0, ly - 12, 1920, H], fill=PANEL); d.line([0, ly - 12, 1920, ly - 12], fill=BORDER)
    x = 40
    for colour, text in ((DANGER, "roter Ring: fehlt bei dir (cfnboost: bei mindestens 90 % der Top-25 offen · wakayashi: im Guide aufgeführt)"),
                         (ACCENT, "gelber Ring: bei dir gesetzt, aber auffällig (cfnboost: höchstens 12 % der Top-25 · wakayashi: nicht im Guide)")):
        d.ellipse([x, ly + 4, x + 22, ly + 26], outline=colour, width=3)
        d.text((x + 32, ly + 6), text, font=font(14), fill=TEXT)
        x += 32 + d.textlength(text, font=font(14)) + 40
    d.text((40, ly + 30), "Nur eine Orientierung, kein bewiesenes Optimum: Änderungen am Brett einzeln prüfen.", font=font(12), fill=MUTED)
    img.convert("RGB").save(out)


if __name__ == "__main__":
    main(int(sys.argv[1]), sys.argv[2], sys.argv[3])
