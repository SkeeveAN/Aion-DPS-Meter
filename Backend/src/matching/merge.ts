import { canonicalServer, nameOf } from "../content/aion2Servers.js";
import { factionOfServerName } from "../factions.js";
import { and, eq, isNull, ne, sql } from "drizzle-orm";
import { db, sqlite } from "../db/client.js";
import {
  bossNpcIds,
  bosses,
  encounterBuffUsage,
  encounterTimelines,
  encounterParticipants,
  encounterSkillUsage,
  encounters,
  instances,
  playerNcMatch,
  players,
  servers,
} from "../db/schema.js";
import { BOSSES_THAT_PAUSE, findFalseStart, withoutFalseStart } from "../falseStart.js";
import { classifyFight, learnSpawnHp, referenceOf, type FightClass } from "../bossHp.js";
import { recomputeEncounterTotals } from "./fightRows.js";
import { normalizeName, jaccardSimilarity, withinRelativeTolerance } from "./roster.js";
import type { ParticipantUpload, ProfilesUploadPayload, UploadPayload } from "../uploadSchema.js";
import { AION2_CLASS_BY_ID, UNASSIGNED_INSTANCE_NAME, type Game } from "../constants.js";
import { slugify, uniqueSlug } from "../seo/slug.js";
import { SAME_READING, upsertProfile } from "../profile.js";
import { ensurePlayerSlug } from "../seo/playerSlug.js";
import { stamp } from "../setups.js";
import { rehomeKnownPlayers } from "./rehome.js";
import { packTimeline, timelineJsonOf } from "../uploadArchive.js";
import { storeChainUsage } from "../chainUsage.js";
import { linkPlayerGuild, reconcileGuildWithNc } from "../guilds.js";
import { askAboutRenamed, noteClassHint, noteLevelHint, checkPlayers, noteClientServer, refreshAfterUpload } from "../ncMatch.js";

/** Time-window tolerance of the END for two encounters to even be considered the same fight (the kill is one moment for everybody). */
const TIME_TOLERANCE_SECONDS = 20;
/** The START may differ more: an uploader who joined late or whose first hit came later saw the fight begin up to half a minute after the others (three runs 20-22 s apart were not merged). */
const START_TOLERANCE_SECONDS = 60;
/**
 * An upload whose clock is off (a computer that runs 20 s fast: start and end both shifted, the length right) falls outside the windows above. It still counts as the same fight
 * when the roster is exactly the same and every player's damage agrees - that is a stronger sign than the time - within this wider window (shorter than two real runs apart).
 */
const IDENTICAL_FIGHT_WINDOW_SECONDS = 180;
/** The identical-fight rule needs at least this many names, so a solo run is never taken for a copy of another one by time alone. */
const IDENTICAL_FIGHT_MIN_NAMES = 3;
/** Jaccard similarity above which a roster counts as "the same group". */
const ROSTER_SIMILARITY_THRESHOLD = 0.5;
/**
 * A world boss has a crowd on it, and what each uploader saw of it differs a lot (a client of an older version knew eight names, a later one
 * the whole thousand): Jaccard of 9 against 1107 names is below 1 %. So on a world boss it is enough that the smaller roster lies in the larger one.
 */
const WORLD_BOSS_CONTAINMENT_THRESHOLD = 0.8;
/** The smaller roster needs this many names for the containment rule - below it a couple of shared names would prove nothing. */
const WORLD_BOSS_CONTAINMENT_MIN_NAMES = 5;
/** How far a returning participant's damage may drift between uploads and still count as the same row. */
const DAMAGE_MATCH_TOLERANCE = 0.15;

export interface ProcessResult {
  status: "created" | "merged";
  encounterId: number;
  serverId: number;
}

/** Looks up the server by (fingerprint, displayName), inserting it on first sight. A real incident
 * (see schema.ts's own remarks on `servers`) confirmed the fingerprint alone can collide between
 * two genuinely different private-server operators - matching on displayName too, not overwriting
 * a differently-named row's name, is what keeps them apart instead of one silently hijacking the
 * other's row (and, with it, every one of its already-uploaded players/encounters). */
/** Server ids found while one upload is stored (set by processUpload, which is synchronous): a crowd asked for the same few servers once per player. */
let serversOfThisUpload: Map<string, number> | null = null;

function upsertServer(rawFingerprint: string, rawDisplayName: string | undefined): number {
  const memoKey = `${rawFingerprint}\u0000${rawDisplayName ?? ""}`;
  const known = serversOfThisUpload?.get(memoKey);
  if (known !== undefined) {
    return known;
  }
  const id = upsertServerRow(rawFingerprint, rawDisplayName);
  serversOfThisUpload?.set(memoKey, id);
  return id;
}

function upsertServerRow(rawFingerprint: string, rawDisplayName: string | undefined): number {
  const { fingerprint, displayName } = canonicalServer(rawFingerprint, rawDisplayName);
  if (displayName) {
    const exact = db
      .select()
      .from(servers)
      .where(and(eq(servers.fingerprint, fingerprint), eq(servers.displayName, displayName)))
      .get();
    if (exact) {
      return exact.id;
    }

    // A same-fingerprint row with no displayName yet (an older upload from before this field
    // existed, or a client that never reported one) is this same server still finding its name -
    // claim it rather than creating a duplicate unnamed row next to a properly named one.
    const unnamed = db
      .select()
      .from(servers)
      .where(and(eq(servers.fingerprint, fingerprint), isNull(servers.displayName)))
      .get();
    if (unnamed) {
      db.update(servers).set({ displayName }).where(eq(servers.id, unnamed.id)).run();
      return unnamed.id;
    }

    const inserted = db.insert(servers).values({ fingerprint, displayName }).run();
    return Number(inserted.lastInsertRowid);
  }

  // No displayName on this upload at all - fall back to fingerprint alone, same best-effort
  // behavior as before (genuinely ambiguous only if two different real servers share a
  // fingerprint AND this particular upload came in nameless).
  const existing = db.select().from(servers).where(eq(servers.fingerprint, fingerprint)).get();
  if (existing) {
    return existing.id;
  }

  const inserted = db.insert(servers).values({ fingerprint, displayName: null }).run();
  return Number(inserted.lastInsertRowid);
}

/** Boss rows of one game - the game lives on the instance, so this is always a join. */
function bossesOfGame(game: Game) {
  return db
    .select({ boss: bosses, instanceSlug: instances.slug })
    .from(bosses)
    .innerJoin(instances, eq(bosses.instanceId, instances.id))
    .where(eq(instances.game, game))
    .all();
}

/**
 * Difficulty step encoded in a boss's NPC ids: the n-th id (ascending) of a Nightmare boss is level n. An Ascension Rite
 * boss's step is its level when the client sent it, else the table of the ids known so far (ASCENSION_STEP_BY_NPC); any other
 * id has no step. Transcendence has no
 * rule common to its instances; only the steps a player confirmed are known (TRANSCENDENCE_STEPS).
 */
export function modeFromNpcId(bossId: number, npcId: number, bossLevel?: number): string {
  const row = db
    .select({ category: instances.category, slug: instances.slug })
    .from(bosses)
    .innerJoin(instances, eq(bosses.instanceId, instances.id))
    .where(eq(bosses.id, bossId))
    .get();
  if (row?.category === "transcendence") {
    return TRANSCENDENCE_STEPS_BY_ID[row.slug ?? ""]?.[npcId] ?? TRANSCENDENCE_STEPS[row.slug ?? ""]?.[Math.floor(npcId / 1000)] ?? "";
  }
  if (row?.category === "ascension") {
    return (bossLevel !== undefined ? ASCENSION_STEP_BY_LEVEL[bossLevel] : undefined) ?? ASCENSION_STEP_BY_NPC[npcId] ?? "";
  }
  if (row?.category !== "nightmare") {
    return "";
  }
  const ids = db.select({ npcId: bossNpcIds.npcId }).from(bossNpcIds).where(eq(bossNpcIds.bossId, bossId)).all().map((r) => r.npcId).sort((a, b) => a - b);
  const index = ids.indexOf(npcId);
  if (index < 0) {
    return "";
  }
  return String(index + 1);
}

