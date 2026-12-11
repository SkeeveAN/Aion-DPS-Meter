import { after, test } from "node:test";
import assert from "node:assert/strict";
import { mkdtempSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

process.env.DATABASE_PATH = path.join(mkdtempSync(path.join(tmpdir(), "dpsmeter-ncsearch-")), "test.sqlite");
process.env.PORTRAITS_OFF = "1";

const { migrate } = await import("drizzle-orm/better-sqlite3/migrator");
const { db, sqlite } = await import("./db/client.js");
migrate(db, { migrationsFolder: path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "drizzle") });
after(() => sqlite.close());

const { candidatePortrait, addNcPlayer, cleanName, forgetRememberedSearches, searchNcPlayers, shardOfServerId } = await import("./ncPlayerSearch.js");
const { players, playerNcMatch } = await import("./db/schema.js");
const { eq } = await import("drizzle-orm");

type Entry = { name: string; race: number; serverId: number; pcId: number; level: number; characterId: string };
/** A fake NC: answers every region's search with the entries of that region (by the server id's digit). */
function fakeNc(entries: Entry[], failRegion?: string) {
  const calls: string[] = [];
  const fetchFn = (async (input: URL | string) => {
    const url = new URL(String(input));
    calls.push(url.searchParams.get("region") ?? "");
    if (failRegion && url.searchParams.get("region") === failRegion) {
      return new Response("nope", { status: 500 });
    }
    if (url.pathname === "/img") {
      return new Response(Buffer.from([0xff, 0xd8, 1, 2]), { status: 200, headers: { "content-type": "image/jpeg" } });
    }
    const list = entries
      .filter((e) => shardOfServerId(e.serverId) === url.searchParams.get("region"))
      .filter((e) => !url.searchParams.get("serverId") || String(e.serverId) === url.searchParams.get("serverId"))
      .map((e) => ({ ...e, name: `<strong>${e.name}</strong>`, profileImageUrl: `https://x.plaync.com/p?gameServerKey=${e.serverId}&charKey=${e.pcId}00` }));
    return new Response(JSON.stringify({ list, pagination: { endPage: 1 } }), { status: 200, headers: { "content-type": "application/json" } });
  }) as typeof fetch;
  return { fetchFn, calls };
}

const nc: Entry[] = [
  { name: "Zyrex", race: 1, serverId: 1304, pcId: 21, level: 50, characterId: "abc123" },
  { name: "Zyrex", race: 2, serverId: 2503, pcId: 9, level: 41, characterId: "def456" },
  { name: "Zyrexa", race: 1, serverId: 1304, pcId: 5, level: 50, characterId: "zzz" },
];

test("names that cannot be a character are refused", () => {
  assert.equal(cleanName("a"), null);
  assert.equal(cleanName("a".repeat(40)), null);
  assert.equal(cleanName("100%"), null);
  assert.equal(cleanName("  Zyrex "), "Zyrex");
  assert.equal(cleanName(5), null);
});

test("the search offers the characters whose name contains the text, exact ones first, on every region, with class and server", async () => {
  forgetRememberedSearches();
  const { fetchFn, calls } = fakeNc(nc);
  const result = await searchNcPlayers("zyrex", fetchFn, 1000);
  assert.deepEqual(result.candidates.map((c) => [c.serverId, c.faction, c.className]), [[1304, "Elyos", "Spiritmaster"], [2503, "Asmodian", "Templar"], [1304, "Elyos", "Gladiator"]]);
  assert.deepEqual(result.candidates.map((c) => c.name), ["Zyrex", "Zyrex", "Zyrexa"]);
  assert.equal(result.incomplete, false);
  assert.equal(new Set(calls).size, 5);
});

test("the same name is asked at NC once for ten minutes", async () => {
  const { fetchFn, calls } = fakeNc(nc);
  await searchNcPlayers("ZYREX", fetchFn, 2000);
  assert.equal(calls.length, 0);
  await searchNcPlayers("ZYREX", fetchFn, 1000 + 11 * 60_000);
  assert.equal(calls.length, 5);
});

test("a region that fails leaves the others and is reported", async () => {
  forgetRememberedSearches();
  const { fetchFn } = fakeNc(nc, "eu");
  const result = await searchNcPlayers("Zyrex", fetchFn, 1000);
  assert.equal(result.incomplete, true);
  assert.deepEqual(result.candidates.map((c) => c.serverId), [2503]);
});

test("picking a character files him as a confirmed player; the search lists him as known afterwards", async () => {
  forgetRememberedSearches();
  const { fetchFn } = fakeNc(nc);
  const added = await addNcPlayer("Zyrex", 1304, fetchFn, 5000);
  assert.ok(added?.created);
  const row = db.select().from(players).where(eq(players.id, added.playerId)).get();
  assert.equal(row?.faction, "Elyos");
  assert.ok(row?.slug);
  const match = db.select().from(playerNcMatch).where(eq(playerNcMatch.playerId, added.playerId)).get();
  assert.equal(match?.status, "verified");
  assert.equal(match?.ncServerId, 1304);
  assert.equal(match?.ncCharacterId, "abc123");
  const again = await addNcPlayer("Zyrex", 1304, fetchFn, 6000);
  assert.deepEqual(again, { playerId: added.playerId, created: false });
  const result = await searchNcPlayers("Zyrex", fetchFn, 7000);
  assert.deepEqual(result.candidates.map((c) => `${c.name}${c.serverId}${c.known ? "+" : ""}`), ["Zyrex1304+", "Zyrex2503", "Zyrexa1304"]);
  assert.equal(result.candidates[0].known?.id, added.playerId);
});

test("a character NC does not list is never filed, whatever the visitor sends", async () => {
  forgetRememberedSearches();
  const { fetchFn } = fakeNc(nc);
  assert.equal(await addNcPlayer("Nobody", 1304, fetchFn, 8000), null);
  assert.equal(await addNcPlayer("Zyrex", 1305, fetchFn, 8000), null);
  assert.equal(await addNcPlayer("Zyrex", 1010, fetchFn, 8000), null);
  assert.equal(db.select().from(players).all().length, 1);
});

test("a portrait is only served for a character a search listed", async () => {
  forgetRememberedSearches();
  const { fetchFn } = fakeNc([{ name: "Quill", race: 2, serverId: 2503, pcId: 9, level: 41, characterId: "q1" }]);
  assert.equal(await candidatePortrait(2503, "Quill", fetchFn, 9000), null);
  const result = await searchNcPlayers("Quill", fetchFn, 9000);
  assert.equal(result.candidates.every((c) => c.hasPortrait), true);
  assert.equal(await candidatePortrait(9999, "Quill", fetchFn, 9000), null);
});
