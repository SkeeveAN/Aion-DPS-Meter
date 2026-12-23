import { and, asc, eq, inArray, ne, sql } from "drizzle-orm";
import { db } from "./db/client.js";
import { bosses, encounterParticipants, encounters, instances } from "./db/schema.js";
import { EXACT_PARTICIPANT, WHOLE_FIGHT } from "./estimated.js";
import { quantile } from "./classStats.js";
import { cached } from "./seo/cache.js";

// "Personal bests per boss" of the profile page: for each boss and difficulty step the player's best iDPS and the run with the most damage, set
// against the class on the same boss and step. Nothing new is collected: the rows are the player's own whole fights that his profile lists already
// (the same filter as the boss rankings: whole fights, exact rows, no pets), the class figures are the aggregates the boss statistics show.

/** Below this many players of a class on a boss and step no comparison is made (a median of three players says nothing). */
export const MIN_CLASS_SAMPLES = 10;
/** How many of the latest fights of a boss the trace shows. */
export const TRACE_RUNS = 12;

export interface PbRun {
  participantId: number;
  encounterId: number;
  startedAt: string;
  durationSeconds: number;
  className: string;
  idps: number;
  totalDamage: number;
  /** Real players in the fight (no pets). */
  groupSize: number;
}

export interface PbClassStat {
  className: string;
  /** Players of this class with a counted fight on this boss and step (each one once, with his best). */
  n: number;
  /** Only when n reaches MIN_CLASS_SAMPLES: */
  median?: number;
  top10?: number;
  /** 1 = nobody of the class is better. */
  rank?: number;
}

export interface PbBoss {
  bossId: number;
  bossName: string;
  bossNameEn: string | null;
  bossSlug: string | null;
  instanceName: string;
  instanceNameEn: string | null;
  instanceCategory: string | null;
  mode: string;
  runs: number;
  lastAt: string;
  bestIdps: PbRun;
  /** The fight with the most damage; null when it is the same fight as the best iDPS one. */
  bestDamage: PbRun | null;
  classStat: PbClassStat;
  /** The latest fights, oldest first: [participantId, startedAt, iDPS]. */
  trace: [number, string, number][];
}

export type Row = {
  participantId: number;
  encounterId: number;
  startedAt: string;
  durationSeconds: number;
  bossId: number;
  bossName: string;
  bossNameEn: string | null;
  bossSlug: string | null;
  instanceName: string;
  instanceNameEn: string | null;
  instanceCategory: string | null;
  mode: string;
  className: string;
  idps: number;
  totalDamage: number;
};

const round1 = (v: number): number => Math.round(v * 10) / 10;

/** Ascending list of every player's best iDPS of the class: key `${mode}|${class}` of one boss. */
export type ClassBests = Map<string, number[]>;

/** One best iDPS per player, per step and class, of one boss: whole fights, exact rows, no pets, no empty ones (the boss statistics' filter). */
export function classBestsOfBoss(bossId: number): ClassBests {
  const rows = db
    .select({ mode: encounters.mode, className: encounterParticipants.className, best: sql<number>`max(${encounterParticipants.idps})` })
    .from(encounterParticipants)
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .where(and(eq(encounters.bossId, bossId), WHOLE_FIGHT, EXACT_PARTICIPANT, ne(encounterParticipants.className, "?"), sql`${encounterParticipants.idps} > 0`))
    .groupBy(encounters.mode, encounterParticipants.className, encounterParticipants.playerId)
    .all();
  const out: ClassBests = new Map();
  for (const r of rows) {
    const key = `${r.mode}|${r.className}`;
    (out.get(key) ?? out.set(key, []).get(key)!).push(round1(r.best));
  }
  for (const list of out.values()) {
    list.sort((a, b) => a - b);
  }
  return out;
}

/** The same, kept for five minutes (many profiles of the same boss; an accepted upload makes it stale). */
function classBestsCached(bossId: number): ClassBests {
  const json = cached(`pb:class:${bossId}`, 5 * 60_000, () => JSON.stringify([...classBestsOfBoss(bossId)]));
  return new Map(JSON.parse(json) as [string, number[]][]);
}

/** The comparison of one value with the sorted bests of its class. Below the threshold only the head count is given. */
export function compareWithClass(className: string, sorted: number[], own: number): PbClassStat {
  const n = sorted.length;
  if (n < MIN_CLASS_SAMPLES) {
    return { className, n };
  }
  const value = round1(own);
  // players with a better best (the player himself is in the list with his own value, so a tie never counts against him)
  let lo = 0;
  let hi = n;
  while (lo < hi) {
    const mid = (lo + hi) >> 1;
    if (sorted[mid]! > value) {
      hi = mid;
    } else {
      lo = mid + 1;
    }
  }
  return { className, n, median: Math.round(quantile(sorted, 0.5)), top10: Math.round(quantile(sorted, 0.9)), rank: n - lo + 1 };
}

