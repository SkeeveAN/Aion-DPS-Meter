import { and, asc, count, desc, eq, gte, inArray, lt, or, sql, type SQL } from "drizzle-orm";
import { jsonAnswerCache } from "../responseCache.js";
import { withServerFaction } from "../factions.js";
import type { FastifyInstance } from "fastify";
import { db } from "../db/client.js";
import { EXACT_ENCOUNTER, EXACT_PARTICIPANT, WHOLE_FIGHT } from "../estimated.js";
import { bossMechanics, bossNpcIds, bosses, encounterChainUsage, encounterParticipants, encounterSkillUsage, encounters, instances, playerNcCharacter, playerProfiles, players, serverCatalog, servers } from "../db/schema.js";
import { profileBadge } from "../profileBadge.js";
import { topBuffsByParticipant, type TopBuff } from "../skills/topBuffs.js";
import { parseIdOrSlug } from "../seo/slug.js";
import { gameFromQuery } from "./instances.js";
import { stepsOf, type Game } from "../constants.js";
import { boxesByClass, skillStatsByClass } from "../classStats.js";
import { skillIconByName, skillNameById, skillNamesByName } from "../profile.js";
import { MIN_RUNS, weekFromFilter, type WeekInfo } from "../isoWeek.js";
import { gearCondition, gearEdges, knownGearCondition, parseGearRange, type GearRange, type Metric } from "../gearFilter.js";

const TOP_N = 10;

/** Boss by numeric id, or by slug within a game (the game lives on the instance row). */
export function findBoss(idOrSlug: string, game: Game) {
  const key = parseIdOrSlug(idOrSlug);
  if (key === null) {
    return null;
  }
  return (
    db
      .select({
        boss: bosses,
        instanceSlug: instances.slug,
        instanceName: instances.name,
        instanceNameEn: instances.nameEn,
        instanceCategory: instances.category,
        game: instances.game,
      })
      .from(bosses)
      .innerJoin(instances, eq(bosses.instanceId, instances.id))
      .where("id" in key ? eq(bosses.id, key.id) : and(eq(bosses.slug, key.slug), eq(instances.game, game)))
      .get() ?? null
  );
}

/**
 * Every server that has at least one encounter for this boss, busiest first - what a page offers
 * as server tabs, and where a request without a chosen server defaults to. The catalog slug comes
 * via the same displayName join servers.ts uses; null for a server whose upload name matches no
 * catalog entry.
 */
export function serversWithEncounters(bossId: number) {
  return db
    .select({
      id: servers.id,
      name: servers.displayName,
      slug: serverCatalog.slug,
      encounterCount: count(encounters.id),
    })
    .from(encounters)
    .innerJoin(servers, eq(encounters.serverId, servers.id))
    .leftJoin(serverCatalog, eq(serverCatalog.name, servers.displayName))
    .where(and(eq(encounters.bossId, bossId), WHOLE_FIGHT))
    .groupBy(servers.id)
    .orderBy(desc(count(encounters.id)))
    .all();
}

/** One boss, optionally narrowed to a server and to one difficulty step (null = every step). Whole fights only: a partial fight is never ranked or counted. */
function encounterScope(bossId: number | number[], serverId: number | null, mode: string | null, gear: GearRange | null = null, week: WeekInfo | null = null) {
  return and(
    WHOLE_FIGHT,
    gearCondition(gear),
    week ? and(gte(encounters.startedAt, week.startsAt), lt(encounters.startedAt, week.endsBefore)) : undefined,
    Array.isArray(bossId) ? inArray(encounters.bossId, bossId) : eq(encounters.bossId, bossId),
    serverId === null ? undefined : eq(encounters.serverId, serverId),
    mode === null ? undefined : eq(encounters.mode, mode),
  );
}

/** The difficulty steps a boss of this instance has, with how many runs each one already has. */
export function modesFor(bossId: number, category: string | null, instanceSlug: string | null) {
  const names = stepsOf(category, instanceSlug);
  if (names.length === 0) {
    return [];
  }
  const counts = new Map(
    db
      .select({ mode: encounters.mode, runs: count(encounters.id) })
      .from(encounters)
      .where(and(eq(encounters.bossId, bossId), WHOLE_FIGHT))
      .groupBy(encounters.mode)
      .all()
      .map((r) => [r.mode, r.runs] as const),
  );
  const steps = names.map((mode) => ({ mode, runs: counts.get(mode) ?? 0 }));
  // Runs whose step is not known (the client does not send it, and the NPC id does not name it for
  // every category, e.g. Transcendence) would otherwise belong to no tab and be invisible.
  const unknown = counts.get("") ?? 0;
  return unknown > 0 ? [...steps, { mode: "", runs: unknown }] : steps;
}

