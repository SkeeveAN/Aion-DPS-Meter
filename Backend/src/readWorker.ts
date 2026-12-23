// A read thread: its own database connection (read-only, see db/client.ts) and the read routes of the site. The main thread sends it a GET (readPool.ts),
// the route runs here exactly as it would in the main thread, and the answer goes back. A slow query only holds this thread.
import { parentPort } from "node:worker_threads";
import Fastify from "fastify";
import { instanceRoutes } from "./routes/instances.js";
import { bossRoutes } from "./routes/bosses.js";
import { encounterRoutes } from "./routes/encounters.js";
import { playerRoutes } from "./routes/players.js";
import { compareRoutes } from "./routes/compare.js";
import { buildStatsRoutes } from "./routes/buildStats.js";
import { serverRoutes } from "./routes/servers.js";
import { serverCatalogRoutes } from "./routes/serverCatalog.js";
import { statsRoutes } from "./routes/stats.js";
import { siteStatsRoutes } from "./routes/siteStats.js";
import { guildRoutes, warmGuildList } from "./routes/guilds.js";
import { notFoundHandler, pageRoutes } from "./routes/pages.js";
import { seoRoutes } from "./routes/seo.js";
import { URL_LANGS } from "./seo/lang.js";
import { dropPageCache } from "./seo/cache.js";

const port = parentPort!;
const app = Fastify({ logger: false, trustProxy: true });
for (const routes of [instanceRoutes, bossRoutes, encounterRoutes, playerRoutes, compareRoutes, buildStatsRoutes, serverRoutes, serverCatalogRoutes, statsRoutes, siteStatsRoutes, guildRoutes, seoRoutes, pageRoutes]) {
  await app.register(routes);
}
// The pages again under every language address (/de/legions ...), as server.ts does for the main thread; readPool.ts hands those addresses over.
for (const lang of URL_LANGS) await app.register(pageRoutes, { prefix: `/${lang.url}` });
// Some read routes fill in a missing value the first time they are asked (a legion's link, a player's link, the chain counts of a fight): the write fails on this
// read-only connection. That answer is not given to the visitor; the main thread, which may write, runs the route instead (readPool.ts).
app.setNotFoundHandler(notFoundHandler);
app.setErrorHandler((err, _request, reply) => {
  if (/readonly database/i.test(String((err as Error).message))) {
    return reply.status(599).header("x-read-fallback", "1").send("");
  }
  return reply.send(err);
});
await app.ready();

port.on("message", async (msg: { type: "get"; id: number; url: string; headers: Record<string, string>; ip: string } | { type: "clear" }) => {
  if (msg.type === "clear") {
    // The main thread keeps the old answers and asks for new ones: here nothing old may be given (dropped, not just marked).
    dropPageCache();
    return;
  }
  try {
    const res = await app.inject({ method: "GET", url: msg.url, headers: msg.headers, remoteAddress: msg.ip });
    const body = new Uint8Array(res.rawPayload);
    port.postMessage({ id: msg.id, status: res.statusCode, headers: res.headers, body }, [body.buffer]);
  } catch (err) {
    port.postMessage({ id: msg.id, error: String(err) });
  }
});
warmGuildList();
port.postMessage({ ready: true });
