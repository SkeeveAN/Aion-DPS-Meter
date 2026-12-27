import { after, test } from "node:test";
import assert from "node:assert/strict";
import { gunzipSync, gzipSync } from "node:zlib";
import { openTestDb } from "./testDb.js";

process.env.CLIENT_UPDATE_ENFORCE = "off";

const { sqlite } = await openTestDb();
const { default: Fastify } = await import("fastify");
const { networkLogRoutes } = await import("./routes/networkLogs.js");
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
const count = (table: string) => (sqlite.prepare(`SELECT COUNT(*) AS n FROM ${table}`).get() as { n: number }).n;

test("the slices of a network log are kept and make up the file again; a slice sent twice counts once", async () => {
  const slice = (part: number, text: string) => ({
    ...member, fileName: "aion2-2026-12-27_13-42-54-Aahz.jsonl", uploadId: "0123456789abcdef0123456789abcdef", part, rawBytes: text.length, marks: ["2026-12-27T14:00:00+01:00"],
    data: gzipSync(text).toString("base64"),
  });
  for (const s of [slice(0, "one\n"), slice(1, "two\n"), slice(1, "two\n")]) {
    assert.equal((await post("/api/uploads/network-log", s)).status, "stored");
  }
  const rows = sqlite.prepare("SELECT data FROM network_logs ORDER BY part").all() as { data: Buffer }[];
  assert.equal(gunzipSync(Buffer.concat(rows.map((r) => r.data))).toString(), "one\ntwo\n");
});

test("a login is kept", async () => {
  assert.equal((await post("/api/uploads/login-dump", { ...member, dump: gzipSync("login\n").toString("base64") })).status, "stored");
  assert.equal(count("login_dumps"), 1);
});

test("nothing of another legion or of a namesake on another server is kept", async () => {
  const before = count("network_logs") + count("login_dumps");
  const dump = gzipSync("x\n").toString("base64");
  for (const who of [{ guild: "Legends" }, { serverId: 2321 }]) {
    assert.equal((await post("/api/uploads/login-dump", { ...member, ...who, dump })).status, "ignored");
    assert.equal((await post("/api/uploads/network-log", { ...member, ...who, fileName: "a.jsonl", uploadId: "f".repeat(32), part: 0, rawBytes: 2, data: dump })).status, "ignored");
  }
  assert.equal(count("network_logs") + count("login_dumps"), before);
});