/** The address spells the "no known step" tab as ?mode=unknown (an empty value reads as "not given"). */
export const UNKNOWN_MODE = "unknown";

export function topGroups(bossId: number, serverId: number | null, _game: Game, mode: string | null = null, gear: GearRange | null = null) {
  const groups = db
    .select({
      encounterId: encounters.id,
      startedAt: encounters.startedAt,
      durationSeconds: encounters.durationSeconds,
      groupIDps: encounters.groupIDps,
      mergedUploadCount: encounters.mergedUploadCount,
      isPartial: encounters.isPartial,
    })
    .from(encounters)
    .where(and(encounterScope(bossId, serverId, mode, gear), EXACT_ENCOUNTER))
    .orderBy(desc(encounters.groupIDps))
    .limit(TOP_N)
    .all();

  // roster carries every member's name (per the user: a group row must show everyone, not
  // just one "face of this run") - representative (highest damage dealer, roster[0] once
  // sorted by damage) is kept alongside it only to pick a face/class-icon for the row.
  const groupsWithRoster = groups.map((group) => {
    const roster = db
      .select({
        participantId: encounterParticipants.id,
        playerId: encounterParticipants.playerId,
        profileId: playerProfiles.playerId,
        profileSource: playerProfiles.source,
        ncCharacterId: playerNcCharacter.characterId,
        ncAttributes: playerNcCharacter.attributesJson,
        playerName: players.name,
        playerDeletedAt: players.deletedAt,
        serverName: servers.displayName,
        className: encounterParticipants.className,
        faction: encounterParticipants.faction,
        totalDamage: encounterParticipants.totalDamage,
        totalHealing: encounterParticipants.totalHealing,
        damageTaken: encounterParticipants.damageTaken,
      })
      .from(encounterParticipants)
      .innerJoin(players, eq(encounterParticipants.playerId, players.id))
      .leftJoin(servers, eq(players.serverId, servers.id))
      .leftJoin(playerProfiles, eq(playerProfiles.playerId, players.id))
      .leftJoin(playerNcCharacter, eq(playerNcCharacter.playerId, players.id))
      .where(eq(encounterParticipants.encounterId, group.encounterId))
      .orderBy(desc(encounterParticipants.totalDamage))
      .all()
      .map(({ profileId, profileSource, ncCharacterId, ncAttributes, playerDeletedAt, ...member }) => ({ ...withServerFaction(member), hasProfile: profileId != null && playerDeletedAt == null, ...profileBadge(profileSource, ncCharacterId, ncAttributes) }));

    return {
      ...group,
      playerCount: roster.length,
      totalDamage: roster.reduce((sum, p) => sum + p.totalDamage, 0),
      totalHealing: roster.reduce((sum, p) => sum + p.totalHealing, 0),
      roster,
      representative: roster[0] ?? null,
    };
  });

  // Per the user: a group row's Buffs must reflect the whole group's reinforcements, not just
  // its top damage dealer's - summed by skill across every member, then capped the same way a
  // single participant's own topBuffs already is.
  const buffsByParticipant = topBuffsByParticipant(
    groupsWithRoster.flatMap((g) => g.roster.map((p) => p.participantId)),
  );
  return groupsWithRoster.map((g) => {
    const castsBySkill = new Map<string, TopBuff>();
    for (const p of g.roster) {
      for (const buff of buffsByParticipant.get(p.participantId) ?? []) {
        const existing = castsBySkill.get(buff.skillName);
        castsBySkill.set(buff.skillName, { ...buff, casts: (existing?.casts ?? 0) + buff.casts });
      }
    }
    const groupBuffs = [...castsBySkill.values()].sort((a, b) => b.casts - a.casts).slice(0, 8);
    return { ...g, groupBuffs };
  });
}

