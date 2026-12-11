import { and, eq, isNull } from "drizzle-orm";
import { db } from "./db/client.js";
import { playerPortraits, players, servers } from "./db/schema.js";
import { AION2_CLASS_BY_ID } from "./constants.js";
import { canonicalServer } from "./content/aion2Servers.js";
import { normalizeName } from "./matching/roster.js";
import { addPlayerFromNc, searchHits, type Hit } from "./ncMatch.js";
import { downloadPortrait, ncFetch, withinBudget } from "./portraitService.js";
import { PRIORITY } from "./refreshPolicy.js";

/**
 * The website's search for players we do not hold yet: the name is asked at NC (every global region), and the characters whose name contains the typed text (LIKE %name%) that are not in our database
 * are offered. Picking one (addNcPlayer) asks NC again for that character and files it as a player, confirmed by NC.
 *
 * Every visitor's search goes to NC, so the answers are remembered for a while (and a search that is running is shared), the route has its own rate limit, and the hourly NC budget
 * is respected (a visitor's search ranks with the profile views).
 */

type FetchFn = typeof fetch;

/** The regions of NC's global search (Taiwan and Korea are other versions of the game with their own server lists). */
export const WEB_SHARDS = ["eu", "as", "nae", "naw", "la"] as const;
/** The region digit of a server id (1 NA East, 2 NA West, 3 Europe, 4 LATAM, 5 Asia). */
const SHARD_OF_BLOCK: Record<number, (typeof WEB_SHARDS)[number]> = { 1: "nae", 2: "naw", 3: "eu", 4: "la", 5: "as" };
export const shardOfServerId = (serverId: number): (typeof WEB_SHARDS)[number] | null => (serverId >= 1000 && serverId <= 9999 ? (SHARD_OF_BLOCK[Math.floor(serverId / 100) % 10] ?? null) : null);

