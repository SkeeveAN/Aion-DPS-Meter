import { after, test } from "node:test";
import assert from "node:assert/strict";
import { randomBytes } from "node:crypto";
import { statSync } from "node:fs";
import { gunzipSync, gzipSync } from "node:zlib";
import Database from "better-sqlite3";
import { openTestDb } from "./testDb.js";

process.env.CLIENT_UPDATE_ENFORCE = "off";

const { sqlite } = await openTestDb();
const { default: Fastify } = await import("fastify");
const { networkLogRoutes } = await import("./routes/networkLogs.js");
const { networkLogDb, purgeNetworkLogs } = await import("./networkLogStore.js");
const { loginDumpRoutes } = await import("./routes/loginDumps.js");

const app = Fastify({ logger: false });
await app.register(networkLogRoutes);
await app.register(loginDumpRoutes);
await app.ready();
after(async () => {
  await app.close();
  sqlite.close();
});

const member = { clientVersion: "2.14.9", characterName: "Aahz", guild: "Akatsuki", serverId: 1304 };
const post = async (url: string, payload: object) => (await app.inject({ method: "POST", url, payload })).json() as { status?: string };
const count = (db: Database.Database, table: string) => (db.prepare(`SELECT COUNT(*) AS n FROM ${table}`).get() as { n: number }).n;
const slice = (uploadId: string, part: number, content: string | Buffer) => ({
  ...member, fileName: "aion2-2026-12-27_13-42-54-Aahz.jsonl", uploadId, part, rawBytes: content.length, marks: ["2026-12-27T14:00:00+01:00"], data: gzipSync(content).toString("base64"),
});

test("the slices of a network log are kept and make up the file again; a slice sent twice counts once", async () => {
  const id = "0123456789abcdef0123456789abcdef";
  for (const s of [slice(id, 0, "one\n"), slice(id, 1, "two\n"), slice(id, 1, "two\n")]) {
    assert.equal((await post("/api/uploads/network-log", s)).status, "stored");
  }
  const rows = networkLogDb().prepare("SELECT data FROM network_logs ORDER BY part").all() as { data: Buffer }[];
  assert.equal(gunzipSync(Buffer.concat(rows.map((r) => r.data))).toString(), "one\ntwo\n");
});

test("a network log has nothing to do with the main database: it is stored while that one is being written", async () => {
  const writer = new Database(process.env.DATABASE_PATH);
  writer.exec("BEGIN IMMEDIATE");
  try {
    assert.equal((await post("/api/uploads/network-log", slice("a".repeat(32), 0, "x\n"))).status, "stored");
  } finally {
    writer.exec("ROLLBACK");
    writer.close();
  }
});

test("old network logs are deleted and the file shrinks with them", async () => {
  const old = "b".repeat(32);
  for (const part of [0, 1, 2]) {
    await post("/api/uploads/network-log", slice(old, part, randomBytes(1024 * 1024)));
  }
  await post("/api/uploads/network-log", slice("c".repeat(32), 0, "today\n"));
  const logs = networkLogDb();
  logs.prepare("UPDATE network_logs SET received_at = datetime('now', '-15 days') WHERE upload_id = ?").run(old);
  logs.pragma("wal_checkpoint(TRUNCATE)");
  const before = statSync(logs.name).size;
  purgeNetworkLogs(14);
  const left = logs.prepare("SELECT DISTINCT upload_id AS id FROM network_logs").all() as { id: string }[];
  assert.ok(!left.some((r) => r.id === old), "the old log is gone");
  assert.ok(left.some((r) => r.id === "c".repeat(32)), "the new one is still there");
  assert.ok(statSync(logs.name).size < before - 3 * 1024 * 1024, `the file gave its space back (${before} -> ${statSync(logs.name).size})`);
});

test("a login is kept", async () => {
  assert.equal((await post("/api/uploads/login-dump", { ...member, dump: gzipSync("login\n").toString("base64") })).status, "stored");
  assert.equal(count(sqlite, "login_dumps"), 1);
});

test("nothing of another legion or of a namesake on another server is kept", async () => {
  const before = count(networkLogDb(), "network_logs") + count(sqlite, "login_dumps");
  const dump = gzipSync("x\n").toString("base64");
  for (const who of [{ guild: "Legends" }, { serverId: 2321 }]) {
    assert.equal((await post("/api/uploads/login-dump", { ...member, ...who, dump })).status, "ignored");
    assert.equal((await post("/api/uploads/network-log", { ...member, ...who, fileName: "a.jsonl", uploadId: "f".repeat(32), part: 0, rawBytes: 2, data: dump })).status, "ignored");
  }
  assert.equal(count(networkLogDb(), "network_logs") + count(sqlite, "login_dumps"), before);
});
