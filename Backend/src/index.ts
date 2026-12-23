import { buildServer } from "./server.js";
import { env } from "./env.js";
import { startStatusProbe } from "./status/serverStatus.js";
import { startStatsService, stopStatsService } from "./stats/statsService.js";
import { startAnnouncements } from "./announcements.js";
import { startPatchnotes } from "./patchnotes.js";
import { startTwitchDrops } from "./twitchDrops.js";
import { startMatchmaking } from "./serverMatchmakingDb.js";
import { dataManifest } from "./dataPack.js";
import { warmGuildList } from "./routes/guilds.js";
import { watchEventLoop } from "./eventLoop.js";
import { startIngestServices } from "./ingestServices.js";
import { startIngestThread } from "./ingestThread.js";
import { createShutdown } from "./shutdown.js";
import { sqlite } from "./db/client.js";

async function main() {
  const app = await buildServer();
  await app.listen({ port: env.PORT, host: env.HOST });
  if (env.READ_THREADS === 0) {
    warmGuildList();
  }
  watchEventLoop((line) => console.warn(line));
  // Uploads, the NC side and the writing routes run in the ingest thread (its own port, see ingestThread.ts); without it they stay here.
  let ingest: { close: () => Promise<void> } | undefined;
  if (env.INGEST_THREAD) {
    ingest = startIngestThread(app.log);
  } else {
    startIngestServices(app.log);
  }
  startStatusProbe();
  startAnnouncements();
  startPatchnotes();
  startTwitchDrops();
  startMatchmaking();
  startStatsService();
  // SIGTERM (systemctl stop/restart) and SIGINT: stop taking requests (this also ends the read threads), let the ingest thread finish its write, end the counting
  // child, then write the log of the database back into its file.
  const stop = createShutdown({
    log: app.log,
    exit: (code) => process.exit(code),
    steps: [
      { name: "http", run: () => app.close() },
      { name: "ingest thread", run: () => ingest?.close() },
      { name: "statistics child", run: () => stopStatsService() },
      { name: "database", run: () => { sqlite.pragma("wal_checkpoint(TRUNCATE)"); sqlite.close(); } },
    ],
  });
  process.on("SIGTERM", () => void stop("SIGTERM"));
  process.on("SIGINT", () => void stop("SIGINT"));
  // The default would end the process without a line in the log (unhandledRejection) or with only the stack on stderr.
  process.on("unhandledRejection", (reason) => app.log.error({ err: String(reason) }, "unhandled rejection"));
  process.on("uncaughtException", (err) => {
    app.log.error({ err: String(err), stack: err.stack }, "uncaught exception, shutting down");
    void stop("uncaughtException");
  });
  // The list of the data files is built (walking thousands of files) shortly after the start, not by the first client that asks.
  setTimeout(() => {
    try {
      dataManifest();
    } catch (err) {
      app.log.warn({ err: String(err) }, "data manifest could not be built");
    }
  }, 15_000).unref();
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
