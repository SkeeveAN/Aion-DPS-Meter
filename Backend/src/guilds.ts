import { createHash } from "node:crypto";
import { and, asc, eq, gt, isNull, like, sql } from "drizzle-orm";
import { db } from "./db/client.js";
import { guilds, playerNcCharacter, playerNcMatch, playerProfiles, players, servers } from "./db/schema.js";
import { AION2_CLASS_BY_ID } from "./constants.js";
import { profileBadge, type ProfileBadge } from "./profileBadge.js";
import { averageItemLevelOf, odyleOf } from "./profile.js";
import { factionOfServerName } from "./factions.js";
import { slugify, uniqueSlug } from "./seo/slug.js";

/**
 * Legions are not a table of their own: the game names a player's legion next to the character, and
 * players.guild keeps the latest one that was seen. A legion is therefore a name on one server, and its
 * members are the players we have seen under that name - not necessarily everybody who is in it.
 */
export interface GuildInfo {
  slug: string;
  name: string;
  serverId: number;
  serverName: string;
  memberCount: number;
  /** The faction of the legion's server ("" when the server is unknown). */
  faction: string;
  /** Only with listGuilds({ stats: true }): the members' classes (English names) and the average of their average item levels. */
  classes?: Record<string, number>;
  avgItemLevel?: number | null;
}

export interface GuildMember extends ProfileBadge {
  id: number;
  slug: string | null;
  name: string;
  className: string | null;
  level: number | null;
  /** NC's gear power (what the profile shows), else the game's own gear score from an opened character window. */
  gearScore: number | null;
  /** NC's combat power, as on the profile. */
  combatPower: number | null;
  /** Our own average item level of the worn gear. */
  avgItemLevel: number | null;
  /** The Odyle energy now (count, bonus from stones) and the energy still lying in items; null when the member never uploaded it. complete false = not current. */
  odyle: { count: number; bonus: number; items: number; complete: boolean; at: string } | null;
}

const odyleSummary = (json: string | null): GuildMember["odyle"] => {
  const o = odyleOf(json);
  return o ? { count: o.count, bonus: o.bonus, items: o.items, complete: o.complete, at: o.at } : null;
};

const normalizeGuild = (name: string) => name.trim().toLowerCase();

/** The legion row of a name on a server, created when it is new. */
export function ensureGuild(name: string, serverId: number): number {
  const trimmed = name.trim();
  const norm = normalizeGuild(trimmed);
  const found = db.select({ id: guilds.id }).from(guilds).where(and(eq(guilds.serverId, serverId), eq(guilds.nameNormalized, norm))).get();
  if (found) {
    return found.id;
  }
  const id = Number(db.insert(guilds).values({ name: trimmed, nameNormalized: norm, serverId }).run().lastInsertRowid);
  // The link is made right away: the read threads cannot write, and the lists they build need every legion to have one.
  assignGuildSlugs();
  return id;
}

/**
 * Points a player at the legion row that matches his legion name and his server. A legion that only this player belonged to
 * moves with him (it keeps its row and its link); otherwise the legion of that name on his server is used or created.
 * Returns true when the link changed.
 */
export function linkPlayerGuild(playerId: number): boolean {
  const p = db.select({ guild: players.guild, serverId: players.serverId, guildId: players.guildId }).from(players).where(eq(players.id, playerId)).get();
  if (!p) {
    return false;
  }
  const name = (p.guild ?? "").trim();
  if (!name || p.serverId === null) {
    if (p.guildId !== null) {
      db.update(players).set({ guildId: null }).where(eq(players.id, playerId)).run();
      return true;
    }
    return false;
  }
  const norm = normalizeGuild(name);
  const target = db.select({ id: guilds.id }).from(guilds).where(and(eq(guilds.serverId, p.serverId), eq(guilds.nameNormalized, norm))).get();
  if (target) {
    if (p.guildId === target.id) {
      return false;
    }
    db.update(players).set({ guildId: target.id }).where(eq(players.id, playerId)).run();
    return true;
  }
  const current = p.guildId !== null ? db.select().from(guilds).where(eq(guilds.id, p.guildId)).get() : undefined;
  if (current && current.nameNormalized === norm) {
    const members = db.select({ n: sql<number>`count(*)` }).from(players).where(eq(players.guildId, current.id)).get()?.n ?? 0;
    if (members <= 1) {
      db.update(guilds).set({ serverId: p.serverId }).where(eq(guilds.id, current.id)).run();
      return true;
    }
  }
  db.update(players).set({ guildId: ensureGuild(name, p.serverId) }).where(eq(players.id, playerId)).run();
  return true;
}

