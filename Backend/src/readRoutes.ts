// The route modules a read thread (readWorker.ts) registers; readPool.test.ts checks them against the addresses readPool.ts hands over.
import { instanceRoutes } from "./routes/instances.js";
import { bossRoutes } from "./routes/bosses.js";
import { encounterRoutes } from "./routes/encounters.js";
import { playerRoutes } from "./routes/players.js";
import { compareRoutes } from "./routes/compare.js";
import { buildStatsRoutes } from "./routes/buildStats.js";
import { classMetaRoutes } from "./routes/classMeta.js";
import { serverRoutes } from "./routes/servers.js";
import { serverCatalogRoutes } from "./routes/serverCatalog.js";
import { statsRoutes } from "./routes/stats.js";
import { siteStatsRoutes } from "./routes/siteStats.js";
import { pageRoutes } from "./routes/pages.js";
import { seoRoutes } from "./routes/seo.js";
import { guildRoutes } from "./routes/guilds.js";

import type { FastifyInstance } from "fastify";
import { URL_LANGS } from "./seo/lang.js";

export const READ_ROUTE_MODULES = [instanceRoutes, bossRoutes, encounterRoutes, playerRoutes, compareRoutes, buildStatsRoutes, classMetaRoutes, serverRoutes, serverCatalogRoutes, statsRoutes, siteStatsRoutes, guildRoutes, seoRoutes, pageRoutes];

/** What a read thread registers: the modules above, and the pages again under every language address (/de/players/...), as server.ts does for the main thread. */
export async function registerReadRoutes(app: FastifyInstance): Promise<void> {
  for (const routes of READ_ROUTE_MODULES) {
    await app.register(routes);
  }
  for (const lang of URL_LANGS) {
    await app.register(pageRoutes, { prefix: `/${lang.url}` });
  }
}
