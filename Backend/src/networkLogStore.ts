import Database from "better-sqlite3";
import { env } from "./env.js";

/**
 * The network logs (routes/networkLogs.ts) live in a database file of their own: they are large, gone after two weeks and not worth a backup, so the file is neither in
 * Litestream nor in the daily copies. It has a connection of its own and is not attached to the main one (db/client.ts), because a transaction there takes the write lock
 * of every attached file.
 */
let file: Database.Database | undefined;

/** Opened (and created) on first use, so only the thread that takes the logs has it open. */
export function networkLogDb(): Database.Database {
  if (!file?.open) {
    file = new Database(env.NETWORK_LOG_DATABASE_PATH);
    file.pragma("auto_vacuum = INCREMENTAL"); // counts only before the first table; without it a purge would leave the file at its size
    file.pragma("journal_mode = WAL");
    file.pragma("synchronous = NORMAL");
    // The slices of one file share upload_id and follow each other as part 0, 1, 2 ... (each a gzip of its own, the file is all of them appended); it is whole when
    // the parts are 0..max without a gap. marks: JSON array of the times the player pressed the hotkey (ISO, local time with offset).
    file.exec(`CREATE TABLE IF NOT EXISTS network_logs (
      id INTEGER PRIMARY KEY,
      received_at TEXT NOT NULL DEFAULT (datetime('now')),
      upload_id TEXT NOT NULL,
      part INTEGER NOT NULL,
      file_name TEXT NOT NULL,
      client_version TEXT NOT NULL,
      character_name TEXT NOT NULL,
      guild TEXT NOT NULL,
      client_server_id INTEGER,
      game_server TEXT,
      ip_hash TEXT NOT NULL,
      raw_bytes INTEGER NOT NULL,
      bytes INTEGER NOT NULL,
      marks TEXT,
      data BLOB NOT NULL,
      UNIQUE (upload_id, part)
    )`);
  }
  return file;
}

export function closeNetworkLogs(): void {
  file?.close();
}

/** Deletes the logs older than `keepDays` and gives their space back to the disk. */
export function purgeNetworkLogs(keepDays: number): void {
  const db = networkLogDb();
  if (db.prepare("DELETE FROM network_logs WHERE received_at < datetime('now', ?)").run(`-${keepDays} days`).changes > 0) {
    db.pragma("incremental_vacuum");
    db.pragma("wal_checkpoint(TRUNCATE)");
  }
}
