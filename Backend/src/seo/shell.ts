import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { assetVersioner, versionHtml } from "../assetVersion.js";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const WEB_ROOT = path.join(__dirname, "..", "..", "..", "Web-Frontend");
const INDEX_PATH = path.join(WEB_ROOT, "index.html");

/** The version of the site's scripts and styles (see assetVersion.ts): part of every address the page template points at. */
export const assetVersion = assetVersioner(WEB_ROOT);

const BANNER_IMAGE = "/images/ui/banner-bg-1920.webp";
// The same picture cropped to its middle 640 px for phones (the banner shows only the middle there): half the bytes before the first paint.
const BANNER_IMAGE_PHONE = "/images/ui/banner-bg-640.webp";
const HEAD_BLOCK = /<!--SEO:HEAD-->[\s\S]*?<!--\/SEO:HEAD-->/;
const APP_MARKER = "<!--SEO:APP-->";

let cachedTemplate: { version: string; html: string } | null = null;

function template(): string {
  const version = assetVersion();
  if (cachedTemplate === null || cachedTemplate.version !== version) {
    cachedTemplate = { version, html: versionHtml(fs.readFileSync(INDEX_PATH, "utf8"), version) };
  }
  return cachedTemplate.html;
}

/**
 * The SPA's index.html doubles as the server-side page template: the default <head> block between
 * the SEO markers is what a crawler sees on "/" and what the client shows before JS runs. Pages that
 * know more (a boss, an instance) swap that block and drop a pre-rendered fragment into <main>.
 */
export function renderShell(options: { head?: string; app?: string; lang?: string; preloadBanner?: boolean } = {}): string {
  let html = template();
  if (options.head !== undefined) {
    html = html.replace(HEAD_BLOCK, options.head);
  }
  if (options.lang) {
    html = html.replace('<html lang="en">', `<html lang="${options.lang}">`);
  }
  if (options.app !== undefined) {
    html = html.replace(APP_MARKER, options.app);
  }
  // The banner picture is asked for early only where it is shown: on the home page.
  if (options.preloadBanner) {
    // The page is already readable from the HTML: the translation module (34 kB) must not compete with the style sheet and the banner picture before the first paint.
    html = html.replace(/ *<link rel="modulepreload" href="\/(?:i18n|locales\/en)\.js(?:\?v=\w+)?" \/>\n/g, "");
    html = html.replace("</head>", `  <link rel="preload" as="image" href="${BANNER_IMAGE_PHONE}" media="(max-width: 560px)" fetchpriority="high" />\n  <link rel="preload" as="image" href="${BANNER_IMAGE}" media="(min-width: 561px)" fetchpriority="high" />\n</head>`);
  }
  // Preview server for the v2 pictures: the page starts with them switched on (see V2 in Web-Frontend/app.js).
  if (process.env.V2_PREVIEW === "1") html = html.replace("</head>", "<script>window.__V2 = true;</script></head>");
  return html;
}
