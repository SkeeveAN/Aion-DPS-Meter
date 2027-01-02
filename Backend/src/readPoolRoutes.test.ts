import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "./testDb.js";

// FORWARDED in readPool.ts repeats the list of the routes by hand (a route missing from it ran in the main thread unnoticed twice on 23.12.2026; a route that the
// read thread does not have answers 404). This test lists every GET route the main thread registers and wants each one either handed over or named below as one
// that stays in the main thread on purpose: a new route fails here until someone has decided which.
process.env.READ_THREADS = "0";
process.env.INGEST_THREAD = "0";
const { sqlite } = await openTestDb();
after(() => sqlite.close());

const { buildServer } = await import("./server.js");
const { isForwarded } = await import("./readPool.js");
const { registerReadRoutes } = await import("./readRoutes.js");
const { default: Fastify } = await import("fastify");

const LANGS = "(de|fr|es|ru|zh|zh-tw|pt|ja|ko)";

// Routes that stay in the main thread on purpose. A pattern that matches no route is an error too (a removed route must leave this list).
const MAIN_THREAD: RegExp[] = [
  // the shells of the site with a fixed text, the files and the machine-readable bits: no database work behind them
  /^\/(\*|robots\.txt|opensearch\.xml|site\.webmanifest|\.well-known\/(abuse|security)\.txt)$/,
  new RegExp(`^(/${LANGS})?(/(about|aion-2-dps-meter|announcements|changelog|download|features|feedback|how-it-works|patchnotes|privacy|stats|status|terms|twitch-drops))?$`),
  /^\/$/,
  /^\/(download\/latest|metrics|p\/:secret)$/,
  // the feeds the main thread keeps in memory (the status probe, the announcements, the patch notes, the Twitch drops, the schedule) and the data pack
  /^\/api\/(announcements|announcements\/latest|patchnotes|twitch-drops|twitch-drops\/latest|schedule|server-status|server-status\/live|changelog|site-changelog|client-policy|data\/file|data\/manifest)$/,
  // the partner side and the admin side have their own checks and never ran in a thread
  /^\/api\/(partner\/v1.*|admin\/uploads\/(pending|rejected)|private-stats\/:secret)$/,
  // uploads and the NC side: they write, or they ask NC (the ingest thread answers them when it runs)
  /^\/api\/(uploads\/receipt\/:receipt|replay|setups\/:id|players\/(:id\/(items\/:slot|portrait|refresh|setups|arcana)|nc-portrait|nc-search))$/,
  // small database reads that have always been answered here; they may move into the read threads (add them to FORWARDED then)
  /^\/api\/(instances|instances\/:id\/(bosses|stats)|servers|server-catalog|build-stats)$/,
];

const sample = (url: string): string => url.replace(/:[A-Za-z]+/g, "1").replace(/\*/g, "x");

const mainRoutes = new Set<string>();
const app = await buildServer("main", (method, url) => {
  if (method === "GET") {
    mainRoutes.add(url);
  }
});
await app.ready();

const workerRoutes = new Set<string>();
const worker = Fastify();
worker.addHook("onRoute", (route) => {
  if ([route.method].flat().includes("GET")) {
    workerRoutes.add(route.url);
  }
});
await registerReadRoutes(worker);
await worker.ready();

test("every GET route is handed to the read threads or named as a main-thread route", () => {
  const forgotten = [...mainRoutes].filter((url) => !isForwarded(sample(url)) && !MAIN_THREAD.some((re) => re.test(url)));
  assert.deepEqual(
    forgotten,
    [],
    "these GET routes are neither in FORWARDED (readPool.ts) nor in MAIN_THREAD (this test): a route that reads the database belongs in FORWARDED, " + "one that must stay in the main thread belongs in MAIN_THREAD",
  );
});

test("a route that is handed over is not also listed as a main-thread route, and every listed pattern still matches a route", () => {
  const both = [...mainRoutes].filter((url) => isForwarded(sample(url)) && MAIN_THREAD.some((re) => re.test(url)));
  assert.deepEqual(both, [], "listed as main-thread but handed over by FORWARDED");
  const stale = MAIN_THREAD.filter((re) => ![...mainRoutes].some((url) => re.test(url)));
  assert.deepEqual(stale.map(String), []);
});

test("every route that is handed over exists in the read thread (else the visitor gets a 404)", () => {
  const missing = [...mainRoutes].filter((url) => isForwarded(sample(url)) && !workerRoutes.has(url));
  assert.deepEqual(missing, []);
});

test("the check does catch a route that is missing from FORWARDED", () => {
  assert.equal(isForwarded(sample("/api/guilds")), true);
  assert.equal(isForwarded(sample("/api/brand-new-db-route")), false);
  assert.equal(MAIN_THREAD.some((re) => re.test("/api/brand-new-db-route")), false);
});
