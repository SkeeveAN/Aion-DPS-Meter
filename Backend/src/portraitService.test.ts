import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "./testDb.js";

const { db, sqlite } = await openTestDb();
after(() => sqlite.close());

const { pickCharacter, searchCharacter, downloadPortrait, fetchPortrait, isFresh, PortraitQueue, portraitUrlFor, refreshViewed, dataVersion, RETRY_AFTER, CHARACTER_RETRY_AFTER, HOUR, DAY, fetchPlayer, pacedFetch, processPlayer, decodeCharacterId, isArenaEqualized, keepClientStats, searchUrlOf, fetchCharacterProfile } = await import("./portraitService.js");
const { playerPortraits, playerNcCharacter, players, servers } = await import("./db/schema.js");
const { europeServerOf } = await import("./content/aion2Servers.js");
const { eq } = await import("drizzle-orm");
const jpeg = (await import("jpeg-js")).default;

const hit = (name: string, serverId: number, charKey: string, race = 1) => ({
  characterId: "AbCd1234%3D", name: `<strong>${name}</strong>`, race, serverId, profileImageUrl: `/game_profile_images/aion2global/images?gameServerKey=${serverId}&charKey=${charKey}`,
});
const key = { name: "Aahz", faction: "Elyos" as const, ownServerId: 1304 };

test("exact match wins over partial matches, tags are removed", () => {
  const list = [hit("Aahzman", 1304, "1"), hit("Aahz", 1304, "2"), hit("aahz", 1304, "3")];
  assert.deepEqual(pickCharacter(list, key), { charKey: "2", serverId: 1304, characterId: "AbCd1234=" });
});

test("several exact matches: own server settles it, otherwise none", () => {
  const list = [hit("Aahz", 1301, "1"), hit("Aahz", 1304, "2")];
  assert.deepEqual(pickCharacter(list, key), { charKey: "2", serverId: 1304, characterId: "AbCd1234=" });
  assert.equal(pickCharacter(list, { ...key, ownServerId: null }), null);
  assert.equal(pickCharacter([hit("Aahz", 1301, "1"), hit("Aahz", 1302, "2")], key), null);
});

test("no hit, wrong race, bad data: none", () => {
  assert.equal(pickCharacter([], key), null);
  assert.equal(pickCharacter([hit("Aahz", 2304, "1", 2)], key), null);
  assert.equal(pickCharacter([{ name: "Aahz", race: 1, serverId: 1304, profileImageUrl: "/x?charKey=abc" }], key), null);
  assert.equal(pickCharacter("nope", key), null);
});

test("search asks NC with the browser headers and the name url-encoded", async () => {
  let seen: URL | undefined;
  let headers: Record<string, string> = {};
  const fake = (async (url: URL, init: RequestInit) => {
    seen = url;
    headers = init.headers as Record<string, string>;
    return new Response(JSON.stringify({ list: [hit("Aahz", 1304, "42")] }), { status: 200 });
  }) as unknown as typeof fetch;
  assert.deepEqual(await searchCharacter(fake, key), { charKey: "42", serverId: 1304, characterId: "AbCd1234=" });
  assert.equal(seen!.hostname, "api-search.plaync.com");
  assert.equal(seen!.searchParams.get("keyword"), "Aahz");
  assert.equal(seen!.searchParams.get("region"), "eu");
  assert.equal(headers.Origin, "https://aion2.plaync.com");
  assert.match(headers["User-Agent"], /Mozilla/);
});

test("image download follows redirects only to NC hosts and checks content type", async () => {
  const ok = (async (url: URL) =>
    url.hostname === "profileimg.plaync.com"
      ? new Response(null, { status: 302, headers: { location: "https://fizz-download.playnccdn.com/a.jpg" } })
      : new Response(new Uint8Array([1, 2, 3]), { status: 200, headers: { "content-type": "image/jpeg" } })) as unknown as typeof fetch;
  assert.equal((await downloadPortrait(ok, { charKey: "1", serverId: 1304, characterId: "AbCd1234=" })).length, 3);

  const evil = (async () => new Response(null, { status: 302, headers: { location: "https://evil.example.com/a.jpg" } })) as unknown as typeof fetch;
  await assert.rejects(downloadPortrait(evil, { charKey: "1", serverId: 1304, characterId: "AbCd1234=" }), /host not allowed/);

  const html = (async () => new Response("<html>", { status: 200, headers: { "content-type": "text/html" } })) as unknown as typeof fetch;
  await assert.rejects(downloadPortrait(html, { charKey: "1", serverId: 1304, characterId: "AbCd1234=" }), /not an image/);

  const huge = (async () => new Response(new Uint8Array(3 * 1024 * 1024), { status: 200, headers: { "content-type": "image/jpeg" } })) as unknown as typeof fetch;
  await assert.rejects(downloadPortrait(huge, { charKey: "1", serverId: 1304, characterId: "AbCd1234=" }), /too large/);
});

test("fetchPortrait: ok, none and error outcomes", async () => {
  const pixels = Buffer.alloc(64 * 64 * 4, 255);
  const jpg = jpeg.encode({ width: 64, height: 64, data: pixels }, 90).data;
  const route = (search: unknown, status = 200) =>
    (async (url: URL) =>
      url.hostname.startsWith("api-search")
        ? new Response(JSON.stringify(search), { status })
        : new Response(new Uint8Array(jpg), { status: 200, headers: { "content-type": "image/jpeg" } })) as unknown as typeof fetch;
  const pk = { playerId: 1, ...key };
  const ok = await fetchPortrait(route({ list: [hit("Aahz", 1304, "7")] }), pk);
  assert.equal(ok.status, "ok");
  assert.ok(ok.png && ok.png.length > 100);
  assert.equal((await fetchPortrait(route({ list: [] }), pk)).status, "none");
  assert.equal((await fetchPortrait(route({}, 500), pk)).status, "error");
});

