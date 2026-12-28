/**
 * One-off (28.12.2026): leaves one row per player in the fights that hold more (matching/fightRows.ts, dropDoubledRows) and sets the class of three players whose own client had read
 * another class out of the fight than their character record holds. One short transaction per fight, with a pause, so the server goes on answering.
 * A second run changes nothing. Without --apply it only reports.
 *
 *   DATABASE_PATH=... node_modules/.bin/tsx scripts/one-row-per-player.ts [--apply]
 */
import { sqlite } from "../src/db/client.js";
import { dropDoubledRows } from "../src/matching/fightRows.js";

const apply = process.argv.includes("--apply");
/** [fight, player, class in the character record] */
const CLASSES: [number, number, string][] = [
  [13601, 13732, "Gladiator"],
  [33890, 73332, "Ranger"],
  [37590, 1987, "Cleric"],
];

const doubled = () =>
  sqlite.prepare("select encounter_id id, count(*) - count(distinct player_id) extra from encounter_participants group by encounter_id having extra > 0 order by encounter_id").all() as { id: number; extra: number }[];
const groupIdps = sqlite.prepare("select group_idps v from encounters where id = ?").pluck();

async function main() {
  const fights = doubled();
  let rows = 0;
  for (const { id, extra } of fights) {
    const before = groupIdps.get(id) as number;
    rows += apply ? sqlite.transaction(() => dropDoubledRows(id))() : extra;
    console.log(`${id}: ${extra} too many, group ${Math.round(before)} -> ${Math.round(groupIdps.get(id) as number)}`);
    await new Promise((r) => setTimeout(r, apply ? 100 : 0));
  }
  const setClass = sqlite.prepare("update encounter_participants set class_name = ? where encounter_id = ? and player_id = ? and class_name <> ?");
  const classes = apply ? CLASSES.reduce((n, [fight, player, name]) => n + setClass.run(name, fight, player, name).changes, 0) : 0;
  console.log(`${fights.length} fights, ${rows} rows ${apply ? "dropped" : "to drop (nothing written)"}, ${classes} classes set, ${doubled().length} fights left with doubled rows`);
  process.exit(0);
}
void main();
