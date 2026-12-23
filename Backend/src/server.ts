import path from "node:path";
import { fileURLToPath } from "node:url";
import Fastify from "fastify";
import cors from "@fastify/cors";
import rateLimit from "@fastify/rate-limit";
import staticPlugin from "@fastify/static";
import { env } from "./env.js";
import { registerGzipBodies } from "./gzipBody.js";
import { uploadRoutes } from "./routes/uploads.js";
import { loginDumpRoutes, startLoginDumpPurge } from "./routes/loginDumps.js";
import { networkLogRoutes, startNetworkLogPurge } from "./routes/networkLogs.js";
import { statRecordingRoutes } from "./routes/statRecordings.js";
import { networkReportRoutes } from "./routes/networkReports.js";
import { startUploadArchive } from "./uploadArchive.js";
import { adminUploadRoutes } from "./routes/adminUploads.js";
import { feedbackRoutes } from "./routes/feedback.js";
import { instanceRoutes } from "./routes/instances.js";
import { bossRoutes } from "./routes/bosses.js";
import { encounterRoutes } from "./routes/encounters.js";
import { playerRoutes } from "./routes/players.js";
import { setupRoutes } from "./routes/setups.js";
import { buildStatsRoutes } from "./routes/buildStats.js";
import { classMetaRoutes } from "./routes/classMeta.js";
import { startBuildStats } from "./buildStats.js";
import { sqlite } from "./db/client.js";
import { compareRoutes } from "./routes/compare.js";
import { serverRoutes } from "./routes/servers.js";
import { serverCatalogRoutes } from "./routes/serverCatalog.js";
import { statsRoutes } from "./routes/stats.js";
import { siteStatsRoutes } from "./routes/siteStats.js";
import { serverStatusRoutes } from "./routes/serverStatus.js";
import { announcementRoutes } from "./routes/announcements.js";
import { changelogRoutes } from "./routes/changelog.js";
import { dataPackRoutes } from "./routes/dataPack.js";
import { scheduleRoutes } from "./routes/schedule.js";
import { patchnoteRoutes } from "./routes/patchnotes.js";
import { twitchDropsRoutes } from "./routes/twitchDrops.js";
import { partnerRoutes } from "./routes/partner.js";
import { downloadRoutes } from "./routes/downloads.js";
import { guildRoutes } from "./routes/guilds.js";
import { devFeatureLayoutRoutes } from "./routes/devFeatureLayout.js";
import { seoRoutes } from "./routes/seo.js";
import { notFoundHandler, pageRoutes } from "./routes/pages.js";
import { URL_LANGS } from "./seo/lang.js";
import { startReadPool } from "./readPool.js";
import { registerQueryGuard } from "./query.js";
import { registerAssetHooks } from "./assetVersion.js";
import { assetVersion } from "./seo/shell.js";

const __dirname = path.dirname(fileURLToPath(import.meta.url));

/**
 * The site's server. Role "main" answers everything; role "ingest" is the second thread (ingestThread.ts): the uploads, the NC side and the routes that write,
 * on a port of their own that nginx sends those requests to, with the main one as its fallback.
 */
