import { localizeMeta, stringsFor } from "../seo/lang.js";
import type { FastifyInstance, FastifyReply, FastifyRequest } from "fastify";
import { renderShell } from "../seo/shell.js";
import { renderHead } from "../seo/meta.js";
import { cached } from "../seo/cache.js";
import { env } from "../env.js";
import { siteHost } from "../seo/ogPage.js";
import { DEFAULT_GAME, type Game } from "../constants.js";
import {
  appOnlyPage,
  bossPage,
  bossStatisticsPage,
  instanceStatisticsPage,
  instanceCategoryPage,
  downloadPage,
  guidePage,
  articlePage,
  changelogPage,
  twitchDropsPage,
  featuresPage,
  statsPage,
  classMetaPage,
  classMetaBossPage,
  serverStatusPage,
  announcementsPage,
  patchnotesPage,
  guildsPage,
  guildPage,
  privateStatsPage,
  feedbackPage,
  comparePage,
  encounterPage,
  participantPage,
  homePage,
  instancePage,
  instancesPage,
  worldBossesPage,
  notFoundPage,
  gonePage,
  playerPage,
  privacyPage,
  aboutPage,
  termsPage,
  type Page,
} from "../seo/pages.js";
import { and, eq, isNull } from "drizzle-orm";
import { db } from "../db/client.js";
import { players } from "../db/schema.js";
import { ensurePlayerSlug } from "../seo/playerSlug.js";
import { findBoss } from "./bosses.js";
import { findInstance } from "./instances.js";

const CONTENT_TTL_MS = 120_000;

interface Rendered {
  status: number;
  html: string;
}

/** The address as the browser sees it - what app.js compares against to decide whether to hydrate. */
function requestPath(request: FastifyRequest): string {
  return request.raw.url ?? request.url;
}

function render(page: Page, ssrPath: string): Rendered {
  // The banner of the home page stays visible while the fragment is hidden (style.css .js [data-ssr]): the largest element of the page needs no script.
  const banner = page.banner ? page.banner(stringsFor(ssrPath) ?? {}).value : "";
  const app = `${banner}<div data-ssr="${ssrPath.replace(/"/g, "&quot;")}">${page.body.value}</div>`;
  // Under a language address (/de/features) the head says so: language, title, canonical address and hreflang (see seo/lang.ts).
  const meta = localizeMeta(page.meta, ssrPath);
  return { status: page.status, html: renderShell({ head: renderHead(meta), app, lang: meta.htmlLang, preloadBanner: page.banner !== undefined }) };
}

/** og:url and the preview pictures carry the address the page was opened on (the website answers under three);
 *  the canonical link stays on the main address, so search engines still list only that one. */
const OG_ORIGIN_LINES = /(<meta (?:property="og:(?:url|image)"|name="twitter:image") content=")([^"]*)/g;

function forHost(html: string, hostname: string): string {
  const origin = `https://${siteHost(hostname)}`;
  return origin === env.BASE_URL ? html : html.replace(OG_ORIGIN_LINES, (m, head: string, url: string) => (url.startsWith(env.BASE_URL) ? head + origin + url.slice(env.BASE_URL.length) : m));
}

function send(reply: FastifyReply, rendered: Rendered): FastifyReply {
  return reply.status(rendered.status).type("text/html; charset=utf-8").header("Cache-Control", "no-cache").send(forHost(rendered.html, reply.request.hostname));
}

/** Renders through the page cache; a null page (unknown slug) is cached as a 404 (410 for players and legions) too, so a bot hammering a dead URL stays cheap. */
function sendCached(request: FastifyRequest, reply: FastifyReply, build: () => Page | null, missing: (path: string) => Page = notFoundPage): FastifyReply {
  const path = requestPath(request);
  const rendered = JSON.parse(
    cached(`page:${path}`, CONTENT_TTL_MS, () => JSON.stringify(render(build() ?? missing(request.url.split("?")[0]), path))),
  ) as Rendered;
  return send(reply, rendered);
}

export function sendNotFound(request: FastifyRequest, reply: FastifyReply): FastifyReply {
  return send(reply, render(notFoundPage(request.url.split("?")[0]), requestPath(request)));
}

type GameParams = Record<string, never>;

