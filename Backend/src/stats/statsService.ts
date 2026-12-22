import { spawn, type ChildProcess } from "node:child_process";
import { fileURLToPath } from "node:url";
import { lastReport } from "../ncReference.js";
import { requestsLastHour } from "../portraitService.js";
import { ncRequestsFromIngest } from "../ingestThread.js";
import { env } from "../env.js";
import { metricsTextFor, type PrivateStats } from "./collect.js";

/**
 * The operator numbers (private statistics page and the Prometheus scrape) are counted over the whole database. That runs in a child process (statsChild.ts), never
 * in a request and not in a thread of this process (a worker thread under tsx held the whole backend for a minute after the start on 2026-12-09): a request gets the
 * newest finished result at once. Before the first result exists (the first minute after a start) the scrape answers with an empty body and the private page waits
 * for the first result.
 */
const REFRESH_MS = 300_000;
const FIRST_COUNT_DELAY_MS = 20_000;
const COUNT_TIMEOUT_MS = 300_000;

let child: ChildProcess | undefined;
let latest: { at: number; stats: PrivateStats } | undefined;
let waiting: ((stats: PrivateStats) => void)[] = [];
let timer: NodeJS.Timeout | undefined;
let first: NodeJS.Timeout | undefined;

/** The loader flags of this process (tsx), so that the child can read the TypeScript files too; test and other flags stay behind. */
function loaderArgs(): string[] {
  const out: string[] = [];
  const flags = new Set(["--import", "--require", "--loader", "--experimental-loader"]);
  const argv = process.execArgv;
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (flags.has(a) && i + 1 < argv.length) out.push(a, argv[++i]);
    else if (/^--(import|require|loader|experimental-loader)=/.test(a)) out.push(a);
  }
  return out;
}

/** Asks for a new count unless one is running. */
export function refreshStats(): void {
  if (child) return;
  let text = "";
  const c = spawn(process.execPath, [...loaderArgs(), fileURLToPath(new URL("./statsChild.ts", import.meta.url))], { stdio: ["ignore", "pipe", "inherit"] });
  child = c;
  const kill = setTimeout(() => c.kill("SIGKILL"), COUNT_TIMEOUT_MS);
  kill.unref();
  c.stdout?.setEncoding("utf8");
  c.stdout?.on("data", (chunk: string) => {
    text += chunk;
  });
  c.on("error", (error) => console.error("statistics count not started:", error));
  c.on("close", (code) => {
    clearTimeout(kill);
    child = undefined;
    if (code !== 0) {
      console.error("statistics count ended with code", code);
      return;
    }
    try {
      const stats = JSON.parse(text) as PrivateStats;
      latest = { at: Date.now(), stats };
      const done = waiting;
      waiting = [];
      for (const resolve of done) resolve(stats);
    } catch (error) {
      console.error("statistics count unreadable:", error);
    }
  });
  c.unref();
}

/** Starts the first count 20 seconds after the start and then one every five minutes. */
export function startStatsService(): void {
  first = setTimeout(refreshStats, FIRST_COUNT_DELAY_MS);
  first.unref();
  timer = setInterval(refreshStats, REFRESH_MS);
  timer.unref();
}

/** The newest finished result; waits for the first one when there is none yet (at most 2 minutes, then the error is passed on). */
export function currentStats(): Promise<PrivateStats> {
  if (latest) return Promise.resolve(latest.stats);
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
  if (!latest) return "";
  return metricsTextFor(latest.stats, {
    serverProblems: lastReport ? lastReport.serverProblems.length : -1,
    classProblems: lastReport ? lastReport.classProblems.length : -1,
    ncRequestsLastHour: env.INGEST_THREAD ? ncRequestsFromIngest() : requestsLastHour(),
  });
}

/** For tests: ends the child process and the timers. */
export async function stopStatsService(): Promise<void> {
  if (timer) clearInterval(timer);
  if (first) clearTimeout(first);
  timer = undefined;
  first = undefined;
  child?.kill("SIGKILL");
  child = undefined;
}
