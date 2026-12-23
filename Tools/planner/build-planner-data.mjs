// Writes Web-Frontend/planner-data/<class>.json, the static data of the planner page (/planner): one small file per class,
// loaded when the class is picked. Nothing is invented here: every field is copied or derived from the game tables the
// repository already holds (Backend/src/data/aion2, Client/assets/aion2). Run from the repository root:  node Tools/planner/build-planner-data.mjs
//
// Daevanion: the board cells [row, col, type (0 start, 1 stat, 2 skill level), grade (1 common .. 4 unique), ref (stat token or
// skill id), value]. Row and column are the game's own (1..15); the plan code addresses a cell by its place on that 15 x 15 grid.
// Stats: the client's texts per language where the repository has them (gear_calc.json), with the percent flag of that table.
// Skills: the active skills and stigmas of the class that have specialisation texts (Web-Frontend/skill-spec). Which of them is a stigma
// is not in the static tables; stigma_ids.json holds it (the flag as the game's own skill lists carry it, see the note in that file).
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const ROOT = path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "..");
const read = (p) => JSON.parse(fs.readFileSync(path.join(ROOT, p), "utf8"));

const nodes = read("Backend/src/data/aion2/daevanion_nodes.json");
const skillNames = read("Backend/src/data/aion2/skill_names_i18n.json");
const skillIcons = read("Backend/src/data/aion2/skill_icons.json");
const spec = read("Web-Frontend/skill-spec/en.json");
const gearStats = read("Client/assets/aion2/gear/gear_calc.json").stats;
const stigmas = new Set(read("Tools/planner/stigma_ids.json").ids);

// slug, class id (the first digit of the board id), skill id prefix (three different orders, see the project notes)
const CLASSES = [
  ["gladiator", 1, "11"],
  ["templar", 2, "12"],
  ["ranger", 3, "14"],
  ["assassin", 4, "13"],
  ["spiritmaster", 5, "16"],
  ["sorcerer", 6, "15"],
  ["cleric", 7, "17"],
  ["chanter", 8, "18"],
];
const GRADE = { Common: 1, Rare: 2, Legend: 3, Unique: 4 };
const TYPE = { Start: 0, Stat: 1, SkillLevel: 2 };
// A stat's value is shown as a percentage (value / 100) only where the client's own table marks the stat so (scale 100);
// CoolTimeDecrease is the one more, read from the game's stat table (unit 1/10000, see the cooldown analysis).
const PERCENT_EXTRA = new Set(["CoolTimeDecrease"]);

const out = path.join(ROOT, "Web-Frontend", "planner-data");
fs.mkdirSync(out, { recursive: true });

const skillEntry = (id) => ({ n: skillNames[id], i: skillIcons[id] ?? null });

for (const [slug, classId, prefix] of CLASSES) {
  const boards = [];
  const stats = {};
  const skills = {};
  for (let n = 1; n <= 7; n++) {
    const boardId = classId * 10 + n;
    const cells = Object.values(nodes.nodes)
      .filter((v) => v[0] === boardId)
      .sort((a, b) => a[1] - b[1] || a[2] - b[2])
      .map((v) => [v[1], v[2], TYPE[v[4]], GRADE[v[3]] ?? 0, v[4] === "Start" ? 0 : v[4] === "SkillLevel" ? Number(v[5]) : v[5], v[6]]);
    for (const c of cells) {
      if (c[2] === 1 && !stats[c[4]]) {
        const g = gearStats[c[4]];
        stats[c[4]] = { ...(g ? { n: g.names } : {}), ...(g?.percent || PERCENT_EXTRA.has(c[4]) ? { p: 1 } : {}) };
      }
      if (c[2] === 2 && !skills[c[4]]) {
        skills[c[4]] = skillEntry(String(c[4]));
      }
    }
    boards.push({ n, deity: nodes.boards[String(boardId)][0], cells });
  }
  const own = Object.keys(spec).filter((id) => id.startsWith(prefix) && skillNames[id]).sort();
  const active = own.filter((id) => !stigmas.has(id));
  const stigma = own.filter((id) => stigmas.has(id));
  for (const id of own) {
    skills[id] = skillEntry(id);
  }
  const data = { v: 1, boards, stats, skills, active: active.map(Number), stigma: stigma.map(Number) };
  fs.writeFileSync(path.join(out, `${slug}.json`), JSON.stringify(data));
  console.log(slug, boards.map((b) => b.cells.length).join("/"), "active", active.length, "stigma", stigma.length, "skills", Object.keys(skills).length, "stats", Object.keys(stats).length);
}
