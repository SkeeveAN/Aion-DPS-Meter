// Smoke test of the website in a real browser: starts the backend on a free port with an empty, freshly migrated
// database (nothing of 4000/4001 is touched), opens the main pages and checks that none of them
//   - logs a console error or throws,
//   - is wider than a 390 px phone screen,
//   - lacks exactly one <h1> (pages where the h1 is not wanted yet are listed in NO_H1),
//   - shows "undefined", "NaN", "[object Object]" or a raw id such as "Title 39000063".
// Run: pnpm web-smoke   (needs a browser once: pnpm exec playwright install chromium; CHROME_PATH uses an installed one)
import { chromium } from "playwright";
import { openTestDb } from "../src/testDb.js";

process.env.NODE_ENV = "test";
process.env.INGEST_THREAD = "0";
process.env.READ_THREADS = "0";
const { sqlite } = await openTestDb();
const { buildServer } = await import("../src/server.js");
const app = await buildServer();
await app.listen({ port: 0, host: "127.0.0.1" });
const origin = `http://127.0.0.1:${(app.server.address() as { port: number }).port}`;

const PAGES: string[] = ["/", "/features", "/download", "/instances", "/stats", "/legions", "/aion-2-dps-meter", "/how-it-works", "/privacy", "/terms", "/feedback", "/about", "/changelog", "/twitch-drops", "/de/features", "/de/about", "/status", "/search"];
// More paths for a one-off run: WEB_SMOKE_EXTRA=/legions/some-slug,/encounters/123,/bosses/atiel/statistics pnpm web-smoke (the database is empty, so data pages show their empty state).
PAGES.push(...(process.env.WEB_SMOKE_EXTRA ?? "").split(",").filter(Boolean));
// Pages that still have no <h1> (they are not part of the accessibility work yet).
const NO_H1 = new Set(["/changelog", "/twitch-drops", "/status", "/search"]);
const BAD_TEXT = /\bundefined\b|\bNaN\b|\[object Object\]|\b(Title|Boss|Item|Instance|Player) \d{4,}\b/;

const failures: string[] = [];
const browser = await chromium.launch({ executablePath: process.env.CHROME_PATH || undefined });
try {
  for (const [name, viewport] of [["desktop", { width: 1280, height: 900 }], ["phone", { width: 390, height: 844 }]] as const) {
    const context = await browser.newContext({ viewport, reducedMotion: "reduce" });
    // Everything outside the test server (GitHub's star count, fonts, ...) is answered with an empty reply: no network needed, no rate limit.
    await context.route((url) => url.origin !== origin, (route) => route.fulfill({ status: 200, contentType: "application/json", body: "{}" }));
    for (const path of PAGES) {
      const page = await context.newPage();
      const problems: string[] = [];
      page.on("console", (m) => m.type() === "error" && problems.push(`console error: ${m.text()}`));
      page.on("pageerror", (e) => problems.push(`script error: ${e.message}`));
      page.on("response", (r) => r.url().startsWith(origin) && r.status() >= 400 && problems.push(`${r.status()} ${r.url()}`));
      await page.goto(origin + path, { waitUntil: "networkidle" });
      await page.waitForTimeout(500);
      const seen = await page.evaluate(() => ({
        h1: document.querySelectorAll("h1").length,
        overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
        text: document.body.innerText,
      }));
      if (!NO_H1.has(path) && seen.h1 !== 1) {
        problems.push(`${seen.h1} <h1> instead of exactly one`);
      }
      if (name === "phone" && seen.overflow > 1) {
        problems.push(`${seen.overflow} px wider than the screen`);
      }
      const bad = BAD_TEXT.exec(seen.text);
      if (bad) {
        problems.push(`shows "${bad[0]}"`);
      }
      for (const p of problems) {
        failures.push(`${name} ${path}: ${p}`);
      }
      console.log(`${problems.length === 0 ? "ok  " : "FAIL"} ${name} ${path}`);
      await page.close();
    }
    await context.close();
  }

  // A profile is fetched again from NC only for a person: opening the page asks for nothing (crawlers run the scripts too), the first move of the mouse does, and
  // the page then shows the new data by itself, on the tab and at the place the reader was at.
  const { db } = await import("../src/db/client.js");
  const { playerNcCharacter, players, servers } = await import("../src/db/schema.js");
  const { forwardViewsTo } = await import("../src/portraitService.js");
  const serverId = db.insert(servers).values({ fingerprint: "aion2:smoke", displayName: "Europe - Kaisinel" }).returning().get().id;
  const player = db.insert(players).values({ name: "Smoketest", nameNormalized: "smoketest", serverId, slug: "smoketest-kaisinel", guild: "Before" }).returning().get();
  let asked = 0;
  forwardViewsTo((key) => {
    asked++;
    setTimeout(() => {
      db.insert(playerNcCharacter).values({ playerId: key.playerId, status: "ok", fetchedAt: Date.now(), nextTryAt: Date.now() + 1e7 }).run();
      db.update(players).set({ guild: "After" }).run();
    }, 1500);
    return true;
  });
  const page = await browser.newPage();
  const problems: string[] = [];
  page.on("pageerror", (e) => problems.push(`script error: ${e.message}`));
  const posts: string[] = [];
  page.on("request", (r) => r.method() === "POST" && posts.push(r.url()));
  await page.goto(`${origin}/players/${player.slug}`, { waitUntil: "networkidle" });
  await page.evaluate(() => {
    window.scrollTo(0, 50);
    document.body.dispatchEvent(new PointerEvent("pointermove", { bubbles: true }));
    document.body.click();
  });
  await page.waitForTimeout(1000);
  if (posts.length > 0 || asked > 0) {
    problems.push("a profile that is only loaded is fetched from NC");
  }
  await page.mouse.move(200, 300);
  await page.getByText("After").first().waitFor({ timeout: 8000 }).catch(() => problems.push("the new data did not appear by itself"));
  await page.mouse.move(300, 200);
  await page.waitForTimeout(500);
  if (asked !== 1 || posts.length !== 1) {
    problems.push(`asked NC ${asked} times with ${posts.length} signals instead of once`);
  }
  failures.push(...problems.map((p) => `profile refresh: ${p}`));
  console.log(`${problems.length === 0 ? "ok  " : "FAIL"} profile refresh`);
  forwardViewsTo(null);
} finally {
  await browser.close();
  await app.close();
  sqlite.close();
}
if (failures.length > 0) {
  console.error(`\n${failures.length} problem(s):\n${failures.map((f) => `  ${f}`).join("\n")}`);
  process.exit(1);
}
console.log("\nweb smoke test passed");
process.exit(0);
