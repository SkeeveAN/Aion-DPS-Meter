import type { FastifyInstance } from "fastify";
import { changelogFeed, isVersion, siteChangelog } from "../changelogFeed.js";

export async function changelogRoutes(app: FastifyInstance) {
  // What the client's update window shows: the client changes after ?from= (the installed version) up to ?to= (the offered one), one line each, in ?lang=
  // (German or English). Plain GET without any identifier; part of the permission to update, so it is asked in restricted mode too.
  app.get<{ Querystring: { from?: string; to?: string; lang?: string } }>("/api/changelog", async (request, reply) => {
    const { from, to, lang } = request.query;
    if (!isVersion(from) || (to !== undefined && !isVersion(to))) {
      return reply.code(400).send({ error: "from and to must be versions like 1.18.2" });
    }

    reply.header("Cache-Control", "public, max-age=300");
    return { versions: changelogFeed(from, to, lang === "de" ? "de" : "en") };
  });

  // The changelog page of the website: a few groups of releases at a time (?offset= groups skipped, ?limit= groups wanted, at most 20), German texts with ?lang=de.
  app.get<{ Querystring: { offset?: string; limit?: string; lang?: string } }>("/api/site-changelog", async (request, reply) => {
    const offset = Math.max(0, Math.trunc(Number(request.query.offset ?? 0)) || 0);
    const limit = Math.min(20, Math.max(1, Math.trunc(Number(request.query.limit ?? 3)) || 3));
    reply.header("Cache-Control", "public, max-age=300");
    return siteChangelog(offset, limit, request.query.lang === "de" ? "de" : "en");
  });
}
