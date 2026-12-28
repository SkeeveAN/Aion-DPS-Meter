import { and, eq, sql } from "drizzle-orm";
import { db } from "./db/client.js";
import { rejectedCounts, uploads } from "./db/schema.js";
import { removeUpload } from "./uploadStore.js";
import type { ReviewFinding } from "./uploadReview.js";

/**
 * Reasons whose uploads are still kept as rows with their payload. A fight that failed the NC check can be a real kill that is filed later once the
 * lookup is repaired, and one that went on long after the boss's last damage is the case the rule was written for; both are few. Everything else
 * (fights of one second, bosses that survived, broken times) is only counted. Empty this set and nothing is kept.
 */
export const KEPT_REASONS: ReadonlySet<string> = new Set(["player_check_failed", "no_kill_at_end"]);

/** True when none of the findings is one whose upload is kept as a row. */
export function onlyCounted(findings: ReviewFinding[]): boolean {
  return findings.length > 0 && !findings.some((f) => KEPT_REASONS.has(f.code));
}

/** Counts one turned-away upload: the first finding names the reason. `at` is an ISO time; the day is its UTC date. */
export function countRejected(ipHash: string, code: string, at: Date = new Date(), times = 1, conn: Pick<typeof db, "insert"> = db): void {
  const iso = at.toISOString();
  conn.insert(rejectedCounts)
    .values({ day: iso.slice(0, 10), ipHash, code, count: times, firstAt: iso, lastAt: iso })
    .onConflictDoUpdate({
      target: [rejectedCounts.day, rejectedCounts.ipHash, rejectedCounts.code],
      set: { count: sql`${rejectedCounts.count} + ${times}`, lastAt: iso },
    })
    .run();
}

/** The reason an upload in the queue carries (the code of its first finding), or `fallback`. */
function reasonOf(reviewReason: string | null, fallback: string): string {
  try {
    const first = (JSON.parse(reviewReason ?? "[]") as ReviewFinding[])[0];
    return typeof first?.code === "string" && first.code.length > 0 ? first.code : fallback;
  } catch {
    return fallback;
  }
}

/** A waiting upload that is turned away: its row goes, the count stays. False when there is no waiting upload with that id. */
export function turnAwayWaiting(id: number, fallbackCode: string): boolean {
  return db.transaction((tx) => {
    const row = tx.select({ ipHash: uploads.ipHash, reviewReason: uploads.reviewReason }).from(uploads).where(and(eq(uploads.id, id), eq(uploads.status, "pending"))).get();
    if (!row) {
      return false;
    }
    removeUpload(id);
    countRejected(row.ipHash, reasonOf(row.reviewReason, fallbackCode), new Date(), 1, tx);
    return true;
  });
}

/** Uploaders with the most turned-away uploads of one reason in the last `days` days: who sends what the rules turn away. */
export function topRejectedUploaders(days: number, limit = 50): { ipHash: string; code: string; count: number; lastAt: string }[] {
  const since = new Date(Date.now() - days * 86_400_000).toISOString().slice(0, 10);
  return db
    .select({ ipHash: rejectedCounts.ipHash, code: rejectedCounts.code, count: sql<number>`sum(${rejectedCounts.count})`, lastAt: sql<string>`max(${rejectedCounts.lastAt})` })
    .from(rejectedCounts)
    .where(sql`${rejectedCounts.day} >= ${since}`)
    .groupBy(rejectedCounts.ipHash, rejectedCounts.code)
    .orderBy(sql`sum(${rejectedCounts.count}) desc`)
    .limit(limit)
    .all();
}
