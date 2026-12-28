/**
 * One-off (28.12.2026): puts right what the server and the clients of that time had stored in older fights.
 * - A player without the tool in a fight with several uploads: the report that came last had won, also when it had seen less of the player. The row takes the damage side of the report
 *   that saw most, in the fights whose damage comes closer to the boss's health with it. What the row knows better (more healing, damage taken, effects) stays.
 * - A player with the tool whose own client had read another class out of the fight than the character record holds: the class of the record.
 * - Run a second time that evening for 4,136 rows of players without the tool, nearly all on world bosses of October and November: their skills and NC's character both named another class
 *   than the row (one reason: the clients of that time took a Chanter's mantra someone had received for a skill of their own).
 * The cases come from a list made on a copy of the database. A row that no longer holds what the list says is left alone, so a second run changes nothing. One short transaction per
 * fight, with a pause, so the server goes on answering. Without --apply it only reports.
 *
 *   DATABASE_PATH=... node_modules/.bin/tsx scripts/better-reports.ts <list.json> [--apply]
 */
import { readFileSync } from "node:fs";
import { sqlite } from "../src/db/client.js";
import { storedPayload } from "../src/uploadStore.js";

/** damage: what the row holds now; upload, index: the better report (the upload and the place among its participants). */
interface List {
  fights: { fight: number; rows: { row: number; damage: number; upload: number; index: number }[] }[];
  classes: { row: number; from: string; to: string }[];
}
interface Row {
  total_damage: number;
  total_healing: number;
  hps: number;
  shields_given: string;
  buffs: number;
}

const list = JSON.parse(readFileSync(process.argv[2], "utf8")) as List;
const apply = process.argv.includes("--apply");

const rowOf = sqlite.prepare("select total_damage, total_healing, hps, shields_given, (select count(*) from encounter_buff_usage where participant_id = p.id) buffs from encounter_participants p where id = ? and encounter_id = ?");
const uploadOf = sqlite.prepare("select id, raw_payload_json rawPayloadJson, raw_payload_gz rawPayloadGz from uploads where id = ? and matched_encounter_id = ?");
const setRow = sqlite.prepare(`update encounter_participants set class_name = @className, faction = @faction, total_damage = @totalDamage, dps = @dps, idps = @idps, crit_rate_percent = @crit,
  total_healing = @totalHealing, hps = @hps, damage_taken = max(damage_taken, @damageTaken), damage_absorbed = max(damage_absorbed, @damageAbsorbed), shields_given = @shieldsGiven,
  stagger = max(stagger, @stagger), combat_power = coalesce(combat_power, @combatPower) where id = @row`);
const dropSkills = sqlite.prepare("delete from encounter_skill_usage where participant_id = ? and is_heal = ?");
const addSkill = sqlite.prepare("insert into encounter_skill_usage (participant_id, skill_name, hits, crit_hits, total_damage, min_hit, max_hit, is_heal) values (?, ?, ?, ?, ?, ?, ?, ?)");
const dropBuffs = sqlite.prepare("delete from encounter_buff_usage where participant_id = ?");
const addBuff = sqlite.prepare("insert into encounter_buff_usage (participant_id, skill_name, casts, skill_id, uptime_permille, givers_json, spans_json) values (?, ?, ?, ?, ?, ?, ?)");
const setGroup = sqlite.prepare("update encounters set group_idps = (select sum(total_damage) from encounter_participants where encounter_id = encounters.id) / duration_seconds where id = ?");
const shareOf = sqlite.prepare("select 100.0 * (select sum(total_damage) from encounter_participants where encounter_id = e.id) / boss_max_hp from encounters e where id = ?").pluck();
const setClass = sqlite.prepare("update encounter_participants set class_name = ? where id = ? and class_name = ?");
const classOf = sqlite.prepare("select class_name from encounter_participants where id = ?").pluck();

/** How much the shields a player gave to others soaked up. */
const soakedUp = (given: { amount: number }[]): number => given.reduce((sum, g) => sum + g.amount, 0);