/** The difficulty of an Ascension Rite by the boss's level (from its spawn frame). */
const ASCENSION_STEP_BY_LEVEL: Readonly<Record<number, string>> = { 45: "easy", 50: "medium", 55: "hard", 60: "extreme" };

/**
 * The step of an Ascension boss whose NPC id is known to belong to it, for clients that do not send the level. The ids are one per step, but their
 * order differs between bosses (Divided Aponos rises with the level, Featherstorm Duduri and Watchful Raptor Dodori fall), so the step is not read off
 * the rank. Confirmed by the boss's level in recorded spawn frames and by its hit points (about 590k / 740k / 1.17M / 1.7M for 45 / 50 / 55 / 60).
 */
const ASCENSION_STEP_BY_NPC: Readonly<Record<number, string>> = {
  2701753: "easy", 2701789: "medium", 2701807: "hard", // Divided Aponos
  2701853: "easy", 2701841: "medium", 2701829: "hard", 2701774: "extreme", // Featherstorm Duduri
  2701854: "easy", 2701842: "medium", 2701830: "hard", 2701788: "extreme", // Watchful Raptor Dodori
};

/**
 * Transcendence step by instance and the first four digits of the boss's NPC ids (2330709 -> 2330). Only what a player
 * confirmed: Shattered Arkanis stage 1 fights carry 2330xxx (11.07 M HP), stage 2 fights 2350xxx (13.69 M HP); Deus Research Base stage 1 fights carry 2320xxx, stage 2 fights 2340xxx (13.69 M HP on Atiel, 7.24 M on Nazmun: the same
 * 1.237 x over stage 1 as Shattered Arkanis shows, and the same +20 in the id; first seen 2026-10-11). The instances differ (Deus Research Base also has 2310 and
 * 2320), so nothing is derived from a pattern; unknown ids leave the step empty ("Stage unknown" on the boss page).
 */
const TRANSCENDENCE_STEPS: Readonly<Record<string, Readonly<Record<number, string>>>> = {
  // Shattered Arkanis stage 3 is 2353 (Siliator 2353707 and Ruthilis 2353708, 9.68 M HP each, confirmed by the player 2026-10-15; the +20 pattern guessed 2370).
  // Stage 4 is 2356 (Talisra of the Void 2356709, run by the player 2026-10-25).
  "shattered-arkanis": { 2330: "1", 2350: "2", 2353: "3", 2356: "4" },
  // Deus Research Base stage 3 is 2343, not 2360 as the +20 pattern guessed: Gelcos 2343616 and Nazmun 2343615 (9.68 M HP each, confirmed by the player
  // 2026-10-14, 1.337 x over stage 2). Stage 4 is 2346 (Atiel 2346601, run by the player 2026-10-25).
  "deus-research-base": { 2320: "1", 2340: "2", 2343: "3", 2346: "4" },
};

/**
 * Transcendence step by exact NPC id, for an instance whose ids do not differ by their first four digits. Submerged Life Temple: its three bosses have ten
 * "grades" each (Submerged Emon 2300000 = grade 2, 2300015 = grade 3, 2300030 = grade 4 ... in steps of 15; Deep Sea Pydeon and Singing Ellyde +1 / +2). Stage 2 of
 * season 2 spawns grade 3 (Emon 2300015, level 76, run by the player 2026-12-16); stages 1 and 3 are grades 2 and 4 (levels 73 and 79), inferred from the client data (see the map below), not yet seen in a run.
 */
const TRANSCENDENCE_STEPS_BY_ID: Readonly<Record<string, Readonly<Record<number, string>>>> = {
  // Stage 2 = grade 3 (confirmed 2026-12-16). The client data holds four grades (1: 2301501-3, level 68; 2: 2300000-2, level 73; 3: 2300015-7, level 76; 4: 2300030-2, level 79)
  // and the season offers three stages, so stage 1 = grade 2 and stage 3 = grade 4 (inferred: grade 1 would put the confirmed stage 2 on grade 2); grade 1 is not used.
  "submerged-life-temple": { 2300000: "1", 2300001: "1", 2300002: "1", 2300015: "2", 2300016: "2", 2300017: "2", 2300030: "3", 2300031: "3", 2300032: "3" },
};

/** The boss a payload names when it is on file (by NPC id, else by name), without creating anything; null for one nobody has catalogued. */
export function findBossId(payload: UploadPayload): number | null {
  if (payload.bossNpcId !== undefined) {
    const byNpcId = db.select({ bossId: bossNpcIds.bossId }).from(bossNpcIds).where(eq(bossNpcIds.npcId, payload.bossNpcId)).get();
    if (byNpcId) {
      return byNpcId.bossId;
    }
  }

  const npcName = payload.bossNpcName;
  return bossesOfGame(payload.game).find(({ boss }) => boss.name === npcName || boss.npcNameAliases.includes(npcName))?.boss.id ?? null;
}

/** The entry level of the content a run was in, 0 when not known (only what was confirmed: Draupnir, Conquest and Expedition, is level 45). */
function entryLevelOf(payload: UploadPayload): number {
  const bossId = findBossId(payload);
  if (bossId === null) {
    return 0;
  }
  const slug = db.select({ slug: instances.slug }).from(bosses).innerJoin(instances, eq(instances.id, bosses.instanceId)).where(eq(bosses.id, bossId)).get()?.slug ?? "";
  return slug.startsWith("draupnir") ? 45 : 0;
}

function resolveBossId(payload: UploadPayload): number {
  // Aion 2 clients know the NPC's numeric id, which is unambiguous where names are not (the same
  // boss name recurs across dungeons there) - so it wins whenever the boss is on file.
  if (payload.bossNpcId !== undefined) {
    const byNpcId = db.select({ bossId: bossNpcIds.bossId }).from(bossNpcIds).where(eq(bossNpcIds.npcId, payload.bossNpcId)).get();
    if (byNpcId) {
      return byNpcId.bossId;
    }
  }

  // Never across games: "Kromede" in Aion 2's Fire Temple is not the Aion boss of the same name.
  const gameBosses = bossesOfGame(payload.game);
  const npcName = payload.bossNpcName;
  const match = gameBosses.find(({ boss }) => boss.name === npcName || boss.npcNameAliases.includes(npcName));
  if (match) {
    return match.boss.id;
  }

  let unassigned = db
    .select({ id: instances.id })
    .from(instances)
    .where(and(eq(instances.name, UNASSIGNED_INSTANCE_NAME), eq(instances.game, payload.game)))
    .get();
  if (!unassigned) {
    const inserted = db
      .insert(instances)
      .values({ name: UNASSIGNED_INSTANCE_NAME, nameEn: "Unassigned", slug: "unassigned", game: payload.game, sortOrder: -1 })
      .run();
    unassigned = { id: Number(inserted.lastInsertRowid) };
  }

  const takenSlugs = new Set(gameBosses.map(({ boss }) => boss.slug).filter((s): s is string => s !== null));
  const nameEn = npcName;
  const slug = uniqueSlug(slugify(nameEn ?? npcName) || "boss", (s) => takenSlugs.has(s));
  const insertedBoss = db
    .insert(bosses)
    .values({ instanceId: unassigned.id, name: npcName, nameEn, slug, npcNameAliases: [] })
    .run();
  return Number(insertedBoss.lastInsertRowid);
}

/**
 * The uploader under the class of his own character record: a fight tells the class only by the skills that hit in it, and an effect of somebody else can mislead that (of 53,231 own reports
 * 69 named another class than the record; NC agreed with the record in 65 of them and with the fight in none).
 */
function withOwnClass(participants: ParticipantUpload[]): ParticipantUpload[] {
  return participants.map((p) => {
    const own = p.isSelf && p.profile?.source === "self" && p.profile.classId !== undefined ? AION2_CLASS_BY_ID[p.profile.classId] : undefined;
    return own ? { ...p, className: own } : p;
  });
}

