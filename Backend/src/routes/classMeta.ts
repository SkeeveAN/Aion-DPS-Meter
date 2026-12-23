import type { FastifyInstance } from "fastify";
import { and, count, countDistinct, eq, gte, lt, ne, sql } from "drizzle-orm";
import { db } from "../db/client.js";
import { bosses, encounterParticipants, encounters, instances } from "../db/schema.js";
import { EXACT_PARTICIPANT, WHOLE_FIGHT } from "../estimated.js";
import { DEFAULT_GAME, UNASSIGNED_INSTANCE_NAME } from "../constants.js";
import { jsonAnswerCache } from "../responseCache.js";
import { MIN_RUNS, classMeta, parseWeek, shiftWeek, weekOfStamp, weekOfTime, type WeekInfo } from "../classMeta.js";
import { UNKNOWN_MODE, findBoss } from "./bosses.js";

/**
 * Class meta (classMeta.ts): per week, boss and class the median and top-tenth iDPS with the number of rows. Only aggregates leave here, never a character.
 * The rows are the ones of the boss leaderboards: whole fights (not partial) and exact damage figures, all servers together.
 */
const COUNTED_BOSS = and(eq(instances.game, DEFAULT_GAME), ne(instances.name, UNASSIGNED_INSTANCE_NAME), eq(instances.hidden, false), eq(bosses.isTrashMob, false));
const MAX_WEEKS = 26;
const WEEK_ERROR = { error: "bad_week" };

const weekJson = (w: WeekInfo) => ({ key: w.key, year: w.year, week: w.week, from: w.from, to: w.to });

/** The weeks that have counted fights, newest first, with their fights. */
function weeksWithFights(): { week: WeekInfo; fights: number }[] {
  const days = db
    .select({ day: sql<string>`substr(${encounters.startedAt}, 1, 10)`, fights: count() })
    .from(encounters)
    .innerJoin(bosses, eq(encounters.bossId, bosses.id))
    .innerJoin(instances, eq(bosses.instanceId, instances.id))
    .where(and(WHOLE_FIGHT, COUNTED_BOSS))
    .groupBy(sql`substr(${encounters.startedAt}, 1, 10)`)
    .all();
  const byWeek = new Map<string, { week: WeekInfo; fights: number }>();
  for (const d of days) {
    const week = weekOfStamp(`${d.day}T12:00:00`);
    if (week) {
      const entry = byWeek.get(week.key) ?? byWeek.set(week.key, { week, fights: 0 }).get(week.key)!;
      entry.fights += d.fights;
    }
  }
  return [...byWeek.values()].sort((a, b) => (a.week.key < b.week.key ? 1 : -1)).slice(0, MAX_WEEKS);
}

/** The week of the page without a ?week: the newest finished week that has fights; the running one only when no finished week has any. */
function defaultWeek(weeks: { week: WeekInfo; fights: number }[], current: WeekInfo): WeekInfo | null {
  return (weeks.find((w) => w.week.key < current.key) ?? weeks[0])?.week ?? null;
}

const inWeek = (week: WeekInfo) => and(gte(encounters.startedAt, week.startsAt), lt(encounters.startedAt, week.endsBefore));

/** The rows of one boss in one week (optionally one difficulty step). */
function rowsOf(bossId: number, week: WeekInfo, mode: string | null) {
  return db
    .select({ className: encounterParticipants.className, idps: encounterParticipants.idps })
    .from(encounterParticipants)
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .where(and(WHOLE_FIGHT, EXACT_PARTICIPANT, eq(encounters.bossId, bossId), inWeek(week), mode === null ? undefined : eq(encounters.mode, mode)))
    .all();
}

