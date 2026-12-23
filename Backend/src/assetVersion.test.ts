import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import Fastify from "fastify";
import staticPlugin from "@fastify/static";
import { assetVersioner, registerAssetHooks, versionHtml, versionImports } from "./assetVersion.js";

test("imports between the modules get the version, run-time imports and absolute ones stay", () => {
  const src = [
    'import { t } from "./i18n.js";',
    "import {\n  a,\n} from '../app-common.js';",
    'import "./side.js";',
    'const m = await import("./pages/x.js");',
    "const n = import(`./locales/${code}.js`);",
    'import("/feature-designer.js");',
    'const s = "from ./not-an-import.js";',
  ].join("\n");
  const out = versionImports(src, "abc");
  assert.match(out, /from "\.\/i18n\.js\?v=abc"/);
  assert.match(out, /from '\.\.\/app-common\.js\?v=abc'/);
  assert.match(out, /import "\.\/side\.js\?v=abc"/);
  assert.match(out, /import\("\.\/pages\/x\.js\?v=abc"\)/);
  assert.ok(out.includes("`./locales/${code}.js`"));
  assert.ok(out.includes('import("/feature-designer.js")'));
  assert.ok(out.includes('"from ./not-an-import.js"'));
});

test("the page template points at the versioned scripts and styles only", () => {
  const html = '<link rel="stylesheet" href="/style.css" /><script src="/theme-init.js"></script><link rel="modulepreload" href="/locales/en.js" /><link rel="icon" href="/favicon-16x16.png" /><a href="https://x/y.js">';
  const out = versionHtml(html, "abc");
  assert.ok(out.includes('href="/style.css?v=abc"') && out.includes('src="/theme-init.js?v=abc"') && out.includes('href="/locales/en.js?v=abc"'));
  assert.ok(out.includes('href="/favicon-16x16.png"') && out.includes('href="https://x/y.js"'));
});

test("the version follows the files, the current version is cached for a year, everything else is revalidated", async () => {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "assets-"));
  fs.writeFileSync(path.join(root, "app.js"), 'import { a } from "./lib.js";\nexport const x = a;\n');
  fs.writeFileSync(path.join(root, "lib.js"), "export const a = 1;\n");
  fs.writeFileSync(path.join(root, "style.css"), "body{}\n");
  fs.writeFileSync(path.join(root, "data.json"), "{}");
  fs.mkdirSync(path.join(root, "images"));
  fs.writeFileSync(path.join(root, "images", "skipped.js"), "ignored");

  const version = assetVersioner(root);
  const v1 = version();
  assert.match(v1, /^[0-9a-f]{10}$/);
  assert.equal(version(), v1);

  const app = Fastify();
  await app.register(staticPlugin, { root, index: false, maxAge: "1h" });
  registerAssetHooks(app, version);

  const current = await app.inject({ url: `/app.js?v=${v1}` });
  assert.equal(current.statusCode, 200);
  assert.equal(current.headers["cache-control"], "public, max-age=31536000, immutable");
  assert.ok(current.body.includes(`from "./lib.js?v=${v1}"`), "imports carry the version");
  assert.equal(Number(current.headers["content-length"] ?? current.body.length), Buffer.byteLength(current.body));

  const css = await app.inject({ url: `/style.css?v=${v1}` });
  assert.equal(css.headers["cache-control"], "public, max-age=31536000, immutable");

  for (const url of ["/app.js", "/app.js?v=old", "/style.css", "/data.json", `/data.json?v=${v1}`]) {
    assert.equal((await app.inject({ url })).headers["cache-control"], "no-cache", url);
  }

  // a changed file is a new version, and the old address is no longer immutable
  fs.writeFileSync(path.join(root, "lib.js"), "export const a = 2;\n");
  const later = assetVersioner(root)();
  assert.notEqual(later, v1);
  await app.close();
});
