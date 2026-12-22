import { after, test } from "node:test";
import assert from "node:assert/strict";
import { brotliDecompressSync, gunzipSync } from "node:zlib";
import { openTestDb } from "./testDb.js";

const { db, sqlite } = await openTestDb();
after(() => sqlite.close());

const { linkPlayerGuild, listGuilds, listGuildsAsync } = await import("./guilds.js");
const { guildRoutes } = await import("./routes/guilds.js");
const { players, servers } = await import("./db/schema.js");
const { default: Fastify } = await import("fastify");

const serverId = Number(db.insert(servers).values({ fingerprint: "aion2:kaisinel", displayName: "Europe - Kaisinel" }).run().lastInsertRowid);
let n = 0;
for (const [guild, members] of [["Gross", 3], ["Klein", 1]] as const) {
  for (let i = 0; i < members; i++) {
    const name = `${guild}${i}`;
    const id = Number(db.insert(players).values({ name, nameNormalized: name.toLowerCase(), serverId, guild, slug: `${name.toLowerCase()}-${++n}` }).run().lastInsertRowid);
    linkPlayerGuild(id);
  }
}

test("the list that yields between chunks equals the plain one", async () => {
  assert.deepEqual(await listGuildsAsync({ stats: true }), listGuilds({ stats: true }));
});

test("the big list comes ready-compressed, small legions carry no class mix, an unchanged list answers 304", async () => {
  const app = Fastify();
  await app.register(guildRoutes);
  const plain = await app.inject({ url: "/api/guilds", headers: { "accept-encoding": "identity" } });
  assert.equal(plain.statusCode, 200);
  const list = plain.json() as { name: string; memberCount: number; classes?: unknown }[];
  assert.deepEqual(list.map((g) => g.name), ["Gross", "Klein"], "the big legion first");
  assert.ok(list[0].classes !== undefined && list[1].classes === undefined);

  const br = await app.inject({ url: "/api/guilds", headers: { "accept-encoding": "gzip, br" } });
  assert.equal(br.headers["content-encoding"], "br");
  assert.equal(brotliDecompressSync(br.rawPayload).toString(), plain.payload);
  const gz = await app.inject({ url: "/api/guilds", headers: { "accept-encoding": "gzip" } });
  assert.equal(gunzipSync(gz.rawPayload).toString(), plain.payload);

  const again = await app.inject({ url: "/api/guilds", headers: { "if-none-match": String(br.headers.etag) } });
  assert.equal(again.statusCode, 304);
  await app.close();
});

test("a legion whose members span several read pages is counted whole", () => {
  sqlite.transaction(() => {
    for (let i = 0; i < 3100; i++) {
      const name = `Mass${i}`;
      const id = Number(db.insert(players).values({ name, nameNormalized: name.toLowerCase(), serverId, guild: "Viele", slug: `mass-${i}` }).run().lastInsertRowid);
      linkPlayerGuild(id);
    }
  })();
  assert.equal(listGuilds().find((g) => g.name === "Viele")?.memberCount, 3100);
});
