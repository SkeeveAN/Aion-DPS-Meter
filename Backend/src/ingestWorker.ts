// The ingest thread (started by ingestThread.ts): a second server on its own port for the uploads, the NC side and the routes that write, plus the background
// runs that go with them. Its database work no longer stops the pages the main thread serves, and the other way round.
import { parentPort } from "node:worker_threads";
import { buildServer } from "./server.js";
import { env } from "./env.js";
import { startIngestServices } from "./ingestServices.js";
import { clearPageCache, onPageCacheClear } from "./seo/cache.js";
import { requestsLastHour } from "./portraitService.js";

const port = parentPort!;
const app = await buildServer("ingest");
// An accepted upload clears the caches: the main thread (and through it the read threads) must hear of it.
onPageCacheClear(() => port.postMessage({ type: "clear" }));
port.on("message", (msg: { type: string }) => {
  if (msg.type === "clear") {
    clearPageCache(false);
  }
});
await app.listen({ port: env.INGEST_PORT, host: "127.0.0.1" });
startIngestServices(app.log);
// The NC request counter lives here (the pace towards NC is kept in this thread); the main thread shows it in the private statistics.
setInterval(() => port.postMessage({ type: "nc", requestsLastHour: requestsLastHour() }), 10_000).unref();
port.postMessage({ type: "ready" });
