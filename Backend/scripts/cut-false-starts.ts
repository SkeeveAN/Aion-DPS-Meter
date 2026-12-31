/**
 * Takes the false start off fights that are on file (see src/falseStart.ts): the raw uploads of every fight are judged by the rule the server uses for new ones; where it finds a pull that
 * was broken off, the fight gets its real start and the players the figures of the real length. A fight where one uploader saw the real start only keeps that one's figures.
 * One short transaction per fight, with a pause, so the server goes on answering. A second run changes nothing. Without --apply it only reports.
 *
 *   DATABASE_PATH=... node_modules/.bin/tsx scripts/cut-false-starts.ts [--fights 1,2,3] [--report out.jsonl] [--apply --backup before.jsonl]
 *
 * --backup  the rows as they were, one line per fight; needed with --apply.
 */
import { appendFileSync, existsSync } from "node:fs";
import { sqlite } from "../src/db/client.js";
import { storeChainUsage } from "../src/chainUsage.js";
import { cutFalseStart } from "../src/matching/merge.js";
import { recomputeEncounterTotals } from "../src/matching/fightRows.js";
import { packTimeline, rawPayloadOf, timelineJsonOf } from "../src/uploadArchive.js";
import { uploadSchema, type UploadPayload } from "../src/uploadSchema.js";

const option = (name: string) => (process.argv.includes(name) ? process.argv[process.argv.indexOf(name) + 1] : undefined);
const apply = process.argv.includes("--apply");
const backup = option("--backup");
const report = option("--report");
if (apply && (!backup || existsSync(backup))) {
  console.error("--apply needs --backup with a file that does not exist yet");
  process.exit(1);
}

type Fight = { id: number; boss_id: number; name: string; started_at: string; ended_at: string; duration_seconds: number; group_idps: number; boss_debuffs_json: string | null };
type Row = { id: number; player_id: number; total_damage: number; dps: number; idps: number; hps: number };
const fightOf = sqlite.prepare("select e.id, e.boss_id, b.name, e.started_at, e.ended_at, e.duration_seconds, e.group_idps, e.boss_debuffs_json from encounters e join bosses b on b.id = e.boss_id where e.id = ? and e.is_partial = 0");
const uploadsOf = sqlite.prepare("select id, raw_payload_json rawPayloadJson, raw_payload_gz rawPayloadGz from uploads where matched_encounter_id = ? and status = 'merged' order by id");
const rowsOf = sqlite.prepare("select id, player_id, total_damage, dps, idps, hps from encounter_participants where encounter_id = ?");
const timelineOf = sqlite.prepare("select data_json dataJson, data_gz dataGz from encounter_timelines where participant_id = ?");
const setRow = sqlite.prepare("update encounter_participants set total_damage = ?, dps = ?, idps = ?, hps = ? where id = ?");
const skillsOf = sqlite.prepare("select id, skill_name, total_damage from encounter_skill_usage where participant_id = ? and is_heal = 0");
const setSkill = sqlite.prepare("update encounter_skill_usage set total_damage = ? where id = ?");
const buffsOf = sqlite.prepare("select id, skill_name, uptime_permille, spans_json from encounter_buff_usage where participant_id = ?");
const setBuff = sqlite.prepare("update encounter_buff_usage set uptime_permille = ?, spans_json = ? where id = ?");
const setTimeline = sqlite.prepare("update encounter_timelines set data_json = '', data_gz = ? where participant_id = ?");
const setDebuffs = sqlite.prepare("update encounters set boss_debuffs_json = ? where id = ?");

type Pair = { was: UploadPayload; now: UploadPayload };

function pairsOf(fight: Fight): Pair[] {
  const out: Pair[] = [];
  for (const row of uploadsOf.all(fight.id) as { id: number; rawPayloadJson: string; rawPayloadGz: Buffer | null }[]) {
    const raw = rawPayloadOf(row);
    const parsed = raw === null ? null : uploadSchema.safeParse(JSON.parse(raw));
    if (parsed?.success) {
      out.push({ was: parsed.data, now: cutFalseStart(parsed.data, fight.boss_id) });
    }
  }
  return out;
}

const round = (v: number, digits = 0) => Number(v.toFixed(digits));

/** The start a stored course counts from, moved by what was cut. It is not always the upload's own start: one whose clock was off had been moved onto the fight's (see merge.ts). */
const movedOrigin = (origin: string, { was, now }: Pair) => new Date(Date.parse(origin) + Date.parse(now.startedAt) - Date.parse(was.startedAt)).toISOString();
const lengthOf = (p: UploadPayload) => (Date.parse(p.endedAt) - Date.parse(p.startedAt)) / 1000;

