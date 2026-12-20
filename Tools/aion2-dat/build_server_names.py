#!/usr/bin/env python3
"""Server names per language from the AION 2 client's texts (ServerName_<id>_desc in dec_1218/l10n).

Writes the names that differ from the English one, keyed by the English name (the key the database and the uploads carry):
  - Client/assets/i18n/server_names.json   (read by the client for its windows)
  - the SERVER_NAMES block in Web-Frontend/game-data.js (the site shows the reader's language)
Usage: build_server_names.py [<l10n folder>]   (default ~/aion2-data/dec_1218/l10n)
The client has no Chinese texts for server names: zh and zh-TW show the English name.
"""
import json, os, re, sys

folder = sys.argv[1] if len(sys.argv) > 1 else os.path.expanduser("~/aion2-data/dec_1218/l10n")
LANGS = {"de": "de-DE", "fr": "fr-FR", "es": "es-ES", "pt": "pt-BR", "ru": "ru-RU", "ja": "ja-JP", "ko": "ko-KR"}
data = {code: json.load(open(f"{folder}/l10n_{tag}.json", encoding="utf-8")) for code, tag in LANGS.items()}
en = json.load(open(f"{folder}/l10n_en-US.json", encoding="utf-8"))

names = {}
for key, english in sorted(en.items()):
    m = re.fullmatch(r"ServerName_(\d+)_desc", key)
    if not m or not isinstance(english, str) or not english:
        continue
    for code in LANGS:
        local = data[code].get(key)
        if isinstance(local, str) and local and local != english:
            entry = names.setdefault(english, {})
            if entry.setdefault(code, local) != local:
                sys.exit(f"{english}: two different {code} names ({entry[code]} / {local})")
# keep the order of the client's id list: English names in first-seen id order
order = []
for key in sorted(en, key=lambda k: int(re.sub(r"\D", "", k) or 0) if k.startswith("ServerName_") else 0):
    if key.startswith("ServerName_") and en[key] not in order:
        order.append(en[key])
names = {n: {c: names[n][c] for c in LANGS if c in names[n]} for n in order if n in names}

root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
with open(os.path.join(root, "Client/assets/i18n/server_names.json"), "w", encoding="utf-8") as f:
    json.dump(names, f, ensure_ascii=False, indent=1)
    f.write("\n")

path = os.path.join(root, "Web-Frontend/game-data.js")
src = open(path, encoding="utf-8").read()
start = src.index("export const SERVER_NAMES = {")
end = src.index("\n};\n", start) + 4
block = "export const SERVER_NAMES = " + json.dumps(names, ensure_ascii=False, indent=2) + ";\n"
src = src[:start] + block + src[end:]
src = src.replace("(ServerName_<id>_desc in the\n// client's L10NString, checked 2026-10-07)", "(ServerName_<id>_desc in the\n// client's L10NString, Tools/aion2-dat/build_server_names.py)")
open(path, "w", encoding="utf-8").write(src)
print(len(names), "servers with a different name in some language")
