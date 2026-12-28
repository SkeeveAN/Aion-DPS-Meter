import { mkdirSync } from "node:fs";
import { dirname } from "node:path";
import Database from "better-sqlite3";
import { drizzle } from "drizzle-orm/better-sqlite3";
import * as schema from "./schema.js";
import { unpackJson } from "./packedJson.js";
import { env } from "../env.js";

// better-sqlite3 does not create the containing directory itself, and git
// does not track an empty one - a fresh checkout has no data/ at all.
mkdirSync(dirname(env.DATABASE_PATH), { recursive: true });

// Exported so tests can close the handle before the process exits: better-sqlite3 statements that
// are still alive at environment teardown trip a native assertion on recent Node versions.
export const sqlite = new Database(env.DATABASE_PATH);
// A read thread (readPool.ts) opens the same file for reading only: it never writes, so it skips the set-up and keeps a smaller cache.
const reader = process.env.DPS_READER === "1";
if (!reader) {
  sqlite.pragma("journal_mode = WAL");
}
// The production server has about 800 disk operations per second for everything on it (200 until 11.12.2026), so the database is set up to ask the disk as little as possible:
// - synchronous NORMAL: in WAL mode the log is synced at checkpoints, not at every commit (an NC answer, an upload, ... each used to wait for an fsync); a
//   power loss can cost the last moments but never corrupts the file.
// - cache_size 256 MB (negative = KiB): pages stay in the process instead of in the file cache of the system, which a memory shortage empties (2.11.2026:
//   after that the cold start took a quarter of an hour at 0.5 MB/s). Only what is used is held.
// - a bigger checkpoint interval (4000 pages = 16 MB) so the log is written back in fewer, larger runs; the log file is kept at 64 MB at most.
sqlite.pragma("synchronous = NORMAL");
sqlite.pragma("cache_size = -262144");
sqlite.pragma("wal_autocheckpoint = 4000");
sqlite.pragma("journal_size_limit = 67108864");

// Slow-statement log: every statement that takes longer than SQL_SLOW_MS (default 250 ms; 0 = off) is written as one JSON line with its text and the time since the process
// started. SQLite itself reports nothing about times, and the backend answers one request at a time, so one slow statement stops everything (2.12.2026: a restart left
// the site unreachable for a minute and nobody could tell which statement it was).
const slowMs = Number(process.env.SQL_SLOW_MS ?? 250);
if (slowMs > 0) {
  const timed = <T extends (...args: never[]) => unknown>(sql: string, fn: T, kind: string): T =>
    ((...args: never[]) => {
      const t0 = performance.now();
      try {
        return fn(...args);
      } finally {
        const ms = performance.now() - t0;
        if (ms >= slowMs) {
          console.warn(JSON.stringify({ level: 40, msg: "slow sql", ms: Math.round(ms), sinceStartMs: Math.round(performance.now()), kind, sql: sql.replace(/\s+/g, " ").slice(0, 300) }));
        }
      }
    }) as T;
  const prepare = sqlite.prepare.bind(sqlite);
  (sqlite as unknown as { prepare: unknown }).prepare = (sql: string) => {
    const stmt = prepare(sql) as unknown as Record<string, (...a: never[]) => unknown>;
    for (const kind of ["run", "get", "all"]) {
      const original = stmt[kind].bind(stmt);
      stmt[kind] = timed(sql, original, kind);
    }
    return stmt as never;
  };
  const exec = sqlite.exec.bind(sqlite);
  (sqlite as unknown as { exec: unknown }).exec = timed("exec", exec, "exec");
}

// The second file with the gzipped raw payloads of settled uploads (uploadArchive.ts): attached to this one connection as "arch", so one statement can read both.
// A commit that touches both files is not atomic across them, so the archive code writes the archive first and empties the main table only afterwards.
// It is read rarely, so its cache stays small.
sqlite.prepare("attach database ? as arch").run(env.ARCHIVE_DATABASE_PATH);
if (!reader) {
  sqlite.pragma("arch.journal_mode = WAL");
}
sqlite.pragma("arch.synchronous = NORMAL");
sqlite.pragma("arch.cache_size = -8192");
if (!reader) {
  sqlite.exec("create table if not exists arch.payloads (upload_id integer primary key, gz blob not null)");
}

// SQL side of the packed JSON columns (packedJson.ts): `unpack_json(col)` gives the text of a column whether it is stored plain or gzipped, for the few
// raw queries that read inside such a column (json_each over the skill lists).
sqlite.function("unpack_json", { deterministic: true }, (value) => (value === null ? null : unpackJson(value as string | Buffer)));

if (reader) {
  sqlite.pragma("query_only = 1");
}

// Every transaction takes the write lock at its start (BEGIN IMMEDIATE). Two threads write (main and ingest), and with SQLite's default a transaction that reads
// first and writes later fails at once with "database is locked" (SQLITE_BUSY_SNAPSHOT) when the other thread wrote in between; the 5 s busy timeout does not apply
// to that case (26. to 28.12.2026: three uploads answered with 500). With the lock taken up front it simply waits its turn. Drizzle's db.transaction asks for
// "deferred" and comes through here as well. A transaction inside another one stays a savepoint, as before.
const transaction = sqlite.transaction.bind(sqlite) as (fn: (...args: unknown[]) => unknown) => { immediate: (...args: unknown[]) => unknown };
(sqlite as unknown as { transaction: unknown }).transaction = (fn: (...args: unknown[]) => unknown) => {
  const { immediate } = transaction(fn);
  return Object.assign((...args: unknown[]) => immediate(...args), { default: immediate, deferred: immediate, immediate, exclusive: immediate });
};

export const db = drizzle(sqlite, { schema });
