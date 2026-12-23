import { readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { and, eq, max, ne } from "drizzle-orm";
import type { FastifyInstance } from "fastify";
import { db } from "../db/client.js";
import { bosses, encounters, instances } from "../db/schema.js";
import { env } from "../env.js";
import { DEFAULT_GAME, UNASSIGNED_INSTANCE_NAME } from "../constants.js";
import { cached } from "../seo/cache.js";
import { localizedPaths } from "../seo/lang.js";
import { escapeHtml } from "../seo/html.js";
import { encounterOgImage } from "../seo/ogEncounter.js";
import { pageOgImage, siteHost } from "../seo/ogPage.js";
import { playerOgImage } from "../seo/ogPlayer.js";
import { mechanicsFor } from "./bosses.js";

const SITEMAP_TTL_MS = 600_000;
const CHANGELOG_FILE = path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "..", "..", "Web-Frontend", "changelog.json");

// Date of the newest release; the client pages (features, download, changelog) change with it.
function latestReleaseDate(): string | undefined {
  try {
    const entries = JSON.parse(readFileSync(CHANGELOG_FILE, "utf8")) as { date?: string }[];
    return entries.map((e) => e.date ?? "").sort().pop() || undefined;
  } catch {
    return undefined;
  }
}

const SEO_TOOL_BOTS = ["SerpstatBot", "AhrefsBot", "SemrushBot", "MJ12bot", "DotBot", "BLEXBot", "PetalBot", "Bytespider", "DataForSeoBot"];

