"""The large pictures of the bosses for the client (the last boss fight on the dashboard): JPGs in Client/assets/aion2/bosses/cards/ with an index
"name of the boss" -> file. A recorded fight knows its boss by name only, so the index has the names of every language of the client.

Every boss shows its portrait from the game's boss list, in this order:
  1. the portrait cards of the website's first version (they were replaced by the 3D models there; taken from the history of the repository, commit PORTRAIT_CARDS),
  2. the game's own portrait (Web-Frontend/images/aion2/bosses/portraits, 256 px on a see-through ground; Backend/src/data/aion2/boss_loot.json says which boss has which)
     in front of the blurred scene of the boss's card,
  3. the website's card with the 3D model, for a boss the game has no portrait of.

Run from the repository root:  python3 Tools/aion2-icons/build_boss_cards.py
"""
import io
import json
import re
import shutil
import subprocess
from pathlib import Path

from PIL import Image, ImageChops, ImageEnhance, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "Client/assets/aion2/bosses/cards"
WEB = "Web-Frontend/images/aion2/bosses/cards/"
PORTRAIT_CARDS = "dbe77282"
SIZE = (540, 300)
# where the face is on a card (shares of its width and height) when it is not where it usually is, (.5, .36): what the small cut-outs of the fight list have in their middle
FOCUS = {
    "abyssal-wings-ketu": (0.5, 0.42), "basilus-the-false": (0.42, 0.55), "black-tentacle-lawa": (0.48, 0.42), "blood-warrior-lannar": (0.5, 0.5), "dark-shadow-vishwada": (0.52, 0.42),
    "decaying-durvati-specimen": (0.45, 0.62), "deceiver-trid": (0.48, 0.5), "desecrator-newbold": (0.5, 0.47), "divided-aponos": (0.5, 0.45), "divine-auldor": (0.55, 0.38), "eloen": (0.48, 0.46),
    "enhanced-harcon": (0.5, 0.2), "enraged-reda": (0.5, 0.56), "executioner-barthien": (0.5, 0.6), "executor-tamasa": (0.52, 0.55), "fafnirs-giftblut": (0.58, 0.55), "faithful-rajit": (0.56, 0.4),
    "festenhueter-notun": (0.48, 0.74), "filthy-grollack": (0.24, 0.3), "forbidden-hexbeast-griosa": (0.52, 0.66), "furious-saursus": (0.49, 0.42), "gargaum": (0.48, 0.42),
    "geist-giselle": (0.47, 0.4), "guardian-lord-nahma": (0.45, 0.46), "heretic-layla": (0.5, 0.46), "kaisinels-illusion": (0.5, 0.64), "karlix": (0.48, 0.42), "kromedes-desire": (0.5, 0.52),
    "kromedes-desolation": (0.57, 0.42), "menoch": (0.52, 0.54), "multiverse-veltiras": (0.5, 0.5), "mutated-ulgorn": (0.5, 0.62), "mutierter-gerod": (0.46, 0.34), "nazarak": (0.42, 0.45),
    "nazmun": (0.5, 0.4), "necromancer-duanka": (0.5, 0.42), "phantasm-kasia": (0.5, 0.48), "rasender-feruk": (0.5, 0.4), "red-spark-ignus": (0.5, 0.42), "rotten-kutar": (0.5, 0.42),
    "sealed-sura": (0.52, 0.64), "sharp-aulak": (0.5, 0.64), "shining-mau-totem": (0.41, 0.5), "silver-blade-rotan": (0.5, 0.47), "singing-ellyde": (0.48, 0.55), "solemn-valkan": (0.57, 0.42),
    "soul-ruler-kashapa-altgard": (0.48, 0.44), "soulreaper-rathman": (0.5, 0.66), "submerged-emon": (0.56, 0.34), "thamon": (0.49, 0.45), "tiere": (0.5, 0.44), "ultimate-berk": (0.52, 0.42),
    "vakron": (0.49, 0.5), "visionary-karuka": (0.5, 0.42), "warden-santras": (0.5, 0.62), "willful-turgen": (0.38, 0.56),
}


