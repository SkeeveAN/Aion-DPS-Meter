import assert from "node:assert/strict";
import test from "node:test";

import { chmodSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
const { NcPacing, DEFAULT_PACING, fileGapStore } = await import("./ncPacing.js");

const pacing = () => new NcPacing({ ...DEFAULT_PACING, okPerStep: 10 }, () => {});

test("pacing: the gap starts slow and gets shorter in small steps while the answers are fine, down to the floor", () => {
  const p = pacing();
  assert.equal(p.gapMs(), 2000);
  for (let i = 0; i < 10; i++) p.note(200);
  assert.equal(p.gapMs(), 1800, "one step of 10 % after ten good answers");
  for (let i = 0; i < 10_000; i++) p.note(200);
  assert.equal(p.gapMs(), DEFAULT_PACING.floorGapMs);
});

test("pacing: a single server error changes nothing, a cluster of them raises the gap once, and it comes down again", () => {
  const p = pacing();
  for (let i = 0; i < 100; i++) p.note(200, 1000);
  const before = p.gapMs();
  p.note(502, 100_000);
  assert.equal(p.gapMs(), before, "one 502 is normal");
  p.note(502, 110_000);
  p.note(502, 120_000);
  assert.equal(p.gapMs(), Math.round(before * 1.5), "three in a minute: raised");
  p.note(502, 121_000);
  p.note(502, 122_000);
  assert.equal(p.gapMs(), Math.round(before * 1.5), "the same cluster does not raise it again");
  const raised = p.gapMs();
  for (let i = 0; i < 10; i++) p.note(200, 130_000);
  assert.ok(p.gapMs() < raised, "and it gets shorter again");
  p.note(502, 400_000);
  p.note(502, 410_000);
  p.note(502, 420_000);
  assert.ok(p.gapMs() > Math.round(raised * 0.9) - 1, "a later cluster raises it again");
});

test("pacing: a 429 or 403 stops all requests for a minute and doubles the gap once, however many requests got it; a later one doubles it again up to the ceiling", () => {
  const p = pacing();
  p.note(429, 5000);
  assert.equal(p.gapMs(), 4000);
  assert.equal(p.pausedUntil(), 5000 + DEFAULT_PACING.limitPauseMs);
  for (let i = 0; i < 20; i++) p.note(403, 5000 + i);
  assert.equal(p.gapMs(), 4000, "requests that were already under way count as one");
  for (let i = 1; i <= 10; i++) p.note(429, 5000 + i * 70_000);
  assert.equal(p.gapMs(), DEFAULT_PACING.ceilingGapMs);
});

test("pacing: the learned gap is saved and taken over after a restart, kept inside the limits", () => {
  let saved: number | null = null;
  const store = { load: () => saved, save: (g: number) => void (saved = g) };
  const a = new NcPacing({ ...DEFAULT_PACING, okPerStep: 10 }, () => {}, store);
  for (let i = 0; i < 50; i++) a.note(200);
  assert.equal(saved, a.gapMs());
  const b = new NcPacing({ ...DEFAULT_PACING, okPerStep: 10 }, () => {}, store);
  assert.equal(b.gapMs(), a.gapMs(), "same gap after the restart");
  saved = 1;
  assert.equal(new NcPacing(DEFAULT_PACING, () => {}, store).gapMs(), DEFAULT_PACING.floorGapMs);
  assert.equal(new NcPacing(DEFAULT_PACING, () => {}, { load: () => null, save: () => {} }).gapMs(), DEFAULT_PACING.startGapMs);
});

test("pacing: the gap file is saved even when the old file cannot be written to (it was root's and the saving failed for eleven days), and a stale one is not trusted", () => {
  const dir = mkdtempSync(join(tmpdir(), "pacing-"));
  try {
    const file = join(dir, "nc-pacing.json");
    writeFileSync(file, JSON.stringify({ gap: 900, at: 1 }));
    chmodSync(file, 0o444);
    let clock = 10_000;
    const store = fileGapStore(file, 5_000, () => clock);
    store.save(500);
    assert.equal(store.load(), 500, "a read-only file in the way does not stop the saving");
    clock += 6_000;
    assert.equal(store.load(), null, "older than the limit: not trusted");
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
