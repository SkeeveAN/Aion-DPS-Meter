import { quantile } from "./classStats.js";

/**
 * Class meta: per boss and class the median and the top-tenth value of the iDPS in one calendar week, always with the number of rows (n) behind it.
 * Below MIN_RUNS rows a class has no figures at all ("too little data"), and the comparison with the week before needs MIN_RUNS rows in both weeks.
 * Pure functions only (the queries are in routes/classMeta.ts), so the thresholds and the week borders are tested with small fixtures.
 */
export const MIN_RUNS = 10;

/** A calendar week by ISO 8601 (Monday to Sunday), counted in UTC like every stored time. */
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

/** One class on one boss in one week. Without enough rows every figure is null on purpose: a number with n = 3 behind it is not shown. */
export interface ClassMetaRow {
  className: string;
  /** Counted rows (one per character per fight). */
  n: number;
  enough: boolean;
  median: number | null;
  /** The value the best tenth of the rows reached (90th percentile). */
  top: number | null;
  /** The week before, with the same rule. */
  previous: { n: number; enough: boolean; median: number | null } | null;
  /** Change of the median against the week before, as a share (0.1 = +10 %); only when both weeks have enough rows. */
  change: number | null;
}

/** Sorted iDPS values per class; rows without damage do not count. */
function valuesByClass(rows: { className: string; idps: number }[]): Map<string, number[]> {
  const byClass = new Map<string, number[]>();
  for (const row of rows) {
    if (row.idps > 0) {
      (byClass.get(row.className) ?? byClass.set(row.className, []).get(row.className)!).push(row.idps);
    }
  }
  for (const values of byClass.values()) {
    values.sort((a, b) => a - b);
  }
  return byClass;
}

/**
 * The class table of one week from its rows and the rows of the week before. Classes with enough rows come first (highest median first), the
 * others after them by their number of rows; no rank is given and nothing is called "best".
 */
export function classMeta(rows: { className: string; idps: number }[], previousRows: { className: string; idps: number }[] = []): ClassMetaRow[] {
  const now = valuesByClass(rows);
  const before = valuesByClass(previousRows);
  const result: ClassMetaRow[] = [];
  for (const [className, values] of now) {
    const enough = values.length >= MIN_RUNS;
    const median = enough ? quantile(values, 0.5) : null;
    const prevValues = before.get(className);
    const previous = prevValues
      ? { n: prevValues.length, enough: prevValues.length >= MIN_RUNS, median: prevValues.length >= MIN_RUNS ? quantile(prevValues, 0.5) : null }
      : null;
    result.push({
      className,
      n: values.length,
      enough,
      median,
      top: enough ? quantile(values, 0.9) : null,
      previous,
      change: median !== null && previous?.median != null ? median / previous.median - 1 : null,
    });
  }
  return result.sort((a, b) => Number(b.enough) - Number(a.enough) || (b.median ?? 0) - (a.median ?? 0) || b.n - a.n || a.className.localeCompare(b.className));
}
