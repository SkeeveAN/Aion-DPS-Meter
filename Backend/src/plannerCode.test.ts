import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  CLASS_SLUGS,
  GRID,
  OBSERVED_CAPS,
  boardCells,
  bonusTotals,
  canActivate,
  canDeactivate,
  cellIndex,
  codeClass,
  decodeBits,
  decodePlan,
  emptyPlan,
  encodeBits,
  encodePlan,
  normalizePlan,
  pointSummary,
  reachable,
  setStone,
  stigmaEffectsUnlocked,
  type PlannerData,
} from "../../Web-Frontend/planner-code.js";

const ROOT = path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "..");
const load = (cls: string): PlannerData => JSON.parse(readFileSync(path.join(ROOT, "Web-Frontend", "planner-data", `${cls}.json`), "utf8"));

test("plan code: bit sets survive a round trip, the empty set is the empty string", () => {
  assert.equal(encodeBits([]), "");
  assert.deepEqual([...(decodeBits("") ?? [])], []);
  for (const set of [[0], [7], [8], [224], [0, 1, 2, 3, 100, 101, 224], Array.from({ length: GRID * GRID }, (_, i) => i)]) {
    assert.deepEqual([...(decodeBits(encodeBits(set)) ?? [])].sort((a, b) => a - b), set);
  }
});

test("plan code: trailing zero bytes are not written, so a small plan is a short code", () => {
  assert.equal(encodeBits([0]).length, 2);
  assert.ok(encodeBits([224]).length <= 39);
});

test("plan code: unreadable bit strings are refused", () => {
  assert.equal(decodeBits("a"), null); // a length no encoder writes
  assert.equal(decodeBits("ab cd"), null);
  assert.equal(decodeBits("ab+/"), null); // not the url-safe alphabet
  assert.equal(decodeBits("A".repeat(60)), null); // more bytes than the grid has
});

test("plan code: a whole plan round trips", () => {
  const plan = emptyPlan("sorcerer");
  plan.boards.set(1, new Set([cellIndex(3, 4), cellIndex(3, 5)]));
  plan.boards.set(5, new Set([cellIndex(8, 8)]));
  plan.stones.set(15060000, [2, 0, 5]);
  plan.stigmas.set(15340000, 10);
  const code = encodePlan(plan);
  assert.match(code, /^p=1&c=sorcerer&b=/);
  const back = decodePlan(code);
  assert.ok(back);
  assert.equal(back.cls, "sorcerer");
  assert.deepEqual([...back.boards.get(1)!].sort((a, b) => a - b), [...plan.boards.get(1)!].sort((a, b) => a - b));
  assert.deepEqual([...back.boards.get(5)!], [cellIndex(8, 8)]);
  assert.deepEqual(back.stones.get(15060000), [2, 0, 5]);
  assert.equal(back.stigmas.get(15340000), 10);
  assert.equal(encodePlan(back), code);
  assert.equal(decodePlan(`#${code}`)?.cls, "sorcerer");
});

test("plan code: an empty plan is just version and class", () => {
  assert.equal(encodePlan(emptyPlan("cleric")), "p=1&c=cleric");
  assert.equal(codeClass("p=1&c=cleric"), "cleric");
});

test("plan code: unreadable codes give null, wrong parts inside a readable code are dropped", () => {
  for (const bad of ["", "#", "x", "p=2&c=cleric", "p=1", "p=1&c=brawler", "p=1&c=", "c=cleric", "p=1&c=cleric&b=" + "A".repeat(5000)]) {
    assert.equal(decodePlan(bad), null, bad.slice(0, 40));
  }
  const plan = decodePlan("p=1&c=ranger&b=!!!.AQ..&s=zz-123,c2-111,3q-009,x-12,5k-120&g=5k-0,5l-21,5m-12,5n-abc");
  assert.ok(plan);
  assert.equal(plan.boards.has(1), false); // the broken board is left out
  assert.equal(plan.boards.has(2), true);
  assert.deepEqual([...plan.stones.keys()], [parseInt("zz", 36), parseInt("5k", 36)]); // 111 repeats a stone, 009 has a stone above 5, "12" is no triple
  assert.deepEqual([...plan.stigmas], [[parseInt("5m", 36), 12]]);
});

test("plan code: unknown parameters are ignored and an extra board section is cut", () => {
  const plan = decodePlan("p=1&c=templar&zzz=1&b=AQ.AQ.AQ.AQ.AQ.AQ.AQ.AQ.AQ");
  assert.ok(plan);
  assert.equal(plan.boards.size, 7);
});

test("data: every class has seven boards on the 15 x 15 grid with exactly one start cell", () => {
  for (const cls of CLASS_SLUGS) {
    const data = load(cls);
    assert.equal(data.boards.length, 7);
    for (const board of data.boards) {
      const cells = boardCells(board);
      assert.equal(cells.size, board.cells.length, `${cls} board ${board.n}: two cells on one place`);
      assert.equal(board.cells.filter((c) => c[2] === 0).length, 1);
      for (const [row, col] of board.cells) {
        assert.ok(row >= 1 && row <= GRID && col >= 1 && col <= GRID);
      }
    }
    assert.ok(data.active.length >= 10 && data.stigma.length === 13, cls);
  }
});

test("rules: every cell of every board can be reached cell by cell from the start", () => {
  for (const cls of CLASS_SLUGS) {
    for (const board of load(cls).boards) {
      const cells = boardCells(board);
      const all = new Set([...cells.keys()].filter((i) => cells.get(i)![2] !== 0));
      assert.equal(reachable(cells, all).size, all.size, `${cls} board ${board.n} has an island`);
    }
  }
});

