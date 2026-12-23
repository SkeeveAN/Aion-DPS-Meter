// The query string of the public GET routes, read in one place. Each route names the parameters it takes as a zod schema built from the fields below; a value that
// does not fit answers 400 { error: <code> } the same way everywhere. The defaults and the clamping are those the routes had when they parsed the strings by hand.
import { z } from "zod";
import type { FastifyInstance, FastifyReply } from "fastify";
import { DEFAULT_GAME, isGame, type Game } from "./constants.js";

const MAX_VALUE_LENGTH = 512;
const MAX_PARAMS = 40;

/** A number from the text that is clamped into [min, max]; anything that is not a number (or 0) is the default. */
export const clampedInt = (fallback: number, min: number, max: number) =>
  z
    .string()
    .optional()
    .transform((v) => Math.min(Math.max(Number(v ?? fallback) || fallback, min), max));

/** "limit": how many rows. */
export const limitField = (fallback: number, max: number) => clampedInt(fallback, 1, max);

/** The game, the default when it is not given. */
export const gameField = z
  .string()
  .optional()
  .refine((v) => v === undefined || isGame(v), { message: "invalid_game" })
  .transform((v): Game => (v ?? DEFAULT_GAME) as Game);

/** An optional whole number (a server's id ...); text that is not one answers with the given code. */
export const optionalIntField = (code: string) =>
  z
    .string()
    .optional()
    .refine((v) => v === undefined || Number.isInteger(Number(v)), { message: code })
    .transform((v) => (v === undefined ? undefined : Number(v)));

/** Free text that is passed on (lang, mode, gear, q ...); only its presence and size are checked here, the route knows what it accepts. */
export const textField = z.string().max(MAX_VALUE_LENGTH).optional();

/** Reads the query with the schema; on a bad value it answers 400 { error: code } and returns null (the route just returns). */
export function readQuery<S extends z.ZodType>(schema: S, query: unknown, reply: FastifyReply): z.output<S> | null {
  const parsed = schema.safeParse(query ?? {});
  if (parsed.success) {
    return parsed.data;
  }
  reply.status(400).send({ error: parsed.error.issues[0]?.message || "invalid_query" });
  return null;
}

/**
 * Every /api GET: a parameter given twice (?limit=1&limit=2 arrives as a list), a nested one, an enormous value or a flood of parameters is a 400 before any route
 * looks at it. The routes can rely on every value being one short string.
 */
export function registerQueryGuard(app: FastifyInstance): void {
  app.addHook("onRequest", async (request, reply) => {
    if (request.method !== "GET" || !request.url.startsWith("/api/")) {
      return undefined;
    }
    const entries = Object.entries(request.query as Record<string, unknown>);
    if (entries.length > MAX_PARAMS || entries.some(([, v]) => typeof v !== "string" || v.length > MAX_VALUE_LENGTH)) {
      return reply.status(400).send({ error: "invalid_query" });
    }
    return undefined;
  });
}