def git(path):
    done = subprocess.run(["git", "show", f"{PORTRAIT_CARDS}:{path}"], cwd=ROOT, capture_output=True)
    return done.stdout if done.returncode == 0 else None


def cards_of(js):
    return dict(re.findall(r'"([^"]+)":\s*"/images/aion2/bosses/cards/([^"]+)\.webp"', js))


def slug_of(name):
    return re.sub("[^a-z0-9]+", "-", name.lower().replace("'", "")).strip("-")


def with_scene(portrait, scene):
    """The portrait in the middle, its sides fading out (many are cut off at the edge of their picture), before its scene, blurred and dimmed."""
    ground = ImageEnhance.Brightness(scene.convert("RGB").resize(SIZE, Image.LANCZOS).filter(ImageFilter.GaussianBlur(16))).enhance(0.55)
    figure = portrait.convert("RGBA").resize((SIZE[1], SIZE[1]), Image.LANCZOS)
    side = SIZE[1] // 8
    fade = Image.new("L", figure.size, 255)
    for x in range(side):
        fade.paste(255 * x // side, (x, 0, x + 1, SIZE[1]))
        fade.paste(255 * x // side, (SIZE[1] - 1 - x, 0, SIZE[1] - x, SIZE[1]))
    figure.putalpha(ImageChops.multiply(figure.getchannel("A"), fade))
    ground.paste(figure, ((SIZE[0] - SIZE[1]) // 2, 0), figure)
    return ground


now = cards_of((ROOT / "Web-Frontend/game-data.js").read_text(encoding="utf-8"))
first = cards_of(git("Web-Frontend/game-data.js").decode("utf-8"))
npcs = json.loads((ROOT / "Client/assets/aion2/npcs/npc_names.json").read_text(encoding="utf-8"))
portraits = {}  # the boss's slug (English name, for some with the instance behind it) -> portrait of the game
for key, boss in json.loads((ROOT / "Backend/src/data/aion2/boss_loot.json").read_text(encoding="utf-8"))["bosses"].items():
    if boss.get("portrait"):
        portraits.setdefault(re.sub("-(verteron|altgard)$", "", key.split("/")[1].split(":")[0]), boss["portrait"])

shutil.rmtree(OUT, ignore_errors=True)
OUT.mkdir(parents=True)
index, kinds = {}, {}
for name, slug in sorted(now.items()):
    card = ROOT / WEB / (slug + ".webp")
    old = git(WEB + first[name] + ".webp") if name in first else None
    portrait = ROOT / "Web-Frontend/images/aion2/bosses/portraits" / (portraits.get(slug_of(name), "-") + ".webp")
    if old:
        kind, image = "first cards", Image.open(io.BytesIO(old)).convert("RGB").resize(SIZE, Image.LANCZOS)
    elif portrait.exists():
        kind, image = "portraits", with_scene(Image.open(portrait), Image.open(card))
    elif card.exists():
        image = Image.open(card).convert("RGB")  # the whole figure: without the lowest quarter its head stays visible where the widget shows a flat strip
        kind, image = "models", image.crop((0, 0, image.width, image.height * 3 // 4))
    else:
        continue
    image.save(OUT / (slug + ".jpg"), quality=84, optimize=True)
    index[name] = slug + ".jpg"
    kinds.setdefault(kind, []).append(name)

# the names of the other languages; a name that belongs to bosses with different pictures in one of them gets none
other, unclear = {}, set()
for names in npcs.values():
    picture = index.get(names.get("en"))
    for name in names.values() if picture else ():
        if name not in index and other.setdefault(name, picture) != picture:
            unclear.add(name)
index.update({name: picture for name, picture in other.items() if name not in unclear})
(OUT / "index.json").write_text(json.dumps({"_readme": "name of a boss (all languages) -> picture; built by Tools/aion2-icons/build_boss_cards.py", "focus": {f"{s}.jpg": at for s, at in sorted(FOCUS.items())}, "cards": dict(sorted(index.items()))}, indent=0, ensure_ascii=False), encoding="utf-8")
print({kind: len(names) for kind, names in kinds.items()}, len(index), "names,", len(unclear), "unclear;", "models:", kinds.get("models"))
