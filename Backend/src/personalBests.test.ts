import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "./testDb.js";

process.env.READ_THREADS = "0";
process.env.INGEST_THREAD = "0";
const { db, sqlite } = await openTestDb();
after(() => sqlite.close());

const { bosses, encounterParticipants, encounters, instances, players } = await import("./db/schema.js");
const { compareWithClass, MIN_CLASS_SAMPLES, personalBestsOf } = await import("./personalBests.js");
const { buildServer } = await import("./server.js");

const inst = db.insert(instances).values({ name: "Dungeon", nameEn: "Dungeon", game: "aion2", slug: "dungeon-pb", category: "nightmare" }).returning().get();
const boss = db.insert(bosses).values({ instanceId: inst.id, name: "Boss A", nameEn: "Boss A", slug: "boss-a" }).returning().get();
const boss2 = db.insert(bosses).values({ instanceId: inst.id, name: "Boss B", nameEn: "Boss B", slug: "boss-b" }).returning().get();

let clock = 0;
const fight = (bossId: number, mode: string, opts: { partial?: boolean; duration?: number } = {}) => {
  const startedAt = new Date(Date.UTC(2026, 11, 1, 12, clock++)).toISOString();
  return db
    .insert(encounters)
    .values({ bossId, mode, startedAt, endedAt: startedAt, durationSeconds: opts.duration ?? 100, groupIDps: 1, rosterFingerprint: "x", isPartial: opts.partial ?? false })
    .returning()
    .get().id;
};
const person = (name: string) => db.insert(players).values({ name, nameNormalized: name.toLowerCase() }).returning().get().id;
const join = (encounterId: number, playerId: number, idps: number, extra: { className?: string; estimated?: boolean; damage?: number } = {}) =>
  db
    .insert(encounterParticipants)
    .values({ encounterId, playerId, className: extra.className ?? "Ranger", totalDamage: extra.damage ?? Math.round(idps * 100), dps: idps, idps, critRatePercent: 0, estimated: extra.estimated ?? false })
    .run();

const hero = person("Hero");

test("pure comparison: below the threshold only the head count, above it median, top tenth and rank", () => {
  assert.deepEqual(compareWithClass("Ranger", [1, 2, 3], 3), { className: "Ranger", n: 3 });
  const nine = Array.from({ length: MIN_CLASS_SAMPLES - 1 }, (_, i) => (i + 1) * 100);
  assert.equal(compareWithClass("Ranger", nine, 900).median, undefined, "nine players are too few");
  const ten = Array.from({ length: 10 }, (_, i) => (i + 1) * 100);
  const stat = compareWithClass("Ranger", ten, 1000);
  assert.deepEqual(stat, { className: "Ranger", n: 10, median: 550, top10: 910, rank: 1 });
  assert.equal(compareWithClass("Ranger", ten, 100).rank, 10);
  // a tie with another player does not put the player behind him
  assert.equal(compareWithClass("Ranger", [...ten.slice(0, 9), 900], 900).rank, 1);
});

test("best run: highest iDPS, most damage as a second run, ties go to the most recent fight", () => {
  const a = fight(boss.id, "1", { duration: 50 });
  const b = fight(boss.id, "1", { duration: 300 });
  const c = fight(boss.id, "1");
  join(a, hero, 5000, { damage: 250_000 });
  join(b, hero, 3000, { damage: 900_000 });
  join(c, hero, 5000, { damage: 500_000 }); // same iDPS as a, later
  const result = personalBestsOf(hero);
  assert.equal(result.bosses.length, 1);
  const [one] = result.bosses;
  assert.equal(one!.runs, 3);
  assert.equal(one!.bestIdps.encounterId, c, "tie: the later fight");
  assert.equal(one!.bestDamage?.encounterId, b);
  assert.equal(one!.bestIdps.groupSize, 1);
  assert.deepEqual(one!.trace.map((t) => t[2]), [5000, 3000, 5000]);
  assert.equal(one!.classStat.n, 1);
  assert.equal(one!.classStat.median, undefined);
});

test("steps are separate, and partial fights, estimated rows, pets and empty rows never count", () => {
  join(fight(boss.id, "2"), hero, 100);
  join(fight(boss.id, "2", { partial: true }), hero, 999_999); // a partial fight
  join(fight(boss.id, "2"), hero, 888_888, { estimated: true });
  join(fight(boss.id, "2"), hero, 777_777, { className: "?" });
  join(fight(boss.id, "2"), hero, 0);
  const step2 = personalBestsOf(hero).bosses.find((b) => b.mode === "2")!;
  assert.equal(step2.bestIdps.idps, 100);
  assert.equal(step2.runs, 1);
  assert.equal(step2.bestDamage, null, "the one run is both bests");
  assert.equal(personalBestsOf(hero).bosses.filter((b) => b.bossId === boss.id).length, 2);
});

test("the class comparison counts every player once, with his best, within the class and step", async () => {
  for (let i = 0; i < 11; i++) {
    const other = person(`Other${i}`);
    join(fight(boss2.id, "", {}), other, 1000 + i * 100);
    join(fight(boss2.id, "", {}), other, 10); // a bad second fight does not make him a second sample
  }
  join(fight(boss2.id, "", {}), person("Healer"), 99_999, { className: "Cleric" }); // another class
  const me = fight(boss2.id, "", {});
  join(me, hero, 1450);
  const stat = personalBestsOf(hero).bosses.find((b) => b.bossId === boss2.id)!.classStat;
  assert.equal(stat.n, 12);
  assert.equal(stat.rank, 7, "six better players (1500 to 2000) in front");
  assert.ok(stat.median! > 1000 && stat.top10! > stat.median!);
});

test("route: 200 with the list, 404 for an unknown or deleted player, 400 for rubbish", async () => {
  const app = await buildServer("main");
  await app.ready();
  const ok = await app.inject(`/api/players/${hero}/personal-bests`);
  assert.equal(ok.statusCode, 200);
  assert.equal((ok.json() as { minSamples: number }).minSamples, MIN_CLASS_SAMPLES);
  assert.equal((await app.inject("/api/players/999999/personal-bests")).statusCode, 404);
  assert.equal((await app.inject("/api/players/!!!/personal-bests")).statusCode, 400);
  const gone = person("Gone");
  join(fight(boss.id, "1"), gone, 10);
  sqlite.prepare("update players set deleted_at = ? where id = ?").run(new Date().toISOString(), gone);
  assert.equal((await app.inject(`/api/players/${gone}/personal-bests`)).statusCode, 404);
  await app.close();
});
