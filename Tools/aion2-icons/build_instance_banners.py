"""The strips of the instances and maps for the client (the head of a fight on the page "fights"): JPGs in Client/assets/aion2/instances/ with an index
"English name without a mode" -> file. Made from the website's pictures, whose table (INSTANCE_IMAGES in game-data.js) says which instance has which; one that only has a
picture of its boss there gets none, the client shows the boss anyway.

Run from the repository root:  python3 Tools/aion2-icons/build_instance_banners.py
"""
import json
import re
import shutil
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "Client/assets/aion2/instances"
WEB = ROOT / "Web-Frontend/images/aion2/instances"
SIZE = (1400, 300)
# where the strip is cut out of the picture (its middle, as a share of the height); what is not here is cut at MIDDLE
MIDDLE = 0.42
AT = {}

table = re.search(r"export const INSTANCE_IMAGES = \{(.*?)\n\};", (ROOT / "Web-Frontend/game-data.js").read_text(encoding="utf-8"), re.S).group(1)
index = {}
for quoted, plain, slug in re.findall(r'(?:"([^"]+)"|(\w+)):\s*"/images/aion2/instances/([a-z0-9-]+)\.webp"', table):
    index.setdefault(re.sub(r" \([^)]*\)$", "", quoted or plain), slug)

shutil.rmtree(OUT, ignore_errors=True)
OUT.mkdir(parents=True)
for slug in sorted(set(index.values())):
    image = Image.open(WEB / f"{slug}.webp").convert("RGB")
    high = image.width * SIZE[1] / SIZE[0]
    top = min(max(0, image.height * AT.get(slug, MIDDLE) - high / 2), image.height - high)
    image.crop((0, round(top), image.width, round(top + high))).resize(SIZE, Image.LANCZOS).save(OUT / f"{slug}.jpg", quality=80, optimize=True)
(OUT / "index.json").write_text(json.dumps({"_readme": "instance or map (English, without its mode) -> strip; built by Tools/aion2-icons/build_instance_banners.py", "banners": {n: s + ".jpg" for n, s in sorted(index.items())}}, indent=0, ensure_ascii=False), encoding="utf-8")
print(len(index), "names,", len(set(index.values())), "pictures,", sum(f.stat().st_size for f in OUT.glob("*.jpg")) // 1024, "KB")