/**
 * The legion NC's own character page names beats what a client reported: clients now and then name a wrong legion for the own
 * character (data of another character, an id that was handed out again), NC's page cannot. Only for a player the check verified
 * with that page's character, and only when NC names a legion at all (a player NC shows without one may just have joined: the
 * client's word stands). Sets the legion name and the link. Returns true when it changed.
 */
export function reconcileGuildWithNc(playerId: number): boolean {
  const row = db
    .select({ guild: players.guild, ncGuild: playerNcCharacter.ncGuild, characterStatus: playerNcCharacter.status, matchStatus: playerNcMatch.status })
    .from(players)
    .innerJoin(playerNcCharacter, eq(playerNcCharacter.playerId, players.id))
    .innerJoin(playerNcMatch, eq(playerNcMatch.playerId, players.id))
    .where(eq(players.id, playerId))
    .get();
  const nc = (row?.ncGuild ?? "").trim();
  if (!row || row.characterStatus !== "ok" || row.matchStatus !== "verified" || !nc || normalizeGuild(nc) === normalizeGuild(row.guild ?? "")) {
    return false;
  }
  db.update(players).set({ guild: nc }).where(eq(players.id, playerId)).run();
  linkPlayerGuild(playerId);
  return true;
}

/** Makes every player's legion link match his legion name and server again (after moves done outside the upload path). */
export function syncGuilds(): number {
  // The migration normalised names with SQLite's lower(), which only handles ASCII; bring every row to the same spelling as the code uses.
  for (const g of db.select({ id: guilds.id, name: guilds.name, norm: guilds.nameNormalized }).from(guilds).all()) {
    const norm = normalizeGuild(g.name);
    if (norm !== g.norm) {
      try {
        db.update(guilds).set({ nameNormalized: norm }).where(eq(guilds.id, g.id)).run();
      } catch {
        // Another row of the same server already has that spelling: the players of this one are linked to that one below.
      }
    }
  }
  const rows = db
    .select({ id: players.id, guild: players.guild, serverId: players.serverId, guildId: players.guildId, gServer: guilds.serverId, gNorm: guilds.nameNormalized })
    .from(players)
    .leftJoin(guilds, eq(players.guildId, guilds.id))
    .orderBy(asc(players.id))
    .all();
  let changed = 0;
  for (const r of rows) {
    const name = (r.guild ?? "").trim();
    const ok = name ? r.guildId !== null && r.gServer === r.serverId && r.gNorm === normalizeGuild(name) : r.guildId === null;
    if (!ok && linkPlayerGuild(r.id)) {
      changed++;
    }
  }
  return changed;
}

/** Gives every legion without a link its slug "<legion>-<server>" (a Latin name reads in the address, any other falls back to a short hash). Kept once set. */
export function assignGuildSlugs(): number {
  const missing = db
    .select({ id: guilds.id, name: guilds.name, serverId: guilds.serverId, serverName: servers.displayName })
    .from(guilds)
    .innerJoin(servers, eq(guilds.serverId, servers.id))
    .where(isNull(guilds.slug))
    .all()
    // Sorted first, so a clash of two names that slugify alike always resolves the same way.
    .sort((a, b) => a.serverId - b.serverId || a.name.localeCompare(b.name));
  if (missing.length === 0) {
    return 0;
  }
  const taken = new Set(db.select({ slug: guilds.slug }).from(guilds).all().map((r) => r.slug).filter((x): x is string => x !== null));
  for (const g of missing) {
    const server = slugify(g.serverName ?? "") || `server-${g.serverId}`;
    const base = slugify(g.name)
      ? `${slugify(g.name)}-${server}`
      : `legion-${createHash("sha1").update(`${g.serverId}:${g.name}`).digest("hex").slice(0, 8)}-${server}`;
    const slug = uniqueSlug(base, (s) => taken.has(s));
    taken.add(slug);
    db.update(guilds).set({ slug }).where(eq(guilds.id, g.id)).run();
  }
  return missing.length;
}

