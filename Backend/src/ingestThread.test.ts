import { after, test } from "node:test";
import assert from "node:assert/strict";
import { createServer } from "node:net";
import { openTestDb } from "./testDb.js";

const { sqlite } = await openTestDb();
const free = await new Promise<number>((resolve) => {
  const s = createServer().listen(0, "127.0.0.1", () => {
    const { port } = s.address() as { port: number };
    s.close(() => resolve(port));
  });
});
process.env.INGEST_PORT = String(free);
const { startIngestThread } = await import("./ingestThread.js");
const thread = startIngestThread({ info: () => undefined, warn: () => undefined, error: () => undefined });
after(async () => {
  await thread.close();
  sqlite.close();
});

const call = async (path: string, init?: RequestInit): Promise<Response> => {
  for (let i = 0; i < 150; i++) {
    try {
      return await fetch(`http://127.0.0.1:${free}${path}`, init);
    } catch {
      await new Promise((r) => setTimeout(r, 100));
    }
  }
  assert.fail("the ingest thread did not come up");
};

test("the ingest thread listens on its own port, takes uploads and answers anything else with a JSON 404", async () => {
  const upload = await call("/api/uploads", { method: "POST", headers: { "content-type": "application/json" }, body: "{}" });
  assert.equal(upload.headers.get("x-ingest-thread"), "1");
  assert.ok(upload.status >= 400 && upload.status < 500, `an empty upload is refused, got ${upload.status}`);
  const other = await fetch(`http://127.0.0.1:${free}/api/instances`);
  assert.equal(other.status, 404);
  assert.deepEqual(await other.json(), { error: "not_found" });
});
