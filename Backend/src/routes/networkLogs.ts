import type { FastifyInstance } from "fastify";
import { z } from "zod";
import { and, eq, ne, sql } from "drizzle-orm";
import { db } from "../db/client.js";
import { networkLogs } from "../db/schema.js";
import { requireCurrentClient } from "../clientPolicy.js";
import { hashIp } from "../ipHash.js";

/**
 * The network log (the client's debug recording file, gzipped) of members of one legion who switched it on, kept for analysis only.
 * The client sends one file as several parts (one row each, tied by uploadId; the file is whole when `parts` rows are there). Only the legion Akatsuki on Kaisinel is
 * stored, anything else is thrown away unread. A file sent again (the hotkey, then the end of the program) replaces the earlier copy of the same file by the same sender.
 * Rows are purged after NETWORK_LOG_KEEP_DAYS (default 14). Read with scripts/pull-network-logs.ts.
 */
const LEGION = "akatsuki";
const SERVER_ID = 1304; // Kaisinel (Elyos); see loginDumps.ts
const MAX_PART_BYTES = 8 * 1024 * 1024;
const MAX_PARTS = 60;

const bodySchema = z.object({
  clientVersion: z.string().max(40).default(""),
  characterName: z.string().trim().min(1).max(40),
  guild: z.string().trim().min(1).max(60),
  serverId: z.number().int().positive().max(99999),
  gameServer: z.string().trim().max(64).optional(),
  fileName: z.string().trim().min(1).max(120),
  uploadId: z.string().regex(/^[0-9a-f]{32}$/),
  part: z.number().int().min(0).max(MAX_PARTS - 1),
  parts: z.number().int().min(1).max(MAX_PARTS),
  rawBytes: z.number().int().min(0).max(2_000_000_000),
  marks: z.array(z.string().max(40)).max(50).optional(),
  data: z.string().min(1), // base64 of a piece of the gzip
});

export async function networkLogRoutes(app: FastifyInstance) {
  app.post("/api/uploads/network-log", { preHandler: requireCurrentClient, bodyLimit: 12 * 1024 * 1024 }, async (request, reply) => {
    const parsed = bodySchema.safeParse(request.body);
    if (!parsed.success || parsed.data.part >= parsed.data.parts) {
      return reply.status(400).send({ error: "invalid_payload" });
    }
    const p = parsed.data;
    if (p.guild.toLowerCase() !== LEGION || p.serverId !== SERVER_ID) {
      return reply.send({ status: "ignored" }); // not that legion: nothing is stored
    }
    const data = Buffer.from(p.data, "base64");
    if (data.length === 0 || data.length > MAX_PART_BYTES) {
      return reply.status(400).send({ error: "invalid_part" });
    }
    if (p.part === 0 && (data[0] !== 0x1f || data[1] !== 0x8b)) {
      return reply.status(400).send({ error: "invalid_log" });
    }
    const ipHash = hashIp(request.ip);
    db.transaction((tx) => {
      // the same file again replaces the copy that came before
      tx.delete(networkLogs)
        .where(and(eq(networkLogs.ipHash, ipHash), eq(networkLogs.fileName, p.fileName), ne(networkLogs.uploadId, p.uploadId)))
        .run();
      tx.insert(networkLogs)
        .values({
          uploadId: p.uploadId, part: p.part, parts: p.parts, fileName: p.fileName, clientVersion: p.clientVersion, characterName: p.characterName,
          guild: p.guild, clientServerId: p.serverId, gameServer: p.gameServer, ipHash, rawBytes: p.rawBytes, bytes: data.length, marks: p.marks?.length ? JSON.stringify(p.marks) : null, data,
        })
        .onConflictDoNothing()
        .run();
    });
    return reply.send({ status: "stored" });
  });
}

/** Deletes network logs older than the keep time, once at start and then every few hours. */
export function startNetworkLogPurge(): void {
  if (process.env.NODE_TEST_CONTEXT) {
    return;
  }
  const days = Number(process.env.NETWORK_LOG_KEEP_DAYS ?? 14);
  const purge = () => {
    try {
      db.delete(networkLogs).where(sql`${networkLogs.receivedAt} < datetime('now', ${`-${days} days`})`).run();
    } catch {
      // the table may not exist yet before the first migration
    }
  };
  purge();
  setInterval(purge, 6 * 3600_000).unref();
}