/** What was found and done about a fight, null when it has no false start (any more). */
function fix(fight: Fight): Record<string, unknown> | null {
  const pairs = pairsOf(fight);
  const cut = pairs.filter((p) => p.was !== p.now);
  if (cut.length === 0) {
    return null;
  }
  const was = Date.parse(fight.started_at);
  const start = Math.max(was, Math.min(...pairs.map((p) => Date.parse(p.now.startedAt))));
  const moves = start - was >= 1000;
  // The fight can have the right start already, from another uploader, while players hold the figures of the longer one. Where the fight itself stays long, an upload without a provable
  // false start holds it there: that one is left alone.
  if (!moves && !cut.some((p) => Math.abs(lengthOf(p.now) - fight.duration_seconds) < 10)) {
    return null;
  }
  const line: Record<string, unknown> = { fight: fight.id, boss: fight.name, uploads: pairs.length, cut: cut.length, starts: pairs.map((p) => p.now.startedAt), start: fight.started_at, seconds: round(fight.duration_seconds, 1), secondsNow: round((Date.parse(fight.ended_at) - start) / 1000, 1) };
  if (moves && Math.abs(Math.min(...pairs.map((p) => Date.parse(p.was.startedAt))) - was) > 1000) {
    return { ...line, skipped: "the fight does not begin with any of its uploads" };
  }
  const saved: Record<string, unknown> = { fight };
  const players: unknown[] = [];
  const kept: unknown[] = [];
  const work = () => {
    for (const row of rowsOf.all(fight.id) as Row[]) {
      const hits = cut.flatMap(({ was, now }) => was.participants.flatMap((p, i) => (row.idps > 0 && p.totalDamage === row.total_damage && Math.abs(p.idps - row.idps) < 0.01 ? [{ was: p, now: now.participants[i]! }] : [])));
      const hit = hits[0];
      const tl = timelineOf.get(row.id) as { dataJson: string; dataGz: Buffer | null } | undefined;
      const json = tl ? timelineJsonOf(tl) : null;
      const stored = json ? (JSON.parse(json) as { origin: string; times: number[] }) : null;
      const skills = skillsOf.all(row.id) as { id: number; skill_name: string; total_damage: number }[];
      const buffs = buffsOf.all(row.id) as { id: number; skill_name: string; uptime_permille: number; spans_json: string }[];
      kept.push({ row, skills, buffs, timeline: tl ? (tl.dataGz ?? Buffer.from(tl.dataJson)).toString("base64") : null, gz: Boolean(tl?.dataGz) });
      if (hit) {
        players.push({ row: row.id, player: row.player_id, damage: row.total_damage, damageNow: hit.now.totalDamage, idps: round(row.idps), idpsNow: round(hit.now.idps) });
        if (apply) {
          setRow.run(hit.now.totalDamage, hit.now.dps, hit.now.idps, hit.now.hps, row.id);
          for (const s of skills) {
            const i = hit.was.skills.findIndex((x) => x.skill === s.skill_name && x.total === s.total_damage);
            if (i >= 0) {
              setSkill.run(hit.now.skills[i]!.total, s.id);
            }
          }
        }
      }
      // the time axis and the effects can come from another upload than the figures: each is matched by itself
      if (apply && stored) {
        for (const { was, now } of cut) {
          const i = was.participants.findIndex((p) => p.timeline && JSON.stringify(p.timeline.times) === JSON.stringify(stored.times));
          if (i >= 0) {
            const timeline = now.participants[i]!.timeline!;
            setTimeline.run(packTimeline(JSON.stringify({ ...timeline, origin: movedOrigin(stored.origin, { was, now }) })), row.id);
            storeChainUsage(row.id, timeline);
            break;
          }
        }
      }
      if (apply) {
        for (const b of buffs) {
          const { o, s } = JSON.parse(b.spans_json) as { o?: string; s?: number[] };
          for (const pair of o && s && s.length > 0 ? cut : []) {
            const at = pair.was.participants.flatMap((p, i) => p.buffs.flatMap((x, k) => (x.skill === b.skill_name && JSON.stringify(x.spans) === JSON.stringify(s) ? [pair.now.participants[i]!.buffs[k]!] : [])))[0];
            if (at) {
              setBuff.run(at.uptimePermille, JSON.stringify({ o: movedOrigin(o!, pair), s: at.spans }), b.id);
              break;
            }
          }
        }
      }
    }
    if (apply) {
      const debuffs = fight.boss_debuffs_json ? (JSON.parse(fight.boss_debuffs_json) as { o: string; list: unknown[] }) : null;
      const source = debuffs && cut.find((p) => JSON.stringify(p.was.bossDebuffs) === JSON.stringify(debuffs.list));
      if (debuffs && source?.now.bossDebuffs) {
        setDebuffs.run(JSON.stringify({ ...debuffs, o: movedOrigin(debuffs.o, source), list: source.now.bossDebuffs }), fight.id);
      }
      recomputeEncounterTotals(fight.id, new Date(start).toISOString(), fight.ended_at);
      appendFileSync(backup!, `${JSON.stringify({ ...saved, participants: kept })}\n`);
    }
  };
  if (apply) {
    sqlite.transaction(work)();
  } else {
    work();
  }
  return moves || players.length > 0 ? { ...line, players, rows: kept.length } : null;
}

async function main() {
  const wanted = option("--fights")?.split(",").map(Number) ?? (sqlite.prepare("select id from encounters where is_partial = 0 order by id").pluck().all() as number[]);
  let found = 0;
  for (const [n, id] of wanted.entries()) {
    const fight = fightOf.get(id) as Fight | undefined;
    const done = fight ? fix(fight) : null;
    if (done) {
      found++;
      if (report) {
        appendFileSync(report, `${JSON.stringify(done)}\n`);
      }
      console.log(`${id} ${done.boss}: ${done.skipped ?? `${done.seconds} s -> ${done.secondsNow} s, ${(done.players as unknown[]).length} of ${done.rows} rows`}`);
    }
    if (done ? apply : n % 200 === 0) {
      await new Promise((r) => setTimeout(r, 50));
    }
  }
  console.log(`${wanted.length} fights looked at, ${found} with a false start ${apply ? "corrected" : "(nothing written)"}`);
  process.exit(0);
}
void main();