export const MAX_NAME_LENGTH = 24;
/** The name a visitor typed, cleaned; null when it cannot be a character name. */
export function cleanName(raw: unknown): string | null {
  const name = typeof raw === "string" ? raw.trim() : "";
  return name.length >= 2 && [...name].length <= MAX_NAME_LENGTH && !/[<>%_\\"]/.test(name) ? name : null;
}

export type NcCandidate = { name: string; serverId: number; serverName: string; race: 1 | 2; faction: "Elyos" | "Asmodian"; level: number; classId: number | null; className: string | null; hasPortrait: boolean; /** Set when we hold this player already: his profile opens on a click, nothing is fetched. */ known: KnownPlayer | null };
export type NcSearchResult = { candidates: NcCandidate[]; incomplete: boolean };

export class NcSearchBusy extends Error {}

/** The most characters offered at once. */
export const MAX_CANDIDATES = 50;
const REMEMBER_FOR = 10 * 60_000;
const MAX_REMEMBERED = 300;
const remembered = new Map<string, { at: number; hits: Promise<{ hits: Hit[]; incomplete: boolean }> }>();

const serverLabel = (serverId: number) => canonicalServer(`aion2:aion-2-server-${serverId}`, undefined).displayName ?? `Server ${serverId}`;

/** All characters whose name contains the typed text (a LIKE %name% search, as NC's own) in the global regions. A region that fails does not lose the others (incomplete); none answering throws. */
async function hitsOf(name: string, fetchFn: FetchFn): Promise<{ hits: Hit[]; incomplete: boolean }> {
  const wanted = normalizeName(name);
  const answers = await Promise.allSettled(WEB_SHARDS.map((shard) => searchHits(fetchFn, name, shard, {}, 2)));
  const failed = answers.filter((a) => a.status === "rejected").length;
  if (failed === answers.length) {
    throw new Error("NC search failed");
  }
  const hits = answers.flatMap((a) => (a.status === "fulfilled" ? a.value : [])).filter((h) => normalizeName(h.name).includes(wanted));
  return { hits, incomplete: failed > 0 };
}

function rememberedHits(name: string, fetchFn: FetchFn, now: number) {
  const key = normalizeName(name);
  const found = remembered.get(key);
  if (found && now - found.at < REMEMBER_FOR) {
    return found.hits;
  }
  if (!withinBudget(PRIORITY.view, now)) {
    throw new NcSearchBusy();
  }
  if (remembered.size >= MAX_REMEMBERED) {
    remembered.clear();
  }
  const hits = hitsOf(name, fetchFn);
  remembered.set(key, { at: now, hits });
  // a failed or incomplete search is not worth remembering: the next visitor tries again
  hits.then(
    (r) => r.incomplete && remembered.get(key)?.hits === hits && remembered.delete(key),
    () => remembered.get(key)?.hits === hits && remembered.delete(key),
  );
  return hits;
}

export type KnownPlayer = { id: number; slug: string | null; portraitUrl: string | null };

/** The (not deleted) player of this name on the server of that NC id, when we hold one. */
export function knownPlayer(name: string, serverId: number): KnownPlayer | null {
  const { fingerprint, displayName } = canonicalServer(`aion2:aion-2-server-${serverId}`, undefined);
  const row = db
    .select({ id: players.id, slug: players.slug })
    .from(players)
    .innerJoin(servers, eq(players.serverId, servers.id))
    .where(and(eq(servers.fingerprint, fingerprint), eq(servers.displayName, displayName ?? ""), eq(players.nameNormalized, normalizeName(name)), isNull(players.deletedAt)))
    .get();
  if (!row) {
    return null;
  }
  const portrait = db.select({ status: playerPortraits.status, fetchedAt: playerPortraits.fetchedAt }).from(playerPortraits).where(eq(playerPortraits.playerId, row.id)).get();
  return { id: row.id, slug: row.slug, portraitUrl: portrait?.status === "ok" ? `/api/players/${row.id}/portrait?v=${portrait.fetchedAt}` : null };
}

export const candidateOf = (h: Hit): NcCandidate => ({
  name: h.name,
  serverId: h.serverId,
  serverName: serverLabel(h.serverId),
  race: h.race,
  faction: h.race === 1 ? "Elyos" : "Asmodian",
  level: h.level,
  classId: h.classId,
  className: h.classId !== null ? (AION2_CLASS_BY_ID[h.classId] ?? null) : null,
  hasPortrait: h.charKey !== undefined,
  known: knownPlayer(h.name, h.serverId),
});

/** The pictures the portrait route may fetch: only characters a search just listed (it is no open proxy to NC). */
const portraitKeys = new Map<string, string>();
const pictures = new Map<string, { at: number; bytes: Buffer }>();
const PICTURE_FOR = 60 * 60_000;
const MAX_PICTURES = 300;

/** The portrait of a candidate (by server and name, as the page names it), as image bytes; null when unknown, not listed by a search or NC has none. */
export async function candidatePortrait(serverId: number, name: string, fetchFn: FetchFn = ncFetch, now = Date.now()): Promise<Buffer | null> {
  const wanted = normalizeName(name);
  const charKey = portraitKeys.get(`${serverId}:${wanted}`);
  if (!charKey) {
    return null;
  }
  const kept = pictures.get(charKey);
  if (kept && now - kept.at < PICTURE_FOR) {
    return kept.bytes;
  }
  if (!withinBudget(PRIORITY.view, now)) {
    return null;
  }
  const bytes = await downloadPortrait(fetchFn, { charKey, serverId, characterId: null });
  if (pictures.size >= MAX_PICTURES) {
    pictures.clear();
  }
  pictures.set(charKey, { at: now, bytes });
  return bytes;
}

/** The characters NC lists for that text (exact names first), each marked when we hold the player already. Throws NcSearchBusy when the hourly budget is used up, any other error when NC did not answer at all. */
export async function searchNcPlayers(name: string, fetchFn: FetchFn = ncFetch, now = Date.now()): Promise<NcSearchResult> {
  const { hits, incomplete } = await rememberedHits(name, fetchFn, now);
  const wanted = normalizeName(name);
  // exact names first, then the shorter (closer) ones, then the higher levels; a short text matches very many names
  const rank = (h: Hit) => (normalizeName(h.name) === wanted ? 0 : 1);
  const candidates = hits
    .sort((a, b) => rank(a) - rank(b) || a.name.length - b.name.length || b.level - a.level)
    .slice(0, MAX_CANDIDATES);
  if (portraitKeys.size > 2000) {
    portraitKeys.clear();
  }
  for (const h of candidates) {
    if (h.charKey) {
      portraitKeys.set(`${h.serverId}:${normalizeName(h.name)}`, h.charKey);
    }
  }
  return { candidates: candidates.map(candidateOf), incomplete };
}

/** Files the character the visitor picked: confirmed by NC first (a hit of that exact name on that server), never from the visitor's word alone. Null when NC does not list it. */
export async function addNcPlayer(name: string, serverId: number, fetchFn: FetchFn = ncFetch, now = Date.now()): Promise<{ playerId: number; created: boolean } | null> {
  const shard = shardOfServerId(serverId);
  if (shard === null) {
    return null;
  }
  const wanted = normalizeName(name);
  const sameCharacter = (h: Hit) => h.serverId === serverId && normalizeName(h.name) === wanted;
  // the search the visitor just saw is as good as asking again
  const seen = remembered.get(wanted);
  let hit = seen && now - seen.at < REMEMBER_FOR ? (await seen.hits.catch(() => null))?.hits.find(sameCharacter) : undefined;
  if (!hit) {
    if (!withinBudget(PRIORITY.view, now)) {
      throw new NcSearchBusy();
    }
    hit = (await searchHits(fetchFn, name, shard, { serverId }, 2)).find(sameCharacter);
  }
  return hit ? addPlayerFromNc(hit, now) : null;
}

/** For tests. */
export function forgetRememberedSearches(): void {
  remembered.clear();
}
