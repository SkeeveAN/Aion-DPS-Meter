import { eq, inArray, sql } from "drizzle-orm";
import { db } from "../db/client.js";
import { encounterBuffUsage, encounterChainUsage, encounterParticipants, encounterSkillUsage, encounterTimelines, encounters, players } from "../db/schema.js";
import { normalizeName } from "./roster.js";

/** Group figures and roster fingerprint of a fight, from the rows it holds. */
export function recomputeEncounterTotals(encounterId: number, startedAtIso: string, endedAtIso: string): void {
  const durationSeconds = Math.max(0.001, (Date.parse(endedAtIso) - Date.parse(startedAtIso)) / 1000);
  const rows = db
    .select({ name: players.name, totalDamage: encounterParticipants.totalDamage })
    .from(encounterParticipants)
    .innerJoin(players, eq(encounterParticipants.playerId, players.id))
    .where(eq(encounterParticipants.encounterId, encounterId))
    .all();
  db.update(encounters)
    .set({
      startedAt: startedAtIso,
      endedAt: endedAtIso,
      durationSeconds,
      groupIDps: rows.reduce((sum, p) => sum + p.totalDamage, 0) / durationSeconds,
      rosterFingerprint: rows.map((r) => normalizeName(r.name)).sort().join(","),
    })
    .where(eq(encounters.id, encounterId))
    .run();
}

/**
 * A fight holds one row per player. Where it holds more (two player rows that turned out to be one character, see ncMatch.mergePlayerRows; uploads until 28.12.2026), one stays: what his
 * own client reported, else real numbers before an estimate, else the report that saw more of him, else the newer one. The others go with everything that hangs on them and the group's
 * figures are computed again. Returns how many rows went.
 */
export function dropDoubledRows(encounterId: number): number {
  const rows = db.select().from(encounterParticipants).where(eq(encounterParticipants.encounterId, encounterId)).all();
  const byPlayer = new Map<number, typeof rows>();
  for (const row of rows) {
    byPlayer.set(row.playerId, [...(byPlayer.get(row.playerId) ?? []), row]);
  }
  let dropped = 0;
  for (const same of byPlayer.values()) {
    if (same.length < 2) {
      continue;
    }
    const [kept, ...rest] = [...same].sort(
      (a, b) => Number(b.isCritRateAuthoritative) - Number(a.isCritRateAuthoritative) || Number(a.estimated) - Number(b.estimated) || b.totalDamage - a.totalDamage || b.id - a.id,
    );
    // Both read the same stagger bar and the same combat power: what only a dropped row knew is kept.
    db.update(encounterParticipants)
      .set({ stagger: Math.max(...same.map((r) => r.stagger)), combatPower: kept.combatPower ?? rest.find((r) => r.combatPower !== null)?.combatPower ?? null })
      .where(eq(encounterParticipants.id, kept.id))
      .run();
    const ids = rest.map((r) => r.id);
    for (const table of [encounterSkillUsage, encounterBuffUsage, encounterTimelines, encounterChainUsage]) {
      db.delete(table).where(inArray(table.participantId, ids)).run();
    }
    db.delete(encounterParticipants).where(inArray(encounterParticipants.id, ids)).run();
    dropped += ids.length;
  }
  const fight = db.select({ startedAt: encounters.startedAt, endedAt: encounters.endedAt }).from(encounters).where(eq(encounters.id, encounterId)).get();
  if (dropped > 0 && fight) {
    recomputeEncounterTotals(encounterId, fight.startedAt, fight.endedAt);
  }
  return dropped;
}

/** The fights that hold rows of both players. */
export function fightsWithBoth(a: number, b: number): number[] {
  return db
    .select({ id: encounterParticipants.encounterId })
    .from(encounterParticipants)
    .where(inArray(encounterParticipants.playerId, [a, b]))
    .groupBy(encounterParticipants.encounterId)
    .having(sql`count(distinct ${encounterParticipants.playerId}) = 2`)
    .all()
    .map((r) => r.id);
}
