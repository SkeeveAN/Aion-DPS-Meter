import { env } from "../env.js";
import { escapeHtml } from "./html.js";

export const SITE_NAME = "Aion DPS";
// ?v= busts Discord/Slack/etc link-preview caches, which key on the exact image URL and otherwise
// keep showing a stale image indefinitely. Bump it whenever og/default.png changes.
/** Languages of the website (BCP 47), the same in every structured-data block. */
const SITE_LANGUAGES = ["en", "de", "fr", "es", "ru", "zh-CN", "zh-TW", "pt-BR", "ja", "ko"];
export const DEFAULT_OG_IMAGE = "/og/default.png?v=20261018f";

export interface PageMeta {
  title: string;
  description: string;
  /** Path (with query if it matters) that is the canonical address of this page. */
  canonicalPath: string;
  noindex?: boolean;
  /** Path of the preview image (Discord, Slack, X ...); the site-wide default when absent. */
  ogImage?: string;
  ogImageAlt?: string;
  /** Pixel size of ogImage when known; lets Discord/Slack lay the card out before the image has loaded. */
  ogImageSize?: { width: number; height: number };
  /** "summary" shows a small square image next to the text (class emblems), the default a wide banner. */
  twitterCard?: "summary" | "summary_large_image";
  ogType?: "website" | "article" | "profile";
  jsonLd?: object[];
  /** Language versions of this page (hreflang + path), set by seo/lang.ts for the translated pages. */
  alternates?: { hreflang: string; path: string }[];
  /** Language of the page under a language address (the locale code of Web-Frontend/locales). */
  htmlLang?: string;
  ogLocale?: string;
}

/** Everything between the SEO:HEAD markers of Web-Frontend/index.html - see seo/shell.ts. */
export function renderHead(meta: PageMeta): string {
  const canonical = env.BASE_URL + meta.canonicalPath;
  const image = env.BASE_URL + (meta.ogImage ?? DEFAULT_OG_IMAGE);
  const lines = [
    `<title>${escapeHtml(meta.title)}</title>`,
    `<meta name="description" content="${escapeHtml(meta.description)}" />`,
    `<link rel="canonical" href="${escapeHtml(canonical)}" />`,
    ...(meta.alternates ?? []).map((a) => `<link rel="alternate" hreflang="${a.hreflang}" href="${escapeHtml(env.BASE_URL + a.path)}" />`),
    meta.noindex ? `<meta name="robots" content="noindex, follow" />` : "",
    `<meta property="og:type" content="${meta.ogType ?? "website"}" />`,
    `<meta property="og:site_name" content="${SITE_NAME}" />`,
    `<meta property="og:title" content="${escapeHtml(meta.title)}" />`,
    `<meta property="og:description" content="${escapeHtml(meta.description)}" />`,
    `<meta property="og:url" content="${escapeHtml(canonical)}" />`,
    `<meta property="og:locale" content="${meta.ogLocale ?? "en_US"}" />`,
    `<meta property="og:image" content="${escapeHtml(image)}" />`,
    meta.ogImageSize ? `<meta property="og:image:width" content="${meta.ogImageSize.width}" />` : "",
    meta.ogImageSize ? `<meta property="og:image:height" content="${meta.ogImageSize.height}" />` : "",
    meta.ogImageAlt ? `<meta property="og:image:alt" content="${escapeHtml(meta.ogImageAlt)}" />` : "",
    `<meta name="twitter:card" content="${meta.twitterCard ?? "summary_large_image"}" />`,
    `<meta name="twitter:title" content="${escapeHtml(meta.title)}" />`,
    `<meta name="twitter:description" content="${escapeHtml(meta.description)}" />`,
    `<meta name="twitter:image" content="${escapeHtml(image)}" />`,
    meta.ogImageAlt ? `<meta name="twitter:image:alt" content="${escapeHtml(meta.ogImageAlt)}" />` : "",
    ...(meta.jsonLd ?? []).map(jsonLdScript),
  ];
  return lines.filter((l) => l !== "").join("\n  ");
}

// "</script" inside JSON would end the script element early; escaping "<" keeps the JSON valid
// while making that impossible.
function jsonLdScript(data: object): string {
  return `<script type="application/ld+json">${JSON.stringify(data).replace(/</g, "\\u003c")}</script>`;
}

export function breadcrumbJsonLd(items: { name: string; path: string }[]): object {
  return {
    "@context": "https://schema.org",
    "@type": "BreadcrumbList",
    itemListElement: items.map((item, i) => ({
      "@type": "ListItem",
      position: i + 1,
      name: item.name,
      item: env.BASE_URL + item.path,
    })),
  };
}

