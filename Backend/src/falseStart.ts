import { BUCKET_SECONDS, rebinDamage } from "./encounterTimeline.js";
import type { ParticipantUpload, UploadPayload } from "./uploadSchema.js";

/**
 * A false start: the group hit the boss, he reset to full health, and the client went on counting, so the fight begins with the pull that was broken off and lasts too long
 * (clients before 2.15.4). The damage gives it away: after a long pause the group dealt the boss's whole health once more, so what came before the pause belongs to no kill.
 *
 * Measured on 38,000 uploads (31.12.2026): of the fights with such a pause and at least 0.75 % of the health dealt before it, the damage after the pause is either the full health
 * (0 to 0.5 % above it) or far off it, hardly anything lies in between. Below 0.75 % the damage beyond the boss's health of an ordinary kill looks the same: those are left alone.
 */
const MIN_PAUSE_BUCKETS = 3;
const MIN_SHARE_BEFORE = 0.0075;
const MAX_SHARE_BEFORE = 0.15;
/** The damage after the pause, measured against the boss's health. */
const FULL_HEALTH_FROM = 0.9995;
const FULL_HEALTH_TO = 1.0055;
/** The damage courses have to hold the damage of the whole group, or nothing can be said. */
const COURSE_TOLERANCE = 0.003;

/** Bosses that leave the fight for a while of their own accord (English name in the catalogue): a pause says nothing there. */
export const BOSSES_THAT_PAUSE: ReadonlySet<string> = new Set(["Silver Blade Rotan"]);

export interface FalseStart {
  /** Tenths of a second from the start of the upload to the first blow of the real fight. */
  cut: number;
  /** The first 5-second bucket that belongs to the real fight. */
  bucket: number;
}

const courseOf = (p: ParticipantUpload): number[] => p.timeline?.analysis?.damage ?? [];
const sum = (values: number[]): number => values.reduce((a, b) => a + b, 0);

export function findFalseStart(payload: UploadPayload, bossHp: number | null | undefined): FalseStart | null {
  if (!bossHp || payload.participants.some((p) => p.estimated)) {
    return null;
  }
  const group: number[] = [];
  for (const p of payload.participants) {
    courseOf(p).forEach((v, i) => {
      group[i] = (group[i] ?? 0) + v;
    });
  }
  const total = sum(group);
  if (total === 0 || Math.abs(total - sum(payload.participants.map((p) => p.totalDamage))) > bossHp * COURSE_TOLERANCE) {
    return null;
  }
  let before = 0;
  let empty = 0;
  for (let i = 0; i < group.length && before <= MAX_SHARE_BEFORE * bossHp; i++) {
    if (group[i] === 0) {
      empty++;
      continue;
    }
    const after = (total - before) / bossHp;
    if (empty >= MIN_PAUSE_BUCKETS && before >= MIN_SHARE_BEFORE * bossHp && after >= FULL_HEALTH_FROM && after <= FULL_HEALTH_TO) {
      return { bucket: i, cut: firstBlow(payload, i) };
    }
    before += group[i]!;
    empty = 0;
  }
  return null;
}

/** The first skill anybody used in the bucket the damage begins in; without one the bucket's start (rather a moment too early than too late). */
function firstBlow(payload: UploadPayload, bucket: number): number {
  const from = bucket * BUCKET_SECONDS * 10;
  const uses = payload.participants.flatMap((p) => p.timeline?.times ?? []).filter((t) => t >= from && t < from + BUCKET_SECONDS * 10);
  return uses.length > 0 ? uses.reduce((a, b) => Math.min(a, b)) : from;
}

/** The parts of the spans (start, end, start, end …) after the cut, on the new clock. */
function cutSpans(spans: number[], cut: number): number[] {
  const out: number[] = [];
  for (let i = 0; i + 1 < spans.length; i += 2) {
    if (spans[i + 1]! > cut) {
      out.push(Math.max(0, spans[i]! - cut), spans[i + 1]! - cut);
    }
  }
  return out;
}

const cutTimes = (times: number[], cut: number): number[] => times.filter((t) => t >= cut).map((t) => t - cut);

function cutDamage(damage: number[], { cut, bucket }: FalseStart, seconds: number): number[] {
  const kept = damage.map((v, i) => (i < bucket ? 0 : v));
  const out = rebinDamage(kept, -cut / 10, seconds);
  // the first bucket began before the first blow: what was spread over that moment belongs to the start of the fight
  out[0] = Math.max(0, (out[0] ?? 0) + sum(kept) - sum(out));
  return out;
}

/**
 * The upload without its false start: the fight begins with the first blow after the pause, the course of every player moves with it, the damage dealt before is taken off, and the
 * figures per second are those of the real length. Which skill dealt the damage before the pause is not known per hit: it is taken off all skills of the player alike.
 */
export function withoutFalseStart(payload: UploadPayload, at: FalseStart): UploadPayload {
  const oldSeconds = (Date.parse(payload.endedAt) - Date.parse(payload.startedAt)) / 1000;
  const seconds = oldSeconds - at.cut / 10;
  const longer = oldSeconds / seconds;
  const buffsOf = <T extends { uptimePermille: number; spans?: number[] | undefined }>(buffs: T[]): T[] =>
    buffs.map((b) => {
      if (!b.spans || b.spans.length === 0) {
        return b;
      }
      const spans = cutSpans(b.spans, at.cut);
      const on = spans.reduce((s, v, i) => s + (i % 2 ? v : -v), 0);
      return { ...b, spans, uptimePermille: Math.min(1000, Math.round((100 * on) / seconds)) };
    });
  const participants = payload.participants.map((p): ParticipantUpload => {
    const before = Math.min(p.totalDamage, sum(courseOf(p).slice(0, at.bucket)));
    const left = p.totalDamage > 0 ? (p.totalDamage - before) / p.totalDamage : 1;
    const t = p.timeline;
    return {
      ...p,
      totalDamage: p.totalDamage - before,
      dps: p.dps * left * longer,
      idps: p.idps * left * longer,
      hps: p.hps * longer,
      skills: before === 0 ? p.skills : p.skills.map((s) => ({ ...s, total: Math.round(s.total * left) })),
      buffs: buffsOf(p.buffs),
      ...(t && {
        timeline: {
          ...t,
          times: cutTimes(t.times, at.cut),
          index: t.index.filter((_, i) => t.times[i]! >= at.cut),
          deaths: cutTimes(t.deaths, at.cut),
          ...(t.analysis && { analysis: { ...t.analysis, damage: cutDamage(t.analysis.damage, at, seconds), dead: cutSpans(t.analysis.dead, at.cut) } }),
        },
      }),
    };
  });
  const bossHp = payload.bossHp?.flatMap((v, i, all) => (i % 2 === 0 && v >= at.cut && i + 1 < all.length ? [v - at.cut, all[i + 1]!] : []));
  return {
    ...payload,
    startedAt: new Date(Date.parse(payload.startedAt) + at.cut * 100).toISOString(),
    participants,
    ...(bossHp && { bossHp }),
    ...(payload.bossDebuffs && { bossDebuffs: buffsOf(payload.bossDebuffs) }),
  };
}
