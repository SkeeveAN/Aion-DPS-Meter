import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";

const titles = JSON.parse(readFileSync(new URL("./data/aion2/titles.json", import.meta.url), "utf8")) as Record<string, { n: Record<string, string>; g: string | null }>;

test("event titles (A_ prefix) such as 39000063 have client names", () => {
  assert.equal(titles["39000063"]?.n.en, "2026 Winter Welcome");
  assert.equal(titles["39000063"]?.n.de, "Frohes Winterfest 2026");
});

test("every title has an English name", () => {
  assert.deepEqual(Object.entries(titles).filter(([, t]) => !t.n.en), []);
});