export function itemListJsonLd(name: string, items: { name: string; path: string }[]): object {
  return {
    "@context": "https://schema.org",
    "@type": "ItemList",
    name,
    numberOfItems: items.length,
    itemListElement: items.map((item, i) => ({
      "@type": "ListItem",
      position: i + 1,
      name: item.name,
      url: env.BASE_URL + item.path,
    })),
  };
}

export function softwareApplicationJsonLd(): object {
  return {
    "@context": "https://schema.org",
    "@type": "SoftwareApplication",
    name: "Aion DPS",
    applicationCategory: ["GameApplication", "UtilitiesApplication"],
    alternateName: ["Daevas Power Suite", "Aion 2 DPS Meter", "AION 2 companion app", "aiondps.com"],
    operatingSystem: "Windows",
    offers: { "@type": "Offer", price: "0", priceCurrency: "EUR" },
    url: env.BASE_URL + "/download",
    downloadUrl: "https://github.com/SkeeveAN/Aion-DPS-Meter/releases",
    softwareRequirements: "Windows 10 or 11, Npcap driver",
    isAccessibleForFree: true,
    isAccessoryOrSupplementTo: { "@type": "VideoGame", name: "AION 2", publisher: { "@type": "Organization", name: "NCSOFT" } },
    license: "https://opensource.org/licenses/MIT",
    inLanguage: SITE_LANGUAGES,
    featureList: [
      "Live combat stats (DPS and HPS) for every player in a group or raid",
      "Per-target iDPS, PvE/PvP split and wipe tracking",
      "Click-through in-game overlay with global hotkeys",
      "Skill breakdown with crit rates and DPS curve",
      "Character view with gear, arcana, skills and Daevanion boards",
      "Interactive map with pet spawns and gathering spots",
      "Event timetable and world boss timers with sound reminders",
      "Network overlay with ping, jitter and packet loss",
      "Official AION 2 announcements and Twitch Drops",
      "Boss leaderboards and public character profiles (optional upload)",
      "Passive packet capture, never reads game memory",
    ],
    description:
      "Aion DPS (Daevas Power Suite) is a free, open-source companion app for AION 2: live combat stats per player, boss leaderboards, character profiles, an interactive map and timers. It reads the game's network traffic passively and never reads game memory.",
  };
}

export const HOME_FAQ: { q: string; a: string }[] = [
  { q: "What is Aion DPS?", a: "Aion DPS (aiondps.com), short for Daevas Power Suite, is a free, open-source companion app for AION 2. It shows live combat stats for your whole group and brings boss leaderboards, character profiles, an interactive map and event and world boss timers, using passive packet capture." },
  { q: "What does DPS stand for?", a: "Daevas Power Suite. The name comes from the world of damage-per-second meters, where Aion DPS started, and grew into a full toolkit for AION 2." },
  { q: "Is Aion DPS allowed?", a: "NCSOFT names no individual programs, only sanctioned behaviors such as bots or tools that raise damage. Aion DPS only reads the network traffic your own computer already receives; it never reads game memory, injects code or sends game data to the game (only if you yourself switch on the network tool does it ping the game server). That it falls outside those rules is our reading, not a statement from NCSOFT, so check the current rules and use it at your own risk." },
  { q: "How do I install Aion DPS?", a: "Install the Npcap driver, download the Windows installer from aiondps.com/download, and start AION 2. Aion DPS picks up your fights automatically and updates itself." },
  { q: "Is Aion DPS free?", a: "Yes. It is free and open source under the MIT license, and uploads to the boss leaderboards are optional and off by default." },
];

export function faqJsonLd(items: { q: string; a: string }[]): object {
  return { "@context": "https://schema.org", "@type": "FAQPage", mainEntity: items.map((f) => ({ "@type": "Question", name: f.q, acceptedAnswer: { "@type": "Answer", text: f.a } })) };
}

export function websiteJsonLd(): object {
  return {
    "@context": "https://schema.org",
    "@type": "WebSite",
    name: SITE_NAME,
    url: env.BASE_URL + "/",
    inLanguage: SITE_LANGUAGES,
  };
}

export function profileJsonLd(profile: { name: string; path: string; description: string; image: string; guild?: string | null; server?: string | null }): object {
  return {
    "@context": "https://schema.org",
    "@type": "ProfilePage",
    url: env.BASE_URL + profile.path,
    mainEntity: {
      "@type": "Person",
      name: profile.name,
      description: profile.description,
      image: env.BASE_URL + profile.image,
      ...(profile.guild ? { memberOf: { "@type": "Organization", name: profile.guild } } : {}),
      ...(profile.server ? { homeLocation: { "@type": "Place", name: profile.server } } : {}),
    },
  };
}
