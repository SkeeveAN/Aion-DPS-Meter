import { Worker } from "node:worker_threads";
import type { FastifyInstance } from "fastify";
import { onPageCacheClear } from "./seo/cache.js";

// The read threads (readWorker.ts). The database work behind a visit ran in the one thread that also takes every request and every upload, so one slow
// statement (0.3 to 1 s for the statistics) stopped the whole site. A GET of the pure read routes is handed to one of a few threads with their own
// read-only connection instead. The same address always goes to the same thread, so its caches (seo/cache.ts) keep their hits.
// Whatever cannot be handed over (no thread ready yet, one just died) runs in the main thread as before: the pool only ever makes things faster.
const FORWARDED = [
  /^\/api\/(guilds|bosses|encounters|participants|activity|compare|build-stats\/)/,
  /^\/api\/instances\/(top|[^/]+\/statistics)$/,
  /^\/api\/stats\/(summary|daily|overview)$/,
  // the pages of the site that are rendered from the database (the shells with a fixed text stay here), the sitemap and the preview pictures
  /^\/(aion2|instances|bosses|players|legions|guilds|compare|encounters|search)(\/|$)/,
  /^\/(sitemap\.xml|og\/.+)$/,
  /^\/api\/players\/(top|search|(?!nc-)[^/]+|[^/]+\/(bosses|build-compare))$/,
];
export const isForwarded = (url: string): boolean => {
  const path = url.split("?", 1)[0]!;
  return FORWARDED.some((re) => re.test(path));
};

const JOB_TIMEOUT_MS = 15_000;
const DROP_HEADERS = new Set(["transfer-encoding", "connection", "keep-alive", "content-length"]);

type Answer = { status: number; headers: Record<string, string | string[] | number | undefined>; body: Buffer };
type Slot = { worker: Worker | null; ready: boolean; deaths: number[]; pending: Map<number, { resolve: (a: Answer) => void; reject: (e: Error) => void; timer: NodeJS.Timeout }> };

export function startReadPool(app: FastifyInstance, size: number): { close: () => Promise<void> } {
  const slots: Slot[] = Array.from({ length: size }, () => ({ worker: null, ready: false, deaths: [], pending: new Map() }));
  let nextId = 1;
  let closing = false;

  const spawn = (slot: Slot): void => {
    const worker = new Worker(new URL("./readWorker.ts", import.meta.url), { env: { ...process.env, DPS_READER: "1" } });
    slot.worker = worker;
    worker.on("message", (msg: { ready?: boolean; id?: number; status?: number; headers?: Answer["headers"]; body?: Uint8Array; error?: string }) => {
      if (msg.ready) {
        slot.ready = true;
        return;
      }
      const job = slot.pending.get(msg.id!);
      if (!job) {
        return;
      }
      slot.pending.delete(msg.id!);
      clearTimeout(job.timer);
      if (msg.error) {
        job.reject(new Error(msg.error));
      } else {
        job.resolve({ status: msg.status!, headers: msg.headers!, body: Buffer.from(msg.body!) });
      }
    });
    worker.on("error", (err) => app.log.error({ err: String(err) }, "read thread failed"));
    worker.on("exit", () => {
      slot.ready = false;
      slot.worker = null;
      for (const job of slot.pending.values()) {
        clearTimeout(job.timer);
        job.reject(new Error("read thread ended"));
      }
      slot.pending.clear();
      if (closing) {
        return;
      }
      // A thread that keeps dying (5 times in a minute) rests five minutes instead of restarting in a loop.
      const now = Date.now();
      slot.deaths = [...slot.deaths.filter((t) => now - t < 60_000), now];
      setTimeout(() => spawn(slot), slot.deaths.length >= 5 ? 300_000 : 1000).unref();
    });
  };
  slots.forEach(spawn);

  onPageCacheClear(() => {
    for (const slot of slots) {
      slot.worker?.postMessage({ type: "clear" });
    }
  });

  const hash = (s: string): number => {
    let h = 2166136261;
    for (let i = 0; i < s.length; i++) {
      h = Math.imul(h ^ s.charCodeAt(i), 16777619);
    }
    return h >>> 0;
  };

  app.addHook("onRequest", async (request, reply) => {
    if (request.method !== "GET" || !isForwarded(request.url)) {
      return undefined;
    }
    const ready = slots.filter((s) => s.ready);
    if (ready.length === 0) {
      return undefined;
    }
    // The same address goes to the same thread (its caches stay useful), unless that one is busy and another is idle.
    let slot = ready[hash(request.url.split("?", 1)[0]!) % ready.length]!;
    if (slot.pending.size >= 2) {
      slot = ready.find((s) => s.pending.size === 0) ?? slot;
    }
    const id = nextId++;
    let answer: Answer;
    try {
      answer = await new Promise<Answer>((resolve, reject) => {
        const timer = setTimeout(() => {
          slot.pending.delete(id);
          reject(new Error("timeout"));
        }, JOB_TIMEOUT_MS);
        slot.pending.set(id, { resolve, reject, timer });
        const headers: Record<string, string> = {};
        for (const [k, v] of Object.entries(request.headers)) {
          if (typeof v === "string" && k !== "content-length") {
            headers[k] = v;
          }
        }
        slot.worker!.postMessage({ type: "get", id, url: request.url, headers, ip: request.ip });
      });
    } catch (err) {
      if (String(err).includes("timeout")) {
        return reply.status(503).send({ error: "busy" });
      }
      return undefined; // the thread ended under the request: the main thread answers it
    }
    if (answer.headers["x-read-fallback"]) {
      return undefined;
    }
    for (const [k, v] of Object.entries(answer.headers)) {
      if (v !== undefined && !DROP_HEADERS.has(k)) {
        reply.header(k, v);
      }
    }
    return reply.header("x-read-thread", "1").status(answer.status).send(answer.body);
  });

  return {
    close: async () => {
      closing = true;
      await Promise.all(slots.map((s) => s.worker?.terminate()));
    },
  };
}