test("retry times: ok 7 days, none 2 days, error 1 hour; freshness", () => {
  assert.equal(RETRY_AFTER.ok, 7 * DAY);
  assert.equal(RETRY_AFTER.none, 2 * DAY);
  assert.equal(RETRY_AFTER.error, HOUR);
  assert.equal(isFresh(undefined, 100), false);
  assert.equal(isFresh({ nextTryAt: 200 }, 100), true);
  assert.equal(isFresh({ nextTryAt: 100 }, 100), false);
});

test("queue: one job at a time, pause between jobs, no duplicates, bounded", async () => {
  let clock = 10_000;
  const sleeps: number[] = [];
  const order: number[] = [];
  let active = 0;
  let maxActive = 0;
  const q = new PortraitQueue(
    async (k) => {
      active++;
      maxActive = Math.max(maxActive, active);
      await Promise.resolve();
      order.push(k.playerId);
      active--;
    },
    { minGapMs: 2000, maxLength: 3, now: () => clock, sleep: async (ms) => { sleeps.push(ms); clock += ms; } },
  );
  const k = (playerId: number) => ({ playerId, name: "n", faction: null, ownServerId: null });
  assert.equal(q.enqueue(k(1)), true);
  assert.equal(q.enqueue(k(1)), false, "duplicate");
  assert.equal(q.enqueue(k(2)), true);
  assert.equal(q.enqueue(k(3)), true);
  assert.equal(q.enqueue(k(4)), false, "full");
  await new Promise((r) => setTimeout(r, 20));
  assert.deepEqual(order, [1, 2, 3]);
  assert.equal(maxActive, 1);
  assert.deepEqual(sleeps, [2000, 2000]);
});

test("a failing job does not stop the queue", async () => {
  const done: number[] = [];
  const q = new PortraitQueue(async (k) => { if (k.playerId === 1) throw new Error("x"); done.push(k.playerId); }, { minGapMs: 0, maxLength: 10, now: () => 0, sleep: async () => {} });
  q.enqueue({ playerId: 1, name: "a", faction: null, ownServerId: null });
  q.enqueue({ playerId: 2, name: "b", faction: null, ownServerId: null });
  await new Promise((r) => setTimeout(r, 20));
  assert.deepEqual(done, [2]);
});

test("portraitUrlFor: a URL only for status ok", () => {
  const server = db.insert(servers).values({ fingerprint: "aion2:europe-kaisinel", displayName: "Europe - Kaisinel" }).returning().get();
  const player = db.insert(players).values({ name: "Aahz", nameNormalized: "aahz", serverId: server.id }).returning().get();
  assert.equal(portraitUrlFor(player.id), null);
  db.insert(playerPortraits).values({ playerId: player.id, status: "none", fetchedAt: 1000, nextTryAt: 5000 }).run();
  assert.equal(portraitUrlFor(player.id), null);
  db.update(playerPortraits).set({ status: "ok", charKey: "1", ncServerId: 1304 }).where(eq(playerPortraits.playerId, player.id)).run();
  assert.equal(portraitUrlFor(player.id), `/api/players/${player.id}/portrait?v=1000`);
});

test("refreshViewed: a profile somebody looks at is fetched again unless the last look is younger than five minutes", () => {
  const MIN = 60_000;
  const server = db.insert(servers).values({ fingerprint: "aion2:europe-viewed", displayName: "Europe - Kaisinel" }).returning().get();
  const player = db.insert(players).values({ name: "Viewed", nameNormalized: "viewed", serverId: server.id }).returning().get();
  const queued: unknown[] = [];
  const fakeQueue = { enqueue: (k: { playerId: number }, how: unknown) => { queued.push([k.playerId, how]); return true; } } as unknown as InstanceType<typeof PortraitQueue>;
  const pk = { playerId: player.id, name: "Viewed", faction: "Elyos" as const, ownServerId: 1304 };
  const t0 = 1_000 * MIN;
  // nothing stored yet: fetched, and a reload right after does not ask again (the first look may still run or have failed)
  assert.equal(refreshViewed(pk, t0, fakeQueue), true);
  assert.deepEqual(queued, [[player.id, { priority: 2, force: true }]]);
  assert.equal(refreshViewed(pk, t0 + MIN, fakeQueue), false);
  // the data counts from its own last look (also one of the sweep), its "not before" time does not matter
  db.insert(playerNcCharacter).values({ playerId: player.id, status: "ok", fetchedAt: t0 + 10 * MIN, nextTryAt: 1e12 }).run();
  assert.equal(refreshViewed(pk, t0 + 14 * MIN, fakeQueue), false);
  assert.equal(refreshViewed(pk, t0 + 15 * MIN, fakeQueue), true);
  assert.equal(queued.length, 2);
});

test("dataVersion: another text after every finished look, also one that found nothing new", async () => {
  const server = db.insert(servers).values({ fingerprint: "aion2:europe-version", displayName: "Europe - Kaisinel" }).returning().get();
  const player = db.insert(players).values({ name: "Version", nameNormalized: "version", serverId: server.id }).returning().get();
  const empty = dataVersion(player.id);
  db.insert(playerNcCharacter).values({ playerId: player.id, status: "error", fetchedAt: 1000, nextTryAt: 2000 }).run();
  const failed = dataVersion(player.id);
  db.update(playerNcCharacter).set({ nextTryAt: 3000 }).where(eq(playerNcCharacter.playerId, player.id)).run();
  const again = dataVersion(player.id);
  assert.equal(new Set([empty, failed, again]).size, 3);
  assert.equal(dataVersion(player.id), again);
});

