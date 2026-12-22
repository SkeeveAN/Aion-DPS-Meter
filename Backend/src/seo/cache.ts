// In-memory cache for rendered page shells, the sitemap and the figures of the statistics pages. Small site, single process: a Map with
// per-entry expiry is all that's needed. An accepted upload only marks the entries stale: the next visitor gets the previous value at once and
// the entry is rebuilt right after (a rebuild costs up to a second, which no visitor should wait for after every upload). A value older than
// MAX_STALE_MS is never served, its visitor waits for the rebuild like before.
type Entry = { value: string; expiresAt: number; builtAt: number; stale: boolean; refreshing: boolean };
const entries = new Map<string, Entry>();
const MAX_ENTRIES = 2000;
const MAX_STALE_MS = 10 * 60_000;

function store(key: string, ttlMs: number, value: string, now: number): Entry {
  if (entries.size >= MAX_ENTRIES && !entries.has(key)) {
    entries.clear();
  }
  const entry: Entry = { value, expiresAt: now + ttlMs, builtAt: now, stale: false, refreshing: false };
  entries.set(key, entry);
  return entry;
}

export function cached(key: string, ttlMs: number, compute: () => string): string {
  const hit = entries.get(key);
  const now = Date.now();
  if (hit && hit.expiresAt > now && !hit.stale) {
    return hit.value;
  }
  if (hit && now - hit.builtAt < MAX_STALE_MS) {
    if (!hit.refreshing) {
      hit.refreshing = true;
      setImmediate(() => {
        try {
          store(key, ttlMs, compute(), Date.now());
        } catch {
          hit.refreshing = false; // the next visitor tries again
        }
      });
    }
    return hit.value;
  }
  return store(key, ttlMs, compute(), now).value;
}

// Rendered preview pictures (seo/ogEncounter.ts). Same rules; a miss that computes null is not remembered.
const bufferEntries = new Map<string, { value: Buffer; expiresAt: number }>();
const MAX_BUFFER_ENTRIES = 300;

export function cachedBuffer(key: string, ttlMs: number, compute: () => Buffer | null): Buffer | null {
  const hit = bufferEntries.get(key);
  const now = Date.now();
  if (hit && hit.expiresAt > now) {
    return hit.value;
  }
  const value = compute();
  if (!value) {
    return null;
  }
  if (bufferEntries.size >= MAX_BUFFER_ENTRIES) {
    bufferEntries.clear();
  }
  bufferEntries.set(key, { value, expiresAt: now + ttlMs });
  return value;
}

let version = 0;
/** Changes with every accepted upload: whatever was kept under an older number is out of date. */
export const pageCacheVersion = (): number => version;

const clearListeners: (() => void)[] = [];
/** Called after every clearPageCache (the read threads keep caches of their own). */
export const onPageCacheClear = (listener: () => void): number => clearListeners.push(listener);

/** `propagate` false: the clear came from another thread, which already told the others. */
export function clearPageCache(propagate = true): void {
  version += 1;
  if (propagate) {
    for (const listener of clearListeners) {
      listener();
    }
  }
  for (const entry of entries.values()) {
    entry.stale = true;
  }
  bufferEntries.clear();
}

/** Drops everything at once (tests, and anything that must never be served stale). */
export function dropPageCache(): void {
  version += 1;
  entries.clear();
  bufferEntries.clear();
}
