import { privateStats } from "./collect.js";
import { sqlite } from "../db/client.js";

// Runs as a child process of its own (started by statsService.ts), prints the counted numbers as one line of JSON and ends. The counting over the whole database takes
// seconds, on a cold disk after a restart half a minute: in the backend's own process it stopped every request meanwhile.
try {
  process.stdout.write(`${JSON.stringify(privateStats())}\n`);
  sqlite.close();
  process.exit(0);
} catch (error) {
  console.error("statistics count failed:", error instanceof Error ? error.message : String(error));
  process.exit(1);
}
