import { readFileSync, statSync } from "node:fs";
import { sqlite } from "../db/client.js";
import { env } from "../env.js";
import { splitConquest } from "../../../Web-Frontend/game-data.js";
import { factionOfServerName } from "../factions.js";
import { nameOf } from "../content/aion2Servers.js";

type Row = Record<string, number | string | null>;
const all = (sql: string, ...params: unknown[]) => sqlite.prepare(sql).all(...params) as Row[];
const one = (sql: string, ...params: unknown[]) => (sqlite.prepare(sql).get(...params) ?? {}) as Row;
const num = (v: unknown) => Number(v ?? 0);

/** When each client version was released (Web-Frontend/releases.json, written by Tools/changelog/gen.mjs from the git tags). */
function releaseTimes(): { version: string; at: number }[] {
  try {
    const raw = JSON.parse(readFileSync(new URL("../../../Web-Frontend/releases.json", import.meta.url), "utf8")) as Record<string, string>;
    return Object.entries(raw).map(([version, iso]) => ({ version, at: Date.parse(iso) })).filter((r) => Number.isFinite(r.at)).sort((a, b) => a.at - b.at);
  } catch {
    return [];
  }
}

/**
 * Client versions seen in the uploads of the last 30 days, each upload judged against the newest release at the moment it
 * arrived: "current" (that very version), "outdated" (an older release was still in use) or "unknown" (a version that was
 * never released at that time, e.g. a local build). Version numbers are no order (0.9.57 came after 0.15.x), only the
 * release times are.
 */
function versionUsage() {
  const releases = releaseTimes();
  const when = new Map(releases.map((r) => [r.version, r.at]));
  type Agg = { uploads: number; users: Set<string>; current: number; outdated: number; unknown: number; last: string };
  const byVersion = new Map<string, Agg>();
  const total = { current: 0, outdated: 0, unknown: 0 };
  const rows = all("select client_version v, received_at t, ip_hash h from uploads where received_at >= datetime('now','-30 days')");
  for (const r of rows) {
    const version = String(r.v || "?");
    const t = Date.parse(`${String(r.t).replace(" ", "T")}Z`);
    let latest: string | null = null;
    for (const rel of releases) {
      if (rel.at <= t) latest = rel.version;
      else break;
    }
    const released = when.get(version);
    const kind = released === undefined || released > t ? "unknown" : version === latest ? "current" : "outdated";
    const a = byVersion.get(version) ?? { uploads: 0, users: new Set<string>(), current: 0, outdated: 0, unknown: 0, last: "" };
    a.uploads++;
    a.users.add(String(r.h));
    a[kind]++;
    total[kind]++;
    if (String(r.t) > a.last) a.last = String(r.t);
    byVersion.set(version, a);
  }
  const versions = [...byVersion.entries()]
    .map(([version, a]) => ({
      version,
      released: when.has(version) ? new Date(when.get(version)!).toISOString() : null,
      uploads: a.uploads,
      uploaders: a.users.size,
      current: a.current,
      outdated: a.outdated,
      unknown: a.unknown,
      lastUpload: a.last,
    }))
    .sort((x, y) => (y.released ? Date.parse(y.released) : 0) - (x.released ? Date.parse(x.released) : 0) || y.uploads - x.uploads);
  return { versions, total };
}

const ASCENSION_WORDS: Record<string, string> = { easy: "Easy", medium: "Medium", hard: "Hard", extreme: "Extreme" };

/** A fight's difficulty label (English, the statistics page is English): "Nightmare 10", "Conquest 3", "Ascension Hard", "World Boss". "" for none. */
function labelOf(category: string, mode: string, instance: string): string {
  const stage = /^\d+$/.test(mode) ? Number(mode) : 0;
  if (category === "nightmare" && stage > 0) {
    return `Nightmare ${stage}`;
  }
  if (category === "transcendence" && stage > 0) {
    return `Transcendence ${stage}`;
  }
  if (category === "ascension" && ASCENSION_WORDS[mode]) {
    return `Ascension ${ASCENSION_WORDS[mode]}`;
  }
  if (category === "expedition") {
    const conquest = splitConquest(instance);
    return conquest ? `Conquest ${conquest.stars.length}${conquest.hard ? " Hard" : ""}` : "Explore";
  }
  return { hideout: "Hideout", sanctuary: "Sanctuary", event: "Event", worldboss: "World Boss" }[category] ?? "";
}