test("europeServerOf maps names to NC ids", () => {
  assert.deepEqual(europeServerOf("Europe - Kaisinel"), { id: 1304, faction: "Elyos" });
  assert.deepEqual(europeServerOf("Europe - Lumiel"), { id: 2304, faction: "Asmodian" });
  assert.equal(europeServerOf("Asia - Ariel"), null);
  assert.equal(europeServerOf(null), null);
});

// --- character data from the official character page ---

const ncInfo = { stat: { statList: [{ type: "STR", value: 10 }, { type: "Justice", value: 50 }, { type: "ItemLevel", value: 2146 }] } };
const ncEquipment = { petwing: { pet: { id: 1124, level: 3 }, wing: { id: 30500200 }, wingSkin: { id: 30400400 } } };
/** A fake NC: search hit, character pages, portrait image; records every request URL. */
function fakeNc(opts: { list?: unknown[]; failPage?: string; badInfo?: boolean; info?: object } = {}) {
  const urls: URL[] = [];
  const jpg = jpeg.encode({ width: 64, height: 64, data: Buffer.alloc(64 * 64 * 4, 255) }, 90).data;
  const fn = (async (url: URL) => {
    urls.push(url);
    if (url.hostname.startsWith("api-search")) {
      return new Response(JSON.stringify({ list: opts.list ?? [hit("Aahz", 1304, "42")] }), { status: 200 });
    }
    if (url.hostname === "aion2.plaync.com") {
      if (opts.failPage && url.pathname.endsWith(opts.failPage)) {
        return new Response("no", { status: 500 });
      }
      return new Response(JSON.stringify(url.pathname.endsWith("/info") ? (opts.badInfo ? {} : (opts.info ?? ncInfo)) : ncEquipment), { status: 200 });
    }
    return new Response(new Uint8Array(jpg), { status: 200, headers: { "content-type": "image/jpeg" } });
  }) as unknown as typeof fetch;
  return { fn, urls };
}

test("character id is decoded from the search hit and validated", () => {
  assert.equal(decodeCharacterId("AbCd1234%3D"), "AbCd1234=");
  assert.equal(decodeCharacterId("AbCd-_12"), "AbCd-_12");
  assert.equal(decodeCharacterId("a/b"), null);
  assert.equal(decodeCharacterId("%E0%A4%A"), null);
  assert.equal(decodeCharacterId(42), null);
  assert.equal(decodeCharacterId("x".repeat(400)), null);
});

test("fetchPlayer: search, image, info and equipment with the NC server id of the hit", async () => {
  const nc = fakeNc({ list: [hit("Aahz", 2304, "42", 1)] });
  const out = await fetchPlayer(nc.fn, { playerId: 1, name: "Aahz", faction: "Elyos", ownServerId: 1304 }, { portrait: true, character: true }, null);
  assert.equal(out.portrait?.status, "ok");
  assert.equal(out.character?.status, "ok");
  assert.equal(out.character?.data?.activePetLevel, 3);
  const info = nc.urls.find((u) => u.pathname === "/api/character/info")!;
  assert.equal(info.searchParams.get("characterId"), "AbCd1234=", "decoded once, encoded by the URL");
  assert.match(info.href, /characterId=AbCd1234%3D/);
  assert.equal(info.searchParams.get("serverId"), "2304", "NC's server of the hit, not the uploader's");
  assert.equal(info.searchParams.get("region"), "eu");
  assert.deepEqual(nc.urls.map((u) => u.hostname), ["api-search.plaync.com", "profileimg.plaync.com", "aion2.plaync.com", "aion2.plaync.com"]);
});

test("fetchPlayer: known character id means no search; nothing due means no request", async () => {
  const nc = fakeNc();
  const known = { characterId: "AbCd1234=", serverId: 1304 };
  const out = await fetchPlayer(nc.fn, { playerId: 1, name: "Aahz", faction: "Elyos", ownServerId: 1304 }, { portrait: false, character: true }, known);
  assert.equal(out.portrait, null);
  assert.equal(out.character?.status, "ok");
  assert.deepEqual(nc.urls.map((u) => u.pathname), ["/api/character/info", "/api/character/equipment"]);
});

test("fetchPlayer: no hit -> none; search or page failure -> error; unusable info -> error", async () => {
  const k = { playerId: 1, name: "Aahz", faction: "Elyos" as const, ownServerId: 1304 };
  const both = { portrait: true, character: true };
  const none = await fetchPlayer(fakeNc({ list: [] }).fn, k, both, null);
  assert.deepEqual([none.portrait?.status, none.character?.status], ["none", "none"]);
  const down = await fetchPlayer((async () => new Response("x", { status: 503 })) as unknown as typeof fetch, k, both, null);
  assert.deepEqual([down.portrait?.status, down.character?.status], ["error", "error"]);
  const page = await fetchPlayer(fakeNc({ failPage: "/equipment" }).fn, k, both, null);
  assert.deepEqual([page.portrait?.status, page.character?.status], ["ok", "error"], "the portrait is independent of the character pages");
  assert.equal((await fetchPlayer(fakeNc({ badInfo: true }).fn, k, both, null)).character?.status, "error");
});

test("pacedFetch keeps the pause between all requests", async () => {
  let clock = 1000;
  const sleeps: number[] = [];
  const starts: number[] = [];
  const f = pacedFetch((async () => { starts.push(clock); return new Response("{}"); }) as unknown as typeof fetch, 2000, () => clock, async (ms) => { sleeps.push(ms); clock += ms; });
  await f("https://aion2.plaync.com/a");
  await f("https://aion2.plaync.com/b");
  clock += 500;
  await f("https://aion2.plaync.com/c");
  clock += 5000;
  await f("https://aion2.plaync.com/d");
  assert.deepEqual(sleeps, [2000, 1500]);
  assert.deepEqual(starts, [1000, 3000, 5000, 10000]);
});

