import { readFileSync, statSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

type Release = { version: string; date: string; items: { text: string; areas?: string[] }[] };
type ShortTexts = Record<string, { en?: string; de?: string }>;

export type ChangelogFeedVersion = { version: string; date: string; items: string[] };

const WEB_FRONTEND = path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "..", "Web-Frontend");
const MAX_VERSIONS = 30;
const FALLBACK_LENGTH = 110;

function parseVersion(version: string): number[] | undefined {
  const m = /^(\d{1,4})\.(\d{1,4})\.(\d{1,4})$/.exec(version);
  return m ? [Number(m[1]), Number(m[2]), Number(m[3])] : undefined;
}

function compareVersions(a: number[], b: number[]): number {
  return a[0] - b[0] || a[1] - b[1] || a[2] - b[2];
}

export function isVersion(value: unknown): value is string {
  return typeof value === "string" && parseVersion(value) !== undefined;
}

/** The line of an item that has no short text of its own: the first clause (before a bracket or a semicolon), cut at a word when it is still long. */
export function shortenText(text: string): string {
  const clause = text.split(/ \(|; /)[0].trim();
  const line = clause.length > FALLBACK_LENGTH ? `${clause.slice(0, FALLBACK_LENGTH).replace(/\s+\S*$/, "")}…` : clause;
  return line.charAt(0).toUpperCase() + line.slice(1);
}

/**
 * What the client shows in its update window: the client changes of every release after `from` up to and including `to`, newest first, one short
 * line per change. A release's last client entry is the release line that sums the others up, so it is left out when there are others (unless it has a short text of its own); a change
 * with no short text in changelog-short.json gets its first clause, one with an empty short text is left out. German when `lang` is "de" (the German text of the full entry for the fallback).
 */
export function buildChangelogFeed(releases: Release[], german: Record<string, string>, shorts: ShortTexts, from: string, to: string | undefined, lang: string): ChangelogFeedVersion[] {
  const low = parseVersion(from);
  const high = to === undefined ? undefined : parseVersion(to);
  if (!low) {
    return [];
  }

  const de = lang === "de";
  const feed: ChangelogFeedVersion[] = [];
  for (const release of releases) {
    const version = parseVersion(release.version);
    if (!version || compareVersions(version, low) <= 0 || (high && compareVersions(version, high) > 0)) {
      continue;
    }

    let items = release.items.filter((item) => item.areas?.includes("Client"));
    // the last entry is the line that sums the release up, unless it has a short text of its own: that one was written for the list (a release made of one feature and a change
    // another session had committed before it showed only that other change)
    if (items.length > 1 && !shorts[items[items.length - 1].text]) {
      items = items.slice(0, -1);
    }

    // an empty short text hides an entry from the list (a detail only a developer cares about)
    const lines = items
      .map((item) => (de ? shorts[item.text]?.de : shorts[item.text]?.en) ?? shortenText(de ? (german[item.text] ?? item.text) : item.text))
      .filter((line) => line.length > 0);
    if (lines.length > 0) {
      feed.push({ version: release.version, date: release.date, items: lines });
    }
  }

  return feed.sort((a, b) => compareVersions(parseVersion(b.version)!, parseVersion(a.version)!)).slice(0, MAX_VERSIONS);
}

type Loaded<T> = { mtime: number; value: T };
const cache = new Map<string, Loaded<unknown>>();

export function loadJson<T>(file: string, fallback: T): T {
  const full = path.join(WEB_FRONTEND, file);
  try {
    const mtime = statSync(full).mtimeMs;
    const hit = cache.get(full);
    if (hit && hit.mtime === mtime) {
      return hit.value as T;
    }

    const value = JSON.parse(readFileSync(full, "utf8")) as T;
    cache.set(full, { mtime, value });
    return value;
  } catch {
    return fallback;
  }
}

/** The feed from the site's own files (changelog.json, changelog.de.json, changelog-short.json), read again when one of them changes. */
export function changelogFeed(from: string, to: string | undefined, lang: string): ChangelogFeedVersion[] {
  return buildChangelogFeed(
    loadJson<Release[]>("changelog.json", []),
    lang === "de" ? loadJson<Record<string, string>>("changelog.de.json", {}) : {},
    loadJson<ShortTexts>("changelog-short.json", {}),
    from,
    to,
    lang,
  );
}

// ---- the changelog page of the website: groups of releases (one per minor version) in pages, so the page does not open with the whole 500 kB file ----

export const CHANGELOG_PRE_VERSION = "Before 0.4.0";
export type SiteChangelogGroup = { minor: string; releases: Release[] };
export type SiteChangelogPage = { total: number; groups: SiteChangelogGroup[]; german: Record<string, string> };

/** The release list grouped as the page shows it: "Unreleased" and the days before 0.4.0 each on their own, every other release under its minor version ("2.13.x"). */
export function groupReleases(releases: Release[]): SiteChangelogGroup[] {
  const groups = new Map<string, Release[]>();
  for (const r of releases) {
    const minor = r.version === "Unreleased" || r.version === CHANGELOG_PRE_VERSION ? r.version : `${r.version.split(".").slice(0, 2).join(".")}.x`;
    const list = groups.get(minor);
    if (list) list.push(r);
    else groups.set(minor, [r]);
  }
  return [...groups].map(([minor, list]) => ({ minor, releases: list }));
}

/** `limit` groups from group number `offset` on; with lang "de" also the German texts of exactly these entries. */
export function siteChangelogPage(releases: Release[], germanAll: Record<string, string>, offset: number, limit: number, lang: string): SiteChangelogPage {
  const all = groupReleases(releases);
  const groups = all.slice(offset, offset + limit);
  const german: Record<string, string> = {};
  if (lang === "de") {
    for (const g of groups) for (const r of g.releases) for (const item of r.items) if (germanAll[item.text] !== undefined) german[item.text] = germanAll[item.text]!;
  }
  return { total: all.length, groups, german };
}

export function siteChangelog(offset: number, limit: number, lang: string): SiteChangelogPage {
  return siteChangelogPage(loadJson<Release[]>("changelog.json", []), lang === "de" ? loadJson<Record<string, string>>("changelog.de.json", {}) : {}, offset, limit, lang);
}
