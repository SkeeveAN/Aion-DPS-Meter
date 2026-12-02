import { announcementList } from "../announcements.js";
import { getNc } from "../portraitService.js";

// The scheduled game server maintenance, read from NC's own notice ("When: October 21, 2026 at 08h30 CEST ... Duration: 5.5 hours").
// During it the login is closed for players although the servers still accept connections, so the status page must not say "online".

type FetchFn = typeof fetch;

const BASE = "https://api-global-community.plaync.com/aion2_global/board";
const MAX_BYTES = 2 * 1024 * 1024;
const RECHECK_MS = 10 * 60_000; // NC edits the notice when the maintenance is extended
const LOOK_AHEAD_MS = 3 * 86_400_000;

export type MaintenanceState = "scheduled" | "active";

export interface MaintenanceWindow {
  id: string;
  title: string;
  url: string;
  /** Epoch ms. */
  start: number;
  end: number;
}

export interface MaintenanceNotice extends MaintenanceWindow {
  state: MaintenanceState;
}

const MONTHS = ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"];
/** Hours to subtract from the written local time to get UTC. */
const ZONES: Record<string, number> = { CEST: 2, CET: 1, PDT: -7, PST: -8 };

/** Notice HTML -> one line of plain text. */
export function plainText(html: string): string {
  return html
    .replace(/<[^>]+>/g, " ")
    .replace(/&nbsp;/g, " ")
    .replace(/&amp;/g, "&")
    .replace(/[​\s]+/g, " ")
    .trim();
}

/** The month number (1-12) of "Dec" / "December" / "12", or -1. */
function monthOf(word: string): number {
  if (/^\d{1,2}$/.test(word)) {
    return Number(word) >= 1 && Number(word) <= 12 ? Number(word) - 1 : -1;
  }
  const w = word.toLowerCase().replace(/\.$/, "");
  return w.length >= 3 ? MONTHS.findIndex((m) => m.startsWith(w)) : -1;
}

/** Start and end of the maintenance in a notice text, or null when it names no date (NC writes "TBD" first, then edits it). All times are real moments (epoch ms, UTC):
 * the notice gives them in Pacific time and in Central European time, the reader's own zone is made by the browser or the meter from the ISO time. */
export function parseWindow(text: string, refYear = new Date().getUTCFullYear()): { start: number; end: number } | null {
  let best: { start: number; end: number | null; zone: string } | null = null;
  // Form 1 (until Nov 2026): "October 21, 2026 at 08h30 CEST", the CEST/CET date is preferred, the PDT/PST one is the same moment.
  const re = /([A-Z][a-z]+)\s+(\d{1,2}),\s*(\d{4})\s+at\s+(\d{1,2})\s*[h:]\s*(\d{2})\s*(CEST|CET|PDT|PST)/g;
  for (const m of text.matchAll(re)) {
    const month = MONTHS.indexOf(m[1].toLowerCase());
    if (month < 0) {
      continue;
    }
    const start = Date.UTC(Number(m[3]), month, Number(m[2]), Number(m[4]) - ZONES[m[6]], Number(m[5]));
    if (!best || (/^CE/.test(m[6]) && !/^CE/.test(best.zone))) {
      best = { start, end: null, zone: m[6] };
    }
  }
  // Form 2 (Dec 2026): "When: Dec 1 22:30 / Dec 2 07:30 CET" or, extended, "11/24 22:30 (prev. day) ~ 11/25 02:00 / 11/25 07:30~12:30 CET": no year, the last
  // date + time before the zone is the one in that zone, "07:30~12:30" gives the end as well.
  if (!best) {
    const f2 = /(?:([A-Za-z]{3,9}\.?)\s+(\d{1,2})|(\d{1,2})\/(\d{1,2}))\s+(\d{1,2}):(\d{2})(?:\s*~\s*(\d{1,2}):(\d{2}))?\s*(CEST|CET)/g;
    for (const m of text.matchAll(f2)) {
      const month = m[1] ? monthOf(m[1]) : Number(m[3]) - 1;
      const day = Number(m[2] ?? m[4]);
      if (month < 0 || month > 11 || day < 1 || day > 31) {
        continue;
      }
      const base = (y: number) => Date.UTC(y, month, day, 0, 0) - ZONES[m[9]] * 3_600_000;
      let start = base(refYear) + (Number(m[5]) * 60 + Number(m[6])) * 60_000;
      // a notice of December about a date in January belongs to the next year, one of January about December to the last
      const ref = Date.UTC(refYear, 5, 30);
      if (start - ref > 183 * 86_400_000) {
        start = base(refYear - 1) + (Number(m[5]) * 60 + Number(m[6])) * 60_000;
      } else if (ref - start > 183 * 86_400_000) {
        start = base(refYear + 1) + (Number(m[5]) * 60 + Number(m[6])) * 60_000;
      }
      const end = m[7] ? start + ((Number(m[7]) * 60 + Number(m[8])) - (Number(m[5]) * 60 + Number(m[6])) + (Number(m[7]) * 60 + Number(m[8]) < Number(m[5]) * 60 + Number(m[6]) ? 1440 : 0)) * 60_000 : null;
      best = { start, end, zone: m[9] };
    }
  }
  if (!best) {
    return null;
  }
  if (best.end !== null) {
    return { start: best.start, end: best.end };
  }
  const d = /Duration:\s*(?:approx\.?|about|~)?\s*(\d+(?:[.,]\d+)?)\s*(hours?|hrs?|h|minutes?|mins?)(?:\s*(?:and\s*)?(\d+)\s*(minutes?|mins?))?/i.exec(text);
  if (!d) {
    return null;
  }
  const n = Number(d[1].replace(",", "."));
  const minutes = (/^h/i.test(d[2]) ? n * 60 : n) + (d[3] ? Number(d[3]) : 0);
  return { start: best.start, end: best.start + Math.round(minutes * 60_000) };
}