/** The server a participant belongs to: the one he announced himself with when the client sent it (a matched world holds players of
 * several servers), else the uploader's. */
function serverOfParticipant(participant: { serverId?: number }, uploaderServerId: number): number {
  if (participant.serverId === undefined || nameOf(participant.serverId) === null) {
    return uploaderServerId;
  }
  return upsertServer(`aion2:aion-2-server-${participant.serverId}`, undefined);
}

/**
 * After an upload: a player whose own client named his server is verified by that; every other player of the upload is checked against
 * NC's character search in the background (see ncMatch.ts). Never blocks the upload.
 */
function checkUploadedPlayers(participants: { name: string; serverId?: number; profile?: { level?: number; classId?: number } }[], uploaderServerId: number) {
  try {
    const ids: number[] = [];
    const named: { id: number; level?: number; classId?: number }[] = [];
    for (const p of participants) {
      const row = db
        .select({ id: players.id })
        .from(players)
        .where(and(eq(players.serverId, serverOfParticipant(p, uploaderServerId)), eq(players.nameNormalized, normalizeName(p.name))))
        .get();
      if (!row) {
        continue;
      }
      named.push({ id: row.id, level: p.profile?.level, classId: p.profile?.classId });
      if (p.serverId !== undefined && nameOf(p.serverId) !== null) {
        noteClientServer(row.id, p.serverId);
      } else {
        ids.push(row.id);
      }
    }
    checkPlayers(ids);
    refreshAfterUpload(named);
  } catch {
    // the check is an extra; the upload is already stored
  }
}

/** Players an old client filed under the uploader's server that this upload now names with their own: see rehome.ts. */
function rehomePlayers(participants: { name: string; guild?: string; serverId?: number }[], uploaderServerId: number) {
  const named = participants
    .filter((p) => p.serverId !== undefined && nameOf(p.serverId) !== null)
    .map((p) => ({ name: p.name, guild: p.guild, target: serverOfParticipant(p, uploaderServerId) }));
  if (named.length > 0) {
    rehomeKnownPlayers(named, uploaderServerId);
  }
}

/** The faction an upload reports for a participant: his own, else that of the server he announced himself with (1xxx Elyos, 2xxx Asmodian). */
function factionOfParticipant(participant: { faction?: string; serverId?: number }): string {
  if (participant.faction) {
    return participant.faction;
  }
  const label = participant.serverId !== undefined ? nameOf(participant.serverId) : null;
  return label ? factionOfServerName(label) : "";
}

function upsertPlayer(name: string, serverId: number, guild?: string, faction?: string, characterId?: number): number {
  const id = upsertPlayerRow(name, serverId, guild, faction, characterId);
  noteGameCharacterId(id, serverId, characterId);
  return id;
}

/**
 * The game's permanent character id of a player, kept as a hint. A NEW row (a name we never saw) that comes with an id another row of the same server already holds is a renamed
 * character: the old row is asked about at once - NC knows his character id and says what he is called now (the new row is merged into the old one then, see ncMatch.applyName).
 * The id never decides anything by itself, so a made-up one costs one extra NC request.
 */
function noteGameCharacterId(playerId: number, serverId: number, characterId?: number): void {
  if (characterId === undefined) {
    return;
  }
  try {
    const mine = db.select({ id: players.gameCharacterId }).from(players).where(eq(players.id, playerId)).get();
    if (mine?.id === characterId) {
      return;
    }
    const older = db.select({ id: players.id }).from(players).where(and(eq(players.serverId, serverId), eq(players.gameCharacterId, characterId), ne(players.id, playerId))).all();
    db.update(players).set({ gameCharacterId: characterId }).where(eq(players.id, playerId)).run();
    if (older.length === 1) {
      askAboutRenamed(older[0].id);
    }
  } catch {
    // a hint only
  }
}

/** The region of a server row ("europe", "na-east" ...): the game's character numbers belong to one region's database. */
const regionOfFingerprint = (fingerprint: string): string => fingerprint.replace(/^aion2:/, "").replace(/-[^-]+$/, "");

/**
 * The one row NC has confirmed that holds this permanent character number (same region and faction), or null. The number does not change with a rename or a server transfer, so a name
 * and a server the client got wrong (the party roster names the server a character was created on, not the one he moved to) still lead to the right player.
 */
function verifiedRowOfCharacterNumber(characterId: number, serverId: number, faction?: string): SeenPlayer | null {
  const target = sqlite.prepare("select fingerprint from servers where id = ?").get(serverId) as { fingerprint: string } | undefined;
  if (!target) {
    return null;
  }
  const rows = sqlite
    .prepare(
      `select p.id, p.name, p.guild, p.faction, p.last_seen_at lastSeenAt, p.server_id serverRow, s.fingerprint from players p join player_nc_match m on m.player_id = p.id join servers s on s.id = p.server_id
       where p.game_character_id = ? and p.deleted_at is null and m.status = 'verified'`,
    )
    .all(characterId) as (SeenPlayer & { serverRow: number; fingerprint: string })[];
  // on the same server a new name with the number of a row is a rename: that goes its own way (noteGameCharacterId asks NC about the old row)
  const same = rows.filter((r) => r.serverRow !== serverId && regionOfFingerprint(r.fingerprint) === regionOfFingerprint(target.fingerprint) && (!faction || !r.faction || r.faction === faction));
  return same.length === 1 ? same[0] : null;
}

/** When the upload being stored was read in the game (set by the functions that store one, each a synchronous step): the end of its fight, a profile upload is read right now. */
let readAt = 0;

/** The end of an upload's fight, never later than now (a clock that runs ahead). */
function readAtOf(payload: { endedAt: string }): number {
  const ended = Date.parse(payload.endedAt);
  return Number.isNaN(ended) ? Date.now() : Math.min(ended, Date.now());
}

type SeenPlayer = Pick<typeof players.$inferSelect, "id" | "name" | "guild" | "faction" | "lastSeenAt">;

/**
 * What an upload tells about a player it names: when he was last seen, his name's spelling, his legion, his faction. A fight that reaches the server late (kept back, or replayed from
 * a log) does not undo what newer uploads said; it only fills in what nobody has said yet.
 */
function noteSeen(player: SeenPlayer, news: { name?: string; guild?: string; faction?: string }) {
  const newest = player.lastSeenAt <= stamp(readAt + SAME_READING);
  const told: typeof news = Object.fromEntries(Object.entries(news).filter(([key, value]) => value && (newest || !player[key as keyof typeof news])));
  db.update(players)
    .set({ ...told, lastSeenAt: sql`max(${players.lastSeenAt}, ${stamp(readAt)})` })
    .where(eq(players.id, player.id))
    .run();
  if (told.guild) {
    linkPlayerGuild(player.id);
    reconcileGuildWithNc(player.id);
  }
}

