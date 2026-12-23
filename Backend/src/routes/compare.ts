import { ownSkillRows, skillIconByName, skillNamesByName } from "../profile.js";
import { and, asc, avg, count, desc, eq, max, ne } from "drizzle-orm";
import type { FastifyInstance } from "fastify";
import { db } from "../db/client.js";
import { bosses, encounterParticipants, encounterSkillUsage, encounters, instances, players, servers } from "../db/schema.js";
import { EXACT_PARTICIPANT, WHOLE_FIGHT } from "../estimated.js";
import { findBoss } from "./bosses.js";
import { gameFromQuery } from "./instances.js";
import { z } from "zod";
import { limitField, readQuery } from "../query.js";

// The comparison pages (runs side by side, two players on one boss) are built from the pickers'
// lists below plus /api/compare/players. Comparing two runs needs nothing new - the page loads
// /api/encounters/:id twice.

// Pets/summons are stored as participants with className "?" (see encounterPage in seo/pages.ts):
// never a person to compare with.
const REAL_PLAYER = ne(encounterParticipants.className, "?");
// Everything that ranks or averages damage only sees rows with real figures (see estimated.ts).
const REAL_EXACT = and(REAL_PLAYER, EXACT_PARTICIPANT);
// Everything that picks a "best" or averages also leaves out partial fights (see WHOLE_FIGHT); needs encounters joined.
const RANKED = and(REAL_EXACT, WHOLE_FIGHT);

function parseId(raw: unknown): number | null {
  const n = Number(raw);
  return Number.isInteger(n) && n > 0 ? n : null;
}

/** One player's own results on one boss: how many fights, their best/average, and the best fight itself. */
function playerOnBoss(playerId: number, bossId: number) {
  const player = db
    .select({ id: players.id, name: players.name, guild: players.guild, serverName: servers.displayName, deletedAt: players.deletedAt })
    .from(players)
    .leftJoin(servers, eq(players.serverId, servers.id))
    .where(eq(players.id, playerId))
    .get();
  if (!player || player.deletedAt !== null) {
    return null;
  }

  const scope = and(eq(encounterParticipants.playerId, playerId), eq(encounters.bossId, bossId), RANKED);
  const totals = db
    .select({
      runs: count(),
      avgIdps: avg(encounterParticipants.idps),
      avgDamage: avg(encounterParticipants.totalDamage),
      avgCrit: avg(encounterParticipants.critRatePercent),
      avgHps: avg(encounterParticipants.hps),
      // null where no run of this player carries a combat power (older clients)
      avgCombatPower: avg(encounterParticipants.combatPower),
    })
    .from(encounterParticipants)
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .where(scope)
    .get();
  if (!totals || totals.runs === 0) {
    return null;
  }

  const best = db
    .select({
      participantId: encounterParticipants.id,
      encounterId: encounters.id,
      startedAt: encounters.startedAt,
      durationSeconds: encounters.durationSeconds,
      groupIDps: encounters.groupIDps,
      className: encounterParticipants.className,
      faction: encounterParticipants.faction,
      totalDamage: encounterParticipants.totalDamage,
      dps: encounterParticipants.dps,
      idps: encounterParticipants.idps,
      totalHealing: encounterParticipants.totalHealing,
      hps: encounterParticipants.hps,
      critRatePercent: encounterParticipants.critRatePercent,
      combatPower: encounterParticipants.combatPower,
    })
    .from(encounterParticipants)
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .where(scope)
    .orderBy(desc(encounterParticipants.idps), desc(encounters.startedAt))
    .get()!;

  const rawSkills = db
    .select({
      skillName: encounterSkillUsage.skillName,
      hits: encounterSkillUsage.hits,
      critHits: encounterSkillUsage.critHits,
      totalDamage: encounterSkillUsage.totalDamage,
      minHit: encounterSkillUsage.minHit,
      maxHit: encounterSkillUsage.maxHit,
      isHeal: encounterSkillUsage.isHeal,
    })
    .from(encounterSkillUsage)
    .where(and(eq(encounterSkillUsage.participantId, best.participantId), eq(encounterSkillUsage.isHeal, false)))
    .orderBy(desc(encounterSkillUsage.totalDamage))
    .all();
  // Own-class skills only (effects folded in), with the game's icon and every language's name.
  const skills = ownSkillRows(best.className, rawSkills).map((s) => ({
    ...s,
    icon: skillIconByName(s.skillName, best.className),
    names: skillNamesByName(s.skillName, best.className),
  }));

  return {
    player,
    runs: totals.runs,
    averages: {
      idps: Number(totals.avgIdps ?? 0),
      totalDamage: Number(totals.avgDamage ?? 0),
      critRatePercent: Number(totals.avgCrit ?? 0),
      hps: Number(totals.avgHps ?? 0),
      combatPower: totals.avgCombatPower == null ? null : Math.round(Number(totals.avgCombatPower)),
    },
    best,
    skills,
  };
}

