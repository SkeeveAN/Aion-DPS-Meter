import { gzipSync } from "node:zlib";
import { and, eq, sql } from "drizzle-orm";
import { db, sqlite } from "./db/client.js";
import { uploads } from "./db/schema.js";
import { rawPayloadOf } from "./uploadArchive.js";
import { uploadSchema } from "./uploadSchema.js";

/**
 * The rows of the uploads table and their text. The row lies in the main file, the text packed in the second one (arch.payloads, see db/client.ts), both from the first moment on.
 * Until 28.12.2026 the plain text lay in the main file for six hours and was packed then: every upload left a gap there, and all of it went through the backup.
 * A commit over both files is not atomic: should the machine fail right in between, a row can be left without its text, like one whose text was dropped.
 */

const pack = (payload: unknown): Buffer => gzipSync(JSON.stringify(payload));

/** Files an upload and its text; returns the row's id. */
export function storeUpload(row: Omit<typeof uploads.$inferInsert, "id" | "rawPayloadJson" | "rawPayloadGz">, payload: unknown): number {
  const gz = pack(payload);
  return sqlite.transaction(() => {
    const id = Number(db.insert(uploads).values({ ...row, rawPayloadJson: "" }).run().lastInsertRowid);
    sqlite.prepare("insert or replace into arch.payloads (upload_id, gz) values (?, ?)").run(id, gz);
    return id;
  })();
}

/** Replaces the text of an upload that waits (a crowd whose players are being looked up). */
export function savePayload(id: number, payload: unknown): void {
  const gz = pack(payload);
  sqlite.transaction(() => {
    sqlite.prepare("insert or replace into arch.payloads (upload_id, gz) values (?, ?)").run(id, gz);
    // a row from before 28.12.2026 still holds its text itself, and that one is read first
    db.update(uploads).set({ rawPayloadJson: "", rawPayloadGz: null }).where(and(eq(uploads.id, id), sql`(${uploads.rawPayloadJson} <> '' or ${uploads.rawPayloadGz} is not null)`)).run();
  })();
}

/** Deletes an upload with its text. */
export function removeUpload(id: number): void {
  sqlite.transaction(() => {
    db.delete(uploads).where(eq(uploads.id, id)).run();
    sqlite.prepare("delete from arch.payloads where upload_id = ?").run(id);
  })();
}

/** The payload of a stored upload, read with today's schema; a text that was dropped does not read. */
export const storedPayload = (row: Pick<typeof uploads.$inferSelect, "id" | "rawPayloadJson" | "rawPayloadGz">) => uploadSchema.safeParse(JSON.parse(rawPayloadOf(row) ?? "null"));

/**
 * The upload of the very same payload this uploader has on file already. The plus keeps SQLite from using the index on the status, which it took for the better one: that read every merged
 * upload, half a second for each upload that came in.
 */
export const sameUpload = (payloadHash: string, ipHash: string) =>
  db
    .select({ id: uploads.id, matchedEncounterId: uploads.matchedEncounterId })
    .from(uploads)
    .where(and(eq(uploads.payloadHash, payloadHash), eq(uploads.ipHash, ipHash), sql`+${uploads.status} = 'merged'`))
    .limit(1);
