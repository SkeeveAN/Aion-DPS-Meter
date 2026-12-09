import { after, test } from "node:test";
import assert from "node:assert/strict";
import { mkdtempSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

// DATABASE_PATH must be set before db/client.ts is first imported (see matching/merge.test.ts); the child process opens the same file.
process.env.DATABASE_PATH = path.join(mkdtempSync(path.join(tmpdir(), "dpsmeter-statsservice-test-")), "test.sqlite");
process.env.ARCHIVE_DATABASE_PATH = path.join(path.dirname(process.env.DATABASE_PATH), "archive.sqlite");

const { migrate } = await import("drizzle-orm/better-sqlite3/migrator");
const { db, sqlite } = await import("./db/client.js");
migrate(db, { migrationsFolder: path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "drizzle") });
const { currentMetricsText, currentStats, refreshStats, startStatsService, stopStatsService } = await import("./stats/statsService.js");

after(async () => {
  await stopStatsService();
  sqlite.close();
});

test("the metrics are empty before the first count and filled after it, and the backend's own timers keep running meanwhile", async () => {
  assert.equal(currentMetricsText(), "", "nothing counted yet: an empty answer instead of a wait");
  let ticks = 0;
  const ticker = setInterval(() => ticks++, 1);
  startStatsService();
  refreshStats(); // the first count would wait 20 seconds
  const stats = await currentStats();
  clearInterval(ticker);
  assert.equal(typeof stats.players, "number");
  assert.ok(ticks > 0, "timers ran while the child counted");
  const text = currentMetricsText();
  assert.match(text, /^# HELP aiondps_players /m);
  assert.match(text, /^aiondps_database_size_bytes \d+$/m);
  assert.match(text, /^aiondps_nc_requests_last_hour -?\d+$/m);
});
