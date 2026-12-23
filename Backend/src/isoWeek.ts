/** Calendar weeks for the period filter of the statistics pages: ISO 8601, Monday to Sunday, counted in UTC like every stored time. */
export const MIN_RUNS = 10;

export interface WeekInfo {
  /** "2026-W49" */
  key: string;
  year: number;
  week: number;
  /** First and last day, "2026-12-01" and "2026-12-07". */
  from: string;
  to: string;
  /** Start (inclusive) and end (exclusive) as the prefix of a stored time, for the database: "2026-12-01T00:00:00". */
  startsAt: string;
  endsBefore: string;
}

const DAY_MS = 86_400_000;
const WEEK_RE = /^(\d{4})-W(\d{2})$/;

const dayOf = (ms: number): string => new Date(ms).toISOString().slice(0, 10);

/** Monday 00:00 UTC (ms) of ISO week 1 of a year: the week with 4 January in it. */
function week1Monday(year: number): number {
  const jan4 = Date.UTC(year, 0, 4);
  const weekday = (new Date(jan4).getUTCDay() + 6) % 7; // Monday = 0
  return jan4 - weekday * DAY_MS;
}

/** How many ISO weeks a year has (52 or 53). */
export function weeksInYear(year: number): number {
  return Math.round((week1Monday(year + 1) - week1Monday(year)) / (7 * DAY_MS));
}

function infoAt(year: number, week: number): WeekInfo {
  const start = week1Monday(year) + (week - 1) * 7 * DAY_MS;
  return {
    key: `${year}-W${String(week).padStart(2, "0")}`,
    year,
    week,
    from: dayOf(start),
    to: dayOf(start + 6 * DAY_MS),
    startsAt: `${dayOf(start)}T00:00:00`,
    endsBefore: `${dayOf(start + 7 * DAY_MS)}T00:00:00`,
  };
}

/** "2026-W49" to its dates; null for anything that is not a week of that year (W00, W54, W53 in a year with 52). */
export function parseWeek(key: string): WeekInfo | null {
  const m = WEEK_RE.exec(key);
  if (!m) {
    return null;
  }
  const year = Number(m[1]);
  const week = Number(m[2]);
  return week >= 1 && week <= weeksInYear(year) ? infoAt(year, week) : null;
}

/** The ISO week a point in time (ms) falls in. */
export function weekOfTime(ms: number): WeekInfo {
  const date = new Date(ms);
  const day = Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate());
  // The Thursday of the week decides the year.
  const thursday = day + (3 - ((new Date(day).getUTCDay() + 6) % 7)) * DAY_MS;
  const year = new Date(thursday).getUTCFullYear();
  return infoAt(year, Math.floor((thursday - week1Monday(year)) / (7 * DAY_MS)) + 1);
}

/** The week of a stored time ("2026-12-23T15:37:59.978Z"); null when it cannot be read. */
export function weekOfStamp(stamp: string): WeekInfo | null {
  const ms = Date.parse(stamp.endsWith("Z") ? stamp : `${stamp}Z`);
  return Number.isNaN(ms) ? null : weekOfTime(ms);
}

/** The week before (offset -1) or after (+1). */
export function shiftWeek(week: WeekInfo, offset: number): WeekInfo {
  return weekOfTime(Date.parse(`${week.from}T12:00:00Z`) + offset * 7 * DAY_MS);
}

/** The period of a statistics page: "last" (the last finished ISO week), "current" (the running one); anything else (or nothing) means all time, null. */
export function weekFromFilter(raw: string | undefined, now: number = Date.now()): WeekInfo | null {
  if (raw === "current") {
    return weekOfTime(now);
  }
  return raw === "last" ? shiftWeek(weekOfTime(now), -1) : null;
}
