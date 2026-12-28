/**
 * One-off: files fights the server turned away by a mistake of its own (2026-12-27: Brawlers, class number above the limit) the normal way, with every check of
 * a fresh upload, and gives them the time they reached the server first. The file holds [{ receivedAtMs, body }], taken from the server's log.
 * A second run changes nothing: a fight that is filed is answered as a duplicate, one that waits or was turned away is skipped. Without --apply it only reports the format.
 *
 *   DATABASE_PATH=... node_modules/.bin/tsx scripts/backfill-turned-away-fights.ts <fights.json> [--apply]
 */
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { and, eq } from "drizzle-orm";
import { db, sqlite } from "../src/db/client.js";
import { uploads } from "../src/db/schema.js";
import { acceptUpload } from "../src/routes/uploads.js";
import { rawPayloadOf } from "../src/uploadArchive.js";
import { uploadSchema } from "../src/uploadSchema.js";

const file = process.argv[2];
const apply = process.argv.includes("--apply");
const fights = (JSON.parse(readFileSync(file, "utf8")) as { receivedAtMs: number; body: unknown }[]).sort((a, b) => a.receivedAtMs - b.receivedAtMs);
const quiet = { info: () => {}, warn: () => {}, error: (e: unknown) => console.error(e) } as never;
const count = new Map<string, number>();

async function main() {
  for (const fight of fights) {
    const parsed = uploadSchema.safeParse(fight.body);
    let outcome = "bad format";
    if (parsed.success) {
      const self = parsed.data.participants.find((p) => p.isSelf)?.name ?? "?";
      const mark = createHash("sha256").update(`backfill 2026-12-27 ${self}`).digest("hex");
      const receivedAt = new Date(fight.receivedAtMs).toISOString().slice(0, 19).replace("T", " ");
      const { startedAt } = parsed.data;
      const known = db.select().from(uploads).where(and(eq(uploads.ipHash, mark), eq(uploads.receivedAt, receivedAt))).all().some((row) => rawPayloadOf(row)?.includes(startedAt));
      if (known) {
        outcome = "already done";
      } else if (!apply) {
        outcome = "good format";
      } else {
        const before = (sqlite.prepare("select max(id) as id from uploads").get() as { id: number }).id;
        const out = await acceptUpload(quiet, parsed.data, mark);
        const body = out.body as { status?: string; error?: string; encounterId?: number; reasons?: string[] };
        sqlite.prepare("update uploads set received_at = ? where id > ? and ip_hash = ?").run(receivedAt, before, mark);
        if (out.status === 200 && body.encounterId) {
          sqlite.prepare("update encounters set created_at = min(created_at, ?) where id = ?").run(receivedAt, body.encounterId);
        }
        outcome = body.error ?? [body.status, ...(body.reasons ?? [])].join(" ");
        console.log(`${receivedAt} ${self} ${parsed.data.bossNpcName}: ${outcome} ${body.encounterId ?? ""}`);
        await new Promise((r) => setTimeout(r, 150));
      }
    }
    count.set(outcome, (count.get(outcome) ?? 0) + 1);
  }
  console.log(fights.length, "fights:", Object.fromEntries(count), apply ? "" : "(nothing written)");
  process.exit(0);
}
void main();