function upsertPlayerRow(name: string, serverId: number, guild?: string, faction?: string, characterId?: number): number {
  const nameNormalized = normalizeName(name);
  const existing = db
    .select()
    .from(players)
    .where(and(eq(players.serverId, serverId), eq(players.nameNormalized, nameNormalized)))
    .get();
  if (characterId !== undefined) {
    // He is a character NC has confirmed under another row (renamed, or moved to another server than the one named here), and the row found here is not confirmed: the confirmed one is him.
    const twin = verifiedRowOfCharacterNumber(characterId, serverId, faction);
    const mine = existing ? (db.select({ status: playerNcMatch.status }).from(playerNcMatch).where(eq(playerNcMatch.playerId, existing.id)).get()?.status ?? null) : null;
    if (twin !== null && twin.id !== existing?.id && mine !== "verified") {
      noteSeen(twin, { guild, faction });
      return twin.id;
    }
  }
  if (existing) {
    noteSeen(existing, { name, guild, faction });
    if (existing.deletedAt !== null) {
      // Seen in a fight again after the mark: a new character took the name. NC is asked again at once.
      db.update(players).set({ deletedAt: null }).where(eq(players.id, existing.id)).run();
      db.run(sql`update player_nc_match set next_try_at = 0 where player_id = ${existing.id}`);
    }
    return existing.id;
  }

  // Per the user: a renamed character otherwise gets a brand new `players` row every time its OLD
  // name resurfaces (a late or replayed upload of an older fight) - see
  // players.aliasNamesNormalized's own remarks. Checked only once the direct lookup above has
  // already missed, and deliberately never touches `name`/`nameNormalized` on a match: an old
  // aliased name showing up again must not regress the player's current display name backward.
  const aliasMatch = db
    .select()
    .from(players)
    .where(eq(players.serverId, serverId))
    .all()
    .find((p) => p.aliasNamesNormalized.includes(nameNormalized));
  if (aliasMatch) {
    noteSeen(aliasMatch, { guild, faction });
    return aliasMatch.id;
  }

  // A row NC moved to the character's real server (merged away): an old upload that names him on the wrong server again finds him there (alias "name@serverId", see ncMatch.mergePlayerRows)
  const movedTo = db
    .select()
    .from(players)
    .where(sql`${players.aliasNamesNormalized} like ${`%"${nameNormalized.replace(/[%_"\\]/g, "")}@${serverId}"%`}`)
    .get();
  if (movedTo) {
    noteSeen(movedTo, { guild, faction });
    return movedTo.id;
  }

  const inserted = db.insert(players).values({ name, nameNormalized, serverId, guild: guild ?? null, faction: faction ?? "", lastSeenAt: stamp(readAt) }).run();
  const playerId = Number(inserted.lastInsertRowid);
  ensurePlayerSlug(playerId);
  if (guild) {
    linkPlayerGuild(playerId);
  }
  return playerId;
}

function isWorldBossId(bossId: number): boolean {
  return (
    db
      .select({ category: instances.category })
      .from(bosses)
      .innerJoin(instances, eq(bosses.instanceId, instances.id))
      .where(eq(bosses.id, bossId))
      .get()?.category === "worldboss"
  );
}

/** Share of the smaller roster that is in the larger one; 0 when the smaller has too few names for the rule (see WORLD_BOSS_CONTAINMENT_*). */
function containment(a: ReadonlySet<string>, b: ReadonlySet<string>): number {
  const [small, large] = a.size <= b.size ? [a, b] : [b, a];
  if (small.size < WORLD_BOSS_CONTAINMENT_MIN_NAMES) {
    return 0;
  }
  let shared = 0;
  for (const name of small) {
    if (large.has(name)) {
      shared += 1;
    }
  }
  const share = shared / small.size;
  // reported as a similarity: reaches the threshold of the roster rule only when the containment rule is met
  return share >= WORLD_BOSS_CONTAINMENT_THRESHOLD ? Math.max(share, ROSTER_SIMILARITY_THRESHOLD) : 0;
}

function findCandidateEncounter(bossId: number, serverId: number, payload: UploadPayload) {
  const startedAtMs = Date.parse(payload.startedAt);
  const endedAtMs = Date.parse(payload.endedAt);

  // serverId first: two different servers must never be candidates for the same encounter even if
  // boss, timing and roster all happen to coincide (per the user, gear standards differ completely
  // between servers, so a merge across them would be actively misleading, not just imprecise).
  const inNormalWindow = (e: { startedAt: string; endedAt: string }) =>
    Math.abs(Date.parse(e.startedAt) - startedAtMs) <= START_TOLERANCE_SECONDS * 1000 &&
    Math.abs(Date.parse(e.endedAt) - endedAtMs) <= TIME_TOLERANCE_SECONDS * 1000;
  const timeCandidates = db
    .select()
    .from(encounters)
    .where(and(eq(encounters.serverId, serverId), eq(encounters.bossId, bossId), eq(encounters.mode, payload.mode)))
    .all()
    .filter(
      (e) =>
        inNormalWindow(e) ||
        (Math.abs(Date.parse(e.startedAt) - startedAtMs) <= IDENTICAL_FIGHT_WINDOW_SECONDS * 1000 &&
          Math.abs(Date.parse(e.endedAt) - endedAtMs) <= IDENTICAL_FIGHT_WINDOW_SECONDS * 1000),
    );

  if (timeCandidates.length === 0) {
    return null;
  }

  // Own name may be wrong (see class docstring), so the primary comparison
  // uses only the teammates the uploader saw under their real names. But
  // relying on that alone fails a real, narrower case: a solo upload with no
  // visible teammates at all has an empty "others" set, which can never pass
  // a similarity threshold against anything - even a later upload of the
  // exact same fight. A second comparison that also includes the (possibly
  // wrong) self name catches that case; it can only ever ADD one name to the
  // set, so on a genuine "wrong self name" upload it just makes that one
  // comparison a bit weaker, never wrongly stronger - the without-self
  // comparison still catches that scenario on its own (see merge.test.ts).
  const uploadRosterNamesWithoutSelf = new Set(
    payload.participants.filter((p) => !p.isSelf).map((p) => normalizeName(p.name)),
  );
  const uploadRosterNamesWithSelf = new Set(
    payload.participants.map((p) => normalizeName(p.name)),
  );

  const worldBoss = isWorldBossId(bossId);
  let best: { encounterId: number; similarity: number; shiftMs: number } | null = null;
  for (const candidate of timeCandidates) {
    const existingRoster = db
      .select({ name: players.name, totalDamage: encounterParticipants.totalDamage })
      .from(encounterParticipants)
      .innerJoin(players, eq(encounterParticipants.playerId, players.id))
      .where(eq(encounterParticipants.encounterId, candidate.id))
      .all();
    const existingNames = new Set(existingRoster.map((r) => normalizeName(r.name)));

    if (!inNormalWindow(candidate)) {
      // Only the identical-fight rule may take it: same roster to the name, nobody doubled, every player's damage within tolerance.
      const damageOf = new Map(existingRoster.map((r) => [normalizeName(r.name), r.totalDamage]));
      const identical =
        !worldBoss &&
        uploadRosterNamesWithSelf.size >= IDENTICAL_FIGHT_MIN_NAMES &&
        payload.participants.length === uploadRosterNamesWithSelf.size &&
        existingRoster.length === existingNames.size &&
        uploadRosterNamesWithSelf.size === existingNames.size &&
        payload.participants.every((p) => {
          const other = damageOf.get(normalizeName(p.name));
          return other !== undefined && withinRelativeTolerance(other, p.totalDamage, DAMAGE_MATCH_TOLERANCE);
        });
      if (identical && (!best || best.similarity < 1)) {
        // the upload's clock is off: its times are moved onto the encounter's (start to start) before it is merged, or the run would grow by the offset
        best = { encounterId: candidate.id, similarity: 1, shiftMs: Date.parse(candidate.startedAt) - startedAtMs };
      }
      continue;
    }

    const similarity = Math.max(
      jaccardSimilarity(uploadRosterNamesWithoutSelf, existingNames),
      jaccardSimilarity(uploadRosterNamesWithSelf, existingNames),
      worldBoss ? containment(uploadRosterNamesWithSelf, existingNames) : 0,
      // The same world boss on the same server at the same moment with exactly the same hit points is one kill, even when each uploader saw
      // another part of the crowd (21 and 30 names, 6 in common). Only when both know the number - a reading from a late join is lower.
      worldBoss && payload.bossMaxHp !== undefined && candidate.bossMaxHp === payload.bossMaxHp ? 1 : 0,
    );
    if (similarity >= ROSTER_SIMILARITY_THRESHOLD && (!best || similarity > best.similarity)) {
      best = { encounterId: candidate.id, similarity, shiftMs: 0 };
    }
  }

  return best ? { encounterId: best.encounterId, shiftMs: best.shiftMs } : null;
}

/** Shared by insertParticipant/overwriteParticipant for both the damage and heal skill lists -
 * isHeal is what tells them apart in encounter_skill_usage (see schema.ts's own remarks). */
