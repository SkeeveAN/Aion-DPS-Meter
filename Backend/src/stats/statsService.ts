import { Worker } from "node:worker_threads";
import { lastReport } from "../ncReference.js";
import { requestsLastHour } from "../portraitService.js";
import { metricsTextFor, type PrivateStats } from "./collect.js";

/**
 * The operator numbers (private statistics page and the Prometheus scrape) are counted over the whole database. That runs in a worker thread (statsWorker.ts), never
 * in a request: a request gets the newest finished result at once. Before the first result exists (the first minute after a start) the scrape answers with
 * an empty body and the private page waits for the first result.
 */
const REFRESH_MS = 300_000;

let worker: Worker | undefined;
let busy = false;
let latest: { at: number; stats: PrivateStats } | undefined;
let waiting: ((stats: PrivateStats) => void)[] = [];
let timer: NodeJS.Timeout | undefined;

function ensureWorker(): Worker {
  if (worker) return worker;
  const w = new Worker(new URL("./statsWorker.ts", import.meta.url));
  w.on("message", (m: { ok: boolean; stats?: PrivateStats; error?: string }) => {
    busy = false;
    if (m.ok && m.stats) {
      latest = { at: Date.now(), stats: m.stats };
      const done = waiting;
      waiting = [];
      for (const resolve of done) resolve(m.stats);
    } else {
      console.error("statistics worker:", m.error);
    }
  });
  w.on("error", (error) => {
    console.error("statistics worker failed:", error);
    busy = false;
    worker = undefined;
  });
  w.on("exit", () => {
    busy = false;
    worker = undefined;
  });
  w.unref();
  worker = w;
  return w;
}

/** Asks for a new count unless one is running. */
export function refreshStats(): void {
  if (busy) return;
  busy = true;
  try {
    ensureWorker().postMessage("count");
  } catch (error) {
    busy = false;
    console.error("statistics worker not started:", error);
  }
}

/** Starts the first count and then one every five minutes. */
export function startStatsService(): void {
  refreshStats();
  timer = setInterval(refreshStats, REFRESH_MS);
  timer.unref();
}

/** The newest finished result; waits for the first one when there is none yet (at most 2 minutes, then the error is passed on). */
export function currentStats(): Promise<PrivateStats> {
  if (latest) return Promise.resolve(latest.stats);
  refreshStats();
  return new Promise((resolve, reject) => {
    const t = setTimeout(() => reject(new Error("statistics not ready")), 120_000);
    waiting.push((stats) => {
      clearTimeout(t);
      resolve(stats);
    });
  });
}

/** Prometheus text of the newest result; empty while there is none. */
export function currentMetricsText(): string {
  if (!latest) {
    refreshStats();
    return "";
  }
  return metricsTextFor(latest.stats, {
    serverProblems: lastReport ? lastReport.serverProblems.length : -1,
    classProblems: lastReport ? lastReport.classProblems.length : -1,
    ncRequestsLastHour: requestsLastHour(),
  });
}

/** For tests: ends the worker and the timer. */
export async function stopStatsService(): Promise<void> {
  if (timer) clearInterval(timer);
  timer = undefined;
  await worker?.terminate();
  worker = undefined;
}
