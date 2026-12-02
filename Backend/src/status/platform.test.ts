import { test } from "node:test";
import assert from "node:assert/strict";
import { decide, sha } from "./platform.js";

test("two different answers (times given / not given) = maintenance, the same answer = open", () => {
  assert.equal(decide('{"value":"AAAA"}', '{"value":"BB"}', null), "maintenance");
  assert.equal(decide('{"value":"AAAA"}', '{"value":"AAAA"}', null), "open");
});

test("a failed query is unknown, never open", () => {
  assert.equal(decide(null, '{"value":"A"}', null), "unknown");
  assert.equal(decide('{"value":"A"}', null, null), "unknown");
});

test("an answer equal to the one for an unknown version means the configured version is outdated: unknown", () => {
  const ref = '{"value":"SHORT"}';
  assert.equal(decide(ref, ref, sha(ref)), "unknown");
  assert.equal(decide('{"value":"LONG1"}', '{"value":"LONG2"}', sha(ref)), "maintenance");
});