function insertSkillUsage(participantId: number, skills: ParticipantUpload["skills"], isHeal: boolean) {
  if (skills.length === 0) {
    return;
  }

  db.insert(encounterSkillUsage)
    .values(
      skills.map((s) => ({
        participantId,
        skillName: s.skill,
        hits: s.hits,
        critHits: s.critHits,
        totalDamage: s.total,
        minHit: s.min,
        maxHit: s.max,
        isHeal,
      })),
    )
    .run();
}

/**
 * The start of the upload being stored (its own clock zero): the times of the time axis (skills, effects, boss health) are tenths of a second from it, and several uploads of one
 * fight start at slightly different moments, so each stored piece carries it and the API lines them up. Set by processUploadAt (an upload is stored in one synchronous step).
 */
let uploadOrigin = "";

/** Same idea as insertSkillUsage above, but for real buffs (see encounterBuffUsage's own remarks
 * on why it's a separate table rather than another isHeal-style flag). */
function insertBuffUsage(participantId: number, buffs: ParticipantUpload["buffs"]) {
  if (buffs.length === 0) {
    return;
  }

  db.insert(encounterBuffUsage)
    .values(buffs.map((b) => ({ participantId, skillName: b.skill, casts: b.casts, skillId: b.skillId, uptimePermille: b.uptimePermille, giversJson: JSON.stringify(b.givers), spansJson: JSON.stringify({ o: uploadOrigin, s: b.spans ?? [] }) })))
    .run();
}

/**
 * The time axis of a participant. Every client of a fight sees every player's skills, so several uploads bring one: the one with the most skill uses is kept
 * (a client that joined late or lost packets has fewer), never a second copy. Its analysis (see uploadSchema.ts) is part of it and keeps the origin of that upload.
 */
function storeTimeline(participantId: number, timeline: ParticipantUpload["timeline"]) {
  if (!timeline || timeline.times.length === 0) {
    return;
  }
  const existing = db.select().from(encounterTimelines).where(eq(encounterTimelines.participantId, participantId)).get();
  if (existing) {
    const stored = JSON.parse(timelineJsonOf(existing) ?? "{}") as { times?: unknown[]; analysis?: unknown; realUses?: boolean };
    const known = stored.times?.length ?? 0;
    // an upload with the analysis replaces an axis without it, even with fewer skill uses, and one without never replaces one that has it; the analysis is never mixed from two uploads (its buckets start at its own origin)
    const bringsAnalysis = timeline.analysis !== undefined && stored.analysis === undefined;
    const losesAnalysis = timeline.analysis === undefined && stored.analysis !== undefined;
    // an axis of real uses goes before one with passives and effects counted in, which is longer only because of them
    const better = timeline.realUses === true && stored.realUses !== true;
    const worse = timeline.realUses !== true && stored.realUses === true;
    if ((known >= timeline.times.length && !bringsAnalysis && !better) || losesAnalysis || worse) {
      return;
    }
  }
  const dataJson = JSON.stringify({ ...timeline, origin: uploadOrigin });
  db.insert(encounterTimelines)
    .values({ participantId, dataJson: "", dataGz: packTimeline(dataJson) })
    .onConflictDoUpdate({ target: encounterTimelines.participantId, set: { dataJson: "", dataGz: packTimeline(dataJson), chainsDone: 0 } })
    .run();
  storeChainUsage(participantId, timeline);
}

/** The effects on the boss: kept when the fight has none yet or the new list is longer (a client that joined late saw fewer); an exact list goes before one of an older client (see uploadSchema.ts). */
function storeBossDebuffs(encounterId: number, list: unknown[], exact = false) {
  if (list.length === 0) {
    return;
  }
  const row = db.select({ json: encounters.bossDebuffsJson }).from(encounters).where(eq(encounters.id, encounterId)).get();
  const stored = row?.json ? (JSON.parse(row.json) as { list?: unknown[]; exact?: boolean }) : null;
  const known = stored?.list?.length ?? 0;
  if (known === 0 || (exact === (stored?.exact === true) ? known < list.length : exact)) {
    db.update(encounters).set({ bossDebuffsJson: JSON.stringify({ o: uploadOrigin, list, ...(exact ? { exact } : {}) }) }).where(eq(encounters.id, encounterId)).run();
  }
}

/** How far the boss's stagger bar fell: the most any upload of the fight saw (each reads the same bar; a late joiner saw less). */
function storeStaggerTotal(encounterId: number, total: number | undefined) {
  if (!total) {
    return;
  }
  const row = db.select({ total: encounters.staggerTotal }).from(encounters).where(eq(encounters.id, encounterId)).get();
  if ((row?.total ?? 0) < total) {
    db.update(encounters).set({ staggerTotal: total }).where(eq(encounters.id, encounterId)).run();
  }
}

/** The boss's health curve: kept when the fight has none yet or the new one has more points. */
function storeBossHp(encounterId: number, bossHp: number[]) {
  if (bossHp.length < 4) {
    return;
  }
  const row = db.select({ json: encounters.bossHpJson }).from(encounters).where(eq(encounters.id, encounterId)).get();
  const known = row?.json ? ((JSON.parse(row.json) as { p?: unknown[] }).p?.length ?? 0) : 0;
  if (known < bossHp.length) {
    db.update(encounters).set({ bossHpJson: JSON.stringify({ o: uploadOrigin, p: bossHp }) }).where(eq(encounters.id, encounterId)).run();
  }
}

/** What is on file about a player in the fight an upload is filed into. */
interface FightRow {
  id: number;
  playerId: number;
  className: string;
  totalDamage: number;
  estimated: boolean;
  /** Reported by the player's own client. */
  own: boolean;
}

function insertParticipant(encounterId: number, playerId: number, participant: ParticipantUpload): FightRow {
  if (participant.profile) {
    upsertProfile(playerId, participant.profile, readAt);
  }
  const inserted = db
    .insert(encounterParticipants)
    .values({
      encounterId,
      playerId,
      className: participant.className,
      faction: participant.faction,
      totalDamage: participant.totalDamage,
      dps: participant.dps,
      idps: participant.idps,
      estimated: participant.estimated,
      totalHealing: participant.totalHealing,
      hps: participant.hps,
      damageTaken: participant.damageTaken,
      damageAbsorbed: participant.damageAbsorbed,
      stagger: participant.stagger,
      combatPower: participant.combatPower ?? null,
      shieldsGiven: participant.shieldsGiven,
      critRatePercent: critRateOf(participant),
      isCritRateAuthoritative: participant.isSelf,
    })
    .run();
  const participantId = Number(inserted.lastInsertRowid);

  insertSkillUsage(participantId, participant.skills, false);
  insertSkillUsage(participantId, participant.healSkills, true);
  insertBuffUsage(participantId, participant.buffs);
  storeTimeline(participantId, participant.timeline);
  return { id: participantId, playerId, className: participant.className, totalDamage: participant.totalDamage, estimated: participant.estimated, own: participant.isSelf };
}

function critRateOf(participant: ParticipantUpload): number {
  const totalHits = participant.skills.reduce((sum, s) => sum + s.hits, 0);
  const totalCrits = participant.skills.reduce((sum, s) => sum + s.critHits, 0);
  return totalHits > 0 ? (100 * totalCrits) / totalHits : 0;
}

function overwriteParticipant(participantId: number, participant: ParticipantUpload, authoritative: boolean) {
  db.update(encounterParticipants)
    .set({
      className: participant.className,
      faction: participant.faction,
      totalDamage: participant.totalDamage,
      dps: participant.dps,
      idps: participant.idps,
      estimated: participant.estimated,
      totalHealing: participant.totalHealing,
      hps: participant.hps,
      damageTaken: participant.damageTaken,
      damageAbsorbed: participant.damageAbsorbed,
      // every upload reads the same bar: the larger value stays (an older client's 0 must not wipe what another upload credited)
      stagger: sql`max(${encounterParticipants.stagger}, ${participant.stagger})`,
      // the newest report wins, but an upload that did not know it (null) leaves the known value
      combatPower: participant.combatPower == null ? sql`${encounterParticipants.combatPower}` : participant.combatPower,
      shieldsGiven: participant.shieldsGiven,
      critRatePercent: critRateOf(participant),
      isCritRateAuthoritative: authoritative,
    })
    .where(eq(encounterParticipants.id, participantId))
    .run();

  db.delete(encounterSkillUsage).where(eq(encounterSkillUsage.participantId, participantId)).run();
  insertSkillUsage(participantId, participant.skills, false);
  insertSkillUsage(participantId, participant.healSkills, true);

  // A client that sends no buffs (an older one) must not wipe what another upload of the same fight already brought.
  if (participant.buffs.length > 0) {
    db.delete(encounterBuffUsage).where(eq(encounterBuffUsage.participantId, participantId)).run();
    insertBuffUsage(participantId, participant.buffs);
  }
  storeTimeline(participantId, participant.timeline);
}