test("processPlayer: stores the data, looks cheaply at later visits, fetches fully on a change, keeps data on errors", async () => {
  const server = db.insert(servers).values({ fingerprint: "aion2:europe-kaisinel-nc", displayName: "Europe - Kaisinel" }).returning().get();
  const player = db.insert(players).values({ name: "Aahz", nameNormalized: "aahz-nc", serverId: server.id }).returning().get();
  const pk = { playerId: player.id, name: "Aahz", faction: "Elyos" as const, ownServerId: 1304 };
  const row = () => db.select().from(playerNcCharacter).where(eq(playerNcCharacter.playerId, player.id)).get()!;
  const t0 = Date.now();
  // seen a minute ago: an active player, looked at daily
  db.update(players).set({ lastSeenAt: new Date(t0 - 60_000).toISOString() }).where(eq(players.id, player.id)).run();

  const first = fakeNc();
  await processPlayer(pk, first.fn, t0);
  assert.equal(row().status, "ok");
  assert.deepEqual(JSON.parse(row().attributesJson), { 1: 10, 7: 50 });
  assert.deepEqual([row().wingId, row().wingSkinId, row().activePet, row().activePetLevel], [30500200, 30400400, 1124, 3]);
  assert.equal(row().characterId, "AbCd1234=");
  assert.equal(row().nextTryAt, t0 + DAY, "an active player is looked at again after a day");
  assert.ok(row().probeJson && row().fullAt === t0);
  assert.equal(CHARACTER_RETRY_AFTER.error, HOUR);

  const idle = fakeNc();
  await processPlayer(pk, idle.fn, t0 + 12 * HOUR);
  assert.equal(idle.urls.length, 0, "everything fresh: no request");

  // Due, and nothing changed: one request (the info page), the picture and the rest stay, the wait doubles.
  const look = fakeNc();
  await processPlayer(pk, look.fn, t0 + DAY + 1);
  assert.deepEqual(look.urls.map((u) => u.pathname), ["/api/character/info"]);
  assert.equal(row().unchangedCount, 1);
  // seen more than a day ago: the base is three days, doubled once
  assert.equal(row().nextTryAt, t0 + DAY + 1 + 6 * DAY);
  assert.equal(row().fullAt, t0, "the complete fetch is still the first one");

  // A forced job (an upload named the player) looks now, even though the data is fresh.
  const forced = fakeNc();
  await processPlayer(pk, forced.fn, t0 + DAY + 2, { force: true });
  assert.deepEqual(forced.urls.map((u) => u.pathname), ["/api/character/info"]);
  assert.equal(row().unchangedCount, 2);

  // Something changed (a higher item level): the look finds it and the complete fetch follows; the wait starts over.
  const changed = fakeNc({ info: { stat: { statList: [{ type: "STR", value: 10 }, { type: "Justice", value: 50 }, { type: "ItemLevel", value: 2200 }] } } });
  await processPlayer(pk, changed.fn, t0 + 4 * DAY, { force: true });
  assert.deepEqual(changed.urls.map((u) => u.pathname), ["/api/character/info", "/api/character/info", "/api/character/equipment"]);
  assert.equal(row().itemLevel, 2200);
  assert.equal(row().unchangedCount, 0);
  assert.equal(row().nextTryAt, t0 + 4 * DAY + 3 * DAY, "not seen for four days: three days");

  // A failure keeps the old data and waits an hour.
  const failing = fakeNc({ failPage: "/equipment", info: { stat: { statList: [{ type: "STR", value: 11 }] } } });
  await processPlayer(pk, failing.fn, t0 + 6 * DAY, { force: true });
  assert.equal(row().status, "error");
  assert.equal(row().itemLevel, 2200, "old data stays");
  assert.equal(row().fetchedAt, t0 + 4 * DAY, "time of the last good data");
  assert.equal(row().nextTryAt, t0 + 6 * DAY + HOUR);

  const stillWaiting = fakeNc();
  await processPlayer(pk, stillWaiting.fn, t0 + 6 * DAY + HOUR - 1);
  assert.equal(stillWaiting.urls.length, 0);
  await processPlayer(pk, fakeNc().fn, t0 + 6 * DAY + 2 + HOUR);
  assert.equal(row().status, "ok");
});

test("processPlayer: no hit stores 'none' with a 2 day wait and no data", async () => {
  const server = db.insert(servers).values({ fingerprint: "aion2:europe-kaisinel-none", displayName: "Europe - Kaisinel" }).returning().get();
  const player = db.insert(players).values({ name: "Ghost", nameNormalized: "ghost-nc", serverId: server.id }).returning().get();
  await processPlayer({ playerId: player.id, name: "Ghost", faction: "Elyos", ownServerId: 1304 }, fakeNc({ list: [] }).fn, 5000);
  const r = db.select().from(playerNcCharacter).where(eq(playerNcCharacter.playerId, player.id)).get()!;
  assert.deepEqual([r.status, r.attributesJson, r.nextTryAt], ["none", "{}", 5000 + 2 * DAY]);
});

test("queue: a profile somebody looks at goes first, then an upload's player, then the sweep; a waiting job only moves up", async () => {
  const order: number[] = [];
  const forced: boolean[] = [];
  const q = new PortraitQueue(async (k, job) => { order.push(k.playerId); forced.push(job.force); }, { minGapMs: 0, maxLength: 10, now: () => 0, sleep: async () => {} });
  const k = (playerId: number) => ({ playerId, name: "n", faction: null, ownServerId: null });
  q.enqueue(k(1)); // starts at once: the queue is idle
  q.enqueue(k(2), { priority: 0 });
  q.enqueue(k(3), { priority: 1 });
  q.enqueue(k(4), { priority: 2, force: true });
  assert.equal(q.enqueue(k(2), { priority: 2 }), false, "already waiting: it only moves up");
  await new Promise((r) => setTimeout(r, 20));
  assert.deepEqual(order, [1, 2, 4, 3], "2 moved up to the view priority, in order of arrival");
  assert.deepEqual(forced, [false, false, true, false]);
});

