import { test } from "node:test";
import assert from "node:assert/strict";
import Fastify from "fastify";
import { jsonAnswerCache } from "./responseCache.js";
import { clearPageCache } from "./seo/cache.js";

function app() {
  const server = Fastify();
  let runs = 0;
  server.get<{ Querystring: { fail?: string } }>("/x", jsonAnswerCache(60_000), async (request, reply) => {
    runs += 1;
    if (request.query.fail) {
      return reply.status(404).send({ error: "nope" });
    }
    return reply.send({ runs });
  });
  return { server, runs: () => runs };
}

test("the second visit gets the kept answer without running the route; another address is its own answer", async () => {
  const { server, runs } = app();
  assert.deepEqual((await server.inject("/x?a=1")).json(), { runs: 1 });
  const again = await server.inject("/x?a=1");
  assert.deepEqual(again.json(), { runs: 1 });
  assert.equal(again.headers["x-answer-cache"], "hit");
  assert.deepEqual((await server.inject("/x?a=2")).json(), { runs: 2 });
  assert.equal(runs(), 2);
});

test("an upload drops the kept answers, and an error is never kept", async () => {
  const { server, runs } = app();
  await server.inject("/x");
  clearPageCache();
  assert.deepEqual((await server.inject("/x")).json(), { runs: 2 });
  assert.equal((await server.inject("/x?fail=1")).statusCode, 404);
  assert.equal((await server.inject("/x?fail=1")).statusCode, 404);
  assert.equal(runs(), 4);
});
