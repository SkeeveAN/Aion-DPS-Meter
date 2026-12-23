import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "../testDb.js";

const { sqlite } = await openTestDb();
after(() => sqlite.close());

const { buildServer } = await import("../server.js");
const app = await buildServer();
after(() => app.close());

test("the home page carries its banner picture in the HTML, loaded with priority, and is the only one that preloads it", async () => {
  const home = (await app.inject({ url: "/" })).payload;
  assert.match(home, /<img class="home-banner-bgimg is-on" src="\/images\/ui\/banner-bg-1920\.webp"[^>]*fetchpriority="high"/);
  assert.match(home, /<source media="\(max-width: 560px\)" srcset="\/images\/ui\/banner-bg-640\.webp">/, "phones get the cropped picture");
  assert.match(home, /<link rel="preload" as="image" href="\/images\/ui\/banner-bg-1920\.webp" media="\(min-width: 561px\)" fetchpriority="high"/);
  assert.match(home, /<link rel="preload" as="image" href="\/images\/ui\/banner-bg-640\.webp" media="\(max-width: 560px\)" fetchpriority="high"/);
  assert.ok(!home.includes('rel="modulepreload"'), "the translation modules do not compete with the first paint");
  assert.equal(home.match(/<h1[ >]/g)?.length, 1, "exactly one h1");
  // the banner comes first, the fragment of the page (hidden once the app runs) after it; headings go h1, h2, h3 without a gap
  assert.ok(home.indexOf("data-ssr-banner") < home.indexOf('<div data-ssr="/">'));
  assert.ok(!/<h[34]/.test(home.slice(home.indexOf("data-ssr="), home.indexOf("What it does"))) && !/<h4/.test(home), "no heading level is skipped");
  for (const url of ["/features", "/de/features", "/download"]) {
    const page = (await app.inject({ url })).payload;
    assert.ok(!page.includes('rel="preload" as="image"'), `${url} has no banner preload`);
    assert.ok(!page.includes("data-ssr-banner"), `${url} has no banner`);
  }
});

test("under a language address the banner texts are in that language", async () => {
  const de = (await app.inject({ url: "/de" })).payload;
  assert.match(de, /home-banner-tag">Aion DPS - deine kostenlose/);
});
