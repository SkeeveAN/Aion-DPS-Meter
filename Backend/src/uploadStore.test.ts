import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "./testDb.js";

process.env.UPLOAD_REVIEW = "on";
process.env.CLIENT_UPDATE_ENFORCE = "off";

const { db, sqlite } = await openTestDb();
const { default: Fastify } = await import("fastify");
const { uploadRoutes } = await import("./routes/uploads.js");
const { approveUpload, rejectUpload } = await import("./uploadReview.js");
const { rawPayloadOf } = await import("./uploadArchive.js");
const { sameUpload } = await import("./uploadStore.js");
const { players, playerNcMatch, uploads } = await import("./db/schema.js");
const { eq } = await import("drizzle-orm");

const app = Fastify({ logger: false });
await app.register(uploadRoutes);
await app.ready();
after(async () => {
  await app.close();
  sqlite.close();
});

const participant = (name: string, className: string, damage: number, isSelf: boolean) => ({
  name, className, faction: "Elyos", serverId: 1304, isSelf, totalDamage: damage, dps: 1, idps: 1, totalHealing: 0, damageTaken: 0, damageAbsorbed: 0, stagger: 0, shieldsGiven: [], buffs: [], hps: 0,
  skills: [{ skill: "Cleave", hits: 100, critHits: 20, total: damage, min: 1, max: 100 }], healSkills: [],
});
const body = (day: number, mate = "Mate") => {
  const start = Date.UTC(2026, 0, day, 20, 0, 0);
  return {
    clientVersion: "1.0.0", game: "aion2", bossNpcName: "Packed Boss", bossNpcId: 2300999, bossMaxHp: 1_000_000,
    startedAt: new Date(start).toISOString(), endedAt: new Date(start + 150_000).toISOString(), serverFingerprint: "aion2:europe-kaisinel", serverName: "Europe - Kaisinel",
    participants: [participant("Packer", "Gladiator", 600_000, true), participant(mate, "Assassin", 500_000, false)],
  };
};
const post = (payload: unknown, url = "/api/uploads") => app.inject({ method: "POST", url, payload: payload as object });
const newest = () => db.select().from(uploads).all().at(-1)!;
/** The text of the newest upload; fails when the main file holds any of it. */
const packedText = () => {
  const row = newest();
  assert.deepEqual([row.rawPayloadJson, row.rawPayloadGz], ["", null], `${row.status}: nothing of the text is in the main file`);
  return JSON.parse(rawPayloadOf(row)!) as { startedAt?: string; participants: { name: string }[] };
};
const archived = (id: number) => (sqlite.prepare("select count(*) n from arch.payloads where upload_id = ?").get(id) as { n: number }).n;

test("whatever becomes of an upload, its text is packed in the second file at once", async () => {
  // waits for a review (nobody has catalogued the boss), then approved
  assert.equal((await post(body(1))).json().status, "pending_review");
  assert.equal(packedText().startedAt, body(1).startedAt);
  assert.ok(approveUpload(newest().id));
  assert.equal(newest().status, "merged");
  assert.equal(packedText().startedAt, body(1).startedAt);

  // filed at once
  assert.equal((await post(body(2))).statusCode, 200);
  assert.equal(newest().status, "merged");
  assert.equal(packedText().startedAt, body(2).startedAt);

  // waits for NC, then one that is turned away and kept
  process.env.NC_GATE = "on";
  assert.deepEqual((await post(body(3, "Stranger"))).json().reasons, ["nc_pending"]);
  assert.equal(packedText().startedAt, body(3).startedAt);
  db.update(players).set({ firstSeenAt: "2026-01-01 00:00:00" }).run();
  for (const { id } of db.select({ id: players.id }).from(players).all()) {
    const values = { status: "unmatched", ncServerId: 1304, candidates: 0, checkedAt: 1, nextTryAt: Date.now() + 1e9 };
    db.insert(playerNcMatch).values({ playerId: id, ...values }).onConflictDoUpdate({ target: playerNcMatch.playerId, set: values }).run();
  }
  assert.equal((await post(body(4, "Stranger"))).json().error, "player_check_failed");
  process.env.NC_GATE = "off";
  assert.equal(newest().status, "rejected");
  assert.equal(packedText().startedAt, body(4).startedAt);

  // characters without a fight
  const profiles = { clientVersion: "1.0.0", game: "aion2", serverFingerprint: "aion2:europe-kaisinel", participants: [{ name: "Packer", className: "Gladiator", faction: "Elyos", serverId: 1304, isSelf: true, profile: { source: "self", level: 45, classId: 1 } }] };
  assert.equal((await post(profiles, "/api/uploads/profiles")).statusCode, 200);
  assert.deepEqual(packedText().participants.map((p) => p.name), ["Packer"]);
});

test("a waiting upload that is turned away in the review takes its text with it", async () => {
  const boss = { ...body(5), bossNpcId: 2300998, bossNpcName: "Another Boss" };
  assert.equal((await post(boss)).json().status, "pending_review");
  const { id } = newest();
  assert.equal(archived(id), 1);
  assert.equal(rejectUpload(id), true);
  assert.equal(archived(id), 0);
  assert.equal(db.select().from(uploads).where(eq(uploads.id, id)).get(), undefined);
});

test("the search for the very same upload goes through the index of the payload's hash, not through every merged upload", () => {
  const { sql, params } = sameUpload("0".repeat(64), "somebody").toSQL();
  const plan = (sqlite.prepare(`explain query plan ${sql}`).all(...params) as { detail: string }[]).map((r) => r.detail).join("; ");
  assert.match(plan, /uploads_payload_hash_idx/);
});
