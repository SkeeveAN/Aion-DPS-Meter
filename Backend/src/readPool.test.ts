import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "./testDb.js";

const { db, sqlite } = await openTestDb();
const { linkPlayerGuild } = await import("./guilds.js");
const { guildRoutes } = await import("./routes/guilds.js");
const { startReadPool, isForwarded } = await import("./readPool.js");
const { players, servers } = await import("./db/schema.js");
const { default: Fastify } = await import("fastify");

const serverId = Number(db.insert(servers).values({ fingerprint: "aion2:kaisinel", displayName: "Europe - Kaisinel" }).run().lastInsertRowid);
for (let i = 0; i < 3; i++) {
  const id = Number(db.insert(players).values({ name: `P${i}`, nameNormalized: `p${i}`, serverId, guild: "Alle", slug: `p${i}` }).run().lastInsertRowid);
  linkPlayerGuild(id);
}

const app = Fastify();
const pool = startReadPool(app, 1);
await app.register(guildRoutes);
app.get("/api/servers", async () => ({ main: true }));
after(async () => {
  await pool.close();
  await app.close();
  sqlite.close();
});

const ready = async (): Promise<void> => {
  for (let i = 0; i < 100; i++) {
    const res = await app.inject({ url: "/api/guilds" });
    if (res.headers["x-read-thread"]) {
      return;
    }
    await new Promise((r) => setTimeout(r, 100));
  }
  assert.fail("the read thread did not come up");
};

test("only the heavy pure-read routes go to a read thread", () => {
  assert.ok(isForwarded("/api/guilds") && isForwarded("/api/bosses/5/leaderboard?mode=10") && isForwarded("/api/players/top?limit=3") && isForwarded("/api/players/12"));
  assert.ok(!isForwarded("/api/servers") && !isForwarded("/api/players/nc-search?q=a") && !isForwarded("/api/players/12/portrait") && !isForwarded("/api/uploads"));
});

test("a read thread answers like the main thread, a route outside the list stays in the main thread", async () => {
  const direct = JSON.parse((await Fastify().register(guildRoutes).inject({ url: "/api/guilds" })).payload);
  await ready();
  const viaThread = await app.inject({ url: "/api/guilds", headers: { "accept-encoding": "identity" } });
  assert.equal(viaThread.statusCode, 200);
  assert.deepEqual(JSON.parse(viaThread.payload), direct);
  assert.equal(direct[0].memberCount, 3);
  assert.equal((await app.inject({ url: "/api/servers" })).headers["x-read-thread"], undefined);
  assert.equal((await app.inject({ url: "/api/guilds", headers: { "if-none-match": String(viaThread.headers.etag) } })).statusCode, 304);
});
