"""Works out the new layouts of the tables a client patch changed, from the column hashes in the file headers.

Usage: python3 infer_layouts.py <old dec dir> <new dec dir> <out dir> [table ...]
  old/new dec dir: the folders with the decrypted .bin files (decrypt_all_tables.py output); out dir: gets layouts.json (the changed structs) and
  AION2/Content/Data/Table/<Table>.json for every table that now decodes exactly.

The header of a table lists one hash per column (every leaf of the row struct). The hashes of the old and the new file are compared: where the new list has
extra hashes, new fields were inserted at that column position; where it lacks some, fields were removed; a changed hash is a field whose type changed. The
field names are not recoverable, so a new field is called Unknown<position>_<Type>. Its type is found by trying the candidates and keeping the one with which
the first rows decode furthest (every decode is strict: strings, bools and enum names are checked, the payload must be consumed exactly and the column count
must match the header). SemaAlter's tools/client-data/october must be at ~/aion2-data/fremd/semaalter/repo; the base layouts are its October schema plus our
layouts-2.0.15.json."""
import copy, difflib, importlib.util, json, os, sys

SEMA = os.path.expanduser("~/aion2-data/fremd/semaalter/repo")
spec = importlib.util.spec_from_file_location("sema_aion2dat", SEMA + "/tools/client-data/october/aion2dat.py")
D = importlib.util.module_from_spec(spec)
spec.loader.exec_module(D)
HERE = os.path.dirname(os.path.abspath(__file__))
TYPES = ["Bool", "Int", "Name", "Byte", "Float", "Int64", "Str", "Array<Int>", "Array<Name>", "Struct<TableItemId>"]
ROWS = 300


def base_schema():
    merged = json.load(open(SEMA + "/tools/client-data/october/october-2026-schema.json"))
    merged["structs"].update(json.load(open(os.path.join(HERE, "layouts-2.0.15.json")))["structs"])
    extra = os.path.join(HERE, "layouts-2.0.16.json")
    if os.path.exists(extra) and not os.environ.get("INFER_FRESH"):
        merged["structs"].update(json.load(open(extra))["structs"])
    extra_b = os.path.join(HERE, "layouts-2.0.16b.json")
    if os.path.exists(extra_b) and not os.environ.get("INFER_FRESH"):
        merged["structs"].update(json.load(open(extra_b))["structs"])
    extra_c = os.path.join(HERE, "layouts-2.0.16c.json")  # patch of 2026-12-16, second round (ItemGetRoute, WorldMapFieldNamed)
    if os.path.exists(extra_c) and not os.environ.get("INFER_FRESH"):
        merged["structs"].update(json.load(open(extra_c))["structs"])
    extra_d = os.path.join(HERE, "layouts-2.0.18.json")  # patch of 2026-12-30
    if os.path.exists(extra_d) and not os.environ.get("INFER_FRESH"):
        merged["structs"].update(json.load(open(extra_d))["structs"])
    tmp = f"/tmp/_infer_schema_{os.getpid()}.json"
    json.dump(merged, open(tmp, "w"))
    sc = D.Schema(SEMA + "/dependencies/AION2-5.3.2.0.usmap", tmp)
    os.remove(tmp)
    return sc


def row_structs(sname):
    """The structs whose leaves the header lists, in order (Item: the base row plus every ItemType sub struct)."""
    return [sname] + (list(D.ITEM_SUBS.values()) if sname == "ItemTableItem" else [])


def layout_points(sc, sname):
    """position -> insertion points (struct, index) of a new field there; position -> (struct, index) of the field that is a single leaf there."""
    ins, one = {}, {}

    def walk(name, off):
        fields = sc.fields(name)
        for j, (fn, ft) in enumerate(fields):
            ins.setdefault(off, set()).add((name.lower(), j))
            n = sc.leaves(ft)
            if n == 1 and ft["t"] not in ("StructProperty", "ArrayProperty", "SetProperty", "MapProperty"):
                one[off] = (name.lower(), j)
            inner = ft
            while inner["t"] in ("ArrayProperty", "SetProperty"):
                inner = inner["inner"]
            if inner["t"] == "StructProperty" and n:
                walk(inner["struct"], off)
            off += n
        ins.setdefault(off, set()).add((name.lower(), len(fields)))
        return off

    off = 0
    for s in row_structs(sname):
        off = walk(s, off)
    return ins, one


