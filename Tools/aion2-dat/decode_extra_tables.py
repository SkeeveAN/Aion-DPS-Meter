"""Decodes the tables that the October schema of SemaAlter's export.py cannot read since the client patches of 2026-12-02 / 2026-12-09
(InputEvent, BMShopGoods, DefaultSettings, GlobalSetting, EventMission, SpecialIdle, DamageFloaterSetting) with the layouts in layouts-2.0.15.json.
Usage: python3 decode_extra_tables.py <dec dir with the .bin files> <out dir for .json>
SemaAlter's tools/client-data/october must be at ~/aion2-data/fremd/semaalter/repo (its aion2dat module is loaded from there, not ours).
GlobalSetting: the bytes are used up exactly, but the header lists 1073 columns and the layout has 1083, so some field boundaries are guesses; the
column check is skipped for it."""
import importlib.util, json, os, struct, sys

SEMA = os.path.expanduser("~/aion2-data/fremd/semaalter/repo")
spec = importlib.util.spec_from_file_location("sema_aion2dat", SEMA + "/tools/client-data/october/aion2dat.py")
D = importlib.util.module_from_spec(spec); spec.loader.exec_module(D)

TABLES = ["InputEvent", "BMShopGoods", "DefaultSettings", "GlobalSetting", "EventMission", "SpecialIdle", "DamageFloaterSetting"]


def main():
    src, out = sys.argv[1:3]
    here = os.path.dirname(os.path.abspath(__file__))
    base = SEMA + "/tools/client-data/october/october-2026-schema.json"
    merged = json.load(open(base))
    merged["structs"].update(json.load(open(os.path.join(here, "layouts-2.0.15.json")))["structs"])
    tmp = os.path.join(out, "_schema.json")
    os.makedirs(out, exist_ok=True)
    json.dump(merged, open(tmp, "w"))
    sc = D.Schema(SEMA + "/dependencies/AION2-5.3.2.0.usmap", tmp)
    os.remove(tmp)
    for t in TABLES:
        data = open(os.path.join(src, t + ".bin"), "rb").read()
        sname = D.row_struct(t)
        try:
            ver, ids, o = D.header(data)
            r = D.Reader(sc, data, o)
            n = r.count()
            rows = [r.struct(sname) for _ in range(n)]
            if r.o != len(data):
                raise D.Bad(f"{len(data) - r.o} trailing bytes")
            if t != "GlobalSetting" and sc.row_leaves(sname) != len(ids):
                raise D.Bad(f"layout has {sc.row_leaves(sname)} columns, header lists {len(ids)}")
        except D.Bad as e:
            print(t, "FAIL", e)
            continue
        doc = {"Version": ver, "Ids": ids, "Properties": {"Data": rows}}
        path = os.path.join(out, "AION2", "Content", "Data", "Table", t + ".json")
        os.makedirs(os.path.dirname(path), exist_ok=True)
        json.dump(doc, open(path, "w", encoding="utf-8"), ensure_ascii=False)
        print(t, "OK", len(rows), "rows")


main()
