import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "./testDb.js";

process.env.CLIENT_UPDATE_ENFORCE = "off";

const { db, sqlite } = await openTestDb();
const { default: Fastify } = await import("fastify");
const { uploadRoutes } = await import("./routes/uploads.js");

const app = Fastify({ logger: false });
await app.register(uploadRoutes);
await app.ready();
after(async () => {
  await app.close();
  sqlite.close();
});

test("the receipt route refuses what is no receipt and says unknown for a fight it has not seen", async () => {
  const bad = await app.inject({ method: "GET", url: "/api/uploads/receipt/not-a-receipt" });
  assert.equal(bad.statusCode, 400);
  const unknown = await app.inject({ method: "GET", url: `/api/uploads/receipt/${"a".repeat(64)}` });
  assert.equal(unknown.statusCode, 200);
  assert.deepEqual(unknown.json(), { state: "unknown", encounterId: null });
});