def score(sc, data, sname):
    """(rows decoded, bytes reached, complete?) for the first rows; complete = the whole table decodes exactly."""
    ver, ids, o = D.header(data)
    r = D.Reader(sc, data, o)
    try:
        n = r.count()
    except D.Bad:
        return (0, o, False)
    done = 0
    try:
        for done in range(min(n, ROWS)):
            r.struct(sname)
        done = min(n, ROWS)
    except D.Bad:
        return (done, r.o, False)
    if n > ROWS:
        try:
            for _ in range(n - ROWS):
                r.struct(sname)
        except D.Bad:
            return (done, r.o, False)
    ok = r.o == len(data) and (n == 0 or sc.row_leaves(sname) == len(ids))
    return (n, r.o, ok)


def failure(sc, data, sname):
    """(struct lower, field index, message) of the first field that cannot be read in the first rows, or None."""
    import re
    ver, ids, o = D.header(data)
    r = D.Reader(sc, data, o)
    try:
        n = r.count()
        for _ in range(min(n, ROWS)):
            r.struct(sname)
    except D.Bad as e:
        found = re.findall(r"(\w+)\.(\w+): ", str(e) + " ")
        if not found:
            return None
        st, fn = found[-1]
        names = [x[0] for x in sc.structs.get(st.lower(), [])]
        return (st.lower(), names.index(fn), str(e)) if fn in names else None
    return None


def repair(sc, data, sname, tries=10):
    """The header does not tell the type of a column and the alignment of its hashes can be ambiguous: where a field cannot be read, try (1) another type for it,
    (2) a new field before it, (3) leaving it out, and keep what reads furthest; the column count of the header is checked at the end."""
    log = []
    for _ in range(tries):
        f = failure(sc, data, sname)
        if f is None:
            break
        s, j, msg = f
        cur = score(sc, data, sname)
        best = None

        def consider(t2, what):
            nonlocal best
            sco = score(t2, data, sname)
            if sco[:2] > cur[:2] and (best is None or sco[:2] > best[0][:2]):
                best = (sco, what, t2)

        name = sc.structs[s][j][0]
        for t in TYPES:
            t2 = copy.deepcopy(sc)
            fl = list(t2.structs[s])
            fl[j] = (name, D.parse_type(t))
            t2.structs[s] = fl
            consider(t2, f"retype {s}.{name} -> {t}")
            for k in range(j, j + 1):
                t3 = copy.deepcopy(sc)
                mod_insert(t3, s, k, t)
                consider(t3, f"insert {t} at {s}[{k}] (breaks at {name})")
        t4 = copy.deepcopy(sc)
        fl = list(t4.structs[s])
        del fl[j]
        t4.structs[s] = fl
        consider(t4, f"drop {s}.{name}")
        if best is None:
            break
        sc = best[2]
        log.append(best[1])
    return sc, log


def mod_insert(sc, struct_lower, idx, tname):
    fields = list(sc.structs[struct_lower])
    fields.insert(idx, (f"Unknown{idx}_{tname.split('<')[0]}", D.parse_type(tname)))
    sc.structs[struct_lower] = fields