export async function compareRoutes(app: FastifyInstance) {
  // Picker for "compare with another run": the boss's fights with everyone who played in them.
  //   sort   newest (default) | fastest | idps
  //   group  encounter id: only fights with exactly the same real players as that fight ("my group")
  //   player player id: only fights this player took part in
  //   exclude encounter id left out of the list (the fight the page is comparing from)
  // The group and player filters run before the limit, so a rarely played group is not cut off by 60 newer fights.
  app.get<{ Params: { id: string }; Querystring: { game?: string; limit?: string; sort?: string; group?: string; player?: string; exclude?: string } }>("/api/bosses/:id/runs", async (request, reply) => {
    const game = gameFromQuery(request.query.game, reply);
    if (game === null) {
      return;
    }
    const found = findBoss(request.params.id, game);
    if (!found) {
      return reply.status(404).send({ error: "boss_not_found" });
    }
    const limit = readQuery(z.object({ limit: limitField(40, 100) }), request.query, reply)?.limit;
    if (limit === undefined) {
      return;
    }

    const rows = db
      .select({
        encounterId: encounters.id,
        startedAt: encounters.startedAt,
        durationSeconds: encounters.durationSeconds,
        groupIDps: encounters.groupIDps,
        mode: encounters.mode,
        isPartial: encounters.isPartial,
      })
      .from(encounters)
      .where(eq(encounters.bossId, found.boss.id))
      .all();

    // Everyone who stood in these fights, strongest first; pets and summons (class "?") are no group members.
    const memberRows = db
      .select({
        encounterId: encounterParticipants.encounterId,
        playerId: encounterParticipants.playerId,
        playerName: players.name,
        className: encounterParticipants.className,
        idps: encounterParticipants.idps,
      })
      .from(encounterParticipants)
      .innerJoin(players, eq(encounterParticipants.playerId, players.id))
      .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
      .where(and(eq(encounters.bossId, found.boss.id), REAL_PLAYER))
      .orderBy(desc(encounterParticipants.totalDamage))
      .all();
    const membersByRun = new Map<number, { playerId: number; playerName: string; className: string; idps: number }[]>();
    for (const m of memberRows) {
      const list = membersByRun.get(m.encounterId) ?? [];
      list.push({ playerId: m.playerId, playerName: m.playerName, className: m.className, idps: m.idps });
      membersByRun.set(m.encounterId, list);
    }

    const excluded = parseId(request.query.exclude);
    let wanted = excluded === null ? rows : rows.filter((r) => r.encounterId !== excluded);
    const groupOf = parseId(request.query.group);
    if (groupOf !== null) {
      const reference = new Set((membersByRun.get(groupOf) ?? []).map((m) => m.playerId));
      if (reference.size > 0) {
        wanted = wanted.filter((r) => {
          const members = membersByRun.get(r.encounterId) ?? [];
          return members.length === reference.size && members.every((m) => reference.has(m.playerId));
        });
      }
    }
    const playerId = parseId(request.query.player);
    if (playerId !== null) {
      wanted = wanted.filter((r) => (membersByRun.get(r.encounterId) ?? []).some((m) => m.playerId === playerId));
    }

    const byStart = (a: { startedAt: string | Date | number }, b: { startedAt: string | Date | number }) => String(b.startedAt).localeCompare(String(a.startedAt));
    if (request.query.sort === "fastest") {
      // A fight without a duration cannot be the fastest.
      wanted = wanted.filter((r) => r.durationSeconds > 0).sort((a, b) => a.durationSeconds - b.durationSeconds || byStart(a, b));
    } else if (request.query.sort === "idps") {
      wanted = wanted.sort((a, b) => b.groupIDps - a.groupIDps || byStart(a, b));
    } else {
      wanted = wanted.sort(byStart);
    }

    const runs = wanted.slice(0, limit).map((r) => ({ ...r, members: membersByRun.get(r.encounterId) ?? [] }));
    return reply.send({ boss: { id: found.boss.id, name: found.boss.name, nameEn: found.boss.nameEn, slug: found.boss.slug }, total: wanted.length, runs });
  });

  // Step 1 of the player comparison: every boss this player has data for.
  app.get<{ Params: { id: string } }>("/api/players/:id/bosses", async (request, reply) => {
    const playerId = parseId(request.params.id);
    if (playerId === null) {
      return reply.status(400).send({ error: "invalid_player_id" });
    }
    const rows = db
      .select({
        bossId: bosses.id,
        bossName: bosses.name,
        bossNameEn: bosses.nameEn,
        bossSlug: bosses.slug,
        instanceName: instances.name,
        instanceNameEn: instances.nameEn,
        runs: count(),
        bestIdps: max(encounterParticipants.idps),
      })
      .from(encounterParticipants)
      .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
      .innerJoin(bosses, eq(encounters.bossId, bosses.id))
      .innerJoin(instances, eq(bosses.instanceId, instances.id))
      .where(and(eq(encounterParticipants.playerId, playerId), RANKED))
      .groupBy(bosses.id)
      .orderBy(asc(instances.name), asc(bosses.name))
      .all();
    return reply.send(rows);
  });

  // Step 2: the other players who have data for that boss (the first player excluded).
  app.get<{ Params: { id: string }; Querystring: { game?: string; exclude?: string } }>("/api/bosses/:id/players", async (request, reply) => {
    const game = gameFromQuery(request.query.game, reply);
    if (game === null) {
      return;
    }
    const found = findBoss(request.params.id, game);
    if (!found) {
      return reply.status(404).send({ error: "boss_not_found" });
    }
    const exclude = parseId(request.query.exclude);

    const rows = db
      .select({
        playerId: players.id,
        name: players.name,
        guild: players.guild,
        serverName: servers.displayName,
        runs: count(),
        bestIdps: max(encounterParticipants.idps),
      })
      .from(encounterParticipants)
      .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
      .innerJoin(players, eq(encounterParticipants.playerId, players.id))
      .leftJoin(servers, eq(players.serverId, servers.id))
      .where(and(eq(encounters.bossId, found.boss.id), RANKED, exclude === null ? undefined : ne(players.id, exclude)))
      .groupBy(players.id)
      .orderBy(desc(max(encounterParticipants.idps)))
      .limit(300)
      .all();

    // The class a player used for their best fight - one extra lookup per row would be 300 queries,
    // so the (small) page of class names is resolved from the most recent row per player instead.
    const classes = new Map<number, string>();
    for (const row of db
      .select({ playerId: encounterParticipants.playerId, className: encounterParticipants.className })
      .from(encounterParticipants)
      .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
      .where(and(eq(encounters.bossId, found.boss.id), RANKED))
      .orderBy(asc(encounters.startedAt))
      .all()) {
      classes.set(row.playerId, row.className);
    }
    return reply.send(rows.map((r) => ({ ...r, className: classes.get(r.playerId) ?? null })));
  });

  // The comparison itself: both players' results on one boss, best fight and averages.
  app.get<{ Querystring: { a?: string; b?: string; boss?: string; game?: string } }>("/api/compare/players", async (request, reply) => {
    const game = gameFromQuery(request.query.game, reply);
    if (game === null) {
      return;
    }
    const a = parseId(request.query.a);
    const b = parseId(request.query.b);
    if (a === null || b === null || request.query.boss === undefined) {
      return reply.status(400).send({ error: "missing_parameters" });
    }
    const found = findBoss(request.query.boss, game);
    if (!found) {
      return reply.status(404).send({ error: "boss_not_found" });
    }

    const left = playerOnBoss(a, found.boss.id);
    const right = playerOnBoss(b, found.boss.id);
    if (!left || !right) {
      return reply.status(404).send({ error: "no_data_for_boss" });
    }
    return reply.send({
      boss: { id: found.boss.id, name: found.boss.name, nameEn: found.boss.nameEn, slug: found.boss.slug, instanceName: found.instanceName },
      a: left,
      b: right,
    });
  });
}
