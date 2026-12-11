import { readFileSync, renameSync, writeFileSync } from "node:fs";

// The pace of all requests towards NC, learned while running: it starts slow, gets shorter in small steps while the answers are fine, and gets
// longer again when server errors (502 and the like) pile up or NC says "too many" (429/403). Measured 2026-10-25 from a home connection: 0.9 requests
// a second per worker and 1.8 in all without a 429/403; a single 502 now and then (0.4-1 %) is normal, a cluster of them is the sign to slow down.

export type PacingOptions = {
  startGapMs: number;
  floorGapMs: number;
  ceilingGapMs: number;
  /** Answers without trouble in a row before the gap is lowered one step. */
  okPerStep: number;
  /** The gap is multiplied by this per step down. */
  stepDown: number;
  /** Server errors within `clusterWindowMs` that count as a cluster, and the factor the gap is raised by then. */
  clusterCount: number;
  clusterWindowMs: number;
  raiseFactor: number;
  /** Pause of every request after a 429/403, and the factor the gap is raised by. */
  limitPauseMs: number;
  limitFactor: number;
};

export const DEFAULT_PACING: PacingOptions = {
  startGapMs: 2000,
  floorGapMs: 500,
  ceilingGapMs: 10_000,
  okPerStep: 100,
  stepDown: 0.9,
  clusterCount: 3,
  clusterWindowMs: 60_000,
  raiseFactor: 1.5,
  limitPauseMs: 60_000,
  limitFactor: 2,
};

export class NcPacing {
  private gap: number;
  private okRun = 0;
  private errorTimes: number[] = [];
  private lastRaise = -Infinity;
  private pausedUntilMs = 0;

  constructor(
    private readonly opts: PacingOptions = DEFAULT_PACING,
    private readonly log: (message: string) => void = (m) => console.log(`[nc-pacing] ${m}`),
    /** Where the learned gap is kept over a restart: `load` gives the gap saved earlier (or null), `save` is called with every new gap. */
    private readonly store: { load(): number | null; save(gap: number): void } | null = null,
  ) {
    const saved = store?.load() ?? null;
    this.gap = saved !== null && Number.isFinite(saved) ? Math.min(opts.ceilingGapMs, Math.max(opts.floorGapMs, Math.round(saved))) : opts.startGapMs;
    if (saved !== null) {
      this.log(`gap taken over from the last run: ${this.gap} ms`);
    }
  }

  private setGap(gap: number): void {
    this.gap = gap;
    try {
      this.store?.save(gap);
    } catch {
      // the pace is only a convenience; a full disk must not stop the requests
    }
  }

  /** The pause between two requests now. */
  gapMs(): number {
    return this.gap;
  }

  /** Until when nothing may be asked (after a 429/403); 0 when there is no pause. */
  pausedUntil(): number {
    return this.pausedUntilMs;
  }

  /** The answer of one request: its HTTP status, or "network" when there was none. */
  note(status: number | "network", now = Date.now()): void {
    if (status === 429 || status === 403) {
      this.okRun = 0;
      // Several requests were under way when the limit came and all get the same answer: they count as one, the gap is not doubled for each.
      if (now < this.pausedUntilMs) {
        return;
      }
      this.setGap(Math.min(this.opts.ceilingGapMs, Math.round(this.gap * this.opts.limitFactor)));
      this.pausedUntilMs = now + this.opts.limitPauseMs;
      this.log(`HTTP ${status}: pause ${this.opts.limitPauseMs / 1000} s, gap raised to ${this.gap} ms`);
      return;
    }
    if (status === "network" || status >= 500) {
      this.errorTimes.push(now);
      while (this.errorTimes.length > 0 && this.errorTimes[0] < now - this.opts.clusterWindowMs) {
        this.errorTimes.shift();
      }
      this.okRun = 0;
      // one raise per window: the errors of one cluster do not raise it again and again
      if (this.errorTimes.length >= this.opts.clusterCount && now - this.lastRaise >= this.opts.clusterWindowMs) {
        this.lastRaise = now;
        this.setGap(Math.min(this.opts.ceilingGapMs, Math.round(this.gap * this.opts.raiseFactor)));
        this.log(`${this.errorTimes.length} server errors in ${this.opts.clusterWindowMs / 1000} s (last ${status}): gap raised to ${this.gap} ms`);
      }
      return;
    }
    if (++this.okRun >= this.opts.okPerStep && this.gap > this.opts.floorGapMs) {
      this.okRun = 0;
      this.setGap(Math.max(this.opts.floorGapMs, Math.round(this.gap * this.opts.stepDown)));
      this.log(`gap lowered to ${this.gap} ms`);
    }
  }
}

/** The learned gap in a small file next to the database: it survives a restart (a deploy would otherwise start again at the slow 2 s and take half an hour to get back down). Older than a week it is not trusted. */
export function fileGapStore(path: string, maxAgeMs = 7 * 24 * 3600_000, now: () => number = Date.now): { load(): number | null; save(gap: number): void } {
  return {
    load() {
      try {
        const { gap, at } = JSON.parse(readFileSync(path, "utf8")) as { gap: number; at: number };
        return typeof gap === "number" && typeof at === "number" && now() - at <= maxAgeMs ? gap : null;
      } catch {
        return null;
      }
    },
    save(gap) {
      // Through a new file and a rename: the rename needs only the folder, so a file left behind by somebody else (owned by root, 30.11.2026) cannot stop the saving -
      // writing into it failed without a sound for eleven days and every restart began again at the slow 2 s.
      const tmp = `${path}.tmp`;
      writeFileSync(tmp, JSON.stringify({ gap, at: now() }));
      renameSync(tmp, path);
    },
  };
}
