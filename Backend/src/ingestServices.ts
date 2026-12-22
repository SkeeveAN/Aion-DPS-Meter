import { startEnrichSweep, startMatchSweep } from "./ncMatch.js";
import { startNcGateSweep } from "./ncGate.js";
import { startCrowdSweep } from "./crowdResolve.js";
import { startReferenceCheck } from "./ncReference.js";

/** The background runs that talk to NC and write the database: they live with the uploads (in the ingest thread, or in the main thread when it is switched off). */
export function startIngestServices(log: Parameters<typeof startCrowdSweep>[0]): void {
  startMatchSweep();
  startEnrichSweep();
  startNcGateSweep();
  startCrowdSweep(log);
  startReferenceCheck();
}