/** Every legion that has members, with its stored slug. */
export function listGuilds(options: { stats?: boolean } = {}): GuildInfo[] {
  const steps = listGuildsSteps(options);
  let step = steps.next();
  while (!step.done) {
    step = steps.next();
  }
  return step.value;
}

/** The same list for the website's big list: it gives the event loop a turn between the chunks, so reading every member's gear (about a second) no longer stalls uploads and other pages. */
export async function listGuildsAsync(options: { stats?: boolean } = {}): Promise<GuildInfo[]> {
  const steps = listGuildsSteps(options);
  let step = steps.next();
  while (!step.done) {
    await new Promise((resolve) => setImmediate(resolve));
    step = steps.next();
  }
  return step.value;
}

function* listGuildsSteps(options: { stats?: boolean }): Generator<void, GuildInfo[]> {
  assignGuildSlugs();
  // Read in pages by player id: one query over every member (gear included) kept the event loop busy for 0.7 s, a page of 3000 for about 40 ms.
  const readPage = (after: number) =>
    db
      .select({
        pid: players.id,
        gid: guilds.id,
        slug: guilds.slug,
        name: guilds.name,
        serverId: guilds.serverId,
        serverName: servers.displayName,
        classId: playerProfiles.classId,
        // The gear lists are the heavy column and only the stats view reads them; the member count alone (a player profile asks for it on
        // every visit) must not drag every member's gear out of the database.
        gearJson: options.stats ? playerProfiles.gearJson : sql<string | null>`null`,
      })
      .from(players)
      .innerJoin(guilds, eq(players.guildId, guilds.id))
      .innerJoin(servers, eq(guilds.serverId, servers.id))
      .leftJoin(playerProfiles, eq(playerProfiles.playerId, players.id))
      .where(and(gt(players.id, after), like(servers.fingerprint, "aion2:%"), isNull(players.deletedAt)))
      .orderBy(asc(players.id))
      .limit(3000)
      .all();

  const counts = new Map<number, { slug: string; name: string; serverId: number; serverName: string; count: number; classes: Record<string, number>; levels: number[] }>();
  for (let after = 0, page = readPage(after); page.length > 0; page = readPage(after)) {
    yield;
    after = page[page.length - 1]!.pid;
    for (const r of page) {
      const entry = counts.get(r.gid) ?? { slug: r.slug ?? "", name: r.name, serverId: r.serverId, serverName: r.serverName ?? "", count: 0, classes: {}, levels: [] };
      entry.count += 1;
      if (options.stats) {
        const cls = r.classId ? AION2_CLASS_BY_ID[r.classId] : undefined;
        if (cls) {
          entry.classes[cls] = (entry.classes[cls] ?? 0) + 1;
        }
        const level = r.gearJson ? averageItemLevelOf(r.gearJson) : null;
        if (level) {
          entry.levels.push(level);
        }
      }
      counts.set(r.gid, entry);
    }
  }

  return [...counts.values()]
    .sort((a, b) => a.serverId - b.serverId || a.name.localeCompare(b.name))
    .map((g) => {
      const info: GuildInfo = { slug: g.slug, name: g.name, serverId: g.serverId, serverName: g.serverName, memberCount: g.count, faction: factionOfServerName(g.serverName) };
      if (options.stats) {
        info.classes = g.classes;
        info.avgItemLevel = g.levels.length > 0 ? Math.round(g.levels.reduce((a, b) => a + b, 0) / g.levels.length) : null;
      }
      return info;
    });
}

