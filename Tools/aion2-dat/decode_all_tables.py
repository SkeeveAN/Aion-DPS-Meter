"""Decodes every decrypted table of a client patch to JSON with the layouts we have (SemaAlter's October schema + the layouts-*.json here).
Usage: python3 decode_all_tables.py <dec dir with the .bin files> <out dir>   (writes <out>/AION2/Content/Data/Table/<Table>.json; prints what fails)
infer_layouts.py works out the layouts of the tables that fail; the stream tables of the main export are decoded here as well."""
import importlib.util, json, os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("infer_layouts_mod", os.path.join(HERE, "infer_layouts.py"))
src = open(os.path.join(HERE, "infer_layouts.py")).read().replace("\nmain()\n", "\n")
g = {"__file__": os.path.join(HERE, "infer_layouts.py"), "__name__": "infer_layouts_mod"}
exec(compile(src, "infer_layouts", "exec"), g)
D = g["D"]
UNSURE = {"CutsceneEvent", "GlobalSetting"}  # every byte is used, but some column borders are guesses (see the note in layouts-2.0.18.json): no column check


def decode(sc, data, t):
    if t not in UNSURE:
        return D.decode_table(sc, data, D.row_struct(t))
    ver, ids, o = D.header(data)
    r = D.Reader(sc, data, o)
    rows = [r.struct(D.row_struct(t)) for _ in range(r.count())]
    if r.o != len(data):
        raise D.Bad(f"{len(data) - r.o} trailing bytes")
    return {"Version": ver, "Ids": ids, "Properties": {"Data": rows}}


def main():
    src_dir, out = sys.argv[1:3]
    sc = g["base_schema"]()
    ok = 0
    fails = []
    for fn in sorted(os.listdir(src_dir)):
        if not fn.endswith(".bin"):
            continue
        t = fn[:-4]
        data = open(os.path.join(src_dir, fn), "rb").read()
        try:
            doc = decode(sc, data, t)
        except D.Bad as e:
            fails.append((t, str(e)[:110]))
            continue
        path = os.path.join(out, "AION2", "Content", "Data", "Table", t + ".json")
        os.makedirs(os.path.dirname(path), exist_ok=True)
        json.dump(doc, open(path, "w", encoding="utf-8"), ensure_ascii=False)
        ok += 1
    print(f"{ok} tables decoded, {len(fails)} not")
    for t, e in fails:
        print("  FAIL", t, e)


main()
