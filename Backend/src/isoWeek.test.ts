import { test } from "node:test";
import assert from "node:assert/strict";
import { parseWeek, shiftWeek, weekFromFilter, weekOfStamp, weeksInYear } from "./isoWeek.js";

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

test("the period filter: last = the finished week before the running one, current = the running one, anything else = all time", () => {
  const now = Date.parse("2026-12-23T10:00:00Z"); // Wednesday of 2026-W52
  assert.equal(weekFromFilter("current", now)!.key, "2026-W52");
  assert.equal(weekFromFilter("last", now)!.key, "2026-W51");
  assert.equal(weekFromFilter(undefined, now), null);
  assert.equal(weekFromFilter("all", now), null);
  assert.equal(weekFromFilter("last", Date.parse("2027-01-04T00:00:00Z"))!.key, "2026-W53");
});
