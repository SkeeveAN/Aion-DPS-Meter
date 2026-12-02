import { createHash } from "node:crypto";
import { env } from "../env.js";

// The live signal for "can players log in": the maintenance query of NC's platform, the same one the game client sends before it contacts any game server
// (POST mobileappconfig.g.nc.com/MobileAppConfigSdk/app/policy/maintenance). The answer is encrypted, so only its shape is compared:
//  - with is_maintenance_time_required=1 the answer carries the times of the maintenance, with =0 it does not, so during a maintenance the two answers differ;
//  - outside of a maintenance both are the same (seen 2026-12-02: 356/228 bytes during the weekly maintenance, 312/312 right after it ended at 10:00 CET).
// The answer also depends on the game version (an unknown version gets a short "wrong version" answer). When the real answer equals that reference
// the configured version is outdated and the signal is "unknown" instead of a wrong "open".

export type PlatformState = "open" | "maintenance" | "unknown";

export interface PlatformSignal {
  state: PlatformState;
  /** ISO time of the last query, null before the first one. */
  checkedAt: string | null;
  /** ISO time since when the state is the current one (this process has seen it), null when not known yet. */
  since: string | null;
}

type FetchFn = typeof fetch;

const URL_MAINT = "https://mobileappconfig.g.nc.com/MobileAppConfigSdk/app/policy/maintenance";
const PROBE_INTERVAL_MS = 60_000;
const REFERENCE_EVERY_MS = 30 * 60_000;
const MAX_BYTES = 64 * 1024;

export const sha = (b: string) => createHash("sha1").update(b).digest("hex").slice(0, 12);

let current: PlatformSignal = { state: "unknown", checkedAt: null, since: null };
let reference: { at: number; hash: string | null } = { at: 0, hash: null };
let started = false;

export function configured(): boolean {
  return env.NC_APP_ID.length > 0;
}

async function ask(fetchFn: FetchFn, timeRequired: "0" | "1", version: string): Promise<string | null> {
  const body = {
    app_id: env.NC_APP_ID,
    app_version: version,
    platform_type: "1",
    language_code: "en-US",
    time_zone: "+00:00",
    app_config_type_key: "WINDOWS_STEAM",
    check_value: "00:00:00:00:00:00",
    is_maintenance_time_required: timeRequired,
  };
  try {
    const res = await fetchFn(URL_MAINT, {
      method: "POST",
      headers: { "Content-Type": "application/json; charset=utf-8", Accept: "application/json", "User-Agent": `NCMop/3.32.0 (${env.NC_APP_ID}/${version}; Windows; en-US; US)` },
      body: JSON.stringify(body),
      redirect: "manual",
      signal: AbortSignal.timeout(10_000),
    });
    if (!res.ok) {
      return null;
    }
    const text = await res.text();
    return text.length > 0 && text.length <= MAX_BYTES && text.startsWith("{") ? text : null;
  } catch {
    return null;
  }
}

/** The decision from the three answers (the real one with times, the real one without times, the reference of an unknown version). Pure, for the tests. */
export function decide(withTimes: string | null, withoutTimes: string | null, referenceHash: string | null): PlatformState {
  if (withTimes === null || withoutTimes === null) {
    return "unknown";
  }
  if (referenceHash !== null && sha(withTimes) === referenceHash) {
    return "unknown"; // the game version is outdated: the platform answers like it does to a version it does not know
  }
  return withTimes === withoutTimes ? "open" : "maintenance";
}

export async function refreshPlatform(fetchFn: FetchFn = fetch, now = Date.now()): Promise<PlatformSignal> {
  if (!configured()) {
    return current;
  }
  if (now - reference.at > REFERENCE_EVERY_MS) {
    const ref = await ask(fetchFn, "1", "9.9.9");
    reference = { at: now, hash: ref === null ? null : sha(ref) };
  }
  const [a, b] = await Promise.all([ask(fetchFn, "1", env.NC_APP_VERSION), ask(fetchFn, "0", env.NC_APP_VERSION)]);
  const state = decide(a, b, reference.hash);
  current = {
    state,
    checkedAt: new Date(now).toISOString(),
    // only a change this process has seen is a "since"; the first answer after a restart does not say when the state began
    since: current.checkedAt === null ? null : state === current.state ? current.since : new Date(now).toISOString(),
  };
  return current;
}

export function platformSignal(): PlatformSignal | null {
  return configured() ? current : null;
}

export function startPlatformProbe(): void {
  if (started || !configured()) {
    return;
  }
  started = true;
  const tick = () => void refreshPlatform().catch(() => undefined);
  tick();
  setInterval(tick, PROBE_INTERVAL_MS).unref();
}

export function resetPlatform(): void {
  current = { state: "unknown", checkedAt: null, since: null };
  reference = { at: 0, hash: null };
}
