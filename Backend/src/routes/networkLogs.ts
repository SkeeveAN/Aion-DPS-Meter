import type { FastifyInstance } from "fastify";
import { z } from "zod";
import { requireCurrentClient } from "../clientPolicy.js";
import { hashIp } from "../ipHash.js";
import { closeNetworkLogs, networkLogDb, purgeNetworkLogs } from "../networkLogStore.js";

/**
 * The network log (the client's debug recording file, gzipped) of members of one legion who switched it on, kept for analysis only.
 * The client sends one file in slices: the new lines since the last slice, gzipped on their own, one row each, tied by uploadId and numbered 0, 1, 2 ... (the file is
 * all slices appended; gzip members simply follow each other). Only the legion Akatsuki on Kaisinel is stored, anything else is thrown away unread.
 * They are kept in a file of their own (networkLogStore.ts) and purged after NETWORK_LOG_KEEP_DAYS (default 14). Read with scripts/export-network-logs.ts.
 */
const LEGION = "akatsuki";
const SERVER_ID = 1304; // Kaisinel (Elyos); see loginDumps.ts
const MAX_PART_BYTES = 8 * 1024 * 1024;
const MAX_PARTS = 2000; // slices of at most 16 MB: far more than a day of play

const bodySchema = z.object({
  clientVersion: z.string().max(40).default(""),
  characterName: z.string().trim().min(1).max(40),
  guild: z.string().trim().min(1).max(60),
  serverId: z.number().int().positive().max(99999),
  gameServer: z.string().trim().max(64).optional(),
  fileName: z.string().trim().min(1).max(120),
  uploadId: z.string().regex(/^[0-9a-f]{32}$/),
  part: z.number().int().min(0).max(MAX_PARTS - 1),
  rawBytes: z.number().int().min(0).max(64 * 1024 * 1024),
  marks: z.array(z.string().max(40)).max(50).optional(),
  data: z.string().min(1), // base64 of a piece of the gzip
});

export async function networkLogRoutes(app: FastifyInstance) {
  app.addHook("onClose", async () => closeNetworkLogs());
  app.post("/api/uploads/network-log", { preHandler: requireCurrentClient, bodyLimit: 12 * 1024 * 1024 }, async (request, reply) => {
    const parsed = bodySchema.safeParse(request.body);
    if (!parsed.success) {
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
    if (data.length < 2 || data[0] !== 0x1f || data[1] !== 0x8b) {
      return reply.status(400).send({ error: "invalid_log" });
    }
    // a part sent again (the first try was cut off) replaces itself
    networkLogDb()
      .prepare(
        `INSERT INTO network_logs (upload_id, part, file_name, client_version, character_name, guild, client_server_id, game_server, ip_hash, raw_bytes, bytes, marks, data)
         VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
         ON CONFLICT (upload_id, part) DO UPDATE SET data = excluded.data, bytes = excluded.bytes, raw_bytes = excluded.raw_bytes,
           character_name = excluded.character_name, marks = excluded.marks`,
      )
      .run(
        p.uploadId, p.part, p.fileName, p.clientVersion, p.characterName, p.guild, p.serverId, p.gameServer ?? null, hashIp(request.ip), p.rawBytes, data.length,
        p.marks?.length ? JSON.stringify(p.marks) : null, data,
      );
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
      purgeNetworkLogs(days);
    } catch (err) {
      console.warn(`network logs: purge failed, next try in six hours: ${err}`);
    }
  };
  purge();
  setInterval(purge, 6 * 3600_000).unref();
}