/** The legion row of a link (indexed), without reading every player: a scraper walking thousands of links must not cost a full scan each. */
function guildBySlug(slug: string): { gid: number; slug: string; name: string; serverId: number; serverName: string } | null {
  const lookup = () =>
    db
      .select({ gid: guilds.id, slug: guilds.slug, name: guilds.name, serverId: guilds.serverId, serverName: servers.displayName })
      .from(guilds)
      .innerJoin(servers, eq(guilds.serverId, servers.id))
      .where(and(eq(guilds.slug, slug), like(servers.fingerprint, "aion2:%")))
      .get();
  let row = lookup();
  if (!row && db.select({ id: guilds.id }).from(guilds).where(isNull(guilds.slug)).limit(1).get()) {
    // A legion that was just created has no link yet: give it one, then look again.
    assignGuildSlugs();
    row = lookup();
  }
  return row ? { gid: row.gid, slug: row.slug ?? slug, name: row.name, serverId: row.serverId, serverName: row.serverName ?? "" } : null;
}

/** The link of a legion by server and name (indexed), for the player page. */
export function guildSlugOf(serverId: number, name: string): string | null {
  const norm = normalizeGuild(name);
  const find = () => db.select({ slug: guilds.slug }).from(guilds).where(and(eq(guilds.serverId, serverId), eq(guilds.nameNormalized, norm))).get();
  let row = find();
  if (row && row.slug === null) {
    assignGuildSlugs();
    row = find();
  }
  return row?.slug ?? null;
}

export function findGuild(slug: string): { guild: GuildInfo; members: GuildMember[] } | null {
  const hit = guildBySlug(slug);
  if (!hit) {
    return null;
  }
  const guild: GuildInfo = { slug: hit.slug, name: hit.name, serverId: hit.serverId, serverName: hit.serverName, memberCount: 0, faction: factionOfServerName(hit.serverName) };
  const rows = db
    .select({
      id: players.id,
      slug: players.slug,
      name: players.name,
      classId: playerProfiles.classId,
      level: playerProfiles.level,
      gearJson: playerProfiles.gearJson,
      gearScore: playerProfiles.gearScore,
      profileSource: playerProfiles.source,
      ncCharacterId: playerNcCharacter.characterId,
      ncAttributes: playerNcCharacter.attributesJson,
      ncItemLevel: playerNcCharacter.itemLevel,
      ncCombatPower: playerNcCharacter.combatPower,
      odyleJson: playerProfiles.odyleJson,
    })
    .from(players)
    .leftJoin(playerProfiles, eq(playerProfiles.playerId, players.id))
    .leftJoin(playerNcCharacter, eq(playerNcCharacter.playerId, players.id))
    .innerJoin(guilds, eq(players.guildId, guilds.id))
    .where(and(eq(guilds.serverId, guild.serverId), eq(guilds.nameNormalized, normalizeGuild(guild.name)), isNull(players.deletedAt)))
    .all();
  const members = rows
    .map((r) => ({
      id: r.id,
      slug: r.slug,
      name: r.name,
      className: r.classId ? (AION2_CLASS_BY_ID[r.classId] ?? null) : null,
      level: r.level,
      gearScore: r.ncItemLevel ?? r.gearScore,
      combatPower: r.ncCombatPower,
      avgItemLevel: r.gearJson ? averageItemLevelOf(r.gearJson) : null,
      odyle: odyleSummary(r.odyleJson),
      ...profileBadge(r.profileSource, r.ncCharacterId, r.ncAttributes),
    }))
    .sort((a, b) => (b.level ?? 0) - (a.level ?? 0) || a.name.localeCompare(b.name));
  if (members.length === 0) {
    return null;
  }
  guild.memberCount = members.length;
  return { guild, members };
}
