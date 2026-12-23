import { test } from "node:test";
import assert from "node:assert/strict";
import { MIN_RUNS, classMeta, parseWeek, shiftWeek, weekOfStamp, weeksInYear } from "./classMeta.js";

test("ISO weeks: the Thursday decides the year, borders are Monday 00:00 to Sunday 24:00 UTC", () => {
  const w49 = parseWeek("2026-W49")!;
  assert.deepEqual([w49.from, w49.to], ["2026-11-30", "2026-12-06"]);
  assert.equal(weekOfStamp("2026-12-06T23:59:59.999Z")!.key, "2026-W49");
  assert.equal(weekOfStamp("2026-12-07T00:00:00Z")!.key, "2026-W50");
  // 1 January 2027 is a Friday: still week 53 of 2026; 4 January 2027 starts week 1.
  assert.equal(weekOfStamp("2027-01-01T10:00:00Z")!.key, "2026-W53");
  assert.equal(weekOfStamp("2027-01-04T00:00:00Z")!.key, "2027-W01");
  assert.equal(weekOfStamp("2024-12-30T08:00:00Z")!.key, "2025-W01");
  assert.equal(weeksInYear(2026), 53);
  assert.equal(weeksInYear(2025), 52);
});

test("parseWeek rejects what is no week", () => {
  for (const bad of ["", "2026-49", "2026-W00", "2026-W54", "2025-W53", "26-W01", "2026-W1", "2026-w01"]) {
    assert.equal(parseWeek(bad), null, bad);
  }
  assert.equal(parseWeek("2026-W53")!.to, "2027-01-03");
});

test("shiftWeek crosses the year", () => {
  assert.equal(shiftWeek(parseWeek("2027-W01")!, -1).key, "2026-W53");
  assert.equal(shiftWeek(parseWeek("2026-W53")!, 1).key, "2027-W01");
  assert.equal(shiftWeek(parseWeek("2026-W50")!, -1).key, "2026-W49");
});

const rows = (className: string, values: number[]) => values.map((idps) => ({ className, idps }));
const seq = (n: number, from = 1000, step = 100) => Array.from({ length: n }, (_, i) => from + i * step);

test("a class with fewer than ten rows has its n but no figures", () => {
  const [row] = classMeta(rows("Cleric", seq(MIN_RUNS - 1)));
  assert.equal(row!.n, 9);
  assert.equal(row!.enough, false);
  assert.equal(row!.median, null);
  assert.equal(row!.top, null);
  assert.equal(row!.change, null);
});

test("ten rows give median and the value of the top tenth", () => {
  const [row] = classMeta(rows("Cleric", seq(10)));
  assert.equal(row!.enough, true);
  assert.equal(row!.median, 1450);
  assert.equal(row!.top, 1810);
});

test("rows without damage are not counted", () => {
  const [row] = classMeta(rows("Ranger", [...seq(10), 0, 0, -5]));
  assert.equal(row!.n, 10);
});

test("the change against the week before needs ten rows in both weeks", () => {
  const now = rows("Gladiator", Array(12).fill(2000));
  const [ok] = classMeta(now, rows("Gladiator", Array(10).fill(1000)));
  assert.equal(ok!.change, 1);
  assert.equal(ok!.previous!.median, 1000);
  const [few] = classMeta(now, rows("Gladiator", Array(9).fill(1000)));
  assert.equal(few!.change, null);
  assert.deepEqual(few!.previous, { n: 9, enough: false, median: null });
  const [none] = classMeta(now, []);
  assert.equal(none!.previous, null);
  const [thin] = classMeta(rows("Gladiator", seq(5)), rows("Gladiator", Array(30).fill(1000)));
  assert.equal(thin!.change, null);
});

test("classes with figures come first by median, the others after them by their rows; no class is dropped", () => {
  const list = classMeta([...rows("Small", seq(3)), ...rows("Low", Array(10).fill(500)), ...rows("High", Array(10).fill(900)), ...rows("Smaller", seq(2))]);
  assert.deepEqual(list.map((r) => r.className), ["High", "Low", "Small", "Smaller"]);
});
