/**
 * Writes the complete network logs (routes/networkLogs.ts) as one .jsonl.gz file each into a folder; a log whose parts are not all there yet is skipped.
 * Run on the server, then fetch the folder with scp (the files are the client's debug recording, gzipped: gunzip gives aion2-*.jsonl).
 *
 *   node_modules/.bin/tsx scripts/export-network-logs.ts <folder>
 */
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { sqlite } from "../src/db/client.js";

const folder = process.argv[2];
if (!folder) {
  console.error("usage: export-network-logs.ts <folder>");
  process.exit(1);
}
mkdirSync(folder, { recursive: true });
type Head = { upload_id: string; parts: number; have: number; file_name: string; character_name: string; received_at: string; marks: string | null };
const heads = sqlite
  .prepare(
    `SELECT upload_id, MAX(parts) AS parts, COUNT(*) AS have, MAX(file_name) AS file_name, MAX(character_name) AS character_name, MAX(received_at) AS received_at, MAX(marks) AS marks
     FROM network_logs GROUP BY upload_id ORDER BY received_at`,
  )
  .all() as Head[];
const parts = sqlite.prepare("SELECT data FROM network_logs WHERE upload_id = ? ORDER BY part");
for (const h of heads) {
  if (h.have !== h.parts) {
    console.log(`skipped ${h.file_name} (${h.have}/${h.parts} parts)`);
    continue;
  }
  const buffers = (parts.all(h.upload_id) as { data: Buffer }[]).map((r) => r.data);
  const out = join(folder, `${h.received_at.replace(/[: ]/g, "-")}-${h.file_name}.gz`);
  writeFileSync(out, Buffer.concat(buffers));
  console.log(`${h.character_name}: hotkey pressed at ${h.marks ? (JSON.parse(h.marks) as string[]).join(", ") : "-"}`);
  console.log(`${out}  ${(buffers.reduce((n, b) => n + b.length, 0) / 1048576).toFixed(1)} MB`);
}
