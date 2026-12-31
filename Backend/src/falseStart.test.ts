import assert from "node:assert/strict";
import { test } from "node:test";
import { findFalseStart, withoutFalseStart } from "./falseStart.js";
import type { ParticipantUpload, UploadPayload } from "./uploadSchema.js";

const HP = 1_000_000;

/** Two players; `one` and `two` are their damage per 5 seconds, `times` the uses of the first one's only skill in tenths of a second. */
function fight(one: number[], two: number[], times: number[] = []): UploadPayload {
  const seconds = Math.max(one.length, two.length) * 5;
  const player = (name: string, isSelf: boolean, damage: number[], uses: number[]): ParticipantUpload => {
    const total = damage.reduce((a, b) => a + b, 0);
    return {
      name, className: "Gladiator", faction: "Elyos", isSelf, totalDamage: total, dps: total / seconds, idps: total / seconds, estimated: false, totalHealing: 1000, hps: 1000 / seconds,
      damageTaken: 0, damageAbsorbed: 0, stagger: 0, shieldsGiven: [],
      skills: [{ skill: "Rending Blow", hits: 10, critHits: 1, total, min: 1, max: total }], healSkills: [],
      buffs: [{ skill: "Zeal", casts: 2, skillId: 1, uptimePermille: 500, givers: [], spans: [0, 100, 380, 500] }],
      timeline: { skills: [{ id: 1, name: "Rending Blow" }], times: uses, index: uses.map(() => 0), deaths: [90, 520], analysis: { damage, addDamage: 0, dead: [90, 200, 520, 600], taken: [] } },
    } as ParticipantUpload;
  };
  return {
    clientVersion: "2.14.0", game: "aion2", bossNpcName: "Vakron", mode: "", startedAt: "2026-12-01T20:00:00.000Z", endedAt: new Date(Date.parse("2026-12-01T20:00:00.000Z") + seconds * 1000).toISOString(),
    serverFingerprint: "aion2:test", participants: [player("Anna", true, one, times), player("Bob", false, two, [])], bossHp: [0, 1000, 80, 970, 372, 1000, 600, 0],
  } as UploadPayload;
}
const rest = [200_000, 100_000, 100_000, 50_000, 50_000];   // half the boss from each player, 25 seconds
const falseStart = () => fight([20_000, 0, 0, 0, 0, 0, 0, ...rest], [10_000, 0, 0, 0, 0, 0, 0, ...rest], [10, 372, 400, 590]);

test("damage of the boss's whole health after a long pause: the fight begins with the first blow after it", () => {
  const at = findFalseStart(falseStart(), HP);
  assert.deepEqual(at, { bucket: 7, cut: 372 });
  const out = withoutFalseStart(falseStart(), at!);
  assert.equal(out.startedAt, "2026-12-01T20:00:37.200Z");
  assert.equal(out.endedAt, falseStart().endedAt);
  const [anna, bob] = out.participants;
  assert.equal(anna!.totalDamage, 500_000);
  assert.equal(bob!.totalDamage, 500_000);
  assert.ok(Math.abs(anna!.idps - 500_000 / 22.8) < 0.01, "damage over the real length");
  assert.equal(anna!.skills[0]!.total, 500_000);
  assert.ok(Math.abs(anna!.hps - 1000 / 22.8) < 0.01);
  assert.deepEqual(anna!.timeline!.times, [0, 28, 218]);
  assert.deepEqual(anna!.timeline!.index, [0, 0, 0]);
  assert.deepEqual(anna!.timeline!.deaths, [148]);
  assert.deepEqual(anna!.timeline!.analysis!.dead, [148, 228]);
  assert.equal(anna!.timeline!.analysis!.damage.reduce((a, b) => a + b, 0), 500_000, "no damage is lost when the buckets move");
  assert.deepEqual(anna!.buffs[0]!.spans, [8, 128]);
  assert.equal(anna!.buffs[0]!.uptimePermille, Math.round(12_000 / 22.8));
  assert.deepEqual(out.bossHp, [0, 1000, 228, 0]);
  assert.equal(findFalseStart(out, HP), null, "a second time there is nothing to cut");
});

test("a real pause stays: both parts together are the boss's health", () => {
  assert.equal(findFalseStart(fight([20_000, 0, 0, 0, 0, 180_000, 300_000], [0, 0, 0, 0, 0, 200_000, 300_000]), HP), null);
});

test("nothing is cut where the damage cannot tell", () => {
  const small = fight([4_000, 0, 0, 0, 0, ...rest], [0, 0, 0, 0, 0, ...rest]);
  assert.equal(findFalseStart(small, HP), null, "0.4 % before the pause is as likely the damage beyond the health of an ordinary kill");
  const short = fight([20_000, 0, 0, ...rest], [0, 0, 0, ...rest]);
  assert.equal(findFalseStart(short, HP), null, "a pause of ten seconds");
  const f = falseStart();
  assert.equal(findFalseStart(f, null), null, "the boss's health is not known");
  assert.equal(findFalseStart({ ...f, participants: f.participants.map((p, i) => (i ? { ...p, estimated: true } : p)) }, HP), null, "estimated damage");
  assert.equal(findFalseStart({ ...f, participants: f.participants.map((p, i) => (i ? { ...p, timeline: undefined } : p)) }, HP), null, "a player without a damage course");
});
