import { after, test } from "node:test";
import assert from "node:assert/strict";
import { z } from "zod";
import { openTestDb } from "./testDb.js";

const { sqlite } = await openTestDb();
after(() => sqlite.close());

const { clampedInt, gameField, limitField, optionalIntField, readQuery, registerQueryGuard } = await import("./query.js");
const { statsRoutes } = await import("./routes/stats.js");
const { playerRoutes } = await import("./routes/players.js");
const { instanceRoutes } = await import("./routes/instances.js");
const { default: Fastify } = await import("fastify");

const app = Fastify();
registerQueryGuard(app);
await app.register(statsRoutes);
await app.register(playerRoutes);
await app.register(instanceRoutes);
await app.ready();
after(() => app.close());

// biome-ignore lint/suspicious/noExplicitAny: a test helper over schemas of different shapes
const parse = (schema: z.ZodType, value: unknown) => schema.parse(value) as any;

test("limit and days keep their defaults and clamp as the hand-parsed routes did", () => {
  const limit = z.object({ limit: limitField(8, 20) });
  assert.equal(parse(limit, {}).limit, 8);
  assert.equal(parse(limit, { limit: "5" }).limit, 5);
  assert.equal(parse(limit, { limit: "0" }).limit, 8);
  assert.equal(parse(limit, { limit: "abc" }).limit, 8);
  assert.equal(parse(limit, { limit: "-3" }).limit, 1);
  assert.equal(parse(limit, { limit: "999" }).limit, 20);
  assert.equal(parse(z.object({ days: clampedInt(14, 1, 90) }), { days: "91" }).days, 90);
});

test("game: default when missing, a code when unknown", () => {
  assert.equal(parse(z.object({ game: gameField }), {}).game, "aion2");
  assert.equal(z.object({ game: gameField }).safeParse({ game: "aion9" }).error?.issues[0]?.message, "invalid_game");
});

test("an optional whole number names its own error code", () => {
  const schema = z.object({ serverId: optionalIntField("invalid_server_id") });
  assert.equal(parse(schema, {}).serverId, undefined);
  assert.equal(parse(schema, { serverId: "1003" }).serverId, 1003);
  assert.equal(schema.safeParse({ serverId: "1.5" }).error?.issues[0]?.message, "invalid_server_id");
  assert.equal(schema.safeParse({ serverId: "x" }).error?.issues[0]?.message, "invalid_server_id");
});

test("readQuery answers 400 with the code of the first bad field", async () => {
  const bad = Fastify();
  bad.get("/t", async (request, reply) => {
    const q = readQuery(z.object({ serverId: optionalIntField("invalid_server_id") }), request.query, reply);
    return q === null ? undefined : q;
  });
  const res = await bad.inject("/t?serverId=zz");
  assert.equal(res.statusCode, 400);
  assert.deepEqual(res.json(), { error: "invalid_server_id" });
  assert.equal((await bad.inject("/t?serverId=7")).statusCode, 200);
});

test("the routes keep their answers for valid and for invalid values", async () => {
  assert.equal((await app.inject("/api/stats/daily?days=7")).statusCode, 200);
  assert.equal((await app.inject("/api/stats/daily?days=abc")).statusCode, 200);
  assert.equal((await app.inject("/api/stats/daily?game=nope")).statusCode, 400);
  assert.deepEqual((await app.inject("/api/stats/daily?game=nope")).json(), { error: "invalid_game" });
  assert.deepEqual((await app.inject("/api/players/top?serverId=x")).json(), { error: "invalid_server_id" });
  assert.equal((await app.inject("/api/players/top?limit=3")).statusCode, 200);
  assert.deepEqual((await app.inject("/api/instances?serverCatalogId=x")).json(), { error: "invalid_server_catalog_id" });
});

test("the guard refuses a repeated or oversized parameter on /api, and leaves pages alone", async () => {
  const repeated = await app.inject("/api/stats/daily?days=1&days=2");
  assert.equal(repeated.statusCode, 400);
  assert.deepEqual(repeated.json(), { error: "invalid_query" });
  assert.equal((await app.inject(`/api/stats/daily?days=${"1".repeat(600)}`)).statusCode, 400);
  const many = Array.from({ length: 41 }, (_, i) => `p${i}=1`).join("&");
  assert.equal((await app.inject(`/api/stats/daily?${many}`)).statusCode, 400);
  assert.notEqual((await app.inject("/somepage?x=1&x=2")).statusCode, 400);
});
