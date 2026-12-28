// The ingest thread (started by ingestThread.ts): a second server on its own port for the uploads, the NC side and the routes that write, plus the background
// runs that go with them. Its database work no longer stops the pages the main thread serves, and the other way round.
import { parentPort } from "node:worker_threads";
import { buildServer } from "./server.js";
import { env } from "./env.js";
import { startIngestServices } from "./ingestServices.js";
import { clearPageCache, onPageCacheClear } from "./seo/cache.js";
import { sqlite } from "./db/client.js";
import { enqueueView, requestsLastHour } from "./portraitService.js";

const port = parentPort!;
const app = await buildServer("ingest");
// An accepted upload clears the caches: the main thread (and through it the read threads) must hear of it.
onPageCacheClear(() => port.postMessage({ type: "clear" }));
port.on("message", async (msg: { type: string; key?: Parameters<typeof enqueueView>[0]; how?: Parameters<typeof enqueueView>[1] }) => {
  if (msg.type === "clear") {
    clearPageCache(false);
  } else if (msg.type === "view" && msg.key && msg.how) {
    enqueueView(msg.key, msg.how);
  } else if (msg.type === "shutdown") {
    try {
      await app.close();
      sqlite.close();
    } finally {
      process.exit(0); // in a worker thread this ends the thread only
    }
  }
});
await app.listen({ port: env.INGEST_PORT, host: "127.0.0.1" });
startIngestServices(app.log);
// The NC request counter lives here (the pace towards NC is kept in this thread); the main thread shows it in the private statistics.
setInterval(() => port.postMessage({ type: "nc", requestsLastHour: requestsLastHour() }), 10_000).unref();
port.postMessage({ type: "ready" });