/** What a report still adds to a row whose numbers it does not replace: the larger reading of the stagger bar, the combat power when nobody knew it, the time axis by its own rule (see storeTimeline). */
function addToParticipant(participantId: number, participant: ParticipantUpload) {
  db.update(encounterParticipants)
    .set({
      stagger: sql`max(${encounterParticipants.stagger}, ${participant.stagger})`,
      combatPower: sql`coalesce(${encounterParticipants.combatPower}, ${participant.combatPower ?? null})`,
    })
    .where(eq(encounterParticipants.id, participantId))
    .run();
  storeTimeline(participantId, participant.timeline);
}

/** The stored player an uploaded name stands for - by its current name or by an alias of a renamed character - without creating anything. */
function knownPlayerId(name: string, serverId: number): number | undefined {
  const normalized = normalizeName(name);
  // By the unique index (server, name) - this ran for every player of a crowd and used to read EVERY player of the server each time (1,400 players x thousands of rows).
  const exact = db.select({ id: players.id }).from(players).where(and(eq(players.serverId, serverId), eq(players.nameNormalized, normalized))).get();
  if (exact) {
    return exact.id;
  }
  // Else a player who once went by this name: the alias list is JSON text, `instr` narrows to rows that may hold it and the exact check is done on the list.
  const withAlias = db
    .select({ id: players.id, aliases: players.aliasNamesNormalized })
    .from(players)
    .where(and(eq(players.serverId, serverId), sql`instr(${players.aliasNamesNormalized}, ${JSON.stringify(normalized)}) > 0`))
    .orderBy(players.id)
    .all();
  return withAlias.find((p) => p.aliases.includes(normalized))?.id;
}

/** Whole or partial fight for an upload (see bossHp.ts); a world boss is never partial. */
function fightClassOf(payload: UploadPayload, bossId: number): FightClass {
  const people = new Set(payload.participants.map((p) => p.name)).size;
  const damage = payload.participants.reduce((sum, p) => sum + p.totalDamage, 0);
  return classifyFight(payload, people, referenceOf(payload.bossNpcId), isWorldBossId(bossId), damage);
}

/**
 * What a merged-in upload changes in the fight's classification, or null for nothing. An encounter stays partial only while every upload of it
 * is partial: a whole upload makes it whole and its real values replace the partial one's. Among partials the higher reading stays; a fight
 * of unknown classification takes the first known one.
 */
function mergeFightClass(existing: typeof encounters.$inferSelect, fight: FightClass): Partial<typeof encounters.$inferInsert> | null {
  const take = {
    isPartial: fight.isPartial,
    bossSpawnMaxHp: fight.bossSpawnMaxHp ?? existing.bossSpawnMaxHp,
    bossRealMaxHp: fight.bossRealMaxHp,
    hpSeenShare: fight.hpSeenShare,
  };
  if (existing.hpSeenShare === null) {
    // The existing fight counts as whole (nothing was judged); a partial upload does not change that.
    if (fight.isPartial || fight.hpSeenShare === null) {
      return fight.bossSpawnMaxHp !== null && existing.bossSpawnMaxHp === null ? { bossSpawnMaxHp: fight.bossSpawnMaxHp } : null;
    }
    return take;
  }
  if (fight.hpSeenShare === null) {
    return null;
  }
  if (existing.isPartial && !fight.isPartial) {
    return take;
  }
  if (existing.isPartial && fight.isPartial && fight.hpSeenShare > existing.hpSeenShare) {
    return take;
  }
  return fight.bossSpawnMaxHp !== null && existing.bossSpawnMaxHp === null ? { bossSpawnMaxHp: fight.bossSpawnMaxHp } : null;
}

/** Two reports that mean the same person: the same class and about the same damage. */
const agrees = (row: FightRow, report: ParticipantUpload): boolean =>
  row.className === report.className && withinRelativeTolerance(row.totalDamage, report.totalDamage, DAMAGE_MATCH_TOLERANCE);

/** Whether the numbers of a report take the place of those on file about the same player: a fight holds one row per player, so one of the two goes. */
function replaces(report: ParticipantUpload, row: FightRow): boolean {
  if (report.estimated !== row.estimated) {
    // Real numbers replace an estimate (hit counts x typical hit), whoever reported it; an estimate never replaces real numbers.
    return row.estimated;
  }
  if (report.isSelf !== row.own) {
    // A player's own client knows best, also when class or damage are far from what the others saw of him; the others never touch his own report.
    return report.isSelf;
  }
  if (report.estimated || (row.own && agrees(row, report))) {
    // Two estimates, or two own reports that agree: the newer one.
    return true;
  }
  // Two reports of the same kind: the one that saw more of him. A client that joined late or lost packets has less, and it used to win when it came last (2 % of the fights with several uploads).
  return report.totalDamage >= row.totalDamage;
}

/**
 * Files the players of an upload into a fight, one row per player: whoever is in it already - under this name, an earlier one, or as the row his character number or a server move leads to -
 * keeps his row, and `replaces` decides whose numbers it shows. (Until 28.12.2026 an own report that disagreed with the teammates' got a second row, and a renamed character one per upload.)
 */
function fileParticipants(encounterId: number, serverId: number, participants: ParticipantUpload[]) {
  const rows: FightRow[] = [];
  // Looked up in tables instead of walking the whole list for every player of the upload (1,400 x 1,400 name normalisations for a crowd).
  const byPlayer = new Map<number, FightRow>();
  const byName = new Map<string, FightRow>();
  for (const r of db
    .select({
      id: encounterParticipants.id,
      playerId: encounterParticipants.playerId,
      className: encounterParticipants.className,
      totalDamage: encounterParticipants.totalDamage,
      estimated: encounterParticipants.estimated,
      own: encounterParticipants.isCritRateAuthoritative,
      name: players.name,
    })
    .from(encounterParticipants)
    .innerJoin(players, eq(encounterParticipants.playerId, players.id))
    .where(eq(encounterParticipants.encounterId, encounterId))
    .orderBy(encounterParticipants.id)
    .all()) {
    const { name, ...row } = r;
    rows.push(row);
    if (!byPlayer.has(row.playerId)) {
      byPlayer.set(row.playerId, row);
    }
    if (!byName.has(normalizeName(name))) {
      byName.set(normalizeName(name), row);
    }
  }

  const named = rows.length === 0 ? [] : participants.map((participant) => {
    const knownId = knownPlayerId(participant.name, serverOfParticipant(participant, serverId));
    const his = knownId === undefined ? undefined : byPlayer.get(knownId);
    if (his) {
      return his;
    }
    // Only the name agrees, the row belongs to a player of another server: the same person under a server a client got wrong - unless the uploader's own report contradicts it, then it is a namesake.
    const sameName = byName.get(normalizeName(participant.name));
    return sameName && (!participant.isSelf || participant.estimated !== sameName.estimated || agrees(sameName, participant)) ? sameName : undefined;
  });

  /**
   * The uploader's row under a name his own client got wrong: the only one nobody has reported for himself whose class and damage line up with his. Several such rows, or one this very
   * upload names as somebody else, prove nothing - a row more is safer than renaming the wrong person.
   */
  const misnamed = (participant: ParticipantUpload): FightRow | undefined => {
    const candidates = rows.filter((row) => !row.own && agrees(row, participant));
    return candidates.length === 1 && !named.includes(candidates[0]) ? candidates[0] : undefined;
  };

  for (const [i, participant] of participants.entries()) {
    let row = named[i];
    if (!row) {
      const playerId = upsertPlayer(participant.name, serverOfParticipant(participant, serverId), participant.guild, factionOfParticipant(participant), participant.characterId);
      row = byPlayer.get(playerId) ?? (participant.isSelf ? misnamed(participant) : undefined);
      if (!row) {
        byPlayer.set(playerId, insertParticipant(encounterId, playerId, participant));
        continue;
      }
      if (row.playerId !== playerId) {
        db.update(encounterParticipants).set({ playerId }).where(eq(encounterParticipants.id, row.id)).run();
        byPlayer.delete(row.playerId);
        byPlayer.set(playerId, row);
        row.playerId = playerId;
      }
    }
    if (participant.isSelf && participant.profile) {
      upsertProfile(row.playerId, participant.profile, readAt);
    }
    if (replaces(participant, row)) {
      row.own ||= participant.isSelf;
      row.className = participant.className;
      row.totalDamage = participant.totalDamage;
      row.estimated = participant.estimated;
      overwriteParticipant(row.id, participant, row.own);
    } else if (participant.isSelf === row.own && participant.estimated === row.estimated) {
      addToParticipant(row.id, participant);
    }
  }
}