// Crawler plumbing. Single encounters, comparisons and search are deliberately absent from the
// sitemap and blocked in robots.txt: thousands of thin, near-duplicate pages would eat crawl budget
// without ranking for anything. Player profiles are open to search engines (per the user) and listed
// in the sitemap.
export async function seoRoutes(app: FastifyInstance) {
  app.get("/robots.txt", async (_request, reply) => {
    reply.type("text/plain; charset=utf-8").header("Cache-Control", "public, max-age=3600");
    return [
      // SEO-tool crawlers (nginx also limits them to one request per second): no use for the site, plenty of load.
      ...SEO_TOOL_BOTS.map((bot) => `User-agent: ${bot}`),
      "Disallow: /",
      "",
      "User-agent: *",
      "Allow: /",
      "Disallow: /download/latest",
      "Disallow: /search",
      "Disallow: /compare/",
      "Disallow: /encounters/",
      "Disallow: /participants/",
      "",
      `Sitemap: ${env.BASE_URL}/sitemap.xml`,
      "",
    ].join("\n");
  });

  // security.txt (RFC 9116): where to report a vulnerability. Expires is moved forward on every request (a file that
  // says it expired is treated as abandoned); it stays under a year, as the RFC asks.
  const securityContact = process.env.SECURITY_CONTACT ?? "mailto:security@aiondps.com";
  const abuseContact = process.env.ABUSE_CONTACT ?? "mailto:abuse@aiondps.com";
  app.get("/.well-known/security.txt", async (_request, reply) => {
    const expires = new Date(Date.now() + 300 * 24 * 3600 * 1000);
    expires.setUTCHours(0, 0, 0, 0);
    reply.type("text/plain; charset=utf-8").header("Cache-Control", "public, max-age=3600");
    return [
      "# Found a security problem in the Aion DPS website or client? Please tell us privately before you make it public.",
      `Contact: ${securityContact}`,
      `Expires: ${expires.toISOString()}`,
      "Preferred-Languages: en, de",
      `Canonical: ${env.BASE_URL}/.well-known/security.txt`,
      "",
    ].join("\n");
  });

  // Where to report abuse (spam, misuse of the feedback form or of the uploads). Not an RFC: a plain text note next to security.txt.
  app.get("/.well-known/abuse.txt", async (_request, reply) => {
    reply.type("text/plain; charset=utf-8").header("Cache-Control", "public, max-age=3600");
    return [
      "# Abuse of the Aion DPS website, its feedback form or its upload interface: please write to",
      `Contact: ${abuseContact}`,
      "Preferred-Languages: en, de",
      "",
    ].join("\n");
  });

  // Search from the browser's address bar: players are found by name.
  app.get("/opensearch.xml", async (_request, reply) => {
    reply.type("application/opensearchdescription+xml; charset=utf-8").header("Cache-Control", "public, max-age=86400");
    return [
      '<?xml version="1.0" encoding="UTF-8"?>',
      '<OpenSearchDescription xmlns="http://a9.com/-/spec/opensearch/1.1/" xmlns:moz="http://www.mozilla.org/2006/browser/search/">',
      "  <ShortName>Aion DPS</ShortName>",
      "  <Description>Search AION 2 players on Aion DPS</Description>",
      "  <InputEncoding>UTF-8</InputEncoding>",
      `  <Image width="48" height="48" type="image/png">${env.BASE_URL}/favicon-48x48.png</Image>`,
      `  <Url type="text/html" method="get" template="${env.BASE_URL}/search?q={searchTerms}"/>`,
      `  <moz:SearchForm>${env.BASE_URL}/</moz:SearchForm>`,
      "</OpenSearchDescription>",
      "",
    ].join("\n");
  });

  // Web app manifest: name, colours and icons when the site is added to a home screen or bookmarked as an app.
  app.get("/site.webmanifest", async (_request, reply) => {
    reply.type("application/manifest+json; charset=utf-8").header("Cache-Control", "public, max-age=86400");
    return JSON.stringify({
      name: "Aion DPS - Daevas Power Suite",
      short_name: "Aion DPS",
      description: "Free open-source AION 2 companion app: live DPS meter, boss leaderboards and character profiles.",
      start_url: "/",
      scope: "/",
      display: "minimal-ui",
      background_color: "#1e1e24",
      theme_color: "#1e1e24",
      icons: [
        { src: "/icon-192.png", sizes: "192x192", type: "image/png" },
        { src: "/logo.png", sizes: "256x256", type: "image/png" },
      ],
    });
  });

  // Link-preview picture of one fight (og:image of /encounters/:id). ?lang= only changes the boss and
  // instance names and the number format - the rest of the picture is icons and numbers.
  app.get<{ Params: { file: string }; Querystring: { lang?: string } }>("/og/encounters/:file", async (request, reply) => {
    const match = /^(\d+)\.png$/.exec(request.params.file);
    const png = match ? encounterOgImage(DEFAULT_GAME, match[1], request.query.lang) : null;
    if (!png) {
      return reply.status(404).send({ error: "not_found" });
    }
    reply.type("image/png").header("Cache-Control", "public, max-age=3600");
    return png;
  });

  // Link-preview picture of a main page (og:image of home, features ...), drawn with the address it was asked for on.
  app.get<{ Params: { file: string } }>("/og/pages/:file", async (request, reply) => {
    const match = /^([a-z0-9-]+)\.png$/.exec(request.params.file);
    const png = match ? pageOgImage(match[1], siteHost(request.hostname)) : null;
    if (!png) {
      return reply.status(404).send({ error: "not_found" });
    }
    reply.type("image/png").header("Cache-Control", "public, max-age=3600");
    return png;
  });

  // Link-preview picture of one player profile (og:image of /players/:idOrSlug).
  app.get<{ Params: { file: string } }>("/og/players/:file", async (request, reply) => {
    const match = /^([a-z0-9-]+)\.png$/.exec(request.params.file);
    const png = match ? playerOgImage(match[1]) : null;
    if (!png) {
      return reply.status(404).send({ error: "not_found" });
    }
    reply.type("image/png").header("Cache-Control", "public, max-age=3600");
    return png;
  });

  app.get("/sitemap.xml", async (_request, reply) => {
    reply.type("application/xml; charset=utf-8").header("Cache-Control", "public, max-age=600");
    return cached("sitemap", SITEMAP_TTL_MS, buildSitemap);
  });
}

