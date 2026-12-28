import { Worker } from "node:worker_threads";
import { clearPageCache, onPageCacheClear } from "./seo/cache.js";
import { forwardViewsTo } from "./portraitService.js";

type Log = { info: (o: object, m: string) => void; warn: (o: object, m: string) => void; error: (o: object, m: string) => void };

let ncRequests = 0;
/** NC requests of the last hour, as the ingest thread last reported them (its counter is the real one while that thread runs). */
export const ncRequestsFromIngest = (): number => ncRequests;

/**
 * Starts the ingest thread (ingestWorker.ts) and keeps it running. nginx sends the uploads and the NC routes to its port and falls back to the main thread's
 * port while it is down, so a restart of the thread costs nothing but a short wait for the background runs.
 */
export function startIngestThread(log: Log): { close: () => Promise<void> } {
  let worker: Worker | null = null;
  let deaths: number[] = [];
  let ready = false;
  let closing = false;

  const spawn = (): void => {
    const w = new Worker(new URL("./ingestWorker.ts", import.meta.url));
    worker = w;
    w.on("message", (msg: { type: string; requestsLastHour?: number }) => {
      if (msg.type === "clear") {
        clearPageCache();
      } else if (msg.type === "nc") {
        ncRequests = msg.requestsLastHour ?? 0;
      } else if (msg.type === "ready") {
        ready = true;
        log.info({}, "ingest thread ready");
      }
    });
    w.on("error", (err) => log.error({ err: String(err) }, "ingest thread failed"));
    w.on("exit", () => {
      worker = null;
      ready = false;
      if (closing) {
        return;
      }
      const now = Date.now();
      deaths = [...deaths.filter((t) => now - t < 60_000), now];
      log.warn({ deaths: deaths.length }, "ingest thread ended, starting it again");
      setTimeout(spawn, deaths.length >= 5 ? 300_000 : 1000).unref();
    });
  };
  spawn();
  // Opened profiles are looked at by the ingest thread: the queue and the pace towards NC live there. While it is down the main thread does it.
  forwardViewsTo((key, how) => {
    if (!worker || !ready) {
      return false;
    }
    worker.postMessage({ type: "view", key, how });
    return true;
  });
  // A clear that starts here (the main thread answered an upload itself, or a read) is told to the ingest thread, which holds caches of its own.
  onPageCacheClear(() => worker?.postMessage({ type: "clear" }));

  return {
    close: async () => {
      closing = true;
      const w = worker;
      if (!w) {
        return;
      }
      // Asks the thread to finish (its server stops, its database handle closes); ends it by force after 10 s.
      const ended = new Promise<void>((resolve) => w.once("exit", () => resolve()));
      w.postMessage({ type: "shutdown" });
      const timer = setTimeout(() => void w.terminate(), 10_000);
      await ended;
      clearTimeout(timer);
    },
  };
}
