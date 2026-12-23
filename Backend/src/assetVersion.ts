import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import type { FastifyInstance } from "fastify";

// The site's own scripts and styles carry a version in their address (/app.js?v=3f2a9c1b04): a short hash of the files themselves,
// so it changes exactly when a file does and never has to be bumped by hand. An address with the current version never changes its
// content, so the browser may keep it for a year (immutable) and stops asking after every page; an address without a version, or with an
// old one, is still answered but must be revalidated as before.

const SKIP_DIRS = new Set(["images", "icons", "og", "node_modules"]);
const CHECK_EVERY_MS = 5000;

function listAssets(root: string, dir = ""): string[] {
  const out: string[] = [];
  for (const entry of fs.readdirSync(path.join(root, dir), { withFileTypes: true })) {
    if (entry.isDirectory()) {
      if (!SKIP_DIRS.has(entry.name)) out.push(...listAssets(root, path.join(dir, entry.name)));
    } else if (/\.(js|css)$/.test(entry.name)) {
      out.push(path.join(dir, entry.name));
    }
  }
  return out.sort();
}

/** Keeps the version of one web root: recomputed only when a file's size or modification time changed (checked at most every few seconds). */
export function assetVersioner(root: string) {
  let signature = "";
  let version = "";
  let checkedAt = 0;
  return (): string => {
    const now = Date.now();
    if (version && now - checkedAt < CHECK_EVERY_MS) return version;
    checkedAt = now;
    const files = listAssets(root);
    const sig = files.map((f) => { const s = fs.statSync(path.join(root, f)); return `${f}:${s.size}:${s.mtimeMs}`; }).join("|");
    if (sig !== signature || !version) {
      const hash = crypto.createHash("sha256");
      for (const f of files) hash.update(f).update("\0").update(fs.readFileSync(path.join(root, f)));
      version = hash.digest("hex").slice(0, 10);
      signature = sig;
    }
    return version;
  };
}

// The imports between the modules ("./i18n.js", "../app-common.js", import("./x.js")) get the same version as the file that holds them, so one page
// load only ever sees one generation of the code. Imports built at run time take it from import.meta.url instead (see app-common.js, i18n.js).
const IMPORT = /(\bfrom\s*|\bimport\s*\(\s*|\bimport\s+)(["'])(\.{1,2}\/[^"'?]+\.js)\2/g;
export function versionImports(source: string, version: string): string {
  return source.replace(IMPORT, (_m, lead: string, quote: string, spec: string) => `${lead}${quote}${spec}?v=${version}${quote}`);
}

/** The script and stylesheet addresses of the page template. */
const HTML_ASSET = /\b(href|src)="(\/[^"?]+\.(?:js|css))"/g;
export function versionHtml(html: string, version: string): string {
  return html.replace(HTML_ASSET, (_m, attr: string, url: string) => `${attr}="${url}?v=${version}"`);
}

const ONE_YEAR = "public, max-age=31536000, immutable";

/** Hooks for the static file plugin: versions the imports inside the scripts and sets the cache headers of scripts, styles and data files. */
export function registerAssetHooks(app: FastifyInstance, version: () => string): void {
  app.addHook("onSend", async (request, reply, payload) => {
    const [pathname, query = ""] = request.url.split("?");
    if (reply.statusCode !== 200 || request.url.startsWith("/api/") || !/\.(js|css|json)$/.test(pathname!)) {
      return payload;
    }
    const current = version();
    const immutable = /\.(js|css)$/.test(pathname!) && new URLSearchParams(query).get("v") === current;
    reply.header("cache-control", immutable ? ONE_YEAR : "no-cache");
    if (!pathname!.endsWith(".js") || payload === null || payload === undefined) {
      return payload;
    }
    // @fastify/static answers with a stream; the module is small, read it and give the versioned text back.
    let source: string;
    if (typeof payload === "string") source = payload;
    else if (Buffer.isBuffer(payload)) source = payload.toString("utf8");
    else {
      const chunks: Buffer[] = [];
      for await (const chunk of payload as AsyncIterable<Buffer | string>) chunks.push(Buffer.from(chunk));
      source = Buffer.concat(chunks).toString("utf8");
    }
    reply.removeHeader("content-length");
    return versionImports(source, current);
  });
}