def infer(sc0, table, old, new):
    sname = D.row_struct(table)
    _, idsa, _ = D.header(old)
    _, idsb, _ = D.header(new)
    ops = [x for x in difflib.SequenceMatcher(None, idsa, idsb, autojunk=False).get_opcodes() if x[0] != "equal"]
    sc = copy.deepcopy(sc0)
    changed = set()
    delta = 0
    log = []
    for tag, a1, a2, b1, b2 in ops:
        pos = a1 + delta
        for _ in range(a2 - a1):  # fields that are gone (or replaced)
            _, one = layout_points(sc, sname)
            if pos not in one:
                raise D.Bad(f"cannot remove the field at column {pos}")
            s, j = one[pos]
            del_fields = list(sc.structs[s])
            log.append(f"remove {s}.{del_fields[j][0]}")
            del del_fields[j]
            sc.structs[s] = del_fields
            changed.add(s)
        delta -= a2 - a1
        added = b2 - b1
        if not added:
            continue
        ins, _ = layout_points(sc, sname)
        best = None
        for (s, j) in sorted(ins.get(pos, ())):
            trial = copy.deepcopy(sc)
            picked = []
            for i in range(added):
                top = None
                for t in TYPES:
                    if s == "tableitemid" and t.startswith("Struct"):
                        continue
                    t2 = copy.deepcopy(trial)
                    mod_insert(t2, s, j + i, t)
                    sco = score(t2, new, sname)
                    if top is None or sco[:2] > top[0][:2]:
                        top = (sco, t, t2)
                trial = top[2]
                picked.append(top[1])
            sco = score(trial, new, sname)
            if best is None or sco[:2] > best[0][:2]:
                best = (sco, s, j, picked, trial)
        if best is None:
            raise D.Bad(f"no place for a new field at column {pos}")
        sc = best[4]
        changed.add(best[1])
        log.append(f"insert {best[3]} into {best[1]} at {best[2]}")
        delta += added
    if not score(sc, new, sname)[2]:
        # the guess from the header did not read the table: repair from the layout as it is, and from the old layout without the guess
        for start in (sc, copy.deepcopy(sc0)):
            sc2, rl = repair(start, new, sname)
            if score(sc2, new, sname)[2]:
                log += rl
                changed.update(x for x in sc2.structs if sc2.structs[x] != sc0.structs.get(x))
                sc = sc2
                break
    return sc, changed, log, score(sc, new, sname)


def main():
    olddir, newdir, out = sys.argv[1:4]
    only = sys.argv[4:]
    sc0 = base_schema()
    layouts, report = {}, []
    for fn in sorted(os.listdir(newdir)):
        if not fn.endswith(".bin"):
            continue
        t = fn[:-4]
        if only and t not in only:
            continue
        new = open(os.path.join(newdir, fn), "rb").read()
        sname = D.row_struct(t)
        try:
            if score(sc0, new, sname)[2]:
                continue  # already decodes with the known layouts
        except D.Bad:
            pass
        op = os.path.join(olddir, fn)
        if not os.path.exists(op):
            print(t, "NEW TABLE (no old file), layout missing")
            continue
        old = open(op, "rb").read()
        try:
            sc, changed, log, sco = infer(sc0, t, old, new)
        except (D.Bad, RecursionError, KeyError, ValueError, IndexError) as e:
            print(t, "FAIL", type(e).__name__, str(e)[:120])
            continue
        status = "OK" if sco[2] else f"PARTIAL (rows {sco[0]}, byte {sco[1]} of {len(new)})"
        print(t, status, "; ".join(log))
        if sco[2]:
            for s in changed:
                layouts[s] = [(n, D.type_str(p)) for n, p in sc.structs[s]]
            ver, ids, o = D.header(new)
            r = D.Reader(sc, new, o)
            rows = [r.struct(sname) for _ in range(r.count())] if False else None
            rr = D.Reader(sc, new, o)
            n = rr.count()
            rows = [rr.struct(sname) for _ in range(n)]
            path = os.path.join(out, "AION2", "Content", "Data", "Table", t + ".json")
            os.makedirs(os.path.dirname(path), exist_ok=True)
            json.dump({"Version": ver, "Ids": ids, "Properties": {"Data": rows}}, open(path, "w", encoding="utf-8"), ensure_ascii=False)
            sc0 = sc  # a struct changed for one table counts for the next ones too
    os.makedirs(out, exist_ok=True)
    json.dump({"_note": "Inferred by infer_layouts.py; Unknown<position>_<Type> names are ours.", "structs": layouts}, open(os.path.join(out, "layouts.json"), "w"), indent=1)


main()