/** "Top 10 per class" for a solo target - fetch once, group and cap in JS (a few thousand rows at most). */
export function topByClass(bossId: number, serverId: number | null, _game: Game, mode: string | null = null, gear: GearRange | null = null, week: WeekInfo | null = null) {
  const allParticipants = db
    .select({
      participantId: encounterParticipants.id,
      encounterId: encounterParticipants.encounterId,
      playerName: players.name,
      serverName: servers.displayName,
      className: encounterParticipants.className,
      faction: encounterParticipants.faction,
      idps: encounterParticipants.idps,
      totalDamage: encounterParticipants.totalDamage,
      totalHealing: encounterParticipants.totalHealing,
    })
    .from(encounterParticipants)
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .innerJoin(players, eq(encounterParticipants.playerId, players.id))
    .leftJoin(servers, eq(players.serverId, servers.id))
    .where(and(encounterScope(bossId, serverId, mode, gear, week), EXACT_PARTICIPANT))
    .all()
    .map(withServerFaction);

  const byClass = new Map<string, typeof allParticipants>();
  for (const p of allParticipants) {
    const list = byClass.get(p.className) ?? [];
    list.push(p);
    byClass.set(p.className, list);
  }

  const result: Record<string, (typeof allParticipants[number] & { topBuffs: TopBuff[] })[]> = {};
  const capped = [...byClass.entries()].map(([className, list]) => [className, list.sort((a, b) => b.idps - a.idps).slice(0, TOP_N)] as const);
  const topBuffs = topBuffsByParticipant(
    capped.flatMap(([, list]) => list.map((p) => p.participantId)),
  );
  for (const [className, list] of capped) {
    result[className] = list.map((p) => ({ ...p, topBuffs: topBuffs.get(p.participantId) ?? [] }));
  }
  return result;
}

/** The iDPS of every counted row of one boss, per class, as a box plot: lowest, middle half, median, highest. */
export function classBoxes(bossId: number, serverId: number | null, mode: string | null = null, gear: GearRange | null = null, week: WeekInfo | null = null) {
  const rows = db
    .select({ className: encounterParticipants.className, idps: encounterParticipants.idps })
    .from(encounterParticipants)
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .where(and(encounterScope(bossId, serverId, mode, gear, week), EXACT_PARTICIPANT))
    .all();
  return boxesByClass(rows);
}

/** For a week-limited view: a class with fewer than MIN_RUNS rows keeps only its number of rows (a median of three runs is not shown). */
export function maskFewRuns(boxes: ReturnType<typeof classBoxes>) {
  return boxes.map((b) => (b.samples >= MIN_RUNS ? b : { className: b.className, samples: b.samples, tooFew: true as const }));
}

/**
 * Per class and skill name: the chain uses offered and taken (filled when the time axis was stored) and the sum and count of the skill levels of the characters
 * (the game's own list from their profile). Both are read from tables that already hold the numbers, so the page does not open a single time axis.
 */
function skillExtras(scope: SQL | undefined) {
  const extras = new Map<string, { chainOffered: number; chainTaken: number; levelSum: number; levelCount: number }>();
  const at = (className: string, skillId: number) => {
    const name = skillNameById(skillId);
    if (!name) {
      return null;
    }
    const key = `${className}\u0000${name}`;
    return extras.get(key) ?? extras.set(key, { chainOffered: 0, chainTaken: 0, levelSum: 0, levelCount: 0 }).get(key)!;
  };
  const chains = db
    .select({
      className: encounterParticipants.className,
      skillId: encounterChainUsage.skillId,
      offered: sql<number>`sum(${encounterChainUsage.offered})`,
      taken: sql<number>`sum(${encounterChainUsage.taken})`,
    })
    .from(encounterChainUsage)
    .innerJoin(encounterParticipants, eq(encounterChainUsage.participantId, encounterParticipants.id))
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .where(and(scope, EXACT_PARTICIPANT))
    .groupBy(encounterParticipants.className, encounterChainUsage.skillId)
    .all();
  for (const c of chains) {
    const e = at(c.className, c.skillId);
    if (e) {
      e.chainOffered += c.offered;
      e.chainTaken += c.taken;
    }
  }
  // the level of a skill in the character's own list: one json_each over the profiles of the rows in scope
  const levels = db.all<{ className: string; skillId: number; levelSum: number; n: number }>(sql`
    select ${encounterParticipants.className} as className, json_extract(j.value, '$.id') as skillId, sum(json_extract(j.value, '$.level')) as levelSum, count(*) as n
    from ${encounterParticipants}
    inner join ${encounters} on ${encounterParticipants.encounterId} = ${encounters.id}
    inner join ${playerProfiles} on ${playerProfiles.playerId} = ${encounterParticipants.playerId},
    json_each(unpack_json(${playerProfiles.skillsJson})) j
    where ${and(scope, EXACT_PARTICIPANT)} and ${playerProfiles.skillsJson} <> '[]' and json_extract(j.value, '$.level') > 0
    group by ${encounterParticipants.className}, json_extract(j.value, '$.id')`);
  for (const l of levels) {
    const e = at(l.className, l.skillId);
    if (e) {
      e.levelSum += l.levelSum;
      e.levelCount += l.n;
    }
  }
  return extras;
}

