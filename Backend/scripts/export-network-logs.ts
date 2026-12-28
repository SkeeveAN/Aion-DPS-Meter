/**
 * Writes the network logs (routes/networkLogs.ts) as one .jsonl.gz file each into a folder (the slices appended); a log with a gap in its parts is skipped.
 * Run on the server, then fetch the folder with scp (the files are the client's debug recording, gzipped: gunzip gives aion2-*.jsonl).
 *
 *   node_modules/.bin/tsx scripts/export-network-logs.ts <folder>
 */
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { networkLogDb } from "../src/networkLogStore.js";

const folder = process.argv[2];
if (!folder) {
  console.error("usage: export-network-logs.ts <folder>");
  process.exit(1);
}
mkdirSync(folder, { recursive: true });
type Head = { upload_id: string; last: number; have: number; file_name: string; received_at: string };
const logs = networkLogDb();
const heads = logs
  .prepare(
    `SELECT upload_id, MAX(part) AS last, COUNT(*) AS have, MAX(file_name) AS file_name, MAX(received_at) AS received_at
     FROM network_logs GROUP BY upload_id ORDER BY received_at`,
  )
  .all() as Head[];
const parts = logs.prepare("SELECT data, character_name, marks FROM network_logs WHERE upload_id = ? ORDER BY part");
for (const h of heads) {
  if (h.have !== h.last + 1) {
    console.log(`skipped ${h.file_name} (${h.have} of ${h.last + 1} parts there)`);
    continue;
  }
  const rows = parts.all(h.upload_id) as { data: Buffer; character_name: string; marks: string | null }[];
  const name = [...rows].reverse().find((r) => r.character_name !== "unknown")?.character_name ?? "unknown";
  const marks = [...new Set(rows.flatMap((r) => (r.marks ? (JSON.parse(r.marks) as string[]) : [])))].sort();
  const out = join(folder, `${h.received_at.replace(/[: ]/g, "-")}-${h.file_name}.gz`);
  writeFileSync(out, Buffer.concat(rows.map((r) => r.data)));
  console.log(`${out}  ${(rows.reduce((n, r) => n + r.data.length, 0) / 1048576).toFixed(1)} MB  ${name}: hotkey pressed at ${marks.length ? marks.join(", ") : "-"}`);
}