/** What the page shows for a window right now; null when it is over or still far away. */
export function stateOf(w: { start: number; end: number }, now: number): MaintenanceState | null {
  if (now >= w.end) {
    return null;
  }
  if (now >= w.start) {
    return "active";
  }
  return w.start - now <= LOOK_AHEAD_MS ? "scheduled" : null;
}

const windows = new Map<string, { checkedAt: number; window: MaintenanceWindow | null }>();

/** Looks at the newest game server maintenance notices and reads the ones that are not completed. Returns how many windows are known. */
export async function refreshMaintenance(fetchFn: FetchFn = fetch, now = Date.now()): Promise<number> {
  const list = announcementList("en")
    .items.filter((x) => x.category === "maintenance" && x.status !== "done" && !/platform/i.test(x.title))
    .slice(0, 3);
  const all = announcementList("en").items;
  for (const [id] of windows) {
    // a notice that got its "(Completed)" ends the window at once
    if (all.some((x) => x.id === id && x.status === "done")) {
      windows.delete(id);
    }
  }
  for (const item of list) {
    const known = windows.get(item.id);
    if (known && now - known.checkedAt < RECHECK_MS) {
      continue;
    }
    try {
      const { body } = await getNc(fetchFn, new URL(`${BASE}/notice_en/article/${encodeURIComponent(item.id)}`), MAX_BYTES);
      const json = JSON.parse(body.toString("utf8")) as { article?: { content?: { content?: unknown } } };
      const html = json?.article?.content?.content;
      const parsed = typeof html === "string" ? parseWindow(plainText(html), new Date(item.postedAt).getUTCFullYear()) : null;
      windows.set(item.id, { checkedAt: now, window: parsed ? { id: item.id, title: item.title, url: item.url, ...parsed } : null });
    } catch {
      // try again next time
    }
  }
  return windows.size;
}

/** The maintenance that is running or comes next (the notices that are completed are not read at all). */
export function maintenanceNotice(now = Date.now()): MaintenanceNotice | null {
  let pick: MaintenanceNotice | null = null;
  for (const { window } of windows.values()) {
    const state = window ? stateOf(window, now) : null;
    if (window && state && (!pick || window.start < pick.start)) {
      pick = { ...window, state };
    }
  }
  return pick;
}

export function resetMaintenance(): void {
  windows.clear();
}
