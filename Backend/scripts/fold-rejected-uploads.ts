/**
 * One-off: folds the turned-away uploads that sit in the uploads table into the counts (rejected_counts: per day, uploader and reason) and deletes their rows.
 * Kept as rows: the reasons in KEPT_REASONS (rejectedCounts.ts) and rows without any reason (a crashed merge, worth a look). Each batch counts and deletes in
 * one transaction, so stopping and starting again never counts a row twice. Without --apply nothing is written, it only reports.
 * The file shrinks only after a VACUUM; the free pages are reused by new rows meanwhile.
 *
 *   node_modules/.bin/tsx scripts/fold-rejected-uploads.ts [--apply] [pause-ms] [batch]
 */
import { sqlite } from "../src/db/client.js";
import { KEPT_REASONS } from "../src/rejectedCounts.js";

const apply = process.argv.includes("--apply");
const [pauseMs, batch] = process.argv.slice(2).filter((a) => !a.startsWith("--")).map(Number);
const pause = pauseMs || 200;
const size = batch || 100;

type Row = { id: number; ip_hash: string; received_at: string; review_reason: string };
const codeOf = (reason: string): string | null => {
  try {
    const findings = JSON.parse(reason) as { code?: string }[];
    if (!Array.isArray(findings) || findings.length === 0 || typeof findings[0]?.code !== "string") {
      return null;
    }
    return findings.some((f) => f.code && KEPT_REASONS.has(f.code)) ? null : findings[0].code;
  } catch {
    return null;
  }
};
const iso = (sqliteTime: string) => sqliteTime.replace(" ", "T") + (sqliteTime.includes("Z") ? "" : "Z");

const ids = (sqlite.prepare("select id from uploads where status = 'rejected' and review_reason is not null order by id").all() as { id: number }[]).map((r) => r.id);
console.log(`${ids.length} turned-away uploads with a reason; ${apply ? "folding" : "DRY RUN, nothing is written"}`);

const select = sqlite.prepare("select id, ip_hash, received_at, review_reason from uploads where id = ?");
const bump = sqlite.prepare(
  `insert into rejected_counts (day, ip_hash, code, count, first_at, last_at) values (@day, @ip, @code, @n, @first, @last)
   on conflict (day, ip_hash, code) do update set count = count + excluded.count, first_at = min(first_at, excluded.first_at), last_at = max(last_at, excluded.last_at)`,
);
const remove = sqlite.prepare("delete from uploads where id = ? and status = 'rejected'");
const removeText = sqlite.prepare("delete from arch.payloads where upload_id = ?");

let folded = 0;
let kept = 0;
const perCode = new Map<string, number>();
for (let i = 0; i < ids.length; i += size) {
  const chunk = ids.slice(i, i + size);
  const work = sqlite.transaction(() => {
    for (const id of chunk) {
      const row = select.get(id) as Row | undefined;
      const code = row ? codeOf(row.review_reason) : null;
      if (!row || code === null) {
        kept++;
        continue;
      }
      const at = iso(row.received_at);
      perCode.set(code, (perCode.get(code) ?? 0) + 1);
      folded++;
      if (apply) {
        bump.run({ day: at.slice(0, 10), ip: row.ip_hash, code, n: 1, first: at, last: at });
        remove.run(id);
        removeText.run(id);
      }
    }
  });
  // The running backend writes too: when it holds the lock for longer than the wait, the batch is tried again (it is one transaction, nothing of it is half done).
  for (let attempt = 1; ; attempt++) {
    const before = { folded, kept, perCode: new Map(perCode) }; // the report numbers of a failed attempt are taken back
    try {
      work();
      break;
    } catch (err) {
      ({ folded, kept } = before);
      perCode.clear();
      before.perCode.forEach((n, c) => perCode.set(c, n));
      if ((err as { code?: string }).code !== "SQLITE_BUSY" || attempt >= 30) {
        throw err;
      }
      await new Promise((resolve) => setTimeout(resolve, 1000 * attempt));
    }
  }
  if (apply) {
    await new Promise((resolve) => setTimeout(resolve, pause));
  }
}
console.log(`${apply ? "folded" : "would fold"} ${folded}, kept as rows ${kept}`);
console.log([...perCode].map(([c, n]) => `  ${c}: ${n}`).join("\n"));
if (apply) {
  const total = (sqlite.prepare("select coalesce(sum(count),0) n, count(*) lines from rejected_counts").get() as { n: number; lines: number });
  console.log(`rejected_counts now: ${total.lines} lines, ${total.n} uploads counted`);
}
sqlite.close();