/** The best fights per boss and step from the player's rows (pure; the group sizes are filled by the caller). */
export function pickBests(rows: Row[]): { key: string; rows: Row[]; bestIdps: Row; bestDamage: Row }[] {
  const groups = new Map<string, Row[]>();
  for (const r of rows) {
    const key = `${r.bossId}|${r.mode}`;
    (groups.get(key) ?? groups.set(key, []).get(key)!).push(r);
  }
  const later = (a: Row, b: Row) => (a.startedAt === b.startedAt ? 0 : a.startedAt > b.startedAt ? 1 : -1);
  return [...groups.entries()].map(([key, list]) => {
    // ties: the most recent fight, like the other "best" lists of the site
    let bestIdps = list[0]!;
    let bestDamage = list[0]!;
    for (const r of list) {
      if (r.idps > bestIdps.idps || (r.idps === bestIdps.idps && later(r, bestIdps) > 0)) {
        bestIdps = r;
      }
      if (r.totalDamage > bestDamage.totalDamage || (r.totalDamage === bestDamage.totalDamage && later(r, bestDamage) > 0)) {
        bestDamage = r;
      }
    }
    return { key, rows: list, bestIdps, bestDamage };
  });
}

/** Everything the profile's "Personal bests" tab shows for one player. */
export function personalBestsOf(playerId: number): { minSamples: number; bosses: PbBoss[] } {
  const rows: Row[] = db
    .select({
      participantId: encounterParticipants.id,
      encounterId: encounters.id,
      startedAt: encounters.startedAt,
      durationSeconds: encounters.durationSeconds,
      bossId: bosses.id,
      bossName: bosses.name,
      bossNameEn: bosses.nameEn,
      bossSlug: bosses.slug,
      instanceName: instances.name,
      instanceNameEn: instances.nameEn,
      instanceCategory: instances.category,
      mode: encounters.mode,
      className: encounterParticipants.className,
      idps: encounterParticipants.idps,
      totalDamage: encounterParticipants.totalDamage,
    })
    .from(encounterParticipants)
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .innerJoin(bosses, eq(encounters.bossId, bosses.id))
    .innerJoin(instances, eq(bosses.instanceId, instances.id))
    .where(and(eq(encounterParticipants.playerId, playerId), eq(instances.game, "aion2"), WHOLE_FIGHT, EXACT_PARTICIPANT, ne(encounterParticipants.className, "?"), sql`${encounterParticipants.idps} > 0`, sql`${encounterParticipants.totalDamage} > 0`))
    .orderBy(asc(encounters.startedAt))
    .all();
  if (rows.length === 0) {
    return { minSamples: MIN_CLASS_SAMPLES, bosses: [] };
  }

  const picks = pickBests(rows);
  // group sizes of the (few) fights that are shown
  const shown = new Set<number>();
  for (const p of picks) {
    shown.add(p.bestIdps.encounterId);
    shown.add(p.bestDamage.encounterId);
  }
  const sizes = new Map<number, number>();
  const ids = [...shown];
  for (let i = 0; i < ids.length; i += 500) {
    for (const r of db
      .select({ encounterId: encounterParticipants.encounterId, n: sql<number>`count(*)` })
      .from(encounterParticipants)
      .where(and(inArray(encounterParticipants.encounterId, ids.slice(i, i + 500)), ne(encounterParticipants.className, "?")))
      .groupBy(encounterParticipants.encounterId)
      .all()) {
      sizes.set(r.encounterId, r.n);
    }
  }
  const run = (r: Row): PbRun => ({
    participantId: r.participantId,
    encounterId: r.encounterId,
    startedAt: r.startedAt,
    durationSeconds: r.durationSeconds,
    className: r.className,
    idps: r.idps,
    totalDamage: r.totalDamage,
    groupSize: sizes.get(r.encounterId) ?? 1,
  });

  const classBests = new Map<number, ClassBests>();
  const result = picks.map((p): PbBoss => {
    const b = p.bestIdps;
    const dist = classBests.get(b.bossId) ?? classBests.set(b.bossId, classBestsCached(b.bossId)).get(b.bossId)!;
    const last = p.rows.at(-1)!;
    return {
      bossId: b.bossId,
      bossName: b.bossName,
      bossNameEn: b.bossNameEn,
      bossSlug: b.bossSlug,
      instanceName: b.instanceName,
      instanceNameEn: b.instanceNameEn,
      instanceCategory: b.instanceCategory,
      mode: b.mode,
      runs: p.rows.length,
      lastAt: last.startedAt,
      bestIdps: run(b),
      bestDamage: p.bestDamage.participantId === b.participantId ? null : run(p.bestDamage),
      classStat: compareWithClass(b.className, dist.get(`${b.mode}|${b.className}`) ?? [], b.idps),
      trace: p.rows.slice(-TRACE_RUNS).map((r): [number, string, number] => [r.participantId, r.startedAt, Math.round(r.idps)]),
    };
  });
  return { minSamples: MIN_CLASS_SAMPLES, bosses: result.sort((a, b) => (a.lastAt < b.lastAt ? 1 : a.lastAt > b.lastAt ? -1 : 0)) };
}