test("queue: a player filed from a search at NC (priority first) is taken before profiles somebody looks at", async () => {
  const order: number[] = [];
  const q = new PortraitQueue(async (k) => { order.push(k.playerId); }, { minGapMs: 0, maxLength: 10, now: () => 0, sleep: async () => {} });
  const k = (playerId: number) => ({ playerId, name: "n", faction: null, ownServerId: null });
  q.enqueue(k(1));
  q.enqueue(k(2), { priority: 2 });
  q.enqueue(k(3), { priority: 2 });
  q.enqueue(k(4), { priority: 3, force: true });
  await new Promise((r) => setTimeout(r, 20));
  assert.deepEqual(order, [1, 4, 2, 3]);
});

test("queue: two buckets - after every three normal jobs one background job is taken, so the sweep's backlog moves while traffic goes on", async () => {
  const order: number[] = [];
  const q = new PortraitQueue(async (k) => { order.push(k.playerId); }, { minGapMs: 0, maxLength: 20, now: () => 0, sleep: async () => {} });
  const k = (playerId: number) => ({ playerId, name: "n", faction: null, ownServerId: null });
  q.enqueue(k(100), { priority: 1 }); // starts at once
  for (const id of [1, 2, 3, 4, 5, 6, 7]) {
    q.enqueue(k(id), { priority: id % 2 === 0 ? 2 : 1 });
  }
  q.enqueue(k(201), { priority: 0 });
  q.enqueue(k(202), { priority: 0 });
  await new Promise((r) => setTimeout(r, 30));
  // three normal jobs (100, then the view ones 2 and 4), one background job, three normal (6, 1, 3), one background job, the rest
  assert.deepEqual(order, [100, 2, 4, 201, 6, 1, 3, 202, 5, 7]);
});

test("queue: when the budget blocks the chosen bucket, the other one is tried", async () => {
  const done: number[] = [];
  let open = false;
  const q = new PortraitQueue(async (k) => { done.push(k.playerId); }, {
    minGapMs: 0, maxLength: 10, now: () => 0, sleep: async (ms) => { if (ms === 60_000) open = true; },
    allow: (priority) => open || priority === 0, // only the background has budget left, until a minute has passed
  });
  const k = (playerId: number) => ({ playerId, name: "n", faction: null, ownServerId: null });
  q.enqueue(k(1), { priority: 0 });
  q.enqueue(k(2), { priority: 1 });
  q.enqueue(k(3), { priority: 0 });
  await new Promise((r) => setTimeout(r, 30));
  assert.deepEqual(done, [1, 3, 2], "the normal job waits, the background ones go on");
});