export async function pageRoutes(app: FastifyInstance) {
  app.get("/", async (request, reply) => send(reply, render(homePage(), requestPath(request))));
  app.get("/download", async (request, reply) => send(reply, render(downloadPage(), requestPath(request))));
  app.get("/aion-2-dps-meter", async (request, reply) => send(reply, render(guidePage(), requestPath(request))));
  app.get("/how-it-works", async (request, reply) => send(reply, render(articlePage(), requestPath(request))));
  app.get("/features", async (request, reply) => send(reply, render(featuresPage(), requestPath(request))));
  app.get("/changelog", async (request, reply) => send(reply, render(changelogPage(), requestPath(request))));
  app.get("/twitch-drops", async (request, reply) => send(reply, render(twitchDropsPage(), requestPath(request))));
  app.get("/legions", async (request, reply) => send(reply, render(guildsPage(), requestPath(request))));
  app.get<{ Params: { slug: string } }>("/legions/:slug", async (request, reply) => sendCached(request, reply, () => guildPage(request.params.slug), gonePage));
  // The language copies (/de/...) have no old addresses to keep working.
  if (!app.prefix) {
    // The pages were first published as /guilds; those links keep working.
    app.get("/guilds", async (_request, reply) => reply.redirect("/legions", 301));
    app.get<{ Params: { slug: string } }>("/guilds/:slug", async (request, reply) => reply.redirect(`/legions/${encodeURIComponent(request.params.slug)}`, 301));
  }
  app.get("/status", async (request, reply) => send(reply, render(serverStatusPage(), requestPath(request))));
  app.get("/announcements", async (request, reply) => send(reply, render(announcementsPage(), requestPath(request))));
  app.get("/patchnotes", async (request, reply) => send(reply, render(patchnotesPage(), requestPath(request))));
  app.get("/stats", async (request, reply) => send(reply, render(statsPage(), requestPath(request))));
  app.get("/meta", async (request, reply) => send(reply, render(classMetaPage(), requestPath(request))));
  app.get<{ Params: { slug: string } }>("/meta/:slug", async (request, reply) => sendCached(request, reply, () => classMetaBossPage(request.params.slug)));
  if (!app.prefix) {
    // The secret address of the operator statistics: anything else under /p/ is an ordinary 404.
    app.get<{ Params: { secret: string } }>("/p/:secret", async (request, reply) => {
      if (!env.STATS_SECRET || request.params.secret !== env.STATS_SECRET) {
        return sendNotFound(request, reply);
      }
      return send(reply, render(privateStatsPage(requestPath(request)), requestPath(request))).header("X-Robots-Tag", "noindex, nofollow").header("Cache-Control", "no-store");
    });
  }
  app.get("/feedback", async (request, reply) => send(reply, render(feedbackPage(), requestPath(request))));
  app.get("/about", async (request, reply) => send(reply, render(aboutPage(), requestPath(request))));
  app.get("/privacy", async (request, reply) => send(reply, render(privacyPage(), requestPath(request))));
  app.get("/terms", async (request, reply) => send(reply, render(termsPage(), requestPath(request))));

  // Every game-scoped page validates the game segment first; an unknown one is a 404, not aion.
  // Only Aion 2 is served, so the game is a constant now rather than part of the address.
  const withGame =
    (handler: (game: Game, request: FastifyRequest, reply: FastifyReply) => FastifyReply | Promise<FastifyReply>) =>
    async (request: FastifyRequest, reply: FastifyReply) =>
      handler(DEFAULT_GAME, request, reply);

  if (!app.prefix) {
    // The game segment used to be part of every address (/aion2/bosses/...). Only Aion 2 is served, so
    // the old links move to the same path without it for good.
    app.get<{ Params: { "*": string } }>("/aion2", async (_request, reply) => reply.redirect("/instances", 301));
    app.get<{ Params: { "*": string } }>("/aion2/*", async (request, reply) => {
      const query = request.url.includes("?") ? request.url.slice(request.url.indexOf("?")) : "";
      return reply.redirect(`/${request.params["*"]}${query}`, 301);
    });

  }

  app.get<GameParams>(
    "/instances",
    withGame((game, request, reply) => sendCached(request, reply, () => instancesPage(game))),
  );

  app.get<GameParams>(
    "/worldbosses",
    withGame((game, request, reply) => sendCached(request, reply, () => worldBossesPage(game))),
  );

  app.get<GameParams & { Params: { slug: string } }>(
    "/worldbosses/:slug",
    withGame((game, request, reply) => {
      const slug = (request.params as { slug: string }).slug;
      const found = findInstance(slug, game);
      if (!found || found.category !== "worldboss") {
        return sendNotFound(request, reply);
      }
      return sendCached(request, reply, () => instancePage(game, slug));
    }),
  );

  app.get<GameParams & { Params: { idOrSlug: string } }>(
    "/instances/:idOrSlug",
    withGame((game, request, reply) => {
      const { idOrSlug } = request.params as { idOrSlug: string };
      // World bosses live under /worldbosses now (their old category address and the areas move there for good).
      if (idOrSlug === "worldboss") {
        return reply.redirect("/worldbosses", 301);
      }
      const asArea = /^\d+$/.test(idOrSlug) ? null : findInstance(idOrSlug, game);
      if (asArea?.category === "worldboss" && asArea.slug) {
        return reply.redirect(`/worldbosses/${asArea.slug}`, 301);
      }
      // A category of the overview has its own address (/instances/nightmare ...).
      const categoryPage = instanceCategoryPage(game, idOrSlug, null);
      if (categoryPage) {
        return send(reply, render(categoryPage, requestPath(request)));
      }
      // Old numeric links (shared before slugs existed) move to the slug URL for good.
      if (/^\d+$/.test(idOrSlug)) {
        const instance = findInstance(idOrSlug, game);
        return instance?.slug ? reply.redirect(`/instances/${instance.slug}`, 301) : sendNotFound(request, reply);
      }
      return sendCached(request, reply, () => instancePage(game, idOrSlug));
    }),
  );

  // The second layer of the Nightmare tree has an address of its own, so it survives a reload and can be linked.
  app.get<GameParams>("/instances/nightmare/layer-2", withGame((game, request, reply) => {
    const page = instanceCategoryPage(game, "nightmare", null, true);
    return page ? send(reply, render(page, requestPath(request))) : sendNotFound(request, reply);
  }));

  app.get<GameParams>("/instances/expedition/conquest/:step", withGame((game, request, reply) => {
    const step = (request.params as { step: string }).step;
    const page = step === "hard" ? instanceCategoryPage(game, "expedition", "conquest-hard") : null;
    return page ? send(reply, render(page, requestPath(request))) : sendNotFound(request, reply);
  }));

  app.get<GameParams & { Params: { variant: string } }>(
    "/instances/expedition/:variant",
    withGame((game, request, reply) => {
      const variant = (request.params as { variant: string }).variant;
      // The old addresses move for good: /normal is the exploration tab, /hard was the conquest tab.
      if (variant === "normal") {
        return reply.redirect("/instances/expedition", 301);
      }
      if (variant === "hard") {
        return reply.redirect("/instances/expedition/conquest", 301);
      }
      if (variant === "conquest-hard") {
        return reply.redirect("/instances/expedition/conquest/hard", 301);
      }
      const page = variant === "conquest" ? instanceCategoryPage(game, "expedition", variant) : null;
      return page ? send(reply, render(page, requestPath(request))) : sendNotFound(request, reply);
    }),
  );

  app.get<GameParams & { Params: { idOrSlug: string }; Querystring: { server?: string; mode?: string } }>(
    "/bosses/:idOrSlug",
    withGame((game, request, reply) => {
      const { idOrSlug } = request.params as { idOrSlug: string };
      const query = request.query as { server?: string; mode?: string };
      if (/^\d+$/.test(idOrSlug)) {
        const found = findBoss(idOrSlug, game);
        if (!found?.boss.slug) {
          return sendNotFound(request, reply);
        }
        const suffix = query.server ? `?server=${encodeURIComponent(query.server)}` : query.mode ? `?mode=${encodeURIComponent(query.mode)}` : "";
        return reply.redirect(`/bosses/${found.boss.slug}${suffix}`, 301);
      }
      // The statistics view has its own address now (the old ?view=stats link moves there for good).
      if ((request.query as { view?: string }).view === "stats") {
        const keep = new URLSearchParams();
        if (query.server) keep.set("server", query.server);
        if (query.mode) keep.set("mode", query.mode);
        return reply.redirect(`/bosses/${idOrSlug}/statistics${keep.toString() ? `?${keep}` : ""}`, 301);
      }
      return sendCached(request, reply, () => bossPage(game, idOrSlug, query));
    }),
  );

  // Statistics of a boss (iDPS per class) and of a dungeon (kill times, best iDPS, classes per boss): pages of their own with their own title and canonical address.
  app.get<GameParams & { Params: { idOrSlug: string }; Querystring: { server?: string; mode?: string } }>(
    "/bosses/:idOrSlug/statistics",
    withGame((game, request, reply) => {
      const { idOrSlug } = request.params as { idOrSlug: string };
      const query = request.query as { server?: string; mode?: string };
      const found = /^\d+$/.test(idOrSlug) ? findBoss(idOrSlug, game) : null;
      if (found?.boss.slug) {
        const keep = new URLSearchParams(request.query as Record<string, string>);
        return reply.redirect(`/bosses/${found.boss.slug}/statistics${keep.toString() ? `?${keep}` : ""}`, 301);
      }
      return sendCached(request, reply, () => bossStatisticsPage(game, idOrSlug, query));
    }),
  );
  for (const base of ["instances", "worldbosses"]) {
    // the parameter keeps the name the sibling route of the same prefix has (/worldbosses/:slug, /instances/:idOrSlug)
    const param = base === "worldbosses" ? "slug" : "idOrSlug";
    app.get<GameParams & { Params: Record<string, string> }>(
      `/${base}/:${param}/statistics`,
      withGame((game, request, reply) => {
        const idOrSlug = (request.params as Record<string, string>)[param];
        const found = findInstance(idOrSlug, game);
        if (!found || (base === "worldbosses") !== (found.category === "worldboss")) {
          return sendNotFound(request, reply);
        }
        return sendCached(request, reply, () => instanceStatisticsPage(game, idOrSlug));
      }),
    );
  }

  app.get<GameParams & { Params: { id: string } }>(
    "/players/:id",
    withGame((game, request, reply) => {
      const id = (request.params as { id: string }).id;
      // Old numeric links move to the name slug for good.
      if (/^\d+$/.test(id)) {
        const row = db.select({ id: players.id }).from(players).where(and(eq(players.id, Number(id)), isNull(players.deletedAt))).get();
        const slug = row ? ensurePlayerSlug(row.id) : null;
        return slug ? reply.redirect(`/players/${slug}`, 301) : sendNotFound(request, reply);
      }
      // Cached like the other content pages: the profile page loads the player's whole run history and gear, and crawlers and link previews hit it in bulk.
      return sendCached(request, reply, () => playerPage(game, id), gonePage);
    }),
  );

  const appOnly = (kind: "servers" | "search" | "participant" | "compare") =>
    withGame((game, request, reply) => send(reply, render(appOnlyPage(game, kind, request.url.split("?")[0]), requestPath(request))));
  app.get<GameParams>("/search", appOnly("search"));
  app.get<GameParams>("/compare/runs", withGame((_game, request, reply) => send(reply, render(comparePage("runs", request.query as { a?: string; b?: string }, request.url.split("?")[0]), requestPath(request)))));
  app.get<GameParams>("/compare/players", withGame((_game, request, reply) => send(reply, render(comparePage("players", request.query as { a?: string; b?: string; boss?: string }, request.url.split("?")[0]), requestPath(request)))));
  // Real boss name + server in the link preview, per the user - a shared encounter link used to
  // show only the generic "Boss fight details" placeholder regardless of which fight it was.
  app.get<GameParams & { Params: { id: string } }>(
    "/encounters/:id",
    withGame((game, request, reply) => {
      const page = encounterPage(game, (request.params as { id: string }).id);
      return page ? send(reply, render(page, requestPath(request))) : sendNotFound(request, reply);
    }),
  );
  app.get<GameParams & { Params: { id: string } }>(
    "/participants/:id",
    withGame((game, request, reply) => {
      const page = participantPage(game, (request.params as { id: string }).id);
      return page ? send(reply, render(page, requestPath(request))) : sendNotFound(request, reply);
    }),
  );
}

/** A wrong address answers 404 with a real page, never 200 with an empty app shell - crawlers would otherwise index every typo as a page. API callers keep getting JSON. */
export function notFoundHandler(request: FastifyRequest, reply: FastifyReply): FastifyReply {
  if (request.url.startsWith("/api/")) {
    return reply.status(404).send({ error: "not_found" });
  }
  // /changelog/ and /bosses/<boss>/ are the same page as without the slash; send crawlers and
  // old links there instead of a 404 (an unknown path then still ends in the real 404 page).
  const [urlPath, query] = request.url.split("?", 2);
  if ((request.method === "GET" || request.method === "HEAD") && urlPath.length > 1 && urlPath.endsWith("/") && !urlPath.endsWith("//")) {
    return reply.redirect(`${urlPath.replace(/\/+$/, "")}${query ? `?${query}` : ""}`, 301);
  }
  return sendNotFound(request, reply);
}
