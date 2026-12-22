import { test } from "node:test";
import assert from "node:assert/strict";
import { cached, clearPageCache, dropPageCache } from "./cache.js";

const turn = () => new Promise((resolve) => setImmediate(resolve));

test("a value is built once and kept for its lifetime", () => {
  dropPageCache();
  let built = 0;
  assert.equal(cached("k", 60_000, () => `v${++built}`), "v1");
  assert.equal(cached("k", 60_000, () => `v${++built}`), "v1");
  assert.equal(built, 1);
});

test("after an upload the visitor gets the previous value at once and the next one the rebuilt value", async () => {
  dropPageCache();
  let built = 0;
  cached("k", 60_000, () => `v${++built}`);
  clearPageCache();
  assert.equal(cached("k", 60_000, () => `v${++built}`), "v1", "no waiting for the rebuild");
  assert.equal(cached("k", 60_000, () => `v${++built}`), "v1", "one rebuild at a time, not one per visitor");
  await turn();
  assert.equal(cached("k", 60_000, () => `v${++built}`), "v2");
  assert.equal(built, 2);
});

test("a rebuild that fails keeps the old value and is tried again by the next visitor", async () => {
  dropPageCache();
  cached("k", 60_000, () => "old");
  clearPageCache();
  assert.equal(cached("k", 60_000, () => { throw new Error("boom"); }), "old");
  await turn();
  assert.equal(cached("k", 60_000, () => "new"), "old");
  await turn();
  assert.equal(cached("k", 60_000, () => "new"), "new");
});

test("a clear that came from another thread is not passed on again", async () => {
  const { onPageCacheClear, clearPageCache } = await import("./cache.js");
  let calls = 0;
  onPageCacheClear(() => calls++);
  clearPageCache(false);
  assert.equal(calls, 0);
  clearPageCache();
  assert.equal(calls, 1);
});