/** Per class and skill: in how many rows the skill was used, its hits, crit hits and damage - plus how many rows each class has. */
export function classSkills(bossId: number, serverId: number | null, mode: string | null = null, gear: GearRange | null = null, week: WeekInfo | null = null) {
  const scope = and(encounterScope(bossId, serverId, mode, gear, week), EXACT_PARTICIPANT);
  const skillRows = db
    .select({
      className: encounterParticipants.className,
      skill: encounterSkillUsage.skillName,
      runs: sql<number>`count(distinct ${encounterParticipants.id})`,
      hits: sql<number>`sum(${encounterSkillUsage.hits})`,
      critHits: sql<number>`sum(${encounterSkillUsage.critHits})`,
      damage: sql<number>`sum(${encounterSkillUsage.totalDamage})`,
    })
    .from(encounterSkillUsage)
    .innerJoin(encounterParticipants, eq(encounterSkillUsage.participantId, encounterParticipants.id))
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .where(and(scope, eq(encounterSkillUsage.isHeal, false)))
    .groupBy(encounterParticipants.className, encounterSkillUsage.skillName)
    .all();
  const rowCounts = db
    .select({ className: encounterParticipants.className, rows: count(encounterParticipants.id) })
    .from(encounterParticipants)
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .where(and(scope, sql`${encounterParticipants.totalDamage} > 0`))
    .groupBy(encounterParticipants.className)
    .all();
  return skillStatsByClass(skillRows, new Map(rowCounts.map((r) => [r.className, r.rows])), skillExtras(scope));
}

/** The game's icon and the names in every language of each skill (Aion 2: the stored name is the English one of the client). */
function withSkillArt(classes: ReturnType<typeof classSkills>) {
  return classes.map((c) => ({
    ...c,
    skills: c.skills.map((s) => ({ ...s, icon: skillIconByName(s.skill, c.className), names: skillNamesByName(s.skill, c.className) })),
  }));
}

/** How many fights of this boss in this scope have a known gear score (all of them: what the filter can work with). `values` = the gearValues already read, so the caller does not read them twice. */
export function gearCoverage(bossId: number | number[], serverId: number | null, mode: string | null = null, metric: Metric = "score", values?: number[]) {
  const scope = encounterScope(bossId, serverId, mode);
  const row = db
    .select({ runs: count(encounters.id), known: sql<number>`sum(case when ${knownGearCondition(metric)} then 1 else 0 end)` })
    .from(encounters)
    .where(scope)
    .get();
  return { runs: row?.runs ?? 0, known: row?.known ?? 0, edges: gearEdges(values ?? gearValues(bossId, serverId, mode, metric), metric) };
}

/** Every known value of the metric of the players of this boss's fights in this scope, a player once per fight (for the edges of the filter). */
export function gearValues(bossId: number | number[], serverId: number | null, mode: string | null, metric: Metric): number[] {
  const scope = encounterScope(bossId, serverId, mode);
  if (metric === "score") {
    return db
      .select({ v: playerProfiles.gearScore })
      .from(encounters)
      .innerJoin(encounterParticipants, eq(encounterParticipants.encounterId, encounters.id))
      .innerJoin(playerProfiles, eq(playerProfiles.playerId, encounterParticipants.playerId))
      .where(and(scope, sql`${playerProfiles.gearScore} > 0`))
      .all()
      .map((r) => r.v ?? 0);
  }
  const column = metric === "power" ? playerNcCharacter.combatPower : playerNcCharacter.itemLevel;
  return db
    .select({ v: column })
    .from(encounters)
    .innerJoin(encounterParticipants, eq(encounterParticipants.encounterId, encounters.id))
    .innerJoin(playerNcCharacter, eq(playerNcCharacter.playerId, encounterParticipants.playerId))
    .where(and(scope, sql`${column} > 0`))
    .all()
    .map((r) => r.v ?? 0);
}

