import type { FastifyReply, FastifyRequest } from "fastify";
import { pageCacheVersion } from "./seo/cache.js";

// Route options for a GET that answers JSON and is the same for everyone: the 200 answer is kept for a short time under its address and sent again
// without running the route (the boss leaderboards took 300 ms of queries per visit). An accepted upload drops all of it (pageCacheVersion).
const answers = new Map<string, { body: string; at: number; version: number }>();
const MAX_ANSWERS = 1000;
const MAX_URL = 300;

export function jsonAnswerCache(ttlMs: number) {
  return {
    preHandler: async (request: FastifyRequest, reply: FastifyReply) => {
      const hit = answers.get(request.url);
      if (hit && hit.version === pageCacheVersion() && Date.now() - hit.at < ttlMs) {
        reply.header("X-Answer-Cache", "hit").type("application/json; charset=utf-8").send(hit.body);
        return reply;
      }
      return undefined;
    },
    onSend: async (request: FastifyRequest, reply: FastifyReply, payload: unknown) => {
      if (reply.statusCode === 200 && typeof payload === "string" && reply.getHeader("X-Answer-Cache") === undefined && request.url.length <= MAX_URL) {
        if (answers.size >= MAX_ANSWERS) {
          answers.clear();
        }
        answers.set(request.url, { body: payload, at: Date.now(), version: pageCacheVersion() });
      }
      return payload;
    },
  };
}