test("rules: a cell is switched on next to the start or next to a cell that is on, and off only while the rest stays connected", () => {
  const data = load("gladiator");
  const board = data.boards[0]!;
  const cells = boardCells(board);
  const start = board.cells.find((c) => c[2] === 0)!;
  const next = board.cells.find((c) => c[2] !== 0 && Math.abs(c[0] - start[0]) + Math.abs(c[1] - start[1]) === 1)!;
  const far = board.cells.find((c) => c[2] !== 0 && Math.abs(c[0] - start[0]) + Math.abs(c[1] - start[1]) > 3)!;
  const on = new Set<number>();
  assert.equal(canActivate(cells, on, cellIndex(start[0], start[1])), false);
  assert.equal(canActivate(cells, on, cellIndex(far[0], far[1])), false);
  assert.equal(canActivate(cells, on, cellIndex(next[0], next[1])), true);
  on.add(cellIndex(next[0], next[1]));
  assert.equal(canActivate(cells, on, cellIndex(next[0], next[1])), false); // already on
  // a second cell behind the first
  const behind = board.cells.find((c) => c[2] !== 0 && !on.has(cellIndex(c[0], c[1])) && canActivate(cells, on, cellIndex(c[0], c[1])))!;
  on.add(cellIndex(behind[0], behind[1]));
  assert.equal(canDeactivate(cells, on, cellIndex(next[0], next[1])), false); // would cut the second off
  assert.equal(canDeactivate(cells, on, cellIndex(behind[0], behind[1])), true);
  assert.equal(canDeactivate(cells, on, 5), false); // not on
});

test("rules: normalizing drops cells off the board, the start cell, cells cut off from the start and foreign skills", () => {
  const data = load("gladiator");
  const board = data.boards[0]!;
  const cells = boardCells(board);
  const start = board.cells.find((c) => c[2] === 0)!;
  const next = board.cells.find((c) => c[2] !== 0 && Math.abs(c[0] - start[0]) + Math.abs(c[1] - start[1]) === 1)!;
  const far = board.cells.find((c) => c[2] !== 0 && Math.abs(c[0] - start[0]) + Math.abs(c[1] - start[1]) > 3)!;
  const plan = emptyPlan("gladiator");
  plan.boards.set(1, new Set([cellIndex(next[0], next[1]), cellIndex(far[0], far[1]), cellIndex(start[0], start[1]), 0, 224]));
  plan.boards.set(2, new Set([cellIndex(1, 1)]));
  plan.stones.set(data.active[0]!, [1, 2, 3]);
  plan.stones.set(15060000, [1, 0, 0]); // a Sorcerer skill
  plan.stigmas.set(data.stigma[0]!, 20);
  plan.stigmas.set(data.active[0]!, 20); // not a stigma
  const clean = normalizePlan(plan, data);
  assert.deepEqual([...clean.boards.get(1)!], [cellIndex(next[0], next[1])]);
  assert.equal(clean.boards.has(2), false);
  assert.equal(cells.has(cellIndex(next[0], next[1])), true);
  assert.deepEqual([...clean.stones.keys()], [data.active[0]]);
  assert.deepEqual([...clean.stigmas.keys()], [data.stigma[0]]);
});

test("points: a cell costs its grade, boards 1-4 share one budget, going over the observed caps is flagged", () => {
  const data = load("ranger");
  const plan = emptyPlan("ranger");
  // switch on everything on board 1 and 2 (all reachable): 134 points each, so 268 of the shared 416
  for (const n of [1, 2]) {
    const board = data.boards[n - 1]!;
    plan.boards.set(n, new Set(board.cells.filter((c) => c[2] !== 0).map((c) => cellIndex(c[0], c[1]))));
  }
  let sum = pointSummary(plan, data);
  assert.equal(sum.perBoard[1], 134);
  assert.equal(sum.shared, 268);
  assert.equal(sum.total, 268);
  assert.equal(sum.over, false);
  for (const n of [3, 4]) {
    const board = data.boards[n - 1]!;
    plan.boards.set(n, new Set(board.cells.filter((c) => c[2] !== 0).map((c) => cellIndex(c[0], c[1]))));
  }
  sum = pointSummary(plan, data);
  assert.equal(sum.shared, 134 * 3 + 168);
  assert.equal(sum.over, true); // 570 > 416
  assert.equal(OBSERVED_CAPS.total, 787);
});

test("totals: stats and skill levels add up over the switched-on nodes", () => {
  const data = load("gladiator");
  const board = data.boards[0]!;
  const stat = board.cells.find((c) => c[2] === 1)!;
  const plan = emptyPlan("gladiator");
  plan.boards.set(1, new Set([cellIndex(stat[0], stat[1])]));
  const totals = bonusTotals(plan, data);
  assert.equal(totals.stats.get(String(stat[4])), stat[5]);
  assert.equal(totals.skills.size, 0);
});

test("stones: a stone sits once per skill, choosing it again moves it", () => {
  assert.deepEqual(setStone(undefined, 0, 3), [3, 0, 0]);
  assert.deepEqual(setStone([3, 0, 0], 1, 3), [0, 3, 0]);
  assert.deepEqual(setStone([3, 2, 0], 1, 0), [3, 0, 0]);
});

test("stigma: one more effect at every fifth level", () => {
  assert.deepEqual([0, 4, 5, 10, 19, 20].map(stigmaEffectsUnlocked), [0, 0, 1, 2, 3, 4]);
});
