import { and, asc, eq } from "drizzle-orm";
import { db } from "./db/client.js";
import { bosses } from "./db/schema.js";
import { classBoxes, gearCoverage, maskFewRuns, gearValues, statsForBossIds } from "./routes/bosses.js";
import { gearEdges, } from "./gearFilter.js";
import type { GearRange } from "./gearFilter.js";
import { MIN_RUNS, type WeekInfo } from "./isoWeek.js";

/** One boss of a dungeon in the dungeon's statistics: its fight numbers and the median iDPS of each class on it. */
export interface InstanceBossStats {
  slug: string | null;
  name: string;
  nameEn: string | null;
  runCount: number;
  bestIdps: number | null;
  avgDurationSeconds: number | null;
  /** `median` is null below MIN_RUNS rows in a week-limited view ("too little data"). */
  classes: { className: string; samples: number; median: number | null }[];
}

export interface InstanceStatistics {
  bosses: InstanceBossStats[];
  /** How many counted rows each class has across all the dungeon's bosses (what is played there), most first. */
  classShare: { className: string; samples: number }[];
  /** How many fights have a known gear score (what a gear score filter can work with) and the range in use. */
  gear: { runs: number; known: number; edges: number[]; selected: GearRange | null };
  /** The same for the combat power NC lists (the second filter). */
  power: { runs: number; known: number; edges: number[]; selected: GearRange | null };
  /** The same for the item level NC lists (the third filter). `edges` cut the known values into thirds: the ranges the filter offers. */
  level: { runs: number; known: number; edges: number[]; selected: GearRange | null };
}

const STATS_TTL_MS = 600_000;
const STATS_MAX_ENTRIES = 300;
const statsCache = new Map<string, { at: number; value: InstanceStatistics }>();

/**
 * The statistics of a dungeon, kept ten minutes: the numbers move slowly and one calculation reads every fight of the dungeon (seconds, and the
 * server does nothing else meanwhile), so a page asked again every minute must not recalculate each time.
 */
export function instanceStatistics(instanceId: number, serverId: number | null, mode: string | null, gear: GearRange | null = null, week: WeekInfo | null = null): InstanceStatistics {
  const key = `${instanceId}|${serverId}|${mode}|${gear ? JSON.stringify(gear) : ""}|${week?.key ?? ""}`;
  const hit = statsCache.get(key);
  if (hit && Date.now() - hit.at < STATS_TTL_MS) {
    return hit.value;
  }
  const value = computeInstanceStatistics(instanceId, serverId, mode, gear, week);
  if (statsCache.size >= STATS_MAX_ENTRIES) {
    statsCache.delete(statsCache.keys().next().value as string);
  }
  statsCache.set(key, { at: Date.now(), value });
  return value;
}

/** The statistics page of a dungeon: per boss the runs, best group iDPS, average kill time and the class medians, and the class share of the whole dungeon. */
function computeInstanceStatistics(instanceId: number, serverId: number | null, mode: string | null, gear: GearRange | null = null, week: WeekInfo | null = null): InstanceStatistics {
  const rows = db
    .select({ id: bosses.id, slug: bosses.slug, name: bosses.name, nameEn: bosses.nameEn })
    .from(bosses)
    .where(and(eq(bosses.instanceId, instanceId), eq(bosses.isTrashMob, false)))
    .orderBy(asc(bosses.name))
    .all();
  const share = new Map<string, number>();
  // The gear numbers are read once for all the bosses of the dungeon (a query per boss and metric took seconds for a world boss: 24 bosses, 1,300 players a fight).
  const ids = rows.map((r) => r.id);
  const values = { score: gearValues(ids, serverId, mode, "score"), power: gearValues(ids, serverId, mode, "power"), level: gearValues(ids, serverId, mode, "level") };
  const coverage = gearCoverage(ids, serverId, mode, "score", values.score);
  const powerCoverage = gearCoverage(ids, serverId, mode, "power", values.power);
  const levelCoverage = gearCoverage(ids, serverId, mode, "level", values.level);
  const result: InstanceBossStats[] = [];
  for (const boss of rows) {
    const stats = statsForBossIds([boss.id], serverId, mode, gear, week);
    const boxes = classBoxes(boss.id, serverId, mode, gear, week);
    const shown = week ? maskFewRuns(boxes) : boxes;
    for (const box of boxes) {
      share.set(box.className, (share.get(box.className) ?? 0) + box.samples);
    }
    result.push({
      slug: boss.slug,
      name: boss.name,
      nameEn: boss.nameEn,
      runCount: stats.runCount,
      bestIdps: stats.bestIdps,
      avgDurationSeconds: stats.avgDurationSeconds,
      classes: shown.map((b) => ({ className: b.className, samples: b.samples, median: "median" in b ? b.median : null })),
    });
  }
  return { bosses: result, classShare: [...share.entries()].map(([className, samples]) => ({ className, samples })).sort((a, b) => b.samples - a.samples), gear: { ...coverage, edges: gearEdges(values.score, "score"), selected: gear?.metric === undefined ? gear : null }, power: { ...powerCoverage, edges: gearEdges(values.power, "power"), selected: gear?.metric === "power" ? gear : null }, level: { ...levelCoverage, edges: gearEdges(values.level, "level"), selected: gear?.metric === "level" ? gear : null } };
}
