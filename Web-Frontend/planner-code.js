// The logic of the planner page (/planner) without any page code: the plan, its share code and the rules the plan follows.
// Pure functions on plain data, so the same file runs in the browser and in the backend's tests.
//
// What is a rule of the game and what is only the planner's:
//  - A node can only be switched on next to a node that is on (the start node counts). Checked against every stored board of
//    the game's own characters: all of them are connected to the start node over four neighbours, none is not.
//  - A node costs as many points as its grade (common 1, rare 2, legend 3, unique 4); the start node is free. This is the
//    convention the profile page and the game window use for "Daevanion points".
//  - The budgets in OBSERVED_CAPS are the highest values seen on real characters, not a documented rule. The planner shows them and
//    warns when a plan goes beyond them; it never blocks.
//  - The planner switches a node off only while every other node stays connected to the start node (convenience of the planner).

export const PLAN_VERSION = 1;

/** The boards of every class are drawn on the same 15 x 15 grid (rows and columns 1..15). */
export const GRID = 15;

export const BOARD_COUNT = 7;

export const CLASS_SLUGS = ["gladiator", "templar", "ranger", "assassin", "spiritmaster", "sorcerer", "cleric", "chanter"];

/** Stone slots of an active skill and the stones to choose from (the game's five specialisations). */
export const STONE_SLOTS = 3;
export const STONE_KINDS = 5;

/** Levels at which a stigma unlocks one more of its effects. */
export const STIGMA_EFFECT_LEVELS = [5, 10, 15, 20];

/** Points per board group on the highest real characters seen so far (identical for all eight classes). Boards 1-4 share one budget. */
export const OBSERVED_CAPS = { shared: 416, boards: { 5: 180, 6: 146, 7: 45 }, total: 787 };

/** Where the board's budget is counted: 1-4 together, the others each on their own. */
export function budgetGroup(boardNumber) {
  return boardNumber <= 4 ? 0 : boardNumber;
}

export const cellIndex = (row, col) => (row - 1) * GRID + (col - 1);

const MAX_CODE_LENGTH = 4096;
const B64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

/** Bit i (LSB first) of a byte array <-> a set of cell indexes, written as unpadded base64url. The empty set is the empty string. */
export function encodeBits(indexes) {
  const list = [...indexes].filter((i) => Number.isInteger(i) && i >= 0 && i < GRID * GRID);
  if (list.length === 0) {
    return "";
  }
  const bytes = new Uint8Array(Math.ceil(GRID * GRID / 8));
  for (const i of list) {
    bytes[i >> 3] |= 1 << (i & 7);
  }
  let end = bytes.length;
  while (end > 0 && bytes[end - 1] === 0) {
    end--;
  }
  let out = "";
  for (let i = 0; i < end; i += 3) {
    const n = (bytes[i] << 16) | ((bytes[i + 1] ?? 0) << 8) | (bytes[i + 2] ?? 0);
    out += B64[(n >> 18) & 63] + B64[(n >> 12) & 63] + (i + 1 < end ? B64[(n >> 6) & 63] : "") + (i + 2 < end ? B64[n & 63] : "");
  }
  return out;
}

/** The set of cell indexes of a string written by encodeBits; null for anything else (a character outside the alphabet, a length no encoder writes). */
export function decodeBits(text) {
  if (text === "") {
    return new Set();
  }
  if (!/^[A-Za-z0-9_-]+$/.test(text) || text.length % 4 === 1) {
    return null;
  }
  const bytes = [];
  for (let i = 0; i < text.length; i += 4) {
    const chunk = text.slice(i, i + 4);
    let n = 0;
    for (let k = 0; k < 4; k++) {
      n = (n << 6) | (k < chunk.length ? B64.indexOf(chunk[k]) : 0);
    }
    bytes.push((n >> 16) & 255);
    if (chunk.length > 2) bytes.push((n >> 8) & 255);
    if (chunk.length > 3) bytes.push(n & 255);
  }
  if (bytes.length > Math.ceil(GRID * GRID / 8)) {
    return null;
  }
  const out = new Set();
  bytes.forEach((byte, b) => {
    for (let bit = 0; bit < 8; bit++) {
      if (byte & (1 << bit) && b * 8 + bit < GRID * GRID) {
        out.add(b * 8 + bit);
      }
    }
  });
  return out;
}

/** An empty plan for a class. boards: board number (1..7) -> Set of cell indexes switched on (without the start cell);
 *  stones: skill id -> the three stone numbers (0 = empty); stigmas: skill id -> the level the plan takes the stigma to (0 = not planned). */
