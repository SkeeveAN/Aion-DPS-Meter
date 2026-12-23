import { test } from "node:test";
import assert from "node:assert/strict";
import { createShutdown } from "./shutdown.js";

const quiet = { info: () => {}, error: () => {} };

test("shutdown runs the steps in order and exits 0", async () => {
  const seen: string[] = [];
  const codes: number[] = [];
  const stop = createShutdown({
    log: quiet,
    exit: (c) => codes.push(c),
    steps: [
      { name: "a", run: async () => void seen.push("a") },
      { name: "b", run: () => void seen.push("b") },
    ],
  });
  await stop("SIGTERM");
  assert.deepEqual(seen, ["a", "b"]);
  assert.deepEqual(codes, [0]);
});

test("a failing step does not stop the later ones, the exit code is 1", async () => {
  const seen: string[] = [];
  const codes: number[] = [];
  const stop = createShutdown({
    log: quiet,
    exit: (c) => codes.push(c),
    steps: [
      { name: "a", run: () => { throw new Error("x"); } },
      { name: "b", run: () => void seen.push("b") },
    ],
  });
  await stop("SIGINT");
  assert.deepEqual(seen, ["b"]);
  assert.deepEqual(codes, [1]);
});

test("a second signal ends the process at once", async () => {
  const codes: number[] = [];
  let release!: () => void;
  const stop = createShutdown({ log: quiet, exit: (c) => codes.push(c), steps: [{ name: "slow", run: () => new Promise<void>((r) => (release = r)) }] });
  const first = stop("SIGTERM");
  await stop("SIGTERM");
  assert.deepEqual(codes, [1]);
  release();
  await first;
});

test("the time limit ends a hanging step", async () => {
  const codes: number[] = [];
  const stop = createShutdown({ log: quiet, exit: (c) => codes.push(c), timeoutMs: 20, steps: [{ name: "hang", run: () => new Promise(() => {}) }] });
  void stop("SIGTERM");
  await new Promise((r) => setTimeout(r, 80));
  assert.deepEqual(codes, [1]);
});