type Report = ReturnType<typeof storedPayload>["data"];

/** The uploads a fight's better reports lie in, read before the transaction: the text of a crowd takes a while and the server must not wait for it. */
function reportsOf({ fight, rows }: List["fights"][number]): Map<number, Report> {
  const read = (upload: number): Report => {
    const stored = uploadOf.get(upload, fight) as Parameters<typeof storedPayload>[0] | undefined;
    return stored && storedPayload(stored).data;
  };
  return new Map([...new Set(rows.map((r) => r.upload))].map((upload) => [upload, read(upload)]));
}

/** Gives the rows of a fight the numbers of the better reports; returns how many it changed. */
function correct({ fight, rows }: List["fights"][number], reports: Map<number, Report>): number {
  let changed = 0;
  for (const { row, damage, upload, index } of rows) {
    const now = rowOf.get(row, fight) as Row | undefined;
    const report = reports.get(upload);
    const better = report?.participants[index];
    if (now?.total_damage !== damage || !report || !better || better.totalDamage <= damage) {
      continue;
    }
    const hits = better.skills.reduce((sum, s) => sum + s.hits, 0);
    const crit = hits > 0 ? (100 * better.skills.reduce((sum, s) => sum + s.critHits, 0)) / hits : 0;
    const healing = better.totalHealing > now.total_healing;
    const { className, faction, totalDamage, dps, idps, damageTaken, damageAbsorbed, stagger } = better;
    const shieldsGiven = soakedUp(better.shieldsGiven) > soakedUp(JSON.parse(now.shields_given)) ? JSON.stringify(better.shieldsGiven) : now.shields_given;
    const heal = healing ? { totalHealing: better.totalHealing, hps: better.hps } : { totalHealing: now.total_healing, hps: now.hps };
    setRow.run({ row, className, faction, totalDamage, dps, idps, crit, damageTaken, damageAbsorbed, shieldsGiven, stagger, combatPower: better.combatPower ?? null, ...heal });
    for (const [skills, isHeal] of [[better.skills, 0], [healing ? better.healSkills : [], 1]] as const) {
      if (isHeal === 0 || healing) {
        dropSkills.run(row, isHeal);
      }
      for (const s of skills) {
        addSkill.run(row, s.skill, s.hits, s.critHits, s.total, s.min, s.max, isHeal);
      }
    }
    if (better.buffs.length > 0 && better.buffs.length >= now.buffs) {
      dropBuffs.run(row);
      for (const b of better.buffs) {
        addBuff.run(row, b.skill, b.casts, b.skillId, b.uptimePermille, JSON.stringify(b.givers), JSON.stringify({ o: report.startedAt, s: b.spans ?? [] }));
      }
    }
    changed++;
  }
  if (changed > 0) {
    setGroup.run(fight);
  }
  return changed;
}

class DryRun extends Error {}

async function main() {
  let rows = 0;
  let listed = 0;
  for (const entry of list.fights) {
    const before = shareOf.get(entry.fight) as number;
    const reports = reportsOf(entry);
    let changed = 0;
    let after = before;
    try {
      sqlite.transaction(() => {
        changed = correct(entry, reports);
        after = shareOf.get(entry.fight) as number;
        if (!apply) {
          throw new DryRun();
        }
      }).immediate();
    } catch (e) {
      if (!(e instanceof DryRun)) {
        throw e;
      }
    }
    rows += changed;
    listed += entry.rows.length;
    console.log(`${entry.fight}: ${changed} of ${entry.rows.length} rows, damage ${before.toFixed(1)} -> ${after.toFixed(1)} % of the boss's health`);
    await new Promise((r) => setTimeout(r, apply ? 100 : 0));
  }
  const classes = list.classes.filter(({ row, from, to }) => (apply ? setClass.run(to, row, from).changes > 0 : classOf.get(row) === from)).length;
  console.log(`${list.fights.length} fights, ${rows} of ${listed} rows, ${classes} of ${list.classes.length} classes ${apply ? "corrected" : "to correct (nothing written)"}`);
  process.exit(0);
}
void main();