/** The length in seconds of every fight of one boss in this scope, for the histogram of kill times (at most 5,000, the newest). */
export function fightDurations(bossId: number, serverId: number | null, mode: string | null = null, gear: GearRange | null = null, week: WeekInfo | null = null): number[] {
  return db
    .select({ seconds: encounters.durationSeconds })
    .from(encounters)
    .where(encounterScope(bossId, serverId, mode, gear, week))
    .orderBy(desc(encounters.id))
    .limit(5000)
    .all()
    .map((r) => r.seconds)
    .filter((v) => v > 0);
}

export type FightStats = {
  runCount: number;
  bestIdps: number | null;
  avgDurationSeconds: number | null;
};

/**
 * Best group iDPS, average kill time and run count across one or more bosses (a single boss for
 * the boss leaderboard, every non-trash boss of an instance for the instance overview) - scoped
 * the same way a leaderboard is (see selectServer): never merged across classic-Aion servers,
 * only ever the picked one or (Aion 2) explicitly combined. Empty beats wrong - a boss/instance
 * with no encounters yet reports null stats, never a fabricated zero.
 */
export function statsForBossIds(bossIds: number[], serverId: number | null, mode: string | null = null, gear: GearRange | null = null, week: WeekInfo | null = null): FightStats {
  if (bossIds.length === 0) {
    return { runCount: 0, bestIdps: null, avgDurationSeconds: null };
  }
  const scope = and(
    WHOLE_FIGHT,
    inArray(encounters.bossId, bossIds),
    serverId === null ? undefined : eq(encounters.serverId, serverId),
    mode === null ? undefined : eq(encounters.mode, mode),
    gearCondition(gear),
    week ? and(gte(encounters.startedAt, week.startsAt), lt(encounters.startedAt, week.endsBefore)) : undefined,
  );
  const row = db
    .select({
      runCount: count(encounters.id),
      bestIdps: sql<number | null>`max(case when ${EXACT_ENCOUNTER} then ${encounters.groupIDps} end)`,
      avgDurationSeconds: sql<number | null>`avg(${encounters.durationSeconds})`,
    })
    .from(encounters)
    .where(scope)
    .get();
  return {
    runCount: row?.runCount ?? 0,
    bestIdps: row?.bestIdps ?? null,
    avgDurationSeconds: row?.avgDurationSeconds ?? null,
  };
}

/** Same server list as serversWithEncounters, generalized to several bosses at once - what an
 * instance-level stats request offers as server tabs (see instances.ts /api/instances/:id/stats). */
export function serversWithEncountersForBossIds(bossIds: number[]) {
  if (bossIds.length === 0) {
    return [];
  }
  return db
    .select({
      id: servers.id,
      name: servers.displayName,
      slug: serverCatalog.slug,
      encounterCount: count(encounters.id),
    })
    .from(encounters)
    .innerJoin(servers, eq(encounters.serverId, servers.id))
    .leftJoin(serverCatalog, eq(serverCatalog.name, servers.displayName))
    .where(and(inArray(encounters.bossId, bossIds), WHOLE_FIGHT))
    .groupBy(servers.id)
    .orderBy(desc(count(encounters.id)))
    .all();
}

/** Wipe-mechanics reference for a boss: its own rows plus the dungeon-wide rules of its instance. */
export function mechanicsFor(bossId: number, instanceId: number) {
  const rows = db
    .select()
    .from(bossMechanics)
    .where(or(eq(bossMechanics.bossId, bossId), eq(bossMechanics.instanceId, instanceId)))
    .orderBy(asc(bossMechanics.sortOrder))
    .all();
  return {
    instanceWide: rows.filter((r) => r.bossId === null),
    mechanics: rows.filter((r) => r.bossId === bossId),
  };
}