function buildSitemap(): string {
  const release = latestReleaseDate();
  const lastFightAll = db.select({ t: max(encounters.startedAt) }).from(encounters).get()?.t ?? undefined;
  const newest = [release, lastFightAll?.slice(0, 10)].filter(Boolean).sort().pop();
  const urls: { path: string; lastmod?: string }[] = [
    { path: "/", lastmod: newest },
    { path: "/download", lastmod: release },
    { path: "/features", lastmod: release },
    { path: "/aion-2-dps-meter", lastmod: release },
    { path: "/how-it-works", lastmod: release },
    { path: "/changelog", lastmod: release },
    { path: "/twitch-drops", lastmod: release },
    { path: "/stats", lastmod: lastFightAll },
    { path: "/meta", lastmod: lastFightAll },
    { path: "/status" },
    { path: "/announcements" },
    { path: "/patchnotes" },
    { path: "/legions", lastmod: lastFightAll },
    { path: "/about", lastmod: release },
    { path: "/privacy" },
    { path: "/terms" },
    { path: "/feedback" },
  ];

  // The translated pages (/de/features ...): the language versions of the main pages, linked to each other with hreflang in their head.
  for (const p of localizedPaths()) {
    urls.push({ path: p, lastmod: release });
  }

  for (const game of [DEFAULT_GAME]) {
    const instanceRows = db
      .select({ id: instances.id, slug: instances.slug, category: instances.category })
      .from(instances)
      .where(and(eq(instances.game, game), ne(instances.name, UNASSIGNED_INSTANCE_NAME), eq(instances.hidden, false)))
      .all();
    if (instanceRows.length === 0) {
      continue;
    }

    // Latest fight per boss doubles as lastmod for the boss page, and the newest of those for its
    // instance page. Bosses without a slug (none after the backfill) or hidden trash mobs are skipped.
    const bossRows = db
      .select({ id: bosses.id, slug: bosses.slug, instanceId: bosses.instanceId, lastFight: max(encounters.startedAt) })
      .from(bosses)
      .leftJoin(encounters, eq(encounters.bossId, bosses.id))
      .innerJoin(instances, eq(bosses.instanceId, instances.id))
      .where(and(eq(instances.game, game), ne(instances.name, UNASSIGNED_INSTANCE_NAME), eq(instances.hidden, false), eq(bosses.isTrashMob, false)))
      .groupBy(bosses.id)
      .all();

    const instanceLastmod = new Map<number, string>();
    for (const b of bossRows) {
      if (b.lastFight && (instanceLastmod.get(b.instanceId) ?? "") < b.lastFight) {
        instanceLastmod.set(b.instanceId, b.lastFight);
      }
    }

    for (const p of ["/instances", "/instances/expedition", "/instances/expedition/conquest", "/instances/expedition/conquest/hard", "/instances/nightmare", "/instances/nightmare/layer-2", "/instances/ascension", "/instances/transcendence", "/instances/sanctuary", "/instances/event", "/worldbosses"]) {
      urls.push({ path: p, lastmod: newest });
    }
    for (const i of instanceRows) {
      if (i.slug) {
        urls.push({ path: `${i.category === "worldboss" ? "/worldbosses" : "/instances"}/${i.slug}`, lastmod: instanceLastmod.get(i.id) ?? release });
        if (instanceLastmod.has(i.id)) {
          urls.push({ path: `${i.category === "worldboss" ? "/worldbosses" : "/instances"}/${i.slug}/statistics`, lastmod: instanceLastmod.get(i.id)! });
        }
      }
    }
    for (const b of bossRows) {
      // A boss without a fight and without a mechanics guide is noindex (see bossPage), so it is not listed either.
      if (b.slug && (b.lastFight || mechanicsFor(b.id, b.instanceId).mechanics.length > 0)) {
        urls.push({ path: `/bosses/${b.slug}`, lastmod: b.lastFight ?? release });
        if (b.lastFight) {
          urls.push({ path: `/bosses/${b.slug}/statistics`, lastmod: b.lastFight });
        }
      }
    }
  }

  // Player profiles, single legion pages and per-difficulty boss variants stay reachable and indexable
  // but are not listed: thousands of thin, similar pages in the sitemap dilute the strong ones.

  return [
    '<?xml version="1.0" encoding="UTF-8"?>',
    '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">',
    ...urls.map(
      (u) =>
        `  <url><loc>${escapeHtml(env.BASE_URL + u.path)}</loc>${u.lastmod ? `<lastmod>${u.lastmod.slice(0, 10)}</lastmod>` : ""}</url>`,
    ),
    "</urlset>",
    "",
  ].join("\n");
}
