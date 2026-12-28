import { Worker } from "node:worker_threads";
import type { FastifyInstance, FastifyReply } from "fastify";
import { onPageCacheClear, pageCacheVersion } from "./seo/cache.js";
import { enqueueView } from "./portraitService.js";

// The read threads (readWorker.ts). The database work behind a visit ran in the one thread that also takes every request and every upload, so one slow
// statement (0.3 to 1 s for the statistics) stopped the whole site. A GET of the pure read routes is handed to one of a few threads with their own
// read-only connection instead. The same address always goes to the same thread, so its caches (seo/cache.ts) keep their hits.
// Whatever cannot be handed over (no thread ready yet, one just died) runs in the main thread as before: the pool only ever makes things faster.
const FORWARDED = [
  /^\/api\/(guilds|bosses|encounters|participants|activity|compare|build-stats\/)/,
  /^\/api\/instances\/(top|[^/]+\/statistics)$/,
  /^\/api\/stats\/(summary|daily|overview)$/,
  // the pages of the site that are rendered from the database (the shells with a fixed text stay here), the sitemap and the preview pictures
  /^(\/(de|fr|es|ru|zh|zh-tw|pt|ja|ko))?\/(aion2|instances|worldbosses|bosses|players|legions|guilds|compare|encounters|participants|search)(\/|$)/,
  /^\/(sitemap\.xml|og\/.+)$/,
  /^\/api\/players\/(top|search|(?!nc-)[^/]+|[^/]+\/(bosses|build-compare))$/,
];
export const isForwarded = (url: string): boolean => {
  const path = url.split("?", 1)[0]!;
  return FORWARDED.some((re) => re.test(path));
};

// The statistics of a dungeon or world boss read every fight (seconds).
const HEAVY = /\/statistics$/;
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
    worker.on("message", (msg: { ready?: boolean; view?: { key: Parameters<typeof enqueueView>[0]; how: Parameters<typeof enqueueView>[1] }; id?: number; status?: number; headers?: Answer["headers"]; body?: Uint8Array; error?: string }) => {
      if (msg.ready) {
        slot.ready = true;
        return;
      }
      if (msg.view) {
        enqueueView(msg.view.key, msg.view.how);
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

  // The last answers, kept here in the main thread: a visitor gets the answer of a page at once even while a thread is busy for seconds with another one (the
  // statistics of a world boss take 5 to 7 s). After an upload (pageCacheVersion) or after a minute an answer is old: it is still given, and one thread is asked
  // for a new one in the background; an answer older than ten minutes is not given, its visitor waits for the thread.
  type Kept = { answer: Answer; at: number; version: number; refreshing: boolean };
  const kept = new Map<string, Kept>();
  let keptBytes = 0;
  const KEEP_FRESH_MS = 60_000;
  const KEEP_STALE_MS = 600_000;
  const KEEP_MAX_BYTES = 96 * 1024 * 1024;
  const KEEP_MAX_BODY = 4 * 1024 * 1024;

  const keep = (key: string, answer: Answer): void => {
    const old = kept.get(key);
    if (old) {
      keptBytes -= old.answer.body.length;
      kept.delete(key);
    }
    if (answer.status !== 200 || answer.body.length > KEEP_MAX_BODY) {
      return;
    }
    kept.set(key, { answer, at: Date.now(), version: pageCacheVersion(), refreshing: false });
    keptBytes += answer.body.length;
    for (const [k, v] of kept) {
      if (keptBytes <= KEEP_MAX_BYTES && kept.size <= 3000) {
        break;
      }
      keptBytes -= v.answer.body.length;
      kept.delete(k);
    }
  };

  // The same address goes to the same thread (its caches stay useful). The statistics pages are the slow ones (seconds): they have a thread for themselves
  // (the last), so the quick pages never wait behind them.
  const pick = (url: string): Slot | null => {
    const ready = slots.filter((s) => s.ready);
    if (ready.length === 0) {
      return null;
    }
    const heavy = HEAVY.test(url.split("?", 1)[0]!);
    const lane = ready.length > 1 ? (heavy ? [ready[ready.length - 1]!] : ready.slice(0, -1)) : ready;
    let slot = lane[hash(url.split("?", 1)[0]!) % lane.length]!;
    if (slot.pending.size >= 2) {
      slot = lane.find((s) => s.pending.size === 0) ?? slot;
    }
    return slot;
  };

  const ask = (slot: Slot, url: string, headers: Record<string, string>, ip: string): Promise<Answer> =>
    new Promise<Answer>((resolve, reject) => {
      const id = nextId++;
      const timer = setTimeout(() => {
        slot.pending.delete(id);
        reject(new Error("timeout"));
      }, JOB_TIMEOUT_MS);
      slot.pending.set(id, { resolve, reject, timer });
      slot.worker!.postMessage({ type: "get", id, url, headers, ip });
    });

  app.addHook("onRequest", async (request, reply) => {
    if (request.method !== "GET" || !isForwarded(request.url)) {
      return undefined;
    }
    const headers: Record<string, string> = {};
    for (const [k, v] of Object.entries(request.headers)) {
      if (typeof v === "string" && k !== "content-length") {
        headers[k] = v;
      }
    }
    const send = (answer: Answer, how: string): FastifyReply => {
      for (const [k, v] of Object.entries(answer.headers)) {
        if (v !== undefined && !DROP_HEADERS.has(k)) {
          reply.header(k, v);
        }
      }
      if (answer.status === 200 && request.headers["if-none-match"] && request.headers["if-none-match"] === answer.headers.etag) {
        return reply.header("x-read-thread", how).status(304).send();
      }
      return reply.header("x-read-thread", how).status(answer.status).send(answer.body);
    };

    // What an answer depends on besides the address: the host (the preview addresses of a page carry it) and the compression the browser takes.
    const key = `${headers.host ?? ""}|${headers["accept-encoding"] ?? ""}|${request.url}`;
    const hit = kept.get(key);
    const now = Date.now();
    if (hit && now - hit.at < KEEP_STALE_MS) {
      const old = hit.version !== pageCacheVersion() || now - hit.at >= KEEP_FRESH_MS;
      if (old && !hit.refreshing) {
        const slot = pick(request.url);
        if (slot) {
          hit.refreshing = true;
          ask(slot, request.url, headers, request.ip).then(
            (fresh) => (fresh.headers["x-read-fallback"] ? void (hit.refreshing = false) : keep(key, fresh)),
            () => void (hit.refreshing = false),
          );
        }
      }
      return send(hit.answer, "kept");
    }

    const slot = pick(request.url);
    if (!slot) {
      return undefined;
    }
    let answer: Answer;
    try {
      answer = await ask(slot, request.url, headers, request.ip);
    } catch (err) {
      if (String(err).includes("timeout")) {
        return reply.status(503).send({ error: "busy" });
      }
      return undefined; // the thread ended under the request: the main thread answers it
    }
    if (answer.headers["x-read-fallback"]) {
      return undefined;
    }
    keep(key, answer);
    return send(answer, "1");
  });

  return {
    close: async () => {
      closing = true;
      await Promise.all(slots.map((s) => s.worker?.terminate()));
    },
  };
}