export function npcIdsFor(bossId: number): number[] {
  return db.select({ npcId: bossNpcIds.npcId }).from(bossNpcIds).where(eq(bossNpcIds.bossId, bossId)).all().map((r) => r.npcId);
}

/**
 * Picks the server a leaderboard shows: an explicit serverId, else an explicit catalog slug
 * (`?server=origin-aion`, the URL form), else the busiest server for this boss. Per the user,
 * different servers' gear standards are incomparable, so there is never an "all servers" merge -
 * only ever exactly one server's ranking, with the others offered as alternatives.
 */
export function selectServer(
  list: ReturnType<typeof serversWithEncounters>,
  query: { serverId?: string; server?: string },
): { id: number } | null | "invalid" {
  if (query.serverId !== undefined) {
    const id = Number(query.serverId);
    return Number.isInteger(id) ? { id } : "invalid";
  }
  if (query.server !== undefined) {
    const hit = list.find((s) => s.slug === query.server);
    return hit ? { id: hit.id } : null;
  }
  return list[0] ? { id: list[0].id } : null;
}

export async function bossRoutes(app: FastifyInstance) {
  app.get<{ Params: { id: string }; Querystring: { serverId?: string; server?: string; game?: string; mode?: string; gear?: string } }>(
    "/api/bosses/:id/leaderboard",
    jsonAnswerCache(60_000),
    async (request, reply) => {
      const game = gameFromQuery(request.query.game, reply);
      if (game === null) {
        return;
      }
      const found = findBoss(request.params.id, game);
      if (!found) {
        return reply.status(404).send({ error: "boss_not_found" });
      }
      const boss = found.boss;

      const bossResponse = {
        id: boss.id,
        name: boss.name,
        nameEn: boss.nameEn,
        slug: boss.slug,
        game: found.game,
        instanceId: boss.instanceId,
        instanceSlug: found.instanceSlug,
        instanceName: found.instanceName,
        instanceNameEn: found.instanceNameEn,
        isSolo: boss.isSolo,
        lootRules: boss.lootRules,
        hasMechanics: mechanicsFor(boss.id, boss.instanceId).mechanics.length > 0,
        instanceCategory: found.instanceCategory,
      };
      // Bosses with difficulty steps (Nightmare stages ...) rank each step on its own: the requested
      // step, else the one with the most runs, else the first.
      const modes = modesFor(boss.id, found.instanceCategory, found.instanceSlug);
      const requested = request.query.mode === UNKNOWN_MODE ? "" : request.query.mode;
      const mode =
        modes.length === 0
          ? null
          : modes.find((m) => m.mode === requested)?.mode ?? [...modes].sort((a, b) => b.runs - a.runs)[0].mode;
      const serverList = serversWithEncounters(boss.id);
      // Aion 2 runs official, same-standard servers and its groups can span them, so its
      // ranking is one list across every server unless one is asked for explicitly. Classic
      // retired classic Aion's servers are never merged (see selectServer).
      const explicitServer = request.query.serverId !== undefined || request.query.server !== undefined;
      const combined = found.game === "aion2" && !explicitServer;
      const selected = combined ? null : selectServer(serverList, request.query);
      if (selected === "invalid") {
        return reply.status(400).send({ error: "missing_or_invalid_server_id" });
      }

      if (selected === null && !combined) {
        return reply.send({
          boss: bossResponse,
          servers: serverList,
          selectedServerId: null,
          combined: false,
          modes,
          selectedMode: mode,
          topGroups: [],
          topByClass: {},
          stats: statsForBossIds([boss.id], null, mode),
        });
      }
      const scope = combined ? null : selected!.id;
      const gear = parseGearRange(request.query.gear);
      const stats = statsForBossIds([boss.id], scope, mode, gear);
      const gearInfo = { ...gearCoverage(boss.id, scope, mode), selected: gear?.metric === undefined ? gear : null };
      const powerInfo = { ...gearCoverage(boss.id, scope, mode, "power"), selected: gear?.metric === "power" ? gear : null };
      const levelInfo = { ...gearCoverage(boss.id, scope, mode, "level"), selected: gear?.metric === "level" ? gear : null };

      // Per the user: a real group fight and a solo practice target (e.g. Training Dummy) rank
      // completely differently - one boss is never both, so only the query the page actually
      // needs runs. isSolo is manually curated (see README), same pattern as isTrashMob.
      if (boss.isSolo) {
        return reply.send({ boss: bossResponse, servers: serverList, selectedServerId: scope, combined, modes, selectedMode: mode, topGroups: [], topByClass: topByClass(boss.id, scope, found.game, mode, gear), stats, gear: gearInfo, power: powerInfo, level: levelInfo });
      }
      return reply.send({ boss: bossResponse, servers: serverList, selectedServerId: scope, combined, modes, selectedMode: mode, topGroups: topGroups(boss.id, scope, found.game, mode, gear), topByClass: {}, stats, gear: gearInfo, power: powerInfo, level: levelInfo });
    },
  );

  // Statistics view of the boss page: the spread of the iDPS per class (box plot) and the top 10 of each class. Scoped like the leaderboard.
  app.get<{ Params: { id: string }; Querystring: { serverId?: string; server?: string; game?: string; mode?: string; gear?: string; week?: string } }>(
    "/api/bosses/:id/stats",
    jsonAnswerCache(60_000),
    async (request, reply) => {
      const game = gameFromQuery(request.query.game, reply);
      if (game === null) {
        return;
      }
      const found = findBoss(request.params.id, game);
      if (!found) {
        return reply.status(404).send({ error: "boss_not_found" });
      }
      const boss = found.boss;
      const mode = request.query.mode === undefined ? null : request.query.mode === UNKNOWN_MODE ? "" : request.query.mode;
      const explicitServer = request.query.serverId !== undefined || request.query.server !== undefined;
      let scope: number | null = null;
      if (!(found.game === "aion2" && !explicitServer)) {
        const selected = selectServer(serversWithEncounters(boss.id), request.query);
        if (selected === "invalid") {
          return reply.status(400).send({ error: "missing_or_invalid_server_id" });
        }
        if (selected === null) {
          return reply.send({ boxes: [], durations: [], topByClass: {} });
        }
        scope = selected.id;
      }
      const gear = parseGearRange(request.query.gear);
      // ?week=last|current limits the figures to one calendar week (the "period" filter of the statistics page); anything else is all time.
      const week = weekFromFilter(request.query.week);
      return reply.send({
        week: week ? { key: week.key, from: week.from, to: week.to, minRuns: MIN_RUNS } : null,
        boxes: week ? maskFewRuns(classBoxes(boss.id, scope, mode, gear, week)) : classBoxes(boss.id, scope, mode, gear),
        durations: fightDurations(boss.id, scope, mode, gear, week),
        topByClass: topByClass(boss.id, scope, found.game, mode, gear, week),
        skills: found.game === "aion2" ? withSkillArt(classSkills(boss.id, scope, mode, gear, week)) : classSkills(boss.id, scope, mode, gear, week),
        gear: { ...gearCoverage(boss.id, scope, mode), selected: gear?.metric === undefined ? gear : null },
        power: { ...gearCoverage(boss.id, scope, mode, "power"), selected: gear?.metric === "power" ? gear : null },
        level: { ...gearCoverage(boss.id, scope, mode, "level"), selected: gear?.metric === "level" ? gear : null },
      });
    },
  );

  // Curated wipe-mechanics reference (see schema.ts bossMechanics) - facts derived from game data
  // plus our own prose; a row with an empty action is still "being written".
  app.get<{ Params: { id: string }; Querystring: { game?: string } }>("/api/bosses/:id/mechanics", async (request, reply) => {
    const game = gameFromQuery(request.query.game, reply);
    if (game === null) {
      return;
    }
    const found = findBoss(request.params.id, game);
    if (!found) {
      return reply.status(404).send({ error: "boss_not_found" });
    }
    const { instanceWide, mechanics } = mechanicsFor(found.boss.id, found.boss.instanceId);
    return reply.send({
      boss: {
        id: found.boss.id,
        name: found.boss.name,
        nameEn: found.boss.nameEn,
        slug: found.boss.slug,
        instanceSlug: found.instanceSlug,
        instanceName: found.instanceName,
        instanceNameEn: found.instanceNameEn,
        npcIds: npcIdsFor(found.boss.id),
        source: found.boss.source,
      },
      instanceWide,
      mechanics,
    });
  });
}
