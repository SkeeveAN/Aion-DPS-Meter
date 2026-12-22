import { buildServer } from "./server.js";
import { env } from "./env.js";
import { startStatusProbe } from "./status/serverStatus.js";
import { startStatsService } from "./stats/statsService.js";
import { startAnnouncements } from "./announcements.js";
import { startPatchnotes } from "./patchnotes.js";
import { startTwitchDrops } from "./twitchDrops.js";
import { startMatchmaking } from "./serverMatchmakingDb.js";
import { dataManifest } from "./dataPack.js";
import { warmGuildList } from "./routes/guilds.js";
import { watchEventLoop } from "./eventLoop.js";
import { startIngestServices } from "./ingestServices.js";
import { startIngestThread } from "./ingestThread.js";

async function main() {
  const app = await buildServer();
  await app.listen({ port: env.PORT, host: env.HOST });
  if (env.READ_THREADS === 0) {
    warmGuildList();
  }
  watchEventLoop((line) => console.warn(line));
  // Uploads, the NC side and the writing routes run in the ingest thread (its own port, see ingestThread.ts); without it they stay here.
  if (env.INGEST_THREAD) {
    startIngestThread(app.log);
  } else {
    startIngestServices(app.log);
  }
  startStatusProbe();
  startAnnouncements();
  startPatchnotes();
  startTwitchDrops();
  startMatchmaking();
  startStatsService();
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