/** Merges a new upload into an already-matched encounter. */
function mergeIntoEncounter(encounterId: number, serverId: number, bossId: number, payload: UploadPayload) {
  const existing = db.select().from(encounters).where(eq(encounters.id, encounterId)).get()!;
  if (payload.bossMaxHp !== undefined && payload.bossMaxHp > (existing.bossMaxHp ?? 0)) {
    // Every client saw the same boss; the highest reading is the closest to its real maximum.
    db.update(encounters).set({ bossMaxHp: payload.bossMaxHp }).where(eq(encounters.id, encounterId)).run();
  }
  const fight = fightClassOf(payload, bossId);
  const merged = mergeFightClass(existing, fight);
  if (merged) {
    db.update(encounters).set(merged).where(eq(encounters.id, encounterId)).run();
  }
  fileParticipants(encounterId, serverId, payload.participants);

  const newStartedAt = new Date(
    Math.min(Date.parse(existing.startedAt), Date.parse(payload.startedAt)),
  ).toISOString();
  const newEndedAt = new Date(
    Math.max(Date.parse(existing.endedAt), Date.parse(payload.endedAt)),
  ).toISOString();

  db.update(encounters)
    .set({ mergedUploadCount: existing.mergedUploadCount + 1 })
    .where(eq(encounters.id, encounterId))
    .run();
  recomputeEncounterTotals(encounterId, newStartedAt, newEndedAt);
}

function createEncounter(bossId: number, serverId: number, payload: UploadPayload, fight: FightClass): number {
  const inserted = db
    .insert(encounters)
    .values({
      serverId,
      bossId,
      startedAt: payload.startedAt,
      endedAt: payload.endedAt,
      durationSeconds: 0,
      groupIDps: 0,
      rosterFingerprint: "",
      mergedUploadCount: 1,
      mode: payload.mode,
      bossMaxHp: payload.bossMaxHp ?? null,
      isPartial: fight.isPartial,
      bossSpawnMaxHp: fight.bossSpawnMaxHp,
      bossRealMaxHp: fight.bossRealMaxHp,
      hpSeenShare: fight.hpSeenShare,
    })
    .run();
  const encounterId = Number(inserted.lastInsertRowid);

  fileParticipants(encounterId, serverId, payload.participants);
  recomputeEncounterTotals(encounterId, payload.startedAt, payload.endedAt);
  return encounterId;
}

/** Sums a and b's skill/heal-skill/buff lists by matching skill name - the shared merge step for
 * both mergeDuplicateParticipants below and any future spot that needs to combine two of these
 * lists (min/max widen to cover both sides, everything else adds). */
function mergeSkillLists<T extends { skill: string; hits?: number; critHits?: number; total?: number; min?: number; max?: number; casts?: number }>(
  a: T[],
  b: T[],
): T[] {
  const bySkill = new Map<string, T>();
  for (const s of [...a, ...b]) {
    const existing = bySkill.get(s.skill);
    if (!existing) {
      bySkill.set(s.skill, { ...s });
      continue;
    }

    bySkill.set(s.skill, {
      ...existing,
      hits: (existing.hits ?? 0) + (s.hits ?? 0),
      critHits: (existing.critHits ?? 0) + (s.critHits ?? 0),
      total: (existing.total ?? 0) + (s.total ?? 0),
      min: existing.min !== undefined && s.min !== undefined ? Math.min(existing.min, s.min) : (existing.min ?? s.min),
      max: existing.max !== undefined && s.max !== undefined ? Math.max(existing.max, s.max) : (existing.max ?? s.max),
      casts: (existing.casts ?? 0) + (s.casts ?? 0),
    } as T);
  }

  return [...bySkill.values()];
}

/** Two buff lists of one person (a renamed character's two rows): the counts add up, the uptime is the longer of the two (the same fight, seen twice), the givers are united. */
export function mergeBuffLists(a: ParticipantUpload["buffs"], b: ParticipantUpload["buffs"]): ParticipantUpload["buffs"] {
  const bySkill = new Map<string, ParticipantUpload["buffs"][number]>();
  for (const buff of [...a, ...b]) {
    const existing = bySkill.get(buff.skill);
    if (!existing) {
      bySkill.set(buff.skill, { ...buff, givers: [...buff.givers] });
      continue;
    }

    bySkill.set(buff.skill, {
      skill: existing.skill,
      casts: existing.casts + buff.casts,
      skillId: existing.skillId || buff.skillId,
      uptimePermille: Math.max(existing.uptimePermille, buff.uptimePermille),
      spans: buff.uptimePermille > existing.uptimePermille ? buff.spans : existing.spans,
      givers: [...new Set([...existing.givers, ...buff.givers])].slice(0, 8),
    });
  }

  return [...bySkill.values()];
}

/**
 * Per the user: a real character rename otherwise splits one person across two participant rows
 * in the SAME upload forever, since the client has no way to know
 * "Alhamdulilah" and "Hidan" are the same real person - only a manually curated alias (see
 * players.aliasNamesNormalized) can say so. Runs once, before anything else touches
 * payload.participants, so every downstream step (self-participant count check, boss/roster
 * matching, participant insertion) only ever sees one row per real person. Two participants
 * collapse into one only when they resolve to the very same existing `players` row - two
 * genuinely different people who happen to share a normalized name on two different servers are
 * unaffected, since aliases are looked up within one specific serverId.
 */
