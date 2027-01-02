import { guildSlugOf } from "../guilds.js";
import { factionOfServerName, withServerFaction } from "../factions.js";
import { and, desc, eq, inArray, isNull, like, max } from "drizzle-orm";
import type { FastifyInstance } from "fastify";
import { db } from "../db/client.js";
import { bosses, encounterParticipants, encounters, instances, playerPortraits, playerProfiles, players, servers } from "../db/schema.js";
import { AION2_CLASS_BY_ID } from "../constants.js";
import { EXACT_PARTICIPANT, WHOLE_FIGHT } from "../estimated.js";
import { normalizeName } from "../matching/roster.js";
import { gameFromQuery } from "./instances.js";
import type { Game } from "../constants.js";
import { buildCharacterView, buildProfileView, factionFromFights } from "../profile.js";
import { serverOfName } from "../content/aion2Servers.js";
import { shardOf } from "../ncMatch.js";
import { dataVersion, portraitFile, portraitUrlFor, refreshViewed } from "../portraitService.js";
import { arcanaOf, itemTipOf, ncLangOf } from "../ncItems.js";
import { readFile } from "node:fs/promises";
import { parseIdOrSlug } from "../seo/slug.js";
import { cached } from "../seo/cache.js";
import { addNcPlayer, candidatePortrait, cleanName, NcSearchBusy, searchNcPlayers } from "../ncPlayerSearch.js";
import { matchEnabled } from "../ncMatch.js";
import { z } from "zod";
import { limitField, optionalIntField, readQuery } from "../query.js";

/**
 * Each player's own single best fight (highest iDPS), ranked - the homepage's "top players"
 * widget. Per the user, classic-Aion servers are never comparable (different gear standards), so
 * this only ever runs scoped to one explicit server there; Aion 2's official servers share one
 * standard and are combined by default (serverId null) - same rule bosses.ts's leaderboard
 * already follows, just applied to a query that spans every boss instead of one.
 *
 * No window function: GROUP BY + MAX already gives the top N (playerId, bestIdps) pairs in one
 * query, and a second per-player lookup (N is always small, 5-10) finds which real fight achieved
 * it - the same "small N, one extra query per row" shape topGroups already uses for its roster.
 */
export function topPlayersOverall(game: Game, serverId: number | null, limit: number) {
  const scope = serverId === null ? and(eq(instances.game, game), EXACT_PARTICIPANT, WHOLE_FIGHT) : and(eq(instances.game, game), eq(encounters.serverId, serverId), EXACT_PARTICIPANT, WHOLE_FIGHT);

  const bestPerPlayer = db
    .select({ playerId: encounterParticipants.playerId, bestIdps: max(encounterParticipants.idps) })
    .from(encounterParticipants)
    .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
    .innerJoin(bosses, eq(encounters.bossId, bosses.id))
    .innerJoin(instances, eq(bosses.instanceId, instances.id))
    .where(scope)
    .groupBy(encounterParticipants.playerId)
    .orderBy(desc(max(encounterParticipants.idps)))
    .limit(limit)
    .all();

  return bestPerPlayer
    .filter((row): row is { playerId: number; bestIdps: number } => row.bestIdps !== null)
    .map(({ playerId, bestIdps }) => {
      // Ties (or a rounding-equal idps from two different fights) resolve to the most recent one.
      const row = db
        .select({
          encounterId: encounters.id,
          playerName: players.name,
          serverName: servers.displayName,
          className: encounterParticipants.className,
          idps: encounterParticipants.idps,
          bossName: bosses.name,
          bossNameEn: bosses.nameEn,
          bossSlug: bosses.slug,
          mode: encounters.mode,
          instanceName: instances.name,
          instanceNameEn: instances.nameEn,
          instanceSlug: instances.slug,
          instanceCategory: instances.category,
          startedAt: encounters.startedAt,
        })
        .from(encounterParticipants)
        .innerJoin(players, eq(encounterParticipants.playerId, players.id))
        .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
        .innerJoin(bosses, eq(encounters.bossId, bosses.id))
        .innerJoin(instances, eq(bosses.instanceId, instances.id))
        .leftJoin(servers, eq(encounters.serverId, servers.id))
        .where(and(eq(encounterParticipants.playerId, playerId), eq(encounterParticipants.idps, bestIdps), EXACT_PARTICIPANT, WHOLE_FIGHT))
        .orderBy(desc(encounters.startedAt))
        .get();
      return row;
    })
    .filter((row) => row !== undefined);
}