/** Totals that are safe to show to everybody: counts only, nothing that identifies a person. */
export function publicStats() {
  const players = num(one("select count(*) n from players").n);
  const own = num(one("select count(*) n from player_profiles where source = 'self'").n);
  const seen = num(one("select count(*) n from player_profiles where source = 'seen'").n);
  const ncProfiles = num(one("select count(*) n from player_profiles where source = 'nc'").n);
  const encounters = num(one("select count(*) n from encounters where is_partial = 0").n);
  const uploads = num(one("select count(*) n from uploads").n);
  const dl = one("select count(*) total, sum(downloaded_at >= datetime('now','-30 days')) last30 from downloads where is_bot = 0");
  const perDay = all(
    "select date(created_at) day, count(*) n from encounters where is_partial = 0 and created_at >= datetime('now','-30 days') group by day order by day",
  ).map((r) => ({ day: String(r.day), count: num(r.n) }));
  const classes = all("select class_name name, count(distinct player_id) n from encounter_participants group by class_name order by n desc limit 12").map((r) => ({ name: String(r.name), count: num(r.n) }));
  // A player's faction is the one the client reported for him (in a fight; the profile's faction field is no faction - Elyos characters carry 1 and 2 there); old uploads filed everybody under the uploader's server, so a player whose
  // faction doesn't match that server's can't really be there: he is counted as "unknown server" of that region, never under the wrong server.
  const serverRows = all(
    `select name, faction, sfaction, count(*) n from (
       select coalesce(s.display_name, s.fingerprint) name,
         (select c.faction from server_catalog c where c.name = s.display_name and c.game = 'aion2' limit 1) sfaction,
         coalesce(nullif(p.faction, ''), nullif((select ep.faction from encounter_participants ep where ep.player_id = p.id and ep.faction <> '' order by ep.id desc limit 1), ''), '') faction
       from players p join servers s on s.id = p.server_id
     ) group by name, faction, sfaction`,
  );
  const serverCounts = new Map<string, { name: string; faction: string; count: number; unknown?: boolean }>();
  for (const r of serverRows) {
    const name = String(r.name);
    const serverFaction = (r.sfaction ? String(r.sfaction) : factionOfServerName(name)) || String(r.faction ?? "");
    const faction = String(r.faction || serverFaction);
    const unknown = faction !== serverFaction;
    // An unknown server keeps only its region ("Europe"); the website writes the words in the visitor's language.
    const shown = unknown ? name.split(" - ")[0] : name;
    const key = `${shown}|${faction}|${unknown}`;
    const row = serverCounts.get(key) ?? { name: shown, faction, count: 0, ...(unknown ? { unknown } : {}) };
    row.count += num(r.n);
    serverCounts.set(key, row);
  }
  const servers = [...serverCounts.values()].sort((x, y) => y.count - x.count);
  const topBosses = all(
    `select b.name_en en, b.name name, coalesce(i.name_en, i.name) instance, i.category cat, e.mode mode, count(*) n from encounters e join bosses b on b.id = e.boss_id join instances i on i.id = b.instance_id where b.is_trash_mob = 0 and e.is_partial = 0 group by e.boss_id, e.mode order by n desc limit 10`,
  ).map((r) => ({ name: String(r.en ?? r.name), instance: String(r.instance), label: labelOf(String(r.cat ?? ""), String(r.mode ?? ""), String(r.instance)), count: num(r.n) }));
  return {
    players,
    ownProfiles: own,
    seenProfiles: seen,
    ncProfiles,
    encounters,
    uploads,
    downloads: { total: num(dl.total), last30: num(dl.last30) },
    encountersPerDay: perDay,
    classes,
    servers,
    topBosses,
  };
}

