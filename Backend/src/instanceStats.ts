import { and, asc, eq } from "drizzle-orm";
import { db } from "./db/client.js";
import { bosses } from "./db/schema.js";
import { classBoxes, gearCoverage, gearValues, statsForBossIds } from "./routes/bosses.js";
import { gearEdges, type Metric } from "./gearFilter.js";
import type { GearRange } from "./gearFilter.js";

/** One boss of a dungeon in the dungeon's statistics: its fight numbers and the median iDPS of each class on it. */
export interface InstanceBossStats {
  slug: string | null;
  name: string;
  nameEn: string | null;
  runCount: number;
  bestIdps: number | null;
  avgDurationSeconds: number | null;
  classes: { className: string; samples: number; median: number }[];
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
export function instanceStatistics(instanceId: number, serverId: number | null, mode: string | null, gear: GearRange | null = null): InstanceStatistics {
  const key = `${instanceId}|${serverId}|${mode}|${gear ? JSON.stringify(gear) : ""}`;
  const hit = statsCache.get(key);
  if (hit && Date.now() - hit.at < STATS_TTL_MS) {
    return hit.value;
  }
  const value = computeInstanceStatistics(instanceId, serverId, mode, gear);
  if (statsCache.size >= STATS_MAX_ENTRIES) {
    statsCache.delete(statsCache.keys().next().value as string);
  }
  statsCache.set(key, { at: Date.now(), value });
  return value;
}

/** The statistics page of a dungeon: per boss the runs, best group iDPS, average kill time and the class medians, and the class share of the whole dungeon. */
function computeInstanceStatistics(instanceId: number, serverId: number | null, mode: string | null, gear: GearRange | null = null): InstanceStatistics {
  const rows = db
    .select({ id: bosses.id, slug: bosses.slug, name: bosses.name, nameEn: bosses.nameEn })
    .from(bosses)
    .where(and(eq(bosses.instanceId, instanceId), eq(bosses.isTrashMob, false)))
    .orderBy(asc(bosses.name))
    .all();
  const share = new Map<string, number>();
  let coverage = { runs: 0, known: 0 };
  let powerCoverage = { runs: 0, known: 0 };
  let levelCoverage = { runs: 0, known: 0 };
  const values: Record<Metric, number[]> = { score: [], power: [], level: [] };
  const result: InstanceBossStats[] = [];
  for (const boss of rows) {
    // The values are read once per metric and handed to the coverage, which would otherwise read them a second time for its edges.
    const own = { score: gearValues(boss.id, serverId, mode, "score"), power: gearValues(boss.id, serverId, mode, "power"), level: gearValues(boss.id, serverId, mode, "level") };
    const bossCoverage = gearCoverage(boss.id, serverId, mode, "score", own.score);
    coverage = { runs: coverage.runs + bossCoverage.runs, known: coverage.known + bossCoverage.known };
    const bossPower = gearCoverage(boss.id, serverId, mode, "power", own.power);
    powerCoverage = { runs: powerCoverage.runs + bossPower.runs, known: powerCoverage.known + bossPower.known };
    const bossLevel = gearCoverage(boss.id, serverId, mode, "level", own.level);
    levelCoverage = { runs: levelCoverage.runs + bossLevel.runs, known: levelCoverage.known + bossLevel.known };
    for (const metric of ["score", "power", "level"] as const) {
      for (const v of own[metric]) {
        values[metric].push(v);
      }
    }
    const stats = statsForBossIds([boss.id], serverId, mode, gear);
    const boxes = classBoxes(boss.id, serverId, mode, gear);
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
      classes: boxes.map((b) => ({ className: b.className, samples: b.samples, median: b.median })),
    });
  }
  return { bosses: result, classShare: [...share.entries()].map(([className, samples]) => ({ className, samples })).sort((a, b) => b.samples - a.samples), gear: { ...coverage, edges: gearEdges(values.score, "score"), selected: gear?.metric === undefined ? gear : null }, power: { ...powerCoverage, edges: gearEdges(values.power, "power"), selected: gear?.metric === "power" ? gear : null }, level: { ...levelCoverage, edges: gearEdges(values.level, "level"), selected: gear?.metric === "level" ? gear : null } };
}
