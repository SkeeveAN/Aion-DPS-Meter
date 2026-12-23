// Clean shutdown: SIGTERM/SIGINT end the server in a fixed order (stop taking requests, end the helper threads and the counting child, flush the log of the
// database into its file) instead of being cut off in the middle of a write. A second signal or the time limit ends the process at once.
type Step = { name: string; run: () => unknown | Promise<unknown> };
type Log = { info: (o: object, m: string) => void; error: (o: object, m: string) => void };

export function createShutdown(opts: { steps: Step[]; log: Log; exit: (code: number) => void; timeoutMs?: number }): (reason: string) => Promise<void> {
  let running = false;
  return async (reason: string) => {
    if (running) {
      opts.log.error({ reason }, "second stop signal, ending now");
      opts.exit(1);
      return;
    }
    running = true;
    opts.log.info({ reason }, "shutting down");
    const limit = setTimeout(() => {
      opts.log.error({}, "shutdown took too long, ending now");
      opts.exit(1);
    }, opts.timeoutMs ?? 20_000);
    limit.unref();
    let failed = false;
    for (const step of opts.steps) {
      try {
        await step.run();
      } catch (err) {
        failed = true;
        opts.log.error({ err: String(err), step: step.name }, "shutdown step failed");
      }
    }
    clearTimeout(limit);
    opts.log.info({}, "shutdown done");
    opts.exit(failed ? 1 : 0);
  };
}