/** Operator view: everything above plus who is active, which client versions are out there and the health of the intake. */
export function privateStats() {
  const uploadsPerDay = all(
    "select date(received_at) day, count(*) n, count(distinct ip_hash) u from uploads where received_at >= datetime('now','-30 days') group by day order by day",
  ).map((r) => ({ day: String(r.day), uploads: num(r.n), uploaders: num(r.u) }));
  const activeUploaders = (days: number) => num(one("select count(distinct ip_hash) n from uploads where received_at >= datetime('now', ?)", `-${days} days`).n);
  // Unique uploaders per server: distinct salted IP hashes of the uploads filed under that server (rejected ones don't count); a hash is no person, but the closest thing the data has.
  const uploaderServers = all(
    `select coalesce(s.display_name, s.fingerprint) name,
       (select c.faction from server_catalog c where c.name = s.display_name and c.game = 'aion2' limit 1) sfaction,
       count(distinct u.ip_hash) n
     from uploads u join servers s on s.id = u.server_id where u.status <> 'rejected' group by u.server_id order by n desc`,
  ).map((r) => ({ name: String(r.name), faction: (r.sfaction ? String(r.sfaction) : factionOfServerName(String(r.name))) || "", count: num(r.n) }));
  const { versions, total: versionTotals } = versionUsage();
  const status = Object.fromEntries(all("select status s, count(*) n from uploads group by status").map((r) => [String(r.s), num(r.n)]));
  // Turned-away uploads are only counted since 0087 (rejected_counts), no longer kept as rows: the count joins the rows that were kept.
  status.rejected = (status.rejected ?? 0) + num(one("select coalesce(sum(count), 0) n from rejected_counts").n);
  // "deleted" = NC no longer has the character (shown apart from "none"). How far the automatic check of the players against NC's character search is (see ncMatch.ts); "unchecked" players have no result yet.
  const ncMatch: Record<string, number> = Object.fromEntries(all("select case when m.status = 'none' and p.deleted_at is not null then 'deleted' else m.status end s, count(*) n from player_nc_match m join players p on p.id = m.player_id group by s").map((r) => [String(r.s), num(r.n)]));
  ncMatch.unchecked = Math.max(0, num(one("select count(*) n from players").n) - Object.values(ncMatch).reduce((x, y) => x + y, 0));
  const newPlayersPerWeek = all(
    "select strftime('%Y-W%W', first_seen_at) week, count(*) n from players group by week order by week desc limit 8",
  ).map((r) => ({ week: String(r.week), count: num(r.n) }));
  const downloadsPerDay = all(
    "select date(downloaded_at) day, count(*) n, count(distinct ip_hash) u from downloads where is_bot = 0 and downloaded_at >= datetime('now','-30 days') group by day order by day",
  ).map((r) => ({ day: String(r.day), clicks: num(r.n), unique: num(r.u) }));
  const downloadsByTag = all("select tag, count(*) n from downloads where is_bot = 0 group by tag order by max(id) desc limit 8").map((r) => ({ tag: String(r.tag), count: num(r.n) }));
  // Which game servers (IP:port) the clients captured from, with the server ids they reported there: the
  // evidence for telling the regions apart.
  const gameServers = all(
    `select game_server addr, count(*) n, group_concat(distinct client_server_id) ids from uploads where game_server is not null group by game_server order by n desc limit 40`,
  ).map((r) => ({ address: String(r.addr), uploads: num(r.n), serverIds: String(r.ids ?? "") }))
    .map((r) => ({ address: r.address, uploads: r.uploads, servers: r.serverIds.split(",").filter(Boolean).map((id) => nameOf(Number(id)) ?? `server ${id}`).join(", ") }));
  const last = one("select max(received_at) a from uploads").a;
  const completeness = one(
    `select sum(gear_json <> '[]') gear, sum(skills_json <> '[]') skills, sum(daevanion_json <> '[]') daevanion, count(*) n from player_profiles where source = 'self'`,
  );
  const statusCounts = (table: string) => Object.fromEntries(all(`select status s, count(*) n from ${table} group by status`).map((r) => [String(r.s), num(r.n)]));
  const guildCount = num(one("select count(*) n from guilds").n);
  let dbBytes = 0;
  try {
    dbBytes = statSync(env.DATABASE_PATH).size;
  } catch {
    // size is informational only
  }
  // Every boss with at least one fight; conquest bosses carry their star rating ("Vakron ★★") like on the site.
  const bossFights = all(
    `select coalesce(b.name_en, b.name) name, coalesce(i.name_en, i.name) instance, count(*) n from encounters e join bosses b on b.id = e.boss_id join instances i on i.id = b.instance_id where b.is_trash_mob = 0 and e.is_partial = 0 group by e.boss_id order by n desc`,
  ).map((r) => {
    const conquest = splitConquest(String(r.instance));
    return { boss: conquest ? `${r.name} ${conquest.stars}${conquest.hard ? " (Hard)" : ""}` : String(r.name), instance: conquest ? conquest.base : String(r.instance), count: num(r.n) };
  });
  return {
    ...publicStats(),
    bossFights,
    gameServers,
    uploadsPerDay,
    uploaderServers,
    activeUploaders: { d1: activeUploaders(1), d7: activeUploaders(7), d30: activeUploaders(30) },
    versions,
    versionTotals,
    uploadStatus: status,
    ncMatch,
    ncCharacter: statusCounts("player_nc_character"),
    portraits: statusCounts("player_portraits"),
    guildCount,
    newPlayersPerWeek,
    downloadsPerDay,
    downloadsByTag,
    botDownloads: num(one("select count(*) n from downloads where is_bot = 1").n),
    lastUpload: last ? String(last) : null,
    ownProfileCompleteness: { gear: num(completeness.gear), skills: num(completeness.skills), daevanion: num(completeness.daevanion), total: num(completeness.n) },
    dbBytes,
  };
}