export async function playerRoutes(app: FastifyInstance) {
  app.get<{ Querystring: { game?: string; serverId?: string; limit?: string } }>("/api/players/top", async (request, reply) => {
    const game = gameFromQuery(request.query.game, reply);
    if (game === null) {
      return;
    }
    const asked = readQuery(z.object({ limit: limitField(5, 20), serverId: optionalIntField("invalid_server_id") }), request.query, reply);
    if (asked === null) {
      return;
    }
    const { limit } = asked;

    const serverId = asked.serverId ?? null;

    // The ranking scans every participant row; the homepage asks for it on each visit. Kept for a minute (an accepted upload clears it anyway).
    const json = cached(`players:top:${game}:${serverId}:${limit}`, 60_000, () => JSON.stringify(topPlayersOverall(game, serverId, limit)));
    return reply.type("application/json; charset=utf-8").send(json);
  });

  // serverId narrows the search when given; without it, results span every server, which is why
  // each row now carries its own serverId/serverName - a name search across servers legitimately
  // can turn up two unrelated people who happen to share a name, and the caller needs to be able
  // to tell them apart rather than silently picking one.
  app.get<{ Querystring: { q?: string; serverId?: string; game?: string } }>("/api/players/search", async (request, reply) => {
    const query = (request.query.q ?? "").trim();
    if (query.length === 0) {
      return reply.send([]);
    }

    const serverId = Number(request.query.serverId);
    // Exact match only (case-insensitive): no wildcards, no partial names, so "%" lists nobody.
    const nameFilter = eq(players.nameNormalized, normalizeName(query));
    // Players have no game column of their own; the server they belong to does, by its fingerprint:
    // clients file everything under "aion2:<server>". Rows of the retired classic-Aion version
    // ("<ip>:<port>") are never returned. Matches players found through a profile upload as much as
    // through a boss fight.
    const gameFilter = like(servers.fingerprint, "aion2:%");
    const alive = isNull(players.deletedAt);
    const scope = Number.isInteger(serverId) ? and(nameFilter, eq(players.serverId, serverId), gameFilter, alive) : and(nameFilter, gameFilter, alive);

    const rows = db
      .select({
        id: players.id,
        slug: players.slug,
        name: players.name,
        guild: players.guild,
        serverId: players.serverId,
        serverName: servers.displayName,
        serverFingerprint: servers.fingerprint,
        faction: players.faction,
      })
      .from(players)
      .leftJoin(servers, eq(players.serverId, servers.id))
      .where(scope)
      .limit(20)
      .all();
    // what the result cards show besides the name: faction, class and level (from the profile, when we have one) and the portrait when it is already there (never fetched for a search)
    return reply.send(
      rows.map((row) => {
        const profile = db.select({ level: playerProfiles.level, classId: playerProfiles.classId }).from(playerProfiles).where(eq(playerProfiles.playerId, row.id)).get();
        const portrait = db.select({ status: playerPortraits.status, fetchedAt: playerPortraits.fetchedAt }).from(playerPortraits).where(eq(playerPortraits.playerId, row.id)).get();
        return {
          ...row,
          faction: row.faction || factionOfServerName(row.serverName) || null,
          level: profile?.level ?? null,
          className: profile?.classId != null ? (AION2_CLASS_BY_ID[profile.classId] ?? null) : null,
          portraitUrl: portrait?.status === "ok" ? `/api/players/${row.id}/portrait?v=${portrait.fetchedAt}` : null,
        };
      }),
    );
  });

  // Characters of that name NC lists and we do not hold yet (the search page offers them under the local hits). One NC search per name every ten minutes, whoever asks.
  app.get<{ Querystring: { q?: string } }>("/api/players/nc-search", { config: { rateLimit: { max: 20, timeWindow: "1 minute" } } }, async (request, reply) => {
    const name = cleanName(request.query.q);
    if (name === null || !matchEnabled()) {
      return reply.send({ candidates: [], incomplete: false });
    }
    try {
      return reply.send(await searchNcPlayers(name));
    } catch (error) {
      return reply.status(error instanceof NcSearchBusy ? 503 : 502).send({ error: error instanceof NcSearchBusy ? "nc_busy" : "nc_unavailable" });
    }
  });

  // The portrait of a character the search listed, fetched from NC by us (the visitor's browser never talks to NC) and kept for an hour.
  app.get<{ Querystring: { serverId?: string; name?: string } }>("/api/players/nc-portrait", { config: { rateLimit: { max: 200, timeWindow: "1 minute" } } }, async (request, reply) => {
    const name = cleanName(request.query.name);
    const serverId = Number(request.query.serverId);
    if (name === null || !Number.isInteger(serverId) || !matchEnabled()) {
      return reply.status(404).send();
    }
    try {
      const bytes = await candidatePortrait(serverId, name);
      if (!bytes) {
        return reply.status(404).send();
      }
      return reply.type(bytes[0] === 0xff ? "image/jpeg" : "image/png").header("Cache-Control", "public, max-age=3600").send(bytes);
    } catch {
      return reply.status(404).send();
    }
  });

  // The visitor picked one of those characters: NC is asked about exactly that one, then it is filed as a player and its profile page opens.
  app.post<{ Body: { name?: unknown; serverId?: unknown } }>("/api/players/nc-add", { config: { rateLimit: { max: 30, timeWindow: "1 hour" } } }, async (request, reply) => {
    const name = cleanName(request.body?.name);
    const serverId = Number(request.body?.serverId);
    if (name === null || !Number.isInteger(serverId) || !matchEnabled()) {
      return reply.status(400).send({ error: "invalid_request" });
    }
    try {
      const added = await addNcPlayer(name, serverId);
      if (!added) {
        return reply.status(404).send({ error: "not_found_at_nc" });
      }
      const row = db.select({ id: players.id, slug: players.slug }).from(players).where(eq(players.id, added.playerId)).get();
      return reply.send({ id: row?.id ?? added.playerId, slug: row?.slug ?? null, created: added.created });
    } catch (error) {
      return reply.status(error instanceof NcSearchBusy ? 503 : 502).send({ error: error instanceof NcSearchBusy ? "nc_busy" : "nc_unavailable" });
    }
  });

  app.get<{ Params: { id: string } }>("/api/players/:id", async (request, reply) => {
    const key = parseIdOrSlug(request.params.id);
    if (!key) {
      return reply.status(400).send({ error: "invalid_player_id" });
    }

    const player = db
      .select({
        id: players.id,
        slug: players.slug,
        name: players.name,
        guild: players.guild,
        faction: players.faction,
        serverId: players.serverId,
        serverName: servers.displayName,
        serverFingerprint: servers.fingerprint,
        deletedAt: players.deletedAt,
      })
      .from(players)
      .leftJoin(servers, eq(players.serverId, servers.id))
      .where("id" in key ? eq(players.id, key.id) : eq(players.slug, key.slug))
      .get();
    if (!player || player.deletedAt !== null) {
      return reply.status(404).send({ error: "player_not_found" });
    }
    const playerId = player.id;

    const history = db
      .select({
        participantId: encounterParticipants.id,
        encounterId: encounters.id,
        bossId: bosses.id,
        bossName: bosses.name,
        instanceName: instances.name,
        instanceCategory: instances.category,
        mode: encounters.mode,
        startedAt: encounters.startedAt,
        isPartial: encounters.isPartial,
        className: encounterParticipants.className,
        faction: encounterParticipants.faction,
        totalDamage: encounterParticipants.totalDamage,
        idps: encounterParticipants.idps,
        estimated: encounterParticipants.estimated,
        critRatePercent: encounterParticipants.critRatePercent,
      })
      .from(encounterParticipants)
      .innerJoin(encounters, eq(encounterParticipants.encounterId, encounters.id))
      .innerJoin(bosses, eq(encounters.bossId, bosses.id))
      .innerJoin(instances, eq(bosses.instanceId, instances.id))
      .where(eq(encounterParticipants.playerId, playerId))
      .orderBy(desc(encounters.startedAt))
      .all()
      .map((run) => withServerFaction({ ...run, playerSlug: player.slug, serverName: player.serverName }));

    // The group of every fight on the list (the other players in it, strongest first), keyed by encounter: the runs tab shows it per run.
    const party: Record<number, { id: number; name: string; slug: string | null; className: string | null; deleted: boolean }[]> = {};
    const encounterIds = history.map((h) => h.encounterId);
    for (let i = 0; i < encounterIds.length; i += 500) {
      const rows = db
        .select({ encounterId: encounterParticipants.encounterId, id: players.id, name: players.name, slug: players.slug, className: encounterParticipants.className, deletedAt: players.deletedAt })
        .from(encounterParticipants)
        .innerJoin(players, eq(encounterParticipants.playerId, players.id))
        .where(inArray(encounterParticipants.encounterId, encounterIds.slice(i, i + 500)))
        .orderBy(desc(encounterParticipants.idps))
        .all();
      for (const { encounterId, deletedAt, ...member } of rows) {
        (party[encounterId] ??= []).push({ ...member, deleted: deletedAt !== null });
      }
    }

    const guildSlug = player.guild && player.serverId !== null
      ? guildSlugOf(player.serverId, player.guild)
      : null;
    const version = dataVersion(playerId); // read before the data: a fetch that ends in between makes the page look once more, never once too little
    const profile = buildProfileView(playerId);
    // Official portrait (all players on servers of a region NC can search; fetched in the background, null until it is there).
    const portraitUrl = serverOfName(player.serverName) ? portraitUrlFor(playerId) : null;
    // Character window data from the player's own client and/or NC's official page (fetched in the background together with the
    // portrait). Also there for players without any profile; the profile carries the same fields when it exists.
    const character = buildCharacterView(playerId);
    return reply.send({
      player: { id: player.id, slug: player.slug, name: player.name, guild: player.guild, faction: player.faction, serverId: player.serverId, serverName: player.serverName, serverFingerprint: player.serverFingerprint, guildSlug, portraitUrl },
      version,
      character,
      history,
      party,
      profile: profile ? { ...profile, faction: (profile.faction || factionOfServerName(player.serverName)) as typeof profile.faction, portraitUrl } : profile,
    });
  });

  // Somebody is looking at this profile (pages/profile.js sends this after the first use of the mouse, a finger or the keyboard): it is fetched from NC again now.
  // The answer and the GET tell the version of the stored data; the page reads the profile again when it changes.
  app.post<{ Params: { id: string } }>("/api/players/:id/refresh", { config: { rateLimit: { max: 60, timeWindow: "1 minute" } } }, async (request, reply) => {
    const id = Number(request.params.id);
    const player = Number.isInteger(id)
      ? db.select({ name: players.name, faction: players.faction, deletedAt: players.deletedAt, serverName: servers.displayName }).from(players).leftJoin(servers, eq(players.serverId, servers.id)).where(eq(players.id, id)).get()
      : undefined;
    if (!player || player.deletedAt !== null) {
      return reply.status(404).send({ error: "player_not_found" });
    }
    // The version before the fetch: whatever the queue does from here on changes it.
    const version = dataVersion(id);
    const home = serverOfName(player.serverName);
    // The faction the client sent wins; the server (the uploader's, matched worlds mix factions) is only the fallback, and it only stands for the player's own
    // server when it has his faction.
    const faction = (player.faction || buildProfileView(id)?.faction || factionFromFights(id) || factionOfServerName(player.serverName) || null) as "Elyos" | "Asmodian" | null;
    const queued = home !== null && refreshViewed({ playerId: id, name: player.name, faction: faction ?? home.faction, ownServerId: !faction || faction === home.faction ? home.id : null, region: shardOf(player.serverName) ?? "eu" });
    return reply.send({ version, queued });
  });
  app.get<{ Params: { id: string } }>("/api/players/:id/refresh", async (request, reply) => {
    const id = Number(request.params.id);
    return Number.isInteger(id) ? reply.header("cache-control", "no-store").send({ version: dataVersion(id) }) : reply.status(400).send({ error: "invalid_player_id" });
  });

  // The tooltip data of one worn piece from NC's own item pages (base stats with the enchant bonus, stone values, god stone text, where
  // it drops), in the reader's language. Asked for on hover only; 404 when NC has nothing, 503 while the hourly NC budget is used up.
  app.get<{ Params: { id: string; slot: string }; Querystring: { lang?: string } }>("/api/players/:id/items/:slot", async (request, reply) => {
    const id = Number(request.params.id);
    const slot = Number(request.params.slot);
    if (!Number.isInteger(id) || id <= 0 || !Number.isInteger(slot) || slot <= 0 || slot > 100) {
      return reply.status(404).send({ error: "no_item" });
    }
    const outcome = await itemTipOf(id, slot, ncLangOf(request.query.lang));
    if (outcome.status === "ok") {
      return reply.header("Cache-Control", "public, max-age=3600").send(outcome.tip);
    }
    return outcome.status === "busy" ? reply.status(503).header("Retry-After", "60").send({ error: "busy" }) : reply.status(404).send({ error: "no_item" });
  });

  // The skills, god stats and levels of the five arcana of a player NC knows, in the shape the own client uploads for its owner (no experience).
  app.get<{ Params: { id: string } }>("/api/players/:id/arcana", async (request, reply) => {
    const id = Number(request.params.id);
    if (!Number.isInteger(id) || id <= 0) {
      return reply.status(404).send({ error: "no_arcana" });
    }
    const outcome = await arcanaOf(id);
    if (outcome.status === "ok") {
      return reply.header("Cache-Control", "public, max-age=3600").send({ pieces: outcome.pieces });
    }
    return outcome.status === "busy" ? reply.status(503).header("Retry-After", "60").send({ error: "busy" }) : reply.status(404).send({ error: "no_arcana" });
  });

  // The cut-out portrait file; 404 while there is none. The page asks with ?v=<fetched_at>, so a day of caching is safe.
  app.get<{ Params: { id: string } }>("/api/players/:id/portrait", async (request, reply) => {
    const id = Number(request.params.id);
    if (!Number.isInteger(id) || id <= 0) {
      return reply.status(404).send({ error: "no_portrait" });
    }
    try {
      const png = await readFile(portraitFile(id));
      return reply.type("image/png").header("Cache-Control", "public, max-age=86400").send(png);
    } catch {
      return reply.status(404).send({ error: "no_portrait" });
    }
  });
}