export async function classMetaRoutes(app: FastifyInstance) {
  /** The weekly digest: which bosses had fights in a week and how many classes have enough rows for figures. */
  app.get<{ Querystring: { week?: string } }>("/api/class-meta", jsonAnswerCache(60_000), async (request, reply) => {
    const current = weekOfTime(Date.now());
    const weeks = weeksWithFights();
    const asked = request.query.week;
    const week = asked === undefined ? defaultWeek(weeks, current) : parseWeek(asked);
    if (asked !== undefined && !week) {
      return reply.status(400).send(WEEK_ERROR);
    }
    const base = {
      minRuns: MIN_RUNS,
      currentWeek: current.key,
      weeks: weeks.map((w) => ({ ...weekJson(w.week), fights: w.fights })),
    };
    if (!week) {
      return reply.send({ ...base, week: null, previousWeek: null, nextWeek: null, bosses: [] });
    }
    const perClass = db
      .select({ bossId: encounters.bossId, className: encounterParticipants.className, n: count() })
      .from(encounterParticipants)
      .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
      .where(and(WHOLE_FIGHT, EXACT_PARTICIPANT, sql`${encounterParticipants.idps} > 0`, inWeek(week)))
      .groupBy(encounters.bossId, encounterParticipants.className)
      .all();
    const fights = new Map(
      db
        .select({ bossId: encounters.bossId, fights: countDistinct(encounters.id) })
        .from(encounterParticipants)
        .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
        .where(and(WHOLE_FIGHT, EXACT_PARTICIPANT, sql`${encounterParticipants.idps} > 0`, inWeek(week)))
        .groupBy(encounters.bossId)
        .all()
        .map((r) => [r.bossId, r.fights] as const),
    );
    const names = db
      .select({
        id: bosses.id,
        slug: bosses.slug,
        name: bosses.name,
        nameEn: bosses.nameEn,
        instanceName: instances.name,
        instanceNameEn: instances.nameEn,
        category: instances.category,
      })
      .from(bosses)
      .innerJoin(instances, eq(bosses.instanceId, instances.id))
      .where(COUNTED_BOSS)
      .all();
    const byBoss = new Map<number, { rows: number; classes: number; withFigures: number }>();
    for (const r of perClass) {
      const entry = byBoss.get(r.bossId) ?? byBoss.set(r.bossId, { rows: 0, classes: 0, withFigures: 0 }).get(r.bossId)!;
      entry.rows += r.n;
      entry.classes += 1;
      entry.withFigures += r.n >= MIN_RUNS ? 1 : 0;
    }
    const list = names
      .filter((b) => b.slug && byBoss.has(b.id))
      .map((b) => ({ slug: b.slug!, name: b.name, nameEn: b.nameEn, instanceName: b.instanceName, instanceNameEn: b.instanceNameEn, category: b.category, fights: fights.get(b.id) ?? 0, ...byBoss.get(b.id)! }))
      .sort((a, b) => b.withFigures - a.withFigures || b.rows - a.rows || a.nameEn?.localeCompare(b.nameEn ?? "") || 0);
    return reply.send({
      ...base,
      week: weekJson(week),
      previousWeek: weekJson(shiftWeek(week, -1)),
      nextWeek: week.key < current.key ? weekJson(shiftWeek(week, 1)) : null,
      bosses: list,
    });
  });

  /** One boss in one week: the table of its classes. ?mode= picks a difficulty step (as the boss page does), without it all steps count. */
  app.get<{ Params: { slug: string }; Querystring: { week?: string; mode?: string } }>("/api/class-meta/:slug", jsonAnswerCache(60_000), async (request, reply) => {
    const found = findBoss(request.params.slug, DEFAULT_GAME);
    if (!found || found.boss.isTrashMob) {
      return reply.status(404).send({ error: "boss_not_found" });
    }
    const current = weekOfTime(Date.now());
    const asked = request.query.week;
    const week = asked === undefined ? defaultWeek(weeksWithFights(), current) : parseWeek(asked);
    if (asked !== undefined && !week) {
      return reply.status(400).send(WEEK_ERROR);
    }
    const bossJson = {
      slug: found.boss.slug,
      name: found.boss.name,
      nameEn: found.boss.nameEn,
      instanceName: found.instanceName,
      instanceNameEn: found.instanceNameEn,
      instanceSlug: found.instanceSlug,
      category: found.instanceCategory,
    };
    if (!week) {
      return reply.send({ boss: bossJson, minRuns: MIN_RUNS, currentWeek: current.key, week: null, previousWeek: null, nextWeek: null, mode: null, modes: [], fights: 0, classes: [] });
    }
    const mode = request.query.mode === undefined ? null : request.query.mode === UNKNOWN_MODE ? "" : request.query.mode;
    const modes = db
      .select({ mode: encounters.mode, fights: countDistinct(encounters.id) })
      .from(encounterParticipants)
      .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
      .where(and(WHOLE_FIGHT, EXACT_PARTICIPANT, sql`${encounterParticipants.idps} > 0`, eq(encounters.bossId, found.boss.id), inWeek(week)))
      .groupBy(encounters.mode)
      .all()
      .sort((a, b) => (a.mode === "" ? 1 : b.mode === "" ? -1 : a.mode.localeCompare(b.mode, "en", { numeric: true })));
    const previous = shiftWeek(week, -1);
    const rows = rowsOf(found.boss.id, week, mode);
    const fights = mode === null ? modes.reduce((sum, m) => sum + m.fights, 0) : (modes.find((m) => m.mode === mode)?.fights ?? 0);
    return reply.send({
      boss: bossJson,
      minRuns: MIN_RUNS,
      currentWeek: current.key,
      week: weekJson(week),
      previousWeek: weekJson(previous),
      nextWeek: week.key < current.key ? weekJson(shiftWeek(week, 1)) : null,
      mode,
      modes: modes.map((m) => ({ mode: m.mode, fights: m.fights })),
      fights,
      rows: rows.filter((r) => r.idps > 0).length,
      classes: classMeta(rows, rowsOf(found.boss.id, previous, mode)),
    });
  });
}
