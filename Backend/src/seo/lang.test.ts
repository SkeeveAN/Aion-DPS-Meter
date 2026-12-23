import { after, test } from "node:test";
import assert from "node:assert/strict";
import { openTestDb } from "../testDb.js";

const { sqlite } = await openTestDb();
after(() => sqlite.close());

const { splitLang, localizedPaths, URL_LANGS } = await import("./lang.js");
const { buildServer } = await import("../server.js");
const app = await buildServer();
after(() => app.close());

const head = (html: string, re: RegExp) => re.exec(html)?.[1];

test("an address splits into language and the page it is the copy of", () => {
  assert.deepEqual(splitLang("/de/features?x=1").base, "/features?x=1");
  assert.equal(splitLang("/de").base, "/");
  assert.equal(splitLang("/zh-tw/download").lang?.hreflang, "zh-TW");
  // not a language: a boss called "ko" or a page that starts like one stays as it is
  assert.equal(splitLang("/download").lang, null);
  assert.equal(splitLang("/de-luxe/x").lang, null);
});

test("a translated page has its own language, title, canonical address and all its hreflang links", async () => {
  const res = await app.inject({ url: "/de/features" });
  assert.equal(res.statusCode, 200);
  assert.match(res.payload, /<html lang="de">/);
  assert.match(res.payload, /<title>Aion DPS Funktionen/);
  assert.equal(head(res.payload, /<link rel="canonical" href="([^"]*)"/), "https://aiondps.com/de/features");
  const links = [...res.payload.matchAll(/<link rel="alternate" hreflang="([^"]*)" href="([^"]*)"/g)].map((m) => `${m[1]} ${m[2]}`);
  assert.ok(links.includes("en https://aiondps.com/features"));
  assert.ok(links.includes("x-default https://aiondps.com/features"));
  assert.ok(links.includes("de https://aiondps.com/de/features"));
  assert.ok(links.includes("zh-TW https://aiondps.com/zh-tw/features"));
  assert.ok(links.includes("pt-BR https://aiondps.com/pt/features"));
  assert.equal(links.length, 2 + URL_LANGS.length);
});

test("the English address lists the translations, the home page of a language is /de", async () => {
  const en = await app.inject({ url: "/features" });
  assert.match(en.payload, /<html lang="en">/);
  assert.match(en.payload, /hreflang="de" href="https:\/\/aiondps.com\/de\/features"/);
  const home = await app.inject({ url: "/ja" });
  assert.equal(home.statusCode, 200);
  assert.match(home.payload, /<html lang="ja">/);
  assert.equal(head(home.payload, /<link rel="canonical" href="([^"]*)"/), "https://aiondps.com/ja");
});

test("the about page exists in every language, with one h1, its own meta and a sitemap entry", async () => {
  const en = await app.inject({ url: "/about" });
  assert.equal(en.statusCode, 200);
  assert.equal([...en.payload.matchAll(/<h1[ >]/g)].length, 1);
  assert.match(en.payload, /MIT License/);
  const de = await app.inject({ url: "/de/about" });
  assert.equal(de.statusCode, 200);
  assert.match(de.payload, /<title>Über Aion DPS/);
  assert.equal(head(de.payload, /<link rel="canonical" href="([^"]*)"/), "https://aiondps.com/de/about");
  const sitemap = await app.inject({ url: "/sitemap.xml" });
  assert.ok(sitemap.payload.includes("<loc>https://aiondps.com/about</loc>"));
  assert.ok(sitemap.payload.includes("<loc>https://aiondps.com/ko/about</loc>"));
});

test("a page without translation shows the language in the browser but keeps the English canonical address", async () => {
  const res = await app.inject({ url: "/fr/privacy" });
  assert.equal(res.statusCode, 200);
  assert.match(res.payload, /<html lang="fr">/);
  assert.equal(head(res.payload, /<link rel="canonical" href="([^"]*)"/), "https://aiondps.com/privacy");
  assert.doesNotMatch(res.payload, /hreflang=/);
});

test("the secret page and the old redirects exist only without a language prefix; unknown pages are a 404", async () => {
  assert.equal((await app.inject({ url: "/de/p/whatever" })).statusCode, 404);
  assert.equal((await app.inject({ url: "/de/aion2/instances" })).statusCode, 404);
  assert.equal((await app.inject({ url: "/de/does-not-exist" })).statusCode, 404);
});

test("the sitemap lists every translated address", async () => {
  const res = await app.inject({ url: "/sitemap.xml" });
  for (const p of localizedPaths()) {
    assert.ok(res.payload.includes(`<loc>https://aiondps.com${p}</loc>`), p);
  }
  assert.ok(localizedPaths().length >= 6 * URL_LANGS.length - 6, "six pages in nine languages");
});
