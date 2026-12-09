import { parentPort } from "node:worker_threads";
import { privateStats } from "./collect.js";

// Runs in its own thread with its own connection to the database (opened by db/client.ts when collect.ts is imported): the counting over the whole
// database can take seconds, on a cold disk after a restart half a minute, and in the main thread it stopped every request meanwhile.
parentPort?.on("message", () => {
  try {
    parentPort?.postMessage({ ok: true, stats: privateStats() });
  } catch (error) {
    parentPort?.postMessage({ ok: false, error: error instanceof Error ? error.message : String(error) });
  }
});