test("queue: with four workers four players are fetched at the same time, none twice, and every job runs", async () => {
  let active = 0;
  let maxActive = 0;
  const done: number[] = [];
  const q = new PortraitQueue(async (k) => {
    active++;
    maxActive = Math.max(maxActive, active);
    await new Promise((r) => setTimeout(r, 15));
    done.push(k.playerId);
    active--;
  }, { minGapMs: 0, maxLength: 50, now: () => 0, sleep: async () => {}, concurrency: 4 });
  const k = (playerId: number) => ({ playerId, name: "n", faction: null, ownServerId: null });
  for (let id = 1; id <= 12; id++) {
    q.enqueue(k(id), { priority: id % 3 === 0 ? 0 : 1 });
  }
  assert.equal(q.enqueue(k(1)), false, "a player that is waiting or running is not queued twice");
  await new Promise((r) => setTimeout(r, 200));
  assert.equal(maxActive, 4);
  assert.deepEqual([...done].sort((a, b) => a - b), [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
});

test("queue: while NC's pause after a 429 runs, no job starts; afterwards the work goes on", async () => {
  let clock = 0;
  const started: number[] = [];
  const q = new PortraitQueue(async (k) => { started.push(clock); void k; }, {
    minGapMs: 0, maxLength: 10, now: () => clock, sleep: async (ms) => { clock += ms; }, pausedUntil: () => 60_000,
  });
  const k = (playerId: number) => ({ playerId, name: "n", faction: null, ownServerId: null });
  q.enqueue(k(1), { priority: 1 });
  q.enqueue(k(2), { priority: 1 });
  await new Promise((r) => setTimeout(r, 30));
  assert.deepEqual(started, [60_000, 60_000], "both jobs started only after the pause");
});

test("queue: the hourly budget holds the sweep back and lets the profile somebody looks at through", async () => {
  const done: number[] = [];
  const sleeps: number[] = [];
  let open = false;
  const q = new PortraitQueue(async (k) => { done.push(k.playerId); }, {
    minGapMs: 0, maxLength: 10, now: () => 0,
    sleep: async (ms) => { sleeps.push(ms); if (ms === 60_000) open = true; },
    allow: (priority) => open || priority >= 2,
  });
  const k = (playerId: number) => ({ playerId, name: "n", faction: null, ownServerId: null });
  q.enqueue(k(1), { priority: 0 });
  q.enqueue(k(2), { priority: 2 });
  await new Promise((r) => setTimeout(r, 30));
  assert.deepEqual(done, [2, 1], "the viewed profile first, the sweep after the budget came back");
  assert.ok(sleeps.includes(60_000), "the queue waited a minute");
});

test("serverOfName maps every region's live servers to NC ids", async () => {
  const { serverOfName } = await import("./content/aion2Servers.js");
  assert.deepEqual(serverOfName("NA East - Nezekan"), { id: 1102, faction: "Elyos" });
  assert.deepEqual(serverOfName("NA West - Siel"), { id: 1201, faction: "Elyos" });
  assert.deepEqual(serverOfName("Europe - Lumiel"), { id: 2304, faction: "Asmodian" });
  assert.equal(serverOfName("Hithanya [1109]"), null);
});

test("the ninth NA East servers carry their region and old 'Name [id]' fingerprints are canonicalised", async () => {
  const { serverOfName, canonicalServer } = await import("./content/aion2Servers.js");
  assert.deepEqual(serverOfName("NA East - Hithanya"), { id: 1109, faction: "Elyos" });
  assert.deepEqual(serverOfName("NA East - Nemon"), { id: 2109, faction: "Asmodian" });
  assert.deepEqual(canonicalServer("aion2:hithanya-1109", "Hithanya [1109]"), { fingerprint: "aion2:na-east-hithanya", displayName: "NA East - Hithanya" });
  assert.deepEqual(canonicalServer("aion2:aion-2-server-9999", "x"), { fingerprint: "aion2:aion-2-server-9999", displayName: "x" });
});

test("NC's page of a player standing in the evened-out arena is recognised by its fixed combat power", () => {
  assert.equal(isArenaEqualized({ combatPower: 397228 }), true);
  assert.equal(isArenaEqualized({ combatPower: 138016 }), false);
  assert.equal(isArenaEqualized({ combatPower: null }), false);
  assert.equal(isArenaEqualized(null), false);
});

test("queue: the workers of the portrait queue also take the player matches, a profile somebody looks at before the bulk ones", async () => {
  const order: string[] = [];
  const q = new PortraitQueue(async (k) => { order.push(`p${k.playerId}`); }, { minGapMs: 0, maxLength: 20, now: () => 0, sleep: async () => {}, concurrency: 2 });
  const { MatchQueue } = await import("./ncMatch.js");
  const matches = new MatchQueue(async (id) => { order.push(`m${id}`); });
  q.attachMatches(matches);
  const k = (playerId: number) => ({ playerId, name: "n", faction: null, ownServerId: null });
  q.enqueue(k(1), { priority: 0 });
  q.enqueue(k(2), { priority: 2 });
  matches.enqueue([10, 11], "bulk");
  matches.enqueue([12]);
  await new Promise((r) => setTimeout(r, 30));
  assert.equal(order.length, 5);
  assert.ok(order.includes("m10") && order.includes("m11") && order.includes("m12") && order.includes("p1") && order.includes("p2"));
  assert.ok(order.indexOf("p2") < order.indexOf("m10"), "a viewed profile goes before a bulk match");
  assert.equal(matches.size, 0);
});

test("queue: the bulk matches and the background profiles take turns, so neither list keeps the other from ever being served", async () => {
  const order: string[] = [];
  const q = new PortraitQueue(async () => { order.push("p"); }, { minGapMs: 0, maxLength: 20, now: () => 0, sleep: async () => {}, concurrency: 1 });
  const { MatchQueue } = await import("./ncMatch.js");
  const matches = new MatchQueue(async () => { order.push("m"); });
  q.attachMatches(matches);
  for (let i = 1; i <= 3; i++) {
    q.enqueue({ playerId: i, name: "n", faction: null, ownServerId: null }, { priority: 0 });
  }
  matches.enqueue([20, 21, 22, 23, 24], "bulk");
  await new Promise((r) => setTimeout(r, 30));
  assert.equal(order.length, 8);
  assert.ok(!/ppp|mmm/.test(order.slice(0, 6).join("")), `turns: ${order.join("")}`);
  assert.equal(order.slice(0, 6).filter((o) => o === "p").length, 3, `turns: ${order.join("")}`);
});

test("queue: the workers also take the crowd lookups of a world boss upload (all of them in parallel), a viewed profile first", async () => {
  const order: string[] = [];
  const q = new PortraitQueue(async (k) => { order.push(`p${k.playerId}`); }, { minGapMs: 0, maxLength: 20, now: () => 0, sleep: async () => {}, concurrency: 3 });
  const left = [0, 1, 2, 3, 4, 5];
  let running = 0;
  let most = 0;
  const crowd = {
    host: null as { wake(): void } | null,
    get size() { return left.length; },
    next: () => (left.length > 0 ? { background: false } : null),
    take: () => left.shift(),
    run: async (i: number) => { order.push(`c${i}`); running++; most = Math.max(most, running); await new Promise((r) => setTimeout(r, 5)); running--; },
  };
  q.enqueue({ playerId: 1, name: "n", faction: null, ownServerId: null }, { priority: 2 });
  q.attachCrowd(crowd);
  await new Promise((r) => setTimeout(r, 60));
  assert.equal(order.filter((o) => o.startsWith("c")).length, 6, "every player of the crowd was looked up");
  assert.ok(most >= 2, `side by side (${most})`);
  assert.equal(order.indexOf("p1"), 0, "a viewed profile goes before the crowd");
});

test("queue: a crowd lookup is not held back by the jobs of uploads (they are always there), only by a viewed profile", async () => {
  const order: string[] = [];
  const q = new PortraitQueue(async (k) => { order.push(`p${k.playerId}`); }, { minGapMs: 0, maxLength: 20, now: () => 0, sleep: async () => {}, concurrency: 1 });
  const left = [0, 1, 2];
  const crowd = {
    host: null as { wake(): void } | null,
    get size() { return left.length; },
    next: () => (left.length > 0 ? { background: false } : null),
    take: () => left.shift(),
    run: async (i: number) => { order.push(`c${i}`); },
  };
  q.attachCrowd(crowd);
  for (const id of [1, 2, 3]) q.enqueue({ playerId: id, name: "n", faction: null, ownServerId: null }, { priority: 1 });
  await new Promise((r) => setTimeout(r, 40));
  assert.deepEqual(order.slice(0, 3), ["c0", "c1", "c2"], `the crowd goes before the upload jobs: ${order.join(" ")}`);
  assert.equal(order.length, 6);
});

test("Korea and Taiwan are searched at their own addresses with the parameters they understand", () => {
  assert.equal(searchUrlOf("tw", "Aahz", { race: 1, serverId: 1004 }, 2).href, "https://tw.ncsoft.com/aion2/api/search/character?keyword=Aahz&race=1&serverId=1004&page=2&size=40");
  assert.equal(searchUrlOf("kr", "가", {}, 1).href, "https://aion2.plaync.com/ko-kr/api/search/aion2/search/v2/character?keyword=%EA%B0%80&page=1&size=40");
  assert.equal(searchUrlOf("eu", "Aahz", { race: 2 }, 1).searchParams.get("region"), "eu", "the global search keeps its region key");
});

test("the character page of a Taiwan or Korea character is asked at that region's address, with the Taiwan headers on tw.ncsoft.com", async () => {
  const seen: { url: URL; origin: string }[] = [];
  const fetchFn = (async (input: unknown, init?: { headers?: Record<string, string> }) => {
    seen.push({ url: new URL(String(input)), origin: init?.headers?.Origin ?? "" });
    return new Response(JSON.stringify({ profile: { characterName: "Taibei", regionName: "", characterLevel: 45, pcId: 22 } }), { status: 200 });
  }) as unknown as typeof fetch;
  assert.equal((await fetchCharacterProfile(fetchFn, { characterId: "abc_DEF=", serverId: 2006 }, "tw"))?.name, "Taibei");
  await fetchCharacterProfile(fetchFn, { characterId: "abc_DEF=", serverId: 1008 }, "kr");
  assert.equal(seen[0].url.origin + seen[0].url.pathname, "https://tw.ncsoft.com/aion2/api/character/info");
  assert.equal(seen[0].url.searchParams.get("lang"), "zh-TW");
  assert.equal(seen[0].url.searchParams.has("region"), false);
  assert.equal(seen[0].origin, "https://tw.ncsoft.com");
  assert.equal(seen[1].url.origin + seen[1].url.pathname, "https://aion2.plaync.com/api/character/info");
  assert.equal(seen[1].url.searchParams.get("lang"), "ko-kr");
});

test("keepClientStats: a client's value stays while NC still shows what it showed before, NC's change wins", () => {
  const before = { combatPower: 163500, itemLevel: 2900, clientStatsAt: 1_000, probeJson: JSON.stringify([159770, 2877, 45]) };
  assert.deepEqual(keepClientStats(before, { combatPower: 159770, itemLevel: 2877 }, 2_000), { combatPower: 163500, itemLevel: 2900, clientStatsAt: 1_000 });
  assert.deepEqual(keepClientStats(before, { combatPower: 164000, itemLevel: 2877 }, 2_000), { combatPower: 164000, itemLevel: 2900, clientStatsAt: 1_000 });
  assert.deepEqual(keepClientStats(before, { combatPower: 164000, itemLevel: 2950 }, 2_000), { combatPower: 164000, itemLevel: 2950, clientStatsAt: null });
  assert.deepEqual(keepClientStats(before, { combatPower: 159770, itemLevel: 2877 }, 1_000 + 8 * 24 * 3600 * 1000), { combatPower: 159770, itemLevel: 2877, clientStatsAt: null });
  assert.deepEqual(keepClientStats(null, { combatPower: 1, itemLevel: 2 }, 5), { combatPower: 1, itemLevel: 2, clientStatsAt: null });
});

test("applyClientStats writes a client's combat power and item level into an existing NC row, never the arena value", async () => {
  const { applyClientStats } = await import("./profile.js");
  const server = db.insert(servers).values({ fingerprint: "aion2:stats-test", displayName: "Stats test" }).returning().get();
  const p = db.insert(players).values({ name: "Statty", nameNormalized: "statty", serverId: server.id }).returning().get();
  applyClientStats(p.id, 163500, 2900, 5000);
  assert.equal(db.select().from(playerNcCharacter).where(eq(playerNcCharacter.playerId, p.id)).get(), undefined, "no row, nothing made up");
  db.insert(playerNcCharacter).values({ playerId: p.id, status: "ok", fetchedAt: 1000, nextTryAt: 1e12, combatPower: 159770, itemLevel: 2877 }).run();
  applyClientStats(p.id, 397228, undefined, 5000);
  assert.equal(db.select().from(playerNcCharacter).where(eq(playerNcCharacter.playerId, p.id)).get()?.combatPower, 159770);
  applyClientStats(p.id, 163500, 2900, 5000);
  const row = db.select().from(playerNcCharacter).where(eq(playerNcCharacter.playerId, p.id)).get();
  assert.deepEqual([row?.combatPower, row?.itemLevel, row?.clientStatsAt], [163500, 2900, 5000]);
});

const lookups = (order: string[], name: string, count: number, background = false) => {
  const left = Array.from({ length: count }, (_, i) => i);
  return {
    host: null as { wake(): void } | null,
    get size() { return left.length; },
    next: () => (left.length > 0 ? { background } : null),
    take: () => left.shift(),
    run: async () => { order.push(name); },
  };
};

test("queue: while viewed profiles wait without end, crowd lookups, bulk matches and the sweep keep a fixed share", async () => {
  const order: string[] = [];
  let id = 1;
  const view = () => q.enqueue({ playerId: id++, name: "n", faction: null, ownServerId: null }, { priority: 2 });
  // every viewed profile that is done is followed by another one: the queue never runs out of them
  const q: InstanceType<typeof PortraitQueue> = new PortraitQueue(async (k) => {
    order.push(k.playerId >= 1000 ? "b" : "v");
    if (k.playerId < 1000 && id < 60) view();
  }, { minGapMs: 0, maxLength: 20, now: () => 0, sleep: async () => {}, concurrency: 1 });
  view();
  view();
  view();
  q.enqueue({ playerId: 1000, name: "n", faction: null, ownServerId: null }, { priority: 0 });
  q.enqueue({ playerId: 1001, name: "n", faction: null, ownServerId: null }, { priority: 0 });
  q.attachCrowd(lookups(order, "c", 4));
  q.attachMatches(lookups(order, "m", 4, true) as never);
  await new Promise((r) => setTimeout(r, 50));
  const text = order.join("");
  assert.equal(text[0], "v", "the viewed profile first");
  for (const [kind, n] of [["c", 4], ["m", 4], ["b", 2]] as const) {
    assert.equal(order.slice(0, 40).filter((o) => o === kind).length, n, `${kind} all had their turn: ${text}`);
  }
  assert.ok(!/[cmb]{3}/.test(text.slice(0, 30)), `a viewed profile never waits for more than two others: ${text}`);
});

test("queue: a viewed profile goes before the matches of uploads, one of them has its turn after three", async () => {
  const order: string[] = [];
  const q = new PortraitQueue(async () => { order.push("v"); }, { minGapMs: 0, maxLength: 20, now: () => 0, sleep: async () => {}, concurrency: 1 });
  for (let i = 1; i <= 7; i++) q.enqueue({ playerId: i, name: "n", faction: null, ownServerId: null }, { priority: 2 });
  q.attachMatches(lookups(order, "m", 3) as never);
  await new Promise((r) => setTimeout(r, 30));
  assert.equal(order.join(""), "vvvmvvvmvm");
});

test("queue: a viewed profile still finds a place when the sweep and the uploads have filled the queue", () => {
  const q = new PortraitQueue(async () => { await new Promise(() => {}); }, { minGapMs: 0, maxLength: 3, now: () => 0, sleep: async () => {} });
  const k = (playerId: number) => ({ playerId, name: "n", faction: null, ownServerId: null });
  for (const id of [1, 2, 3]) q.enqueue(k(id), { priority: 1 });
  assert.equal(q.enqueue(k(4), { priority: 1 }), false);
  assert.equal(q.enqueue(k(5), { priority: 2 }), true);
});

test("processPlayer: a profile somebody looks at is fetched completely, not only looked at", async () => {
  const server = db.insert(servers).values({ fingerprint: "aion2:europe-kaisinel-full", displayName: "Europe - Kaisinel" }).returning().get();
  const player = db.insert(players).values({ name: "Aahz", nameNormalized: "aahz-full", serverId: server.id }).returning().get();
  const pk = { playerId: player.id, name: "Aahz", faction: "Elyos" as const, ownServerId: 1304 };
  const t0 = Date.now();
  await processPlayer(pk, fakeNc().fn, t0);
  const viewed = fakeNc();
  await processPlayer(pk, viewed.fn, t0 + HOUR, { force: true, full: true });
  assert.ok(viewed.urls.length > 1, viewed.urls.map((u) => u.pathname).join(" "));
  assert.equal(db.select().from(playerNcCharacter).where(eq(playerNcCharacter.playerId, player.id)).get()?.fullAt, t0 + HOUR);
});

test("pacedFetch: an urgent request goes before those that wait, the pause between all of them stays", async () => {
  let clock = 0;
  let urgent = false;
  const starts: [string, number][] = [];
  const wake: (() => void)[] = [];
  const f = pacedFetch((async (u: unknown) => { starts.push([String(u), clock]); return new Response("{}"); }) as unknown as typeof fetch, 500, () => clock, (ms) => new Promise((r) => { wake.push(() => { clock += ms; r(); }); }), () => urgent);
  const all = [f("a"), f("b"), f("c")];
  await new Promise((r) => setTimeout(r, 1));
  urgent = true;
  all.push(f("view")); // comes while "b" already waits for its turn
  for (let i = 0; i < 10; i++) {
    wake.shift()?.();
    await new Promise((r) => setTimeout(r, 1));
  }
  await Promise.all(all);
  assert.deepEqual(starts, [["a", 0], ["view", 500], ["b", 1000], ["c", 1500]]);
});

test("queue: a viewed profile starts at once although every worker is busy, and its extra worker ends with it", async () => {
  const started: number[] = [];
  const end = new Map<number, () => void>();
  const q = new PortraitQueue((k) => { started.push(k.playerId); return new Promise<void>((r) => end.set(k.playerId, r)); }, { minGapMs: 0, maxLength: 20, now: () => 0, sleep: async () => {}, concurrency: 2, viewWorkers: 1 });
  const tick = () => new Promise((r) => setTimeout(r, 2));
  const add = (playerId: number, priority: 0 | 1 | 2) => q.enqueue({ playerId, name: "n", faction: null, ownServerId: null }, { priority });
  for (const id of [1, 2, 3, 4]) add(id, 1);
  await tick();
  assert.deepEqual(started, [1, 2]);
  add(9, 2);
  await tick();
  assert.deepEqual(started, [1, 2, 9]);
  end.get(9)?.();
  await tick();
  assert.deepEqual(started, [1, 2, 9], "the extra worker takes nothing else");
  assert.equal(q.state().workers, 2);
  end.get(1)?.();
  await tick();
  assert.deepEqual(started, [1, 2, 9, 3]);
  for (const id of [2, 3]) end.get(id)?.();
  await tick();
  assert.deepEqual(started, [1, 2, 9, 3, 4]);
  end.get(4)?.();
  await tick();
  assert.equal(q.state().workers, 0);
});