function mergeDuplicateParticipants(participants: ParticipantUpload[], serverId: number): ParticipantUpload[] {
  const allOnServer = db.select().from(players).where(eq(players.serverId, serverId)).all();
  const canonicalIdOf = new Map<string, number>();
  for (const p of allOnServer) {
    canonicalIdOf.set(p.nameNormalized, p.id);
    for (const alias of p.aliasNamesNormalized) {
      canonicalIdOf.set(alias, p.id);
    }
  }

  // Group by canonical player id when one is known, otherwise by the reported name itself (a
  // brand new player this upload is introducing has no `players` row yet to key on).
  const groups = new Map<string | number, ParticipantUpload[]>();
  for (const participant of participants) {
    const normalized = normalizeName(participant.name);
    const key = canonicalIdOf.get(normalized) ?? normalized;
    const group = groups.get(key) ?? [];
    group.push(participant);
    groups.set(key, group);
  }

  return [...groups.values()].map((group) => {
    if (group.length === 1) {
      return group[0];
    }

    // The isSelf row (if any) wins for name/className/faction - it's the uploader's own
    // authoritative report of themselves, the same trust order insertParticipant already gives
    // a self-report over a third-person one.
    const primary = group.find((p) => p.isSelf) ?? group[0];
    return {
      ...primary,
      isSelf: group.some((p) => p.isSelf),
      totalDamage: group.reduce((sum, p) => sum + p.totalDamage, 0),
      // One estimated half makes the summed damage an estimate.
      estimated: group.some((p) => p.estimated),
      totalHealing: group.reduce((sum, p) => sum + p.totalHealing, 0),
      // idps/dps are already rates, not sums-of-rates - re-derived from the summed totals divided
      // by whichever single row's own rate implies the longest window, so a merge never invents a
      // faster clip than either half actually sustained on its own.
      dps: Math.max(...group.map((p) => p.dps)),
      idps: Math.max(...group.map((p) => p.idps)),
      damageTaken: group.reduce((sum, p) => sum + p.damageTaken, 0),
      damageAbsorbed: group.reduce((sum, p) => sum + p.damageAbsorbed, 0),
      // every uploader read the same bar: the most one of them credited, not the sum
      stagger: Math.max(...group.map((p) => p.stagger)),
      combatPower: primary.combatPower ?? group.find((p) => p.combatPower != null)?.combatPower ?? null,
      shieldsGiven: [...group.flatMap((p) => p.shieldsGiven).reduce((acc, g) => acc.set(g.playerName, (acc.get(g.playerName) ?? 0) + g.amount), new Map<string, number>())].map(([playerName, amount]) => ({ playerName, amount })),
      skills: group.reduce((acc, p) => mergeSkillLists(acc, p.skills), [] as ParticipantUpload["skills"]),
      healSkills: group.reduce((acc, p) => mergeSkillLists(acc, p.healSkills), [] as ParticipantUpload["healSkills"]),
      buffs: group.reduce((acc, p) => mergeBuffLists(acc, p.buffs), [] as ParticipantUpload["buffs"]),
      timeline: group.map((p) => p.timeline).filter((t) => t !== undefined).sort((a, b) => Number(b!.realUses === true) - Number(a!.realUses === true) || b!.times.length - a!.times.length)[0],
    };
  });
}

/**
 * `receivedAt` is the moment the upload reached the server, in the database's own text format. An upload that waited for the NC check or
 * a review is only merged later, but the fight must show up (feed, "x minutes ago") at the time it was really uploaded, so the encounter
 * is never dated later than its earliest upload.
 */
export function processUpload(payload: UploadPayload, receivedAt?: string): ProcessResult {
  // One transaction for the whole upload: the dozens of single inserts commit (and sync to disk) once instead of one by one, and a
  // failure half way leaves no half-written fight behind.
  return sqlite.transaction((): ProcessResult => {
    serversOfThisUpload = new Map();
    let result: ProcessResult;
    try {
      result = processUploadAt(payload);
    } finally {
      serversOfThisUpload = null;
    }
    if (receivedAt) {
      db.update(encounters)
        .set({ createdAt: sql`min(${encounters.createdAt}, ${receivedAt})` })
        .where(eq(encounters.id, result.encounterId))
        .run();
    }
    return result;
  })();
}

/** The upload without the pull that was broken off before the fight (see falseStart.ts); as it came when it has none. */
export function cutFalseStart(payload: UploadPayload, bossId: number): UploadPayload {
  if (isWorldBossId(bossId)) {
    return payload;
  }
  const fight = fightClassOf(payload, bossId);
  const name = db.select({ name: bosses.name }).from(bosses).where(eq(bosses.id, bossId)).get()?.name ?? "";
  const falseStart = fight.isPartial || BOSSES_THAT_PAUSE.has(name) ? null : findFalseStart(payload, fight.bossRealMaxHp ?? payload.bossMaxHp);
  return falseStart ? withoutFalseStart(payload, falseStart) : payload;
}

function processUploadAt(payload: UploadPayload): ProcessResult {
  uploadOrigin = payload.startedAt;
  readAt = readAtOf(payload);
  const serverId = upsertServer(payload.serverFingerprint, payload.serverName);
  rehomePlayers(payload.participants, serverId);
  payload = { ...payload, participants: mergeDuplicateParticipants(withOwnClass(payload.participants), serverId) };
  const bossId = resolveBossId(payload);
  // Nightmare bosses carry one NPC id per level (Pinopi 2980040 = level 1 ... 2980049 = level 10), so
  // the level is read off the id when the client did not name it.
  if (payload.mode === "" && payload.bossNpcId !== undefined) {
    payload = { ...payload, mode: modeFromNpcId(bossId, payload.bossNpcId, payload.bossLevel) };
  }
  // The spawn value teaches the boss-health reference; a world boss has none worth keeping.
  if (!isWorldBossId(bossId)) {
    learnSpawnHp(payload.bossNpcId, payload.bossSpawnMaxHp);
  }
  payload = cutFalseStart(payload, bossId);
  uploadOrigin = payload.startedAt;
  const candidate = findCandidateEncounter(bossId, serverId, payload);

  if (candidate) {
    const candidateEncounterId = candidate.encounterId;
    if (candidate.shiftMs !== 0) {
      payload = {
        ...payload,
        startedAt: new Date(Date.parse(payload.startedAt) + candidate.shiftMs).toISOString(),
        endedAt: new Date(Date.parse(payload.endedAt) + candidate.shiftMs).toISOString(),
      };
      uploadOrigin = payload.startedAt;
    }
    mergeIntoEncounter(candidateEncounterId, serverId, bossId, payload);
    storeBossHp(candidateEncounterId, payload.bossHp ?? []);
    storeBossDebuffs(candidateEncounterId, payload.bossDebuffs ?? [], payload.bossDebuffsExact);
    storeStaggerTotal(candidateEncounterId, payload.staggerTotal);
    checkUploadedPlayers(payload.participants, serverId);
    return { status: "merged", encounterId: candidateEncounterId, serverId };
  }

  const encounterId = createEncounter(bossId, serverId, payload, fightClassOf(payload, bossId));
  storeBossHp(encounterId, payload.bossHp ?? []);
  storeBossDebuffs(encounterId, payload.bossDebuffs ?? [], payload.bossDebuffsExact);
  storeStaggerTotal(encounterId, payload.staggerTotal);
  checkUploadedPlayers(payload.participants, serverId);
  return { status: "created", encounterId, serverId };
}

/**
 * Files the players of a fight upload (server, name, faction, legion) without storing the fight, and queues their check against NC. For
 * the NC gate (see ncGate.ts), which has to know the players' state before the run may count. Returns the player rows in roster order.
 */
export function registerUploadPlayers(payload: UploadPayload): number[] {
  readAt = readAtOf(payload);
  const serverId = upsertServer(payload.serverFingerprint, payload.serverName);
  rehomePlayers(payload.participants, serverId);
  const ids = payload.participants.map((p) => upsertPlayer(p.name, serverOfParticipant(p, serverId), p.guild, factionOfParticipant(p), p.characterId));
  withOwnClass(payload.participants).forEach((p, i) => noteClassHint(ids[i], p.className));
  const entryLevel = entryLevelOf(payload);
  if (entryLevel > 0) {
    ids.forEach((id) => noteLevelHint(id, entryLevel));
  }
  checkUploadedPlayers(payload.participants, serverId);
  return ids;
}

/**
 * Stores the profiles of an upload that has no boss fight (see profilesUploadSchema): the server and
 * the players are found or created like for a fight, then each profile goes through upsertProfile
 * (a "seen" profile never replaces a "self" one there).
 */
export function processProfilesUpload(payload: ProfilesUploadPayload): { serverId: number; players: number } {
  return sqlite.transaction(() => {
    readAt = Date.now();
    const serverId = upsertServer(payload.serverFingerprint, payload.serverName);
    rehomePlayers(payload.participants, serverId);
    for (const participant of payload.participants) {
      const playerId = upsertPlayer(participant.name, serverOfParticipant(participant, serverId), participant.guild, factionOfParticipant(participant), participant.characterId);
      upsertProfile(playerId, participant.profile, readAt);
    }
    checkUploadedPlayers(payload.participants, serverId);
    return { serverId, players: payload.participants.length };
  })();
}
