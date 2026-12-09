// Run by the deploy (deploy/install-backend.sh) shortly before the restart, with idle I/O priority while the old backend still answers: building the server once reads
// every source file and module the real start needs, so they sit in the file cache when the new backend starts (a cold start read them one by one at 200 IOPS,
// 20 seconds and more of "502" after a deploy). Nothing is started: no port, no sweeps.
const { buildServer } = await import("./server.js");
const app = await buildServer();
await app.close();
process.exit(0);
