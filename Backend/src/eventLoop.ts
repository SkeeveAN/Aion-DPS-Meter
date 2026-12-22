/**
 * Lets the event loop run one turn: waiting timers, sockets and the clean-up of native objects (better-sqlite3 statements, ...) get their turn.
 *
 * Filing one crowded world boss upload (1,300+ players) is a synchronous job of seconds, and several of them in a row only chained by promises
 * never let the loop turn (promise callbacks run before it does). Measured on 2.11.2026 with such a fight: without a turn in between, every filing kept
 * about 85 MB of native memory until the process was killed (5.8 GB), and the site did not answer meanwhile; with one `setImmediate` between two
 * filings the memory stayed flat at 430 MB.
 */
export const yieldToEventLoop = (): Promise<void> => new Promise((resolve) => setImmediate(resolve));

/** Writes one line whenever the event loop stood still for 200 ms or more (it answers every visitor, so each stop is a slow page for all of them): with the "slow sql" lines it shows what held it. */
export function watchEventLoop(log: (line: string) => void, thresholdMs = 200): NodeJS.Timeout {
  let last = Date.now();
  const timer = setInterval(() => {
    const now = Date.now();
    const stalled = now - last - 50;
    last = now;
    if (stalled >= thresholdMs) {
      log(JSON.stringify({ level: 40, msg: "event loop stalled", ms: stalled }));
    }
  }, 50);
  timer.unref();
  return timer;
}