const esc = (v: string) => v.replace(/\\/g, "\\\\").replace(/"/g, '\\"').replace(/\n/g, " ");

export type PrivateStats = ReturnType<typeof privateStats>;
/** What the metrics need besides the database: state of this process (the last check against NC's lists, the requests towards NC). -1 = not checked yet. */
export type ProcessGauges = { serverProblems: number; classProblems: number; ncRequestsLastHour: number };

/** Prometheus text exposition of the operator numbers (pure: the numbers come in, nothing is counted here). */
export function metricsTextFor(p: PrivateStats, g: ProcessGauges): string {
  const out: string[] = [];
  const metric = (name: string, help: string, type: "gauge" | "counter", samples: [Record<string, string> | null, number][]) => {
    out.push(`# HELP ${name} ${help}`, `# TYPE ${name} ${type}`);
    for (const [labels, value] of samples) {
      const l = labels ? `{${Object.entries(labels).map(([k, v]) => `${k}="${esc(v)}"`).join(",")}}` : "";
      out.push(`${name}${l} ${value}`);
    }
  };
  metric("aiondps_players", "Distinct players known (name + server).", "gauge", [[null, p.players]]);
  const byRegion = new Map<string, number>();
  for (const sv of p.servers) {
    const region = sv.name.split(" - ")[0];
    const key = `${/\[\d+\]/.test(region) ? "unresolved" : region}|${sv.faction}`;
    byRegion.set(key, (byRegion.get(key) ?? 0) + sv.count);
  }
  metric("aiondps_players_by_region", "Players known per region and faction (kept coarse on purpose: per server would be about 70 series).", "gauge", [...byRegion].map(([k, n]) => [{ region: k.split("|")[0], faction: k.split("|")[1] || "unknown" }, n]));
  metric("aiondps_players_by_class", "Distinct players per class (top 12).", "gauge", p.classes.map((c) => [{ class: c.name }, c.count]));
  metric("aiondps_guilds", "Legions known (name + server).", "gauge", [[null, p.guildCount]]);
  metric("aiondps_nc_match_players", "Players by result of the check against NC's character search (unchecked = no result yet).", "gauge", Object.entries(p.ncMatch).map(([s, n]) => [{ status: s }, n]));
  metric("aiondps_nc_character_players", "Players by result of the last fetch of NC's character page (ok / none / error).", "gauge", Object.entries(p.ncCharacter).map(([s, n]) => [{ status: s }, n]));
  metric("aiondps_portraits_players", "Players by result of the last portrait fetch (ok / none / error).", "gauge", Object.entries(p.portraits).map(([s, n]) => [{ status: s }, n]));
  metric("aiondps_own_profile_parts", "Own-client profiles that carry gear, skills or Daevanion data.", "gauge", [[{ part: "gear" }, p.ownProfileCompleteness.gear], [{ part: "skills" }, p.ownProfileCompleteness.skills], [{ part: "daevanion" }, p.ownProfileCompleteness.daevanion]]);
  metric("aiondps_bot_downloads_total", "Download clicks recognised as bots.", "counter", [[null, p.botDownloads]]);
  metric("aiondps_nc_reference_problems", "Differences between our server/class tables and NC's official lists at the last daily check (see ncReference.ts); -1 = not checked yet.", "gauge", [
    [{ kind: "servers" }, g.serverProblems],
    [{ kind: "classes" }, g.classProblems],
  ]);
  metric("aiondps_nc_requests_last_hour", "Requests towards NC's character pages in the last hour (the hourly budget is NC_BUDGET_PER_HOUR, default 1000 for the background sweep).", "gauge", [[null, g.ncRequestsLastHour]]);
  metric("aiondps_profiles", "Player profiles by source (self = own client, seen = seen in a group, nc = built from NC's character page).", "gauge", [[{ source: "self" }, p.ownProfiles], [{ source: "seen" }, p.seenProfiles], [{ source: "nc" }, p.ncProfiles]]);
  metric("aiondps_encounters_total", "Boss fights stored.", "counter", [[null, p.encounters]]);
  metric("aiondps_uploads_total", "Uploads received, by status.", "counter", Object.entries(p.uploadStatus).map(([s, n]) => [{ status: s }, n]));
  metric("aiondps_boss_fights", "Boss fights per boss (conquest bosses with their stars).", "gauge", p.bossFights.map((b) => [{ boss: b.boss, dungeon: b.instance }, b.count]));
  metric("aiondps_downloads_total", "Download button clicks through the website (bots excluded).", "counter", [[null, p.downloads.total]]);
  metric("aiondps_active_uploaders", "Distinct uploader hashes with an upload in the last N days.", "gauge", [[{ days: "1" }, p.activeUploaders.d1], [{ days: "7" }, p.activeUploaders.d7], [{ days: "30" }, p.activeUploaders.d30]]);
  metric("aiondps_client_version_uploads_30d", "Uploads of the last 30 days per client version.", "gauge", p.versions.map((v) => [{ version: v.version }, v.uploads]));
  metric("aiondps_client_uploads_by_freshness_30d", "Uploads of the last 30 days by whether the client was the newest release at that moment.", "gauge", Object.entries(p.versionTotals).map(([kind, n]) => [{ kind }, n]));
  metric("aiondps_last_upload_timestamp_seconds", "Time of the newest upload.", "gauge", [[null, p.lastUpload ? Math.floor(Date.parse(p.lastUpload.replace(" ", "T") + "Z") / 1000) : 0]]);
  metric("aiondps_database_size_bytes", "Size of the SQLite file.", "gauge", [[null, p.dbBytes]]);
  return out.join("\n") + "\n";
}
