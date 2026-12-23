import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "./testDb.js";

const { db, sqlite } = await openTestDb();
after(() => sqlite.close());

const { bosses, encounterParticipants, encounters, instances, players, servers } = await import("./db/schema.js");
const { classMetaRoutes } = await import("./routes/classMeta.js");
const { default: Fastify } = await import("fastify");

const instance = db.insert(instances).values({ name: "Void", nameEn: "Void", game: "aion2", slug: "void", category: "worldboss" }).returning().get();
const boss = db.insert(bosses).values({ instanceId: instance.id, name: "Talisra", nameEn: "Talisra", slug: "talisra" }).returning().get();
const trash = db.insert(bosses).values({ instanceId: instance.id, name: "Mob", nameEn: "Mob", slug: "mob", isTrashMob: true }).returning().get();
const serverId = Number(db.insert(servers).values({ fingerprint: "aion2:x", displayName: "X" }).run().lastInsertRowid);
const playerId = Number(db.insert(players).values({ name: "P", nameNormalized: "p", serverId, slug: "p" }).run().lastInsertRowid);

let seq = 0;
function fight(bossId: number, startedAt: string, parts: { cls: string; idps: number; estimated?: boolean }[], opts: { partial?: boolean; mode?: string } = {}) {
  const e = db
    .insert(encounters)
    .values({ serverId, bossId, startedAt, endedAt: startedAt, durationSeconds: 60, groupIDps: 1, rosterFingerprint: `f${++seq}`, isPartial: opts.partial ?? false, mode: opts.mode ?? "" })
    .returning()
    .get();
  for (const p of parts) {
    db.insert(encounterParticipants).values({ encounterId: e.id, playerId, className: p.cls, totalDamage: 1, dps: 1, idps: p.idps, critRatePercent: 0, estimated: p.estimated ?? false }).run();
  }
}
const many = (cls: string, n: number, idps: number) => Array.from({ length: n }, () => ({ cls, idps }));

// Week 49 (30 Nov to 6 Dec): 12 Clerics at 2000, 4 Rangers; one fight on the last second of Sunday.
fight(boss.id, "2026-11-30T00:00:00.000Z", many("Cleric", 6, 2000));
fight(boss.id, "2026-12-06T23:59:59.999Z", [...many("Cleric", 6, 2000), ...many("Ranger", 4, 5000)]);
// Week 50 (7 to 13 Dec): the first second of Monday; 10 Clerics at 3000, 9 Rangers; a partial fight and estimated rows that must not count.
fight(boss.id, "2026-12-07T00:00:00.000Z", [...many("Cleric", 10, 3000), ...many("Ranger", 9, 4000)]);
fight(boss.id, "2026-12-08T12:00:00.000Z", many("Cleric", 20, 99999), { partial: true });
fight(boss.id, "2026-12-09T12:00:00.000Z", [{ cls: "Assassin", idps: 99999, estimated: true }, { cls: "Assassin", idps: 0 }]);
fight(trash.id, "2026-12-09T12:00:00.000Z", many("Cleric", 10, 1));
// A step of its own on week 50.
fight(boss.id, "2026-12-10T12:00:00.000Z", many("Cleric", 10, 1000), { mode: "2" });

const app = Fastify();
await app.register(classMetaRoutes);
after(() => app.close());

type Meta = { classes: { className: string; n: number; enough: boolean; median: number | null; top: number | null; change: number | null }[]; fights: number; week: { key: string; from: string; to: string } | null; modes: { mode: string; fights: number }[] };
const get = async (url: string) => app.inject({ url });

test("the week border is exact: Sunday 23:59:59 belongs to week 49, Monday 00:00:00 to week 50", async () => {
  const w49 = (await get("/api/class-meta/talisra?week=2026-W49")).json() as Meta;
  assert.equal(w49.fights, 2);
  assert.deepEqual(w49.classes.map((c) => [c.className, c.n, c.enough]), [["Cleric", 12, true], ["Ranger", 4, false]]);
  assert.equal(w49.classes[0]!.median, 2000);
  assert.equal(w49.classes[1]!.median, null, "no figure below ten rows");
  assert.equal(w49.classes[1]!.top, null);
  assert.deepEqual([w49.week!.from, w49.week!.to], ["2026-11-30", "2026-12-06"]);
});

test("partial fights, estimated rows, rows without damage and trash mobs do not count; the comparison needs both weeks", async () => {
  const w50 = (await get("/api/class-meta/talisra?week=2026-W50&mode=unknown")).json() as Meta;
  assert.equal(w50.classes.length, 2, "Assassin has no counted row");
  const cleric = w50.classes.find((c) => c.className === "Cleric")!;
  assert.deepEqual([cleric.n, cleric.median], [10, 3000]);
  assert.equal(cleric.change, 3000 / 2000 - 1);
  const ranger = w50.classes.find((c) => c.className === "Ranger")!;
  assert.deepEqual([ranger.n, ranger.enough, ranger.change], [9, false, null]);
});

test("steps: without ?mode all steps count, with it only that step; the answer lists the steps", async () => {
  const all = (await get("/api/class-meta/talisra?week=2026-W50")).json() as Meta;
  assert.equal(all.classes.find((c) => c.className === "Cleric")!.n, 20);
  const step = (await get("/api/class-meta/talisra?week=2026-W50&mode=2")).json() as Meta;
  assert.deepEqual(step.classes.map((c) => [c.className, c.n, c.median]), [["Cleric", 10, 1000]]);
  assert.deepEqual(all.modes.map((m) => m.mode), ["2", ""]);
});

test("the digest lists the bosses of a week with their rows and the classes that have figures; no trash mob", async () => {
  const d = (await get("/api/class-meta?week=2026-W50")).json() as { bosses: { slug: string; rows: number; classes: number; withFigures: number; fights: number }[]; nextWeek: unknown; previousWeek: { key: string } };
  assert.deepEqual(d.bosses.map((b) => b.slug), ["talisra"]);
  assert.deepEqual([d.bosses[0]!.rows, d.bosses[0]!.classes, d.bosses[0]!.withFigures, d.bosses[0]!.fights], [29, 2, 1, 2]);
  assert.equal(d.previousWeek.key, "2026-W49");
  assert.notEqual(d.nextWeek, null);
});

test("without ?week the newest finished week with fights is used; a bad week is a 400, an unknown boss a 404", async () => {
  const d = (await get("/api/class-meta")).json() as { week: { key: string }; weeks: { key: string }[] };
  assert.equal(d.week.key, "2026-W50");
  assert.deepEqual(d.weeks.map((w) => w.key), ["2026-W50", "2026-W49"]);
  assert.equal((await get("/api/class-meta?week=2026-W99")).statusCode, 400);
  assert.equal((await get("/api/class-meta/talisra?week=nope")).statusCode, 400);
  assert.equal((await get("/api/class-meta/nobody")).statusCode, 404);
  assert.equal((await get("/api/class-meta/mob")).statusCode, 404, "trash mob");
  const empty = (await get("/api/class-meta/talisra?week=2026-W20")).json() as Meta;
  assert.deepEqual(empty.classes, []);
});