export function emptyPlan(cls) {
  return { cls, boards: new Map(), stones: new Map(), stigmas: new Map() };
}

const id36 = (id) => Number(id).toString(36);

/** The share code: "p=1&c=gladiator&b=<board 1>.<board 2>...&s=<skill>-<stones>,...&g=<stigma>-<level>,..." (without the "#"). */
export function encodePlan(plan) {
  const parts = [`p=${PLAN_VERSION}`, `c=${plan.cls}`];
  const boards = [];
  for (let n = 1; n <= BOARD_COUNT; n++) {
    boards.push(encodeBits(plan.boards.get(n) ?? []));
  }
  while (boards.length > 0 && boards[boards.length - 1] === "") {
    boards.pop();
  }
  if (boards.length > 0) {
    parts.push(`b=${boards.join(".")}`);
  }
  const stones = [...plan.stones].filter(([, s]) => s.some((x) => x > 0)).sort((a, b) => a[0] - b[0]);
  if (stones.length > 0) {
    parts.push(`s=${stones.map(([id, s]) => `${id36(id)}-${s.join("")}`).join(",")}`);
  }
  const stigmas = [...plan.stigmas].filter(([, l]) => l > 0).sort((a, b) => a[0] - b[0]);
  if (stigmas.length > 0) {
    parts.push(`g=${stigmas.map(([id, l]) => `${id36(id)}-${l}`).join(",")}`);
  }
  return parts.join("&");
}

/** The class a code names, or null when the code is not one this version reads (another version, no class, an unknown class). */
export function codeClass(code) {
  const parsed = parseCode(code);
  return parsed ? parsed.cls : null;
}

