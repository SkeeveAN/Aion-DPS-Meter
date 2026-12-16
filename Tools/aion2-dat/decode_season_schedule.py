"""Reads the SeasonSchedule table (decrypted .bin, client 2.0.16) and writes the season dates.

Usage:  python3 decode_season_schedule.py <SeasonSchedule.bin> <out.json>

Layout found from the bytes (the header-guided layout inference gave only a partial result), all 80 rows consume the file exactly:
  header: [i32 13][i32 n][n bytes of column hashes incl. NUL] [i32 row count]
  row:    [i32 id][XOR string GroupName][i32 number within the group][4 x i64 .NET ticks: start, end, end again, show-until][i32][XOR string title key][XOR string sub title key]
The ticks are UTC; 16:00 UTC is 08:00 Pacific standard time, the hour the maintenance-free resets of the global client use (see build_passes.py).
Written: the main seasons (Season_Main_Live), the Abyss halves (Abyss_Season) and everything else raw under "all".
"""
import datetime
import json
import struct
import sys

KEY = bytes([0x25, 0, 0xA8, 0, 0x7E, 0, 0x91, 0])
d = open(sys.argv[1], "rb").read()


def xor_string(p):
    n = struct.unpack_from("<i", d, p)[0]
    assert -300 < n < 0, (p, n)
    raw = bytearray(d[p + 4 : p + 4 + (-n) * 2])
    for i in range(len(raw)):
        raw[i] ^= KEY[i % 8]
    return raw.decode("utf-16le")[:-1], p + 4 + (-n) * 2


def iso(ticks):
    return (datetime.datetime(1, 1, 1) + datetime.timedelta(microseconds=ticks // 10)).strftime("%Y-%m-%dT%H:%M:%SZ")


assert struct.unpack_from("<i", d, 0)[0] == 13
p = 8 + struct.unpack_from("<i", d, 4)[0]
count = struct.unpack_from("<i", d, p)[0]
p += 4
rows = []
for _ in range(count):
    rid = struct.unpack_from("<i", d, p)[0]
    p += 4
    group, p = xor_string(p)
    number = struct.unpack_from("<i", d, p)[0]
    p += 4
    ticks = struct.unpack_from("<4q", d, p)
    p += 32
    p += 4
    title, p = xor_string(p)
    sub, p = xor_string(p)
    rows.append({"id": rid, "group": group, "number": number, "start": iso(ticks[0]), "end": iso(ticks[1]), "showUntil": iso(ticks[3]), "title": title, "subTitle": sub})
assert p == len(d), (p, len(d))
out = {
    "_note": "SeasonSchedule of the client 2.0.16 (2026-12-16), times in UTC. 16:00 UTC = 08:00 Pacific. Read by Tools/aion2-dat/decode_season_schedule.py.",
    "seasons": [{"season": r["number"], "start": r["start"], "end": r["end"]} for r in rows if r["group"] == "Season_Main_Live"],
    "abyssHalves": [{"half": r["number"], "start": r["start"], "end": r["end"]} for r in rows if r["group"] == "Abyss_Season"],
    "all": rows,
}
json.dump(out, open(sys.argv[2], "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(json.dumps({k: out[k] for k in ("seasons", "abyssHalves")}, indent=1))
