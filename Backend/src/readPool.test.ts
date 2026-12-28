import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "./testDb.js";

const { db, sqlite } = await openTestDb();
const { linkPlayerGuild } = await import("./guilds.js");
const { guildRoutes } = await import("./routes/guilds.js");
const { startReadPool, isForwarded } = await import("./readPool.js");
const { players, servers } = await import("./db/schema.js");
const { clearPageCache } = await import("./seo/cache.js");
const { forwardViewsTo } = await import("./portraitService.js");
const { default: Fastify } = await import("fastify");

const serverId = Number(db.insert(servers).values({ fingerprint: "aion2:kaisinel", displayName: "Europe - Kaisinel" }).run().lastInsertRowid);
for (let i = 0; i < 3; i++) {
  const id = Number(db.insert(players).values({ name: `P${i}`, nameNormalized: `p${i}`, serverId, guild: "Alle", slug: `p${i}` }).run().lastInsertRowid);
  linkPlayerGuild(id);
}

// A legion without a link (older data): the thread cannot write it, so its first answer comes from the main thread, which does.
const lone = Number(db.insert(players).values({ name: "Neu", nameNormalized: "neu", serverId, guild: "Frisch", slug: "neu" }).run().lastInsertRowid);
linkPlayerGuild(lone);
sqlite.prepare("update guilds set slug = null where name = 'Frisch'").run();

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
  assert.ok(isForwarded("/api/guilds") && isForwarded("/api/bosses/5/leaderboard?mode=10") && isForwarded("/api/players/top?limit=3") && isForwarded("/api/players/12") && isForwarded("/worldbosses/verteron/statistics"));
  assert.ok(!isForwarded("/api/servers") && !isForwarded("/api/players/nc-search?q=a") && !isForwarded("/api/players/12/portrait") && !isForwarded("/api/uploads"));
  assert.ok(isForwarded("/instances/krao-cave/statistics") && isForwarded("/players/aahz-kaisinel") && isForwarded("/sitemap.xml") && !isForwarded("/status") && !isForwarded("/p/secret") && !isForwarded("/announcements"));
  // the language copies of the pages (/de/bosses/...) go to the read threads like the English ones, the fixed pages (/de/features) stay
  assert.ok(isForwarded("/de/bosses/eternal-ludra") && isForwarded("/zh-tw/instances/x/statistics?mode=1") && isForwarded("/ja/legions") && !isForwarded("/de/features") && !isForwarded("/xx/bosses/a"));
});

test("a read thread answers like the main thread, a route outside the list stays in the main thread", async () => {
  const first = await app.inject({ url: "/api/guilds", headers: { "accept-encoding": "identity" } });
  assert.equal(first.statusCode, 200);
  assert.equal(first.headers["x-read-thread"], undefined, "the main thread answers while a legion has no link");
  assert.ok(JSON.parse(first.payload).some((g: { name: string }) => g.name === "Frisch"));
  await ready();
  const viaThread = await app.inject({ url: "/api/guilds", headers: { "accept-encoding": "identity" } });
  assert.equal(viaThread.statusCode, 200);
  assert.deepEqual(JSON.parse(viaThread.payload), JSON.parse(first.payload));
  assert.equal((await app.inject({ url: "/api/servers" })).headers["x-read-thread"], undefined);
  assert.equal((await app.inject({ url: "/api/guilds", headers: { "if-none-match": String(viaThread.headers.etag) } })).statusCode, 304);
  // The answer is kept: given at once, also after an upload (it is then renewed in the background).
  assert.equal((await app.inject({ url: "/api/guilds", headers: { "accept-encoding": "identity" } })).headers["x-read-thread"], "kept");
  clearPageCache();
  assert.equal((await app.inject({ url: "/api/guilds", headers: { "accept-encoding": "identity" } })).headers["x-read-thread"], "kept");
});

test("a profile opened through a read thread is handed to the thread that may write", async () => {
  // The read thread asked NC itself and could not store the answer: opened profiles stayed old for six days (22 to 28.12.2026).
  const views: { playerId: number; priority?: number }[] = [];
  forwardViewsTo((key, how) => {
    views.push({ playerId: key.playerId, priority: how.priority });
    return true;
  });
  try {
    await ready();
    const res = await app.inject({ url: `/api/players/${lone}`, headers: { "accept-encoding": "identity" } });
    assert.equal(res.statusCode, 200);
    assert.equal(res.headers["x-read-thread"], "1", "the read thread answered");
    for (let i = 0; i < 50 && views.length === 0; i++) {
      await new Promise((r) => setTimeout(r, 20));
    }
    assert.deepEqual(views, [{ playerId: lone, priority: 2 }]);
  } finally {
    forwardViewsTo(null);
  }
});