export async function buildServer(role: "main" | "ingest" = "main", onRoute?: (method: string, url: string) => void) {
  const app = Fastify({
    logger: true,
    // The two default lines per request (with the whole request object) came to about 3 GB a day in the journal on a server with
    // 200 IOPS; requests are logged by the hook below only when they say something (see there).
    disableRequestLogging: true,
    // nginx puts a request id on every call (X-Request-ID, also in its access log as rid=); using it as the log's
    // reqId lets a 502 or a slow call be followed from the nginx line to the backend lines.
    requestIdHeader: "x-request-id",
    // Listens on 127.0.0.1 behind nginx only, which overwrites X-Forwarded-For with the real peer
    // address; without this every visitor shows up as 127.0.0.1 and shares one rate-limit bucket.
    trustProxy: true,
  });

  // For the test that checks which routes the read threads take (readPool.test.ts): told every route as it is registered.
  if (onRoute) {
    app.addHook("onRoute", (route) => {
      for (const method of [route.method].flat()) {
        onRoute(method, route.url);
      }
    });
  }

  // One line for the requests that matter: everything that is not a plain GET (uploads), errors (status 400 and up, but not the 404s of the scanners that look for
  // .env files all day) and slow answers (a second and more).
  app.addHook("onResponse", async (request, reply) => {
    const ms = reply.elapsedTime;
    if (request.method !== "GET" || (reply.statusCode >= 400 && reply.statusCode !== 404) || ms >= 1000) {
      request.log.info({ method: request.method, url: request.url.split("?")[0], statusCode: reply.statusCode, ms: Math.round(ms) }, "request");
    }
  });

  registerGzipBodies(app);
  registerQueryGuard(app);
  // methods: @fastify/cors 11 narrowed the default to GET,HEAD,POST; the earlier default is kept.
  await app.register(cors, { origin: env.CORS_ORIGIN, methods: ["GET", "HEAD", "PUT", "PATCH", "POST", "DELETE"] });
  await app.register(rateLimit, {
    // 30/min was too tight for a real client: it sends the fights of a session back to back, so
    // dozens of uploads can come in one burst. 120/min gives real headroom for that while still
    // bounding a single IP.
    max: 120,
    timeWindow: "1 minute",
    // Only the upload endpoint needs protecting - the read-only leaderboard
    // routes are cheap, indexed lookups with no reason to throttle browsing.
    allowList: (request) =>
      !request.url.startsWith("/api/uploads") &&
      !request.url.startsWith("/api/feedback") &&
      !request.url.startsWith("/api/diagnostics") &&
      // thumbs (routes/setups.ts): the writes are limited, reading the thumbs is not
      !(request.method !== "GET" && request.url.startsWith("/api/setups")) &&
      // each of these goes on to NC (routes/players.ts)
      !request.url.startsWith("/api/players/nc-"),
  });

  // Before any route, so the hook sees every request; the pure read routes are answered by the read threads.
  if (role === "main" && env.READ_THREADS > 0) {
    const pool = startReadPool(app, env.READ_THREADS);
    app.addHook("onClose", () => pool.close());
  }

  await app.register(uploadRoutes);
  await app.register(loginDumpRoutes);
  await app.register(networkLogRoutes);
  await app.register(statRecordingRoutes);
  await app.register(networkReportRoutes);
  if (role === "ingest" || !env.INGEST_THREAD) {
    startLoginDumpPurge();
    startNetworkLogPurge();
    startUploadArchive(app.log);
    startBuildStats(sqlite, app.log);
  }
  await app.register(adminUploadRoutes);
  await app.register(feedbackRoutes);
  if (role === "ingest") {
    await app.register(playerRoutes);
    await app.register(setupRoutes);
    await app.register(downloadRoutes);
    await app.register(devFeatureLayoutRoutes);
    app.addHook("onSend", async (_request, reply) => {
      reply.header("x-ingest-thread", "1");
    });
    app.setNotFoundHandler((_request, reply) => reply.status(404).send({ error: "not_found" }));
    return app;
  }
  await app.register(instanceRoutes);
  await app.register(bossRoutes);
  await app.register(encounterRoutes);
  await app.register(playerRoutes);
  await app.register(setupRoutes);
  await app.register(buildStatsRoutes);
  await app.register(classMetaRoutes);
  await app.register(compareRoutes);
  await app.register(serverRoutes);
  await app.register(serverCatalogRoutes);
  await app.register(statsRoutes);
  await app.register(siteStatsRoutes);
  await app.register(serverStatusRoutes);
  await app.register(announcementRoutes);
  await app.register(changelogRoutes);
  await app.register(dataPackRoutes);
  await app.register(scheduleRoutes);
  await app.register(patchnoteRoutes);
  await app.register(twitchDropsRoutes);
  await app.register(partnerRoutes);
  await app.register(downloadRoutes);
  await app.register(guildRoutes);
  await app.register(devFeatureLayoutRoutes);
  await app.register(seoRoutes);
  await app.register(pageRoutes);
  // The same pages under a language address (/de/features): the browser shows that language, search engines get a title and hreflang of their own (seo/lang.ts).
  for (const lang of URL_LANGS) {
    await app.register(pageRoutes, { prefix: `/${lang.url}` });
  }

  // Assets only - HTML comes from pageRoutes above so it can carry per-page <head> content and
  // stay uncached, while everything here may sit in browser caches for an hour (revalidated via ETag).
  await app.register(staticPlugin, {
    root: path.join(__dirname, "..", "..", "Web-Frontend"),
    index: false,
    maxAge: "1h",
  });

  // The site's own scripts and styles carry their version in the address (assetVersion.ts): the current version is cached for a year, anything else
  // (no version, an old one, the data files) is revalidated. After a deploy an old cached app.js would not know the new pages, so those must never be served
  // stale: "no-cache" still lets the browser keep the file, it just asks first (ETag) and gets a tiny 304 when nothing changed.
  registerAssetHooks(app, assetVersion);

  // robots.txt must let Googlebot fetch /api/ - the pages load their content from there when it renders them,
  // and blocked calls left an empty shell that Search Console reported as "Soft 404". The JSON itself
  // stays out of the index via this header.
  app.addHook("onSend", async (request, reply) => {
    if (request.url.startsWith("/api/")) {
      reply.header("x-robots-tag", "noindex");
    }
  });

  // Pictures change rarely and are only replaced under a new name: a week in the browser cache keeps repeat
  // visits from fetching dozens of card photos and icons again.
  app.addHook("onSend", async (request, reply) => {
    if (reply.statusCode === 200 && (request.url.startsWith("/images/") || request.url.startsWith("/icons/"))) {
      reply.header("cache-control", "public, max-age=604800");
    }
  });

  // The favicons and the touch icon only change under a new file name too (and sit on every page): a week as well.
  app.addHook("onSend", async (request, reply) => {
    if (reply.statusCode === 200 && /^\/(favicon-\d+x\d+|apple-touch-icon)\.png$/.test(request.url.split("?")[0])) {
      reply.header("cache-control", "public, max-age=604800");
    }
  });

  // A wrong address must answer 404 with a real page, never 200 with an empty app shell - crawlers
  // would otherwise index every typo as a page. API callers keep getting JSON.
  app.setNotFoundHandler(notFoundHandler);

  return app;
}
