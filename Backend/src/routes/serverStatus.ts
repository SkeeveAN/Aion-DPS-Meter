import type { FastifyInstance } from "fastify";
import { liveStatus, statusSnapshot } from "../status/serverStatus.js";
import { maintenanceNotice } from "../status/maintenance.js";

export async function serverStatusRoutes(app: FastifyInstance) {
  app.get("/api/server-status", async (_request, reply) => {
    reply.header("Cache-Control", "public, max-age=30");
    return statusSnapshot();
  });
  // The small answer for the desktop client: can players log in right now, plus the announced maintenance window. No identifiers go in, none come out.
  app.get("/api/server-status/live", async (_request, reply) => {
    reply.header("Cache-Control", "public, max-age=30");
    const live = liveStatus();
    const m = maintenanceNotice();
    return {
      state: live.state,
      source: live.source,
      since: live.since,
      checkedAt: live.checkedAt,
      maintenance: m ? { state: m.state, start: new Date(m.start).toISOString(), end: new Date(m.end).toISOString() } : null,
    };
  });
}
