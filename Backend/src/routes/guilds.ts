import { brotliCompress, constants, gzip } from "node:zlib";
import { promisify } from "node:util";
import type { FastifyInstance } from "fastify";
import { findGuild, listGuildsAsync } from "../guilds.js";

const brotli = promisify(brotliCompress);
const gzipAsync = promisify(gzip);

type Entry = { at: number; etag: string; json: Buffer; br: Buffer; gz: Buffer };

// The list of every legion is 15,000+ rows and reads every member's gear: built once, kept as ready-compressed bytes and rebuilt in the background when it is older than the lifetime.
// A visitor never waits for the build except the very first one after a start (warmGuildList does that at start).
const LIFETIME_MS = 5 * 60_000;
let entry: Entry | null = null;
let building: Promise<Entry> | null = null;

function build(): Promise<Entry> {
  building ??= (async () => {
    const list = (await listGuildsAsync({ stats: true })).sort((a, b) => b.memberCount - a.memberCount || a.name.localeCompare(b.name));
    // The page shows classes and item level only on the cards of legions with 3+ members: the small ones go without, which is half of the bytes.
    const json = Buffer.from(JSON.stringify(list.map((g) => (g.memberCount >= 3 ? g : { slug: g.slug, name: g.name, serverId: g.serverId, serverName: g.serverName, memberCount: g.memberCount, faction: g.faction }))));
    const [br, gz] = await Promise.all([brotli(json, { params: { [constants.BROTLI_PARAM_QUALITY]: 9 } }), gzipAsync(json, { level: 9 })]);
    entry = { at: Date.now(), etag: `"g${json.length.toString(36)}-${br.length.toString(36)}-${br.subarray(0, 16).toString("hex")}"`, json, br, gz };
    return entry;
  })().finally(() => {
    building = null;
  });
  return building;
}

/** Builds the list in the background after the start, so the first visitor already finds it. */
export function warmGuildList(): void {
  void build().catch(() => undefined);
}

export async function guildRoutes(app: FastifyInstance) {
  app.get("/api/guilds", async (request, reply) => {
    const ready = entry ?? (await build());
    if (Date.now() - ready.at > LIFETIME_MS) {
      void build().catch(() => undefined);
    }
    reply.header("Cache-Control", "public, max-age=300").header("Vary", "Accept-Encoding").header("ETag", ready.etag).type("application/json; charset=utf-8");
    if (request.headers["if-none-match"] === ready.etag) {
      return reply.status(304).send();
    }
    const accepts = String(request.headers["accept-encoding"] ?? "");
    if (/\bbr\b/.test(accepts)) {
      return reply.header("Content-Encoding", "br").send(ready.br);
    }
    if (/\bgzip\b/.test(accepts)) {
      return reply.header("Content-Encoding", "gzip").send(ready.gz);
    }
    return reply.send(ready.json);
  });

  app.get<{ Params: { slug: string } }>("/api/guilds/:slug", async (request, reply) => {
    const found = findGuild(request.params.slug);
    if (!found) {
      return reply.status(404).send({ error: "guild_not_found" });
    }
    return reply.header("Cache-Control", "public, max-age=300").send(found);
  });
}