function parseCode(code) {
  if (typeof code !== "string") {
    return null;
  }
  const text = code.replace(/^#/, "");
  if (text.length === 0 || text.length > MAX_CODE_LENGTH) {
    return null;
  }
  const params = new URLSearchParams(text);
  if (params.get("p") !== String(PLAN_VERSION)) {
    return null;
  }
  const cls = params.get("c");
  if (!CLASS_SLUGS.includes(cls)) {
    return null;
  }
  return { cls, params };
}

/** Reads a code into a plan. Everything wrong inside a readable code (a broken board, an unknown skill, a stone chosen twice) is left out
 *  and the rest is kept; a code that is not readable at all gives null. The plan is not yet checked against the class's data: see normalizePlan. */
export function decodePlan(code) {
  const parsed = parseCode(code);
  if (!parsed) {
    return null;
  }
  const { cls, params } = parsed;
  const plan = emptyPlan(cls);
  (params.get("b") ?? "").split(".").slice(0, BOARD_COUNT).forEach((text, i) => {
    const bits = decodeBits(text);
    if (bits && bits.size > 0) {
      plan.boards.set(i + 1, bits);
    }
  });
  for (const item of (params.get("s") ?? "").split(",").slice(0, 400)) {
    const m = /^([0-9a-z]{1,7})-([0-5]{3})$/.exec(item);
    if (!m) continue;
    const stones = [...m[2]].map(Number);
    const picked = stones.filter((x) => x > 0);
    if (new Set(picked).size === picked.length && picked.length > 0) {
      plan.stones.set(parseInt(m[1], 36), stones);
    }
  }
  for (const item of (params.get("g") ?? "").split(",").slice(0, 400)) {
    const m = /^([0-9a-z]{1,7})-(\d{1,2})$/.exec(item);
    if (!m) continue;
    const level = Number(m[2]);
    if (level >= 1 && level <= 20) {
      plan.stigmas.set(parseInt(m[1], 36), level);
    }
  }
  return plan;
}

/** The cell lookup of a board: index -> cell [row, col, type, grade, ref, value]. */
export function boardCells(board) {
  const map = new Map();
  for (const cell of board.cells) {
    map.set(cellIndex(cell[0], cell[1]), cell);
  }
  return map;
}

export const NEIGHBOURS = [[0, 1], [1, 0], [0, -1], [-1, 0]];

function neighbourIndexes(index) {
  const row = Math.floor(index / GRID) + 1;
  const col = (index % GRID) + 1;
  const out = [];
  for (const [dr, dc] of NEIGHBOURS) {
    const r = row + dr;
    const c = col + dc;
    if (r >= 1 && r <= GRID && c >= 1 && c <= GRID) {
      out.push(cellIndex(r, c));
    }
  }
  return out;
}

/** The start cell of a board (type 0), as an index. */
export function startIndex(cells) {
  for (const [index, cell] of cells) {
    if (cell[2] === 0) {
      return index;
    }
  }
  return -1;
}

/** The cells of `on` that are connected to the start cell over cells that are on (the start counts as on). */
export function reachable(cells, on) {
  const start = startIndex(cells);
  const seen = new Set();
  if (start < 0) {
    return seen;
  }
  seen.add(start);
  const stack = [start];
  while (stack.length > 0) {
    for (const next of neighbourIndexes(stack.pop())) {
      if (cells.has(next) && !seen.has(next) && on.has(next)) {
        seen.add(next);
        stack.push(next);
      }
    }
  }
  seen.delete(start);
  return seen;
}

/** May this cell be switched on? It has to exist, not be the start, not be on, and touch a cell that is on (or the start). */
export function canActivate(cells, on, index) {
  const cell = cells.get(index);
  if (!cell || cell[2] === 0 || on.has(index)) {
    return false;
  }
  const start = startIndex(cells);
  return neighbourIndexes(index).some((n) => n === start || on.has(n));
}

/** May this cell be switched off? Only while all other cells that are on stay connected to the start. */
export function canDeactivate(cells, on, index) {
  if (!on.has(index)) {
    return false;
  }
  const rest = new Set(on);
  rest.delete(index);
  return reachable(cells, rest).size === rest.size;
}

/** Cuts a plan down to what the class's data allows: cells that exist, are no start cell and are connected to the start; skills of the class;
 *  a stone only once per skill. Returns a new plan. `data` is the class file (planner-data/<class>.json). */
export function normalizePlan(plan, data) {
  const out = emptyPlan(plan.cls);
  for (const board of data.boards) {
    const cells = boardCells(board);
    const asked = plan.boards.get(board.n);
    if (!asked) continue;
    const on = reachable(cells, new Set([...asked].filter((i) => cells.get(i)?.[2] !== 0 && cells.has(i))));
    if (on.size > 0) {
      out.boards.set(board.n, on);
    }
  }
  const active = new Set(data.active);
  for (const [id, stones] of plan.stones) {
    if (active.has(id)) {
      out.stones.set(id, stones.slice(0, STONE_SLOTS));
    }
  }
  const stigmas = new Set(data.stigma);
  for (const [id, level] of plan.stigmas) {
    if (stigmas.has(id)) {
      out.stigmas.set(id, level);
    }
  }
  return out;
}

/** Points of one cell: its grade (start 0). */
export const cellPoints = (cell) => (cell[2] === 0 ? 0 : cell[3]);

/** Points per board number, per budget group and in total, with the observed caps next to them. */
export function pointSummary(plan, data) {
  const perBoard = {};
  let total = 0;
  for (const board of data.boards) {
    const cells = boardCells(board);
    let points = 0;
    for (const index of plan.boards.get(board.n) ?? []) {
      const cell = cells.get(index);
      if (cell) points += cellPoints(cell);
    }
    perBoard[board.n] = points;
    total += points;
  }
  const shared = perBoard[1] + perBoard[2] + perBoard[3] + perBoard[4];
  const over = shared > OBSERVED_CAPS.shared || [5, 6, 7].some((n) => perBoard[n] > OBSERVED_CAPS.boards[n]) || total > OBSERVED_CAPS.total;
  return { perBoard, shared, total, caps: OBSERVED_CAPS, over };
}

/** Sums of all switched-on nodes: stat token -> value, skill id -> levels. */
export function bonusTotals(plan, data) {
  const stats = new Map();
  const skills = new Map();
  for (const board of data.boards) {
    const cells = boardCells(board);
    for (const index of plan.boards.get(board.n) ?? []) {
      const cell = cells.get(index);
      if (!cell) continue;
      if (cell[2] === 1) {
        stats.set(cell[4], (stats.get(cell[4]) ?? 0) + cell[5]);
      } else if (cell[2] === 2) {
        skills.set(cell[4], (skills.get(cell[4]) ?? 0) + cell[5]);
      }
    }
  }
  return { stats, skills };
}

/** The effects of a stigma that its planned level unlocks: how many of the four (levels 5, 10, 15, 20). */
export function stigmaEffectsUnlocked(level) {
  return STIGMA_EFFECT_LEVELS.filter((need) => level >= need).length;
}

/** Sets stone `stone` (1..5, or 0 to empty) into `slot` of a skill's stone list; a stone sits only once per skill, so choosing one that is
 *  in another slot moves it. Returns the new list. */
export function setStone(stones, slot, stone) {
  const next = [...(stones ?? [0, 0, 0])];
  while (next.length < STONE_SLOTS) next.push(0);
  if (stone > 0) {
    for (let i = 0; i < STONE_SLOTS; i++) {
      if (next[i] === stone) next[i] = 0;
    }
  }
  next[slot] = stone;
  return next;
}
