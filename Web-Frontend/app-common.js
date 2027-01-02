import { BOSS_CARDS, BOSS_IMAGES, INSTANCE_IMAGES, SERVER_NAMES, smallPhoto, splitConquest } from "./game-data.js";
import { BOSS_CARDS_V2 } from "./game-data-v2.js";
import { formatNumber, getLocale, stripLangPrefix, t, translateGameName, withLangPrefix } from "./i18n.js";

// Lazily loaded page modules (pages/*.js). The ?v= of this file's own address is passed on, so the pages come in the same cache generation.
const PAGE_VERSION = new URL(import.meta.url).search;
const loadedPages = {};
const pg = (name) => (loadedPages[name] ??= import(`./pages/${name}.js${PAGE_VERSION}`));


// Preview switch for the v2 boss cards: ?v2=1 turns it on for this tab, ?v2=0 off. Without it nothing changes.
export const V2 = (() => {
  if (window.__V2) return true;
  try {
    const q = new URLSearchParams(location.search).get("v2");
    if (q === "1") sessionStorage.setItem("v2", "1");
    if (q === "0") sessionStorage.removeItem("v2");
    return sessionStorage.getItem("v2") === "1";
  } catch { return false; }
})();

export const bossCards = V2 ? { ...BOSS_CARDS, ...BOSS_CARDS_V2 } : BOSS_CARDS;


export const app = document.getElementById("app");

export const breadcrumb = document.getElementById("breadcrumb");


// Real path URLs (/aion2/bosses/enhanced-harcon) - one address per page, so search engines and
// Discord previews see distinct pages. The first path segment names the game (only Aion 2 exists
// now; the segment stays so every shared link keeps working).
export const APP_SECTIONS = ["download", "features", "aion-2-dps-meter", "how-it-works", "changelog", "twitch-drops", "stats", "status", "announcements", "patchnotes", "legions", "guilds", "feedback", "privacy", "terms", "about", "instances", "worldbosses", "bosses", "players", "encounters", "participants", "compare", "search"];

export const DEFAULT_GAME = "aion2";

// The address without its language prefix (/de/features -> /features): what the router and the navigation compare against.
export const appPathname = () => stripLangPrefix(location.pathname);

// The server gives a translated page its own title in the language of the address (see Backend seo/lang.ts, marked by its hreflang links).
// The first draw of such a page keeps it, so what a search engine reads after rendering is the same text it got from the server; after that
// (a click, the language switcher) the page sets its own titles again.
export const keepServerTitleState = { value: false };

export function setTitle(text) {
  if (!keepServerTitleState.value) {
    document.title = text;
  }
}

export const currentGameState = { value: DEFAULT_GAME };


// The game is no longer part of the address; every page lives directly under /.
export function gp(path) {
  return path;
}


export function gameLabel(game) {
  return t(`game.${game}`);
}


export async function fetchJson(url) {
  const res = await fetch(url);
  if (!res.ok) {
    throw new Error(`${res.status} ${res.statusText}`);
  }
  return res.json();
}


// Resolves with the visitor's first use of the mouse, a finger or the keyboard on this site (isTrusted: not one a script made up). Crawlers run the pages' scripts
// but never do that; scrolling does not count, because a script can scroll as well.
const USES = ["pointermove", "pointerdown", "touchstart", "wheel", "keydown"];
const visitorIsThere = new Promise((resolve) => {
  const used = (e) => {
    if (e.isTrusted) {
      USES.forEach((type) => removeEventListener(type, used, { capture: true }));
      resolve();
    }
  };
  USES.forEach((type) => addEventListener(type, used, { capture: true, passive: true }));
});

let profileVisit = 0;
/**
 * Has the profile of a player fetched again from NCSoft as soon as a person looks at it, and calls redraw(version) when the server holds something else than the
 * page shows (`shown` = the version of the data on the page). The server decides whether a new fetch is due; most take a few seconds.
 */
export async function refreshProfile(playerId, shown, redraw) {
  const visit = ++profileVisit;
  const path = location.pathname;
  const gone = () => visit !== profileVisit || location.pathname !== path;
  await visitorIsThere;
  if (gone()) {
    return;
  }
  const url = `/api/players/${playerId}/refresh`;
  const started = await fetch(url, { method: "POST" });
  if (!started.ok || gone()) {
    return;
  }
  const { version, queued } = await started.json();
  if (version !== shown) {
    await redraw(version); // the page came from an answer the server had kept
  }
  // Every second for the first twenty (a fetch takes about five), then every five seconds, for two minutes.
  for (let waited = 0, wait = 1000; queued && waited < 120_000; waited += wait) {
    wait = waited < 20_000 ? 1000 : 5000;
    await new Promise((resolve) => setTimeout(resolve, wait));
    if (gone()) {
      return;
    }
    const now = (await fetchJson(url)).version;
    if (now !== version) {
      if (!gone()) {
        await redraw(now);
      }
      return;
    }
  }
}


export function el(tag, props = {}, children = []) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    // ARIA attributes have no DOM property to assign to.
    if (key.startsWith("aria-") || key === "role") {
      node.setAttribute(key, String(value));
    } else {
      node[key] = value;
    }
  }
  for (const child of children) {
    node.append(child);
  }
  return node;
}


export function link(text, href, className) {
  return el("a", { href, textContent: text, ...(className ? { className } : {}) });
}


// Icons are best-effort - a class/faction/skill name with no matching file (an unmapped class,
// an unknown faction, a skill the collected dataset doesn't cover) just renders without one,
// mirroring the desktop client's own Convert() returning null for a missing asset rather than
// erroring.
export function icon(src, className) {
  // Lazy by default (aiondps_design_pack_v1 section 16: "Lazy Loading für Kartenbilder") - covers
  // every card photo (via posterCard) and every small class/faction/skill icon alike; a hero image
  // is never built through this helper (see instanceHero/bossHero), so it keeps the browser's
  // default eager loading instead.
  const img = el("img", { src, alt: "", className, loading: "lazy" });
  img.addEventListener("error", () => img.remove(), { once: true });
  return img;
}


// Gladiator (tank or DD) and Chanter (DD or healer) switch roles in Aion 2, so the class alone does
// not say which one a player played. From the encounter itself: a Chanter is a DD only when a Cleric
// covers the healing AND his damage is well above his healing (CHANTER_DD_RATIO times); alone, he is
// the healer; a Gladiator is the tank when no Templar is in the group (with several, the one
// who took the most damage), otherwise a DD. Sets p.role on every roster entry.
export const CHANTER_DD_RATIO = 2;


export function assignRoles(roster) {
  const real = roster.filter((p) => p.className !== "?");
  const hasCleric = real.some((p) => p.className === "Cleric");
  const hasTemplar = real.some((p) => p.className === "Templar");
  const gladiators = real.filter((p) => p.className === "Gladiator");
  const tankGladiator = hasTemplar || gladiators.length === 0 ? null : gladiators.reduce((a, b) => ((b.damageTaken ?? 0) > (a.damageTaken ?? 0) ? b : a));
  for (const p of roster) {
    const base = classMeta(p.className).role;
    if (p.className === "Chanter") {
      p.role = hasCleric && (p.totalDamage ?? 0) > (p.totalHealing ?? 0) * CHANTER_DD_RATIO ? "dd" : "healer";
    } else if (p.className === "Gladiator") {
      p.role = p === tankGladiator ? "tank" : "dd";
    } else {
      p.role = base;
    }
  }
}


// The short text badge of each of Aion 2's nine classes, the fallback where there is no emblem (mirrors src/data/aion2/classes.json).
export const AION2_CLASS_ABBREVIATIONS = {
  Assassin: "ASN",
  Chanter: "CHA",
  Cleric: "CLR",
  Spiritmaster: "SM",
  Brawler: "BRW",
  Gladiator: "GLA",
  Ranger: "RNG",
  Sorcerer: "SOR",
  Templar: "TPL",
};


// Per-class accent color + trinity role for the encounter page's meter bars (see meterRow below). A pet
// ("?" className) gets its own PET_META; any OTHER unmapped className gets UNKNOWN_CLASS_META instead of
// silently being mislabeled a pet/companion - see classMeta and meterRow's role-badge check.
export const CLASS_META = {
  Cleric: { color: "#ffe27a", role: "healer" },
  Chanter: { color: "#e0a020", role: "healer" },
  Templar: { color: "#2f5fd0", role: "tank" },
  Gladiator: { color: "#5aa9ff", role: "dd" },
  Brawler: { color: "#e07a5f", role: "dd" },
  Assassin: { color: "#7ee08f", role: "dd" },
  Ranger: { color: "#2f9e57", role: "dd" },
  Sorcerer: { color: "#b98af5", role: "dd" },
  Spiritmaster: { color: "#8a4fd8", role: "dd" },
};

export const PET_META = { color: "#8a99a3", role: "companion" };

// role: null - a real class we just don't have a confident trinity role for yet, never asserted in the UI
// (meterRow skips the role badge entirely when role is falsy).
export const UNKNOWN_CLASS_META = { color: "#9fb3c8", role: null };


export function classMeta(className) {
  if (className === "?") {
    return PET_META;
  }
  return CLASS_META[className] ?? UNKNOWN_CLASS_META;
}


// A class's name in the reader's language, as the game client spells it (class.<English name> in locales/); the English name
// stays the key everywhere else (icons, colors, uploads).
export function classLabel(className) {
  const key = `class.${className}`;
  const text = t(key);
  return text === key ? className : text;
}


// The emblem of a class (CLASS_EMBLEM), a short text badge where there is none.
export function classIcon(className) {
  const file = CLASS_EMBLEM[className];
  if (file) {
    return el("img", { className: "class-emblem", src: `/images/aion2/classes/badge/${file}.webp`, alt: classLabel(className), title: classLabel(className), width: 128, height: 128, loading: "lazy" });
  }
  return el("span", { className: "class-badge", title: classLabel(className), textContent: AION2_CLASS_ABBREVIATIONS[className] ?? className.slice(0, 3).toUpperCase() });
}


export function factionIcon(faction) {
  return faction ? icon(`/icons/races/${encodeURIComponent(faction)}.png`, "faction-icon") : null;
}


export function iconLabel(iconEl, text) {
  return el("span", { className: "icon-label" }, [iconEl, text].filter((x) => x != null));
}


export const SITE_TITLE = "Aion DPS";

export const HOME_TITLE = "Aion DPS – Daevas Power Suite | AION 2 Companion App & DPS Meter";


export function setBreadcrumb(parts) {
  breadcrumb.replaceChildren();
  parts.forEach((part, i) => {
    if (i > 0) {
      breadcrumb.append(" › ");
    }
    breadcrumb.append(part);
  });
  // The trailing crumb is always the most specific thing on screen (boss, player, instance…), which
  // makes it the right tab title / bookmark label / Discord preview text.
  const last = parts[parts.length - 1];
  const text = typeof last === "string" ? last : last?.textContent;
  setTitle(text ? `${text} – ${SITE_TITLE}` : HOME_TITLE);
}


/** Root crumbs every game-scoped page shares: start page › this game's instance list. */
export function gameCrumbs() {
  return [link(t("breadcrumb.home"), "/"), link(t("breadcrumb.instances"), gp("/instances"))];
}


// The server may already have rendered this exact page into <main> (see Backend/src/seo/pages.ts):
// a crawler or link preview sees real content without JavaScript. When that pre-rendered fragment
// matches the current address, the "Loading…" placeholder is skipped so the page doesn't flash
// empty before the full interactive version replaces it.
export const hydratingState = { value: app.querySelector(":scope > [data-ssr]")?.dataset?.ssr === location.pathname + location.search };


export function showLoading(text) {
  if (!hydratingState.value) {
    app.replaceChildren(el("p", { textContent: text, role: "status" }));
  }
}


// The tab of the current page gets .active (the footer-less main navigation in index.html).
export const NAV_PAGES = { "nav-features": "/features", "nav-guilds": "/legions", "nav-stats": "/stats", "nav-twitch-drops": "/twitch-drops", "nav-status": "/status", "nav-announcements": "/announcements", "nav-patchnotes": "/patchnotes" };

export function markActiveNav() {
  const path = appPathname().replace(/\/+$/, "") || "/";
  for (const [id, base] of Object.entries(NAV_PAGES)) {
    const link = document.getElementById(id);
    const on = path === base || path.startsWith(`${base}/`);
    link?.classList.toggle("active", on);
    if (on) {
      link?.setAttribute("aria-current", "page");
    } else {
      link?.removeAttribute("aria-current");
    }
  }
}


// Download arrow inside a circle: the icon alone says "download", so the buttons need no extra word for it.
export const DOWNLOAD_CIRCLE_SVG = '<svg viewBox="0 0 24 24" width="26" height="26" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><path d="M12 7v9M8 12.5l4 4 4-4"/></svg>';


export const GITHUB_REPO = "SkeeveAN/Aion-DPS-Meter";


/**
 * Homepage (aiondps_design_pack_v1 startseite brief) - a fast way in to the client download and
 * the real Aion/Aion 2 data, not a marketing funnel. Everything below the hero is real data or
 * omitted entirely: the live stats bar only appears once at least one real number is non-zero
 * (Backend/src/routes/stats.ts already returns honest zeros for an empty game), and the top
 * players/recent activity columns only draw from whichever games actually have real rows.
 */
export const BANNER_WIN_SIZE = {
  meter: [1760, 1128], "map-crop": [878, 570], "overlay-chips": [780, 410], bossfight: [956, 326], analyzer: [2000, 1136],
  craft: [1500, 1152], "craft-overlay": [544, 284], "character-gear": [1760, 1230], "character-skills": [1760, 851], "timetable-hero": [545, 500],
};

// The pictures of the banner slider: background, the client windows (name, height in px, how it looks) and where "More about this" leads.
// "dark" puts a dark fill behind windows with see-through areas, so that the gold frame gradient does not shine through them;
// "bare" is a window that already carries its own frame and fade (timetable-hero), "over" lays the second window over the first.
export const HOME_SLIDES = [
  { key: "suite", bg: "/images/ui/banner-bg-1920.webp", wins: [["meter", 250], ["map-crop", 220]], link: "/features" },
  { key: "stats", bg: "/images/ui/hero/colosseum.webp", pos: "100% 18%", size: "125% auto", wins: [["meter", 250], ["overlay-chips", 140]], link: "/features#feature-meter" },
  { key: "boss", bg: "/images/features/scene-bossfight.webp", wins: [["bossfight", 130, "dark"], ["analyzer", 225]], link: "/features#feature-bossfight" },
  { key: "craft", bg: "/images/features/scene-craft.webp", wins: [["craft", 210], ["craft-overlay", 175, "dark over"]], link: "/features#feature-craft" },
  { key: "character", bg: "/images/features/scene-character.webp", wins: [["character-gear", 250], ["character-skills", 210]], link: "/features#feature-character" },
  { key: "event", bg: "/images/ui/hero/sundial.webp", pos: "100% 18%", size: "110% auto", wins: [["timetable-hero", 250, "bare"]], link: "/features#feature-timetable" },
];

export const HOME_SLIDE_SECONDS = 7;


// The banner's three ways in: big buttons (icon, title, one line of what is behind them, an arrow) so that they read as links, not as labels.
export const bannerIcon = (paths) => `<svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${paths}</svg>`;

export const BANNER_ICON_TOOL = bannerIcon('<rect x="3" y="4" width="18" height="14" rx="2"/><path d="M7 14l3-4 3 3 4-6M8 21h8"/>');

export const BANNER_ICON_RANK = bannerIcon('<path d="M8 21h8M12 17v4M7 4h10v5a5 5 0 0 1-10 0zM7 6H4v2a3 3 0 0 0 3 3M17 6h3v2a3 3 0 0 1-3 3"/>');

export const BANNER_ICON_BOSS = bannerIcon('<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2M12 3v2M21 12h-2M12 21v-2M3 12h2"/>');

export const BANNER_ARROW = '<svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M5 12h14M13 6l6 6-6 6"/></svg>';

export function bannerCta(href, icon, title, sub, main = false) {
  return el("a", { className: `home-cta${main ? " home-cta-main" : ""}`, href }, [
    el("span", { className: "home-cta-ico", innerHTML: icon, "aria-hidden": "true" }),
    el("span", { className: "home-cta-text" }, [el("b", { textContent: title }), el("small", { textContent: sub })]),
    el("span", { className: "home-cta-arrow", innerHTML: BANNER_ARROW, "aria-hidden": "true" }),
  ]);
}

export const HOME_NAME_PARTS = [["D", "aevas "], ["P", "ower "], ["S", "uite"]];

export const HOME_FAQ_KEYS = ["what", "stand", "safe", "install", "free"];

// FAQ row under the two ranking cards: the same text the server renders for search engines (Backend/src/seo/meta.ts HOME_FAQ), so visitors and crawlers read the same thing.
export function buildHomeFaq() {
  return el("section", { className: "home-section-card home-faq" }, [
    el("div", { className: "home-section-head" }, [el("h2", { textContent: t("home.faqHeading") })]),
    el("div", { className: "home-faq-grid" }, HOME_FAQ_KEYS.map((k) => el("div", { className: "home-faq-item", id: `faq-${k}` }, [el("b", { textContent: t(`home.faq.${k}.q`) }), el("p", { textContent: t(`home.faq.${k}.a`) })]))),
  ]);
}

export let homeSliderTimer = null;

// The banner slider: one picture every few seconds; small squares jump to a picture, arrows go to the previous or next one.
// It stops while the mouse is over the banner and does not run by itself when the system asks for less motion.
export function mountHomeSlider(hero, parts, bannerWin, firstLayer = null) {
  clearInterval(homeSliderTimer);
  const layers = new Map(); // slide index -> background layer, made when first needed (the first one may come from the server's HTML)
  if (firstLayer) layers.set(0, firstLayer);
  let current = -1;
  let hovering = false;
  const reduceMotion = window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;

  const slideText = (slide) =>
    slide.key === "suite"
      ? { tag: t("home.heroTagline"), text: t("home.bannerIntro"), more: t("home.slideAll") }
      : { title: t(`home.slide.${slide.key}.title`), tag: t(`home.slide.${slide.key}.tag`), text: t(`home.slide.${slide.key}.text`), more: t("home.slideMore") };

  const bgLayer = (i) => {
    if (!layers.has(i)) {
      const slide = HOME_SLIDES[i];
      const layer = el("div", { className: "home-banner-bgimg" });
      layer.style.backgroundImage = `url(${slide.bg})`;
      if (slide.size) layer.style.backgroundSize = slide.size;
      if (slide.pos) layer.style.backgroundPosition = slide.pos;
      parts.bg.append(layer);
      layers.set(i, layer);
    }
    return layers.get(i);
  };

  const dots = HOME_SLIDES.map((slide, i) =>
    el("button", { type: "button", className: "home-slider-dot", "aria-label": t("home.slideGo", { n: i + 1 }), onclick: () => show(i, true) }),
  );
  const arrow = (dir) =>
    el("button", {
      type: "button",
      className: `home-slider-arrow home-slider-arrow-${dir < 0 ? "prev" : "next"}`,
      "aria-label": t(dir < 0 ? "home.slidePrev" : "home.slideNext"),
      innerHTML: `<svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${dir < 0 ? "M15 5l-7 7 7 7" : "M9 5l7 7-7 7"}"/></svg>`,
      onclick: () => show((current + dir + HOME_SLIDES.length) % HOME_SLIDES.length, true),
    });
  hero.append(arrow(-1), arrow(1), el("div", { className: "home-slider-dots", role: "group" }, dots));

  const fill = (i) => {
    const slide = HOME_SLIDES[i];
    const text = slideText(slide);
    parts.stage.replaceChildren(...slide.wins.map(([name, h, look]) => bannerWin(name, h, look)));
    const title =
      slide.key === "suite"
        ? el("h1", { className: "home-banner-name" }, HOME_NAME_PARTS.map(([initial, rest]) => el("span", {}, [el("b", { textContent: initial }), rest])))
        : el("h1", { textContent: text.title });
    parts.copy.replaceChildren(
      title,
      el("p", { className: "home-banner-tag", textContent: text.tag }),
      el("p", { className: "home-banner-intro", textContent: text.text }),
      el("a", { className: "home-slide-more", href: slide.link, textContent: `${text.more} \u2192` }),
    );
  };

  // The other pictures are not fetched up front (about 480 kB): the next one is asked for only after the current one has been on screen for a while,
  // and not at all when the slider does not run by itself (reduced motion) - then a picture loads when it is picked.
  const prefetchNext = () => {
    if (reduceMotion || !hero.isConnected) return;
    new Image().src = HOME_SLIDES[(current + 1) % HOME_SLIDES.length].bg;
  };

  const show = (i, byUser = false) => {
    if (i === current) return;
    const first = current < 0;
    const swap = () => {
      for (const [k, layer] of layers) layer.classList.toggle("is-on", k === i);
      bgLayer(i).classList.add("is-on");
      fill(i);
      dots.forEach((d, k) => { d.classList.toggle("is-on", k === i); d.setAttribute("aria-current", k === i ? "true" : "false"); });
      parts.stage.classList.remove("is-out"); parts.copy.classList.remove("is-out");
      setTimeout(prefetchNext, 3000);
    };
    current = i;
    if (first) { swap(); return; }
    parts.stage.classList.add("is-out"); parts.copy.classList.add("is-out");
    setTimeout(swap, 180);
    if (byUser) restart();
  };

  const restart = () => {
    clearInterval(homeSliderTimer);
    if (reduceMotion) return;
    homeSliderTimer = setInterval(() => { if (!hovering && document.hidden !== true && hero.isConnected) show((current + 1) % HOME_SLIDES.length); else if (!hero.isConnected) clearInterval(homeSliderTimer); }, HOME_SLIDE_SECONDS * 1000);
  };

  hero.addEventListener("mouseenter", () => { hovering = true; });
  hero.addEventListener("mouseleave", () => { hovering = false; });
  hero.addEventListener("keydown", (e) => {
    if (e.key === "ArrowLeft") show((current - 1 + HOME_SLIDES.length) % HOME_SLIDES.length, true);
    else if (e.key === "ArrowRight") show((current + 1) % HOME_SLIDES.length, true);
  });
  show(0);
  restart();
}


export async function renderHome() {
  setBreadcrumb([]);
  setTitle(HOME_TITLE);
  showLoading(t("loading.instances"));

  // Slim banner = the Features hero (same look as the tour's scenes): it points at the three entry areas (Features, Instances, World Bosses)
  // but stays small, so Top players and Recent activity below remain the main content.
  const bannerWin = (name, h, look = "") =>
    el("img", { className: `home-banner-win${look ? ` ${look.split(" ").map((c) => `is-${c}`).join(" ")}` : ""}`, width: BANNER_WIN_SIZE[name][0], height: BANNER_WIN_SIZE[name][1], src: `/images/features/${name}@2x.webp?v=${FEATURE_VERSION}`, alt: "", style: `--h:${h}px` });
  // The server draws the first picture of the banner into the page (Backend seo/pages.ts homeBanner); that element is taken over, so the picture is not
  // drawn twice and the largest element of the page stays the one that was there from the start. Texts of the buttons are drawn again in the visitor's language.
  const ssrBanner = hydratingState.value ? app.querySelector(".home-banner[data-ssr-banner]") : null;
  const ctas = el("div", { className: "home-banner-ctas" }, [
    bannerCta("/features", BANNER_ICON_TOOL, t("home.bannerFeatures"), t("home.bannerFeaturesSub"), true),
    bannerCta("/instances", BANNER_ICON_RANK, t("home.bannerInstances"), t("home.bannerInstancesSub")),
    bannerCta("/worldbosses", BANNER_ICON_BOSS, t("home.bannerWorldbosses"), t("home.bannerWorldbossesSub")),
  ]);
  let heroRow, bannerBg, bannerStage, bannerCopy;
  if (ssrBanner) {
    heroRow = ssrBanner;
    bannerBg = ssrBanner.querySelector(".home-banner-bg");
    bannerStage = ssrBanner.querySelector(".home-banner-stage");
    bannerCopy = ssrBanner.querySelector(".home-banner-copy");
    ssrBanner.querySelector(".home-banner-ctas").replaceWith(ctas);
    ssrBanner.removeAttribute("data-ssr-banner");
  } else {
    bannerBg = el("div", { className: "home-banner-bg" });
    bannerStage = el("div", { className: "home-banner-stage" });
    bannerCopy = el("div", { className: "home-banner-copy" });
    heroRow = el("section", { className: "home-banner", tabIndex: 0, "aria-roledescription": "carousel" }, [bannerBg, bannerStage, bannerCopy, ctas]);
  }

  mountHomeSlider(heroRow, { bg: bannerBg, stage: bannerStage, copy: bannerCopy }, bannerWin, ssrBanner?.querySelector(".home-banner-bgimg") ?? null);

  // The three requests do not depend on each other: started together, the page waits for the slowest instead of the sum.
  const aion2StatsRequest = fetchJson("/api/stats/summary?game=aion2").catch(() => null);
  const topPlayersRequest = fetchJson("/api/players/top?game=aion2&limit=5").catch(() => []);
  const recentActivityRequest = fetchJson("/api/activity/recent?game=aion2&limit=5").catch(() => []);

  const aion2Stats = await aion2StatsRequest;
  const totals = {
    encounterCount: aion2Stats?.encounterCount ?? 0,
    parseCount: aion2Stats?.parseCount ?? 0,
    playerCount: aion2Stats?.playerCount ?? 0,
  };
  const statsBar =
    totals.encounterCount + totals.parseCount + totals.playerCount > 0
      ? el("div", { className: "home-stats-card" }, [
          homeStatItem(ICON_STAT_ENCOUNTERS, formatNumber(totals.encounterCount), t("home.statEncounters")),
          homeStatItem(ICON_STAT_PARSES, formatNumber(totals.parseCount), t("home.statParses")),
          homeStatItem(ICON_STAT_PLAYERS, formatNumber(totals.playerCount), t("home.statPlayers")),
        ])
      : null;

  // Aion 2's official servers are one comparable standard, so the ranking runs combined across them.
  const topPlayers = await topPlayersRequest;
  const topPlayersGame = "aion2";
  const topPlayersSection = topPlayers.length > 0 ? buildTopPlayersSection(topPlayers, topPlayersGame) : null;

  const recentActivity = (await recentActivityRequest)
    .map((r) => ({ ...r, game: "aion2" }))
    .sort((a, b) => parseServerTime(b.createdAt) - parseServerTime(a.createdAt));
  const recentActivitySectionEl = recentActivity.length > 0 ? buildRecentActivitySection(recentActivity) : null;

  // Leaderboard + recent activity side by side 50/50 (per the user, 2026-09-24). The homepage
  // otherwise never lists individual instances - a picked classic-Aion server plus Aion 2's own
  // unscoped catalog made "Featured instances" here look mixed/inconsistent (per the user), so it
  // was dropped rather than fixed again; /aion/instances and /aion2/instances are the real lists.
  // With only one of the two present (no server picked yet, say), that one takes the full row
  // rather than leaving an empty half beside it - the cards float over the hero artwork, so an
  // empty slot there would read as a hole, not as whitespace.
  const sections = [topPlayersSection, recentActivitySectionEl].filter((s) => s != null);
  const contentGrid = el(
    "div",
    { className: "home-content-grid" + (sections.length === 1 ? " home-content-grid-single" : "") },
    sections.map((s) => el("div", { className: "home-content-col" }, [s])),
  );

  // Footer itself is appended centrally by route() (buildSiteFooter), not here - see its own
  // remarks for why this used to be the ONE page that had it.
  // One wrapper carries the 190px pull-up into the hero, so the stats card can sit at a fixed
  // offset above the cards' top edge (see .home-below-hero / .home-stats-card) exactly as in the
  // prototype, instead of being measured down from the hero's bottom.
  app.replaceChildren(heroRow, el("div", { className: "home-below-hero" }, [...(statsBar ? [statsBar] : []), contentGrid, buildHomeFaq()]));
  scrollToHash();
}


// 3-column footer (aiondps_claude_design_pack prototype comparison, index-3.html): logo left, CTA
// centered, legal + real social links right - the prototype only had the center CTA wired up
// before; these are the same real destinations that comparison page used. Used to be built only
// inside renderHome, so every other page (encounters, instances, bosses, leaderboard, participant/
// player profiles, search, legal pages, download, 404...) silently had no footer at all - reported
// by the user for the encounter page specifically, but it was really every non-home route. Now a
// standalone builder appended once, centrally, by route() itself (see its own remarks) rather than
// something every individual render function has to remember to add.
export const ICON_STAR = '<svg viewBox="0 0 24 24" width="16" height="16" fill="currentColor" aria-hidden="true"><path d="M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8-6.2-3.3-6.2 3.3 1.2-6.8-5-4.9 6.9-1z"/></svg>';

export let starCountPromise;

// The repository's star count, read once per page load from GitHub (unauthenticated, so it can be rate limited: null then).
export function fetchStarCount() {
  starCountPromise ??= fetchJson(`https://api.github.com/repos/${GITHUB_REPO}`).then((r) => (Number.isFinite(r?.stargazers_count) ? r.stargazers_count : null), () => null);
  return starCountPromise;
}

// "Star on GitHub" with the live count: an invitation, not a button that stars for you (that needs the visitor's own GitHub login).
export function buildStarLink() {
  const count = el("span", { className: "star-count" });
  const a = el("a", { className: "star-link", href: `https://github.com/${GITHUB_REPO}`, target: "_blank", rel: "noopener", title: t("star.hint") }, [
    el("span", { className: "star-icon", innerHTML: ICON_STAR }),
    el("span", { textContent: t("star.label") }),
    count,
  ]);
  fetchStarCount().then((n) => (n === null ? count.remove() : (count.textContent = n.toLocaleString())));
  return a;
}


export function buildSiteFooter() {
  const cta = el("div", { className: "home-footer-cta" }, [
    el("div", { className: "home-footer-logo" }, [
      el("img", { src: "/images/ui/emblem.webp", alt: "", className: "home-footer-emblem", loading: "lazy" }),
      el("img", { src: "/images/ui/aion-dps-wordmark.webp", alt: "Aion DPS", className: "wordmark", width: 186, height: 96, loading: "lazy" }),
      el("div", { className: "home-footer-legal home-footer-legal-logo" }, [
        link(t("legal.privacyTitle"), "/privacy"),
        link(t("legal.termsTitle"), "/terms"),
        link(t("footer.about"), "/about"),
      ]),
    ]),
    el("div", { className: "home-footer-center" }, [
      el("h2", { textContent: t("home.footerCtaHeading") }),
      el("a", { className: "btn btn-gold", href: "/download" }, [
        el("span", { className: "btn-icon btn-icon-circle", innerHTML: DOWNLOAD_CIRCLE_SVG, "aria-hidden": "true" }),
        el("span", { textContent: "Aion DPS" }),
      ]),
    ]),
    el("div", { className: "home-footer-links" }, [
      el("div", { className: "home-footer-legal" }, [
        link(t("nav.changelog"), "/changelog"),
        link(t("guide.breadcrumb"), "/aion-2-dps-meter"),
        link(t("footer.howItWorks"), "/how-it-works"),
        buildStarLink(),
      ]),
      el("div", { className: "home-footer-social" }, [
        el("a", { href: "https://aiondps.com/twitch", target: "_blank", rel: "noopener", title: "Twitch", innerHTML: ICON_SOCIAL_TWITCH }),
        el("a", { href: "https://aiondps.com/discord", target: "_blank", rel: "noopener", title: "Discord", innerHTML: ICON_SOCIAL_DISCORD }),
        el("a", { href: "https://aiondps.com/steam_aion2", target: "_blank", rel: "noopener", title: "Steam", innerHTML: ICON_SOCIAL_STEAM }),
      ]),
    ]),
  ]);
  return el("footer", { className: "site-footer", role: "contentinfo" }, [cta, el("p", { className: "site-disclaimer", textContent: t("footer.disclaimer") })]);
}


export function buildTopPlayersSection(rows, game) {
  const best = Math.max(...rows.map((r) => r.idps), 1);
  const list = rows.map((r, i) =>
    el("a", { className: "hp-prow", href: gp(`/encounters/${r.encounterId}`), style: `--cc:${classMeta(r.className).color};${i < 3 ? `--medal:${MEDAL_COLORS[i]}` : ""}` }, [
      el("span", { className: "hp-rank", textContent: String(i + 1) }),
      classEmblem(r.className, false, true),
      el("span", { className: "hp-who" }, [
        el("b", { textContent: r.playerName }),
        el("span", {}, [displayName({ name: r.bossName, nameEn: r.bossNameEn }), " ", diffPill(r.instanceCategory, r.mode, r.instanceName), serverLabel(r.serverName) ? ` · ${serverLabel(r.serverName)}` : ""].filter((x) => x != null)),
      ]),
      el("span", { className: "hp-score" }, [el("b", { textContent: formatNumber(r.idps) }), el("span", { textContent: t("leaderboard.idpsShort") })]),
      el("i", { className: "hp-fill", style: `width:${(r.idps / best) * 100}%` }),
    ]),
  );
  // Which scope this ranking covers, right next to the heading: combined across the servers.
  const scopeTag = gameLabel(game);
  const head = el("div", { className: "home-section-head" }, [
    el("h2", { textContent: t("home.topPlayersHeading") }),
    ...(scopeTag ? [el("span", { className: "home-section-tag", textContent: scopeTag })] : []),
  ]);
  return el("section", { className: "home-section-card" }, [head, el("div", { className: "hp-list" }, list)]);
}


export function buildRecentActivitySection(rows) {
  const cards = rows.map((r) => {
    const photo = bossCards[r.bossNameEn] ?? bossCards[r.bossName] ?? BOSS_IMAGES[r.bossNameEn] ?? BOSS_IMAGES[r.bossName] ?? INSTANCE_IMAGES[r.instanceNameEn] ?? INSTANCE_IMAGES[r.instanceName];
    return el("a", { className: "hp-run", href: gp(`/encounters/${r.encounterId}`) }, [
      el("span", { className: "hp-thumb", style: photo ? `background-image:url('${smallPhoto(photo)}')` : "" }),
      el("span", { className: "hp-run-mid" }, [
        el("b", {}, [
          displayName({ name: r.bossName, nameEn: r.bossNameEn }),
          ...[diffPill(r.instanceCategory, r.mode, r.instanceName), seasonBadge(r), partialBadge(r)].filter((x) => x != null).flatMap((p) => [" ", p]),
        ]),
        el("span", { className: "hp-run-sub" }, [
          `${plainInstanceName(r)} · ${formatDuration(r.durationSeconds)} · ${formatRelativeTime(r.createdAt)}`,
          ...(r.topPlayerName ? [" · ", classEmblem(r.topPlayerClassName, true), r.topPlayerName] : []),
        ]),
      ]),
      el("span", { className: "hp-run-score" }, [el("b", { textContent: formatNumber(r.groupIDps) }), el("span", { textContent: t("leaderboard.groupIdps") })]),
    ]);
  });
  // Per the user: this heading sits flush RIGHT (mirroring Top players' flush-left one), with the
  // live marker directly beside it.
  const head = el("div", { className: "home-section-head home-section-head-right" }, [
    el("h2", { textContent: t("home.recentActivityHeading") }),
    el("span", { className: "home-section-tag" }, [el("span", { className: "home-live-dot" }), t("home.liveTag")]),
  ]);
  return el("section", { className: "home-section-card" }, [head, el("div", { className: "hp-list" }, cards)]);
}

/** After a page is built: jump to the element the URL's #anchor names (the browser tried before the page existed). */
export function scrollToHash() {
  const id = decodeURIComponent(location.hash.slice(1));
  if (id) document.getElementById(id)?.scrollIntoView();
}

export const FEATURE_VERSION = "20261229b";


// Set by renderFeatures, run by route() when the page is left.
export const featuresCleanupState = { value: null };


/** Display name as the UI translation table knows it, else the English name the DB carries, else the raw name. */
/** A server label as stored ("Europe - Tsenka", "NA East - Siel", "Hogalum [1317]") with the server's name in the
 * reader's language, as the game spells it (only a few names differ - see SERVER_NAMES). The region is translated too. */
export function regionLabel(region) {
  return ["Europe", "Asia", "North America", "NA East", "NA West", "LATAM", "Taiwan", "Korea"].includes(region) ? t(`region.${region}`) : region;
}


export function serverLabel(label) {
  if (!label) {
    return label;
  }
  const cut = label.lastIndexOf(" - ");
  const head = cut >= 0 ? regionLabel(label.slice(0, cut)) + " - " : "";
  const m = /^(.+?)( \[\d+\])?$/.exec(label.slice(cut >= 0 ? cut + 3 : 0));
  const name = m ? m[1] : label;
  return head + (SERVER_NAMES[name]?.[getLocale()] ?? name) + (m?.[2] ?? "");
}


export function displayName(row) {
  // Conquest instances read "Draupnir", not "Draupnir (Conquest)": the stage is a label next to the name (instanceDiffPill).
  const conquest = splitConquest(row.name);
  if (conquest) {
    return displayName({ name: conquest.base });
  }
  const translated = translateGameName(row.name);
  return translated !== row.name ? translated : row.nameEn ?? row.name;
}


// ---- Instances page: categories as tabs. Expeditions split into Exploration (normal) and Conquest
// (hard) - separate instances with their own rankings; Nightmare is laid out like the in-game boss
// tree; Ascension and Transcendence show their difficulty steps. Everything shown comes from the API;
// nothing about a player's own progress is shown (the page is public).
export const INSTANCE_TAB_ORDER = ["expedition", "nightmare", "ascension", "transcendence", "sanctuary", "event"];


/** An instance's name without the Conquest stars (the fight's own label says the stage). */
export function plainInstanceName(row) {
  const conquest = splitConquest(row.instanceName);
  return conquest ? displayName({ name: conquest.base }) : displayName({ name: row.instanceName, nameEn: row.instanceNameEn });
}


/** The Nightmare instances of Layer II (season 2) carry "(Layer II)" behind their English name. */
export function isLayerTwo(instanceName) {
  return typeof instanceName === "string" && instanceName.endsWith("(Layer II)");
}


/** A fight's difficulty label ("Nightmare 10", "Conquest 3", "Ascension Hard", "World Boss") with its colour class; null for none (plain exploration). */
export function difficultyOf(category, mode, instanceName) {
  const stage = /^\d+$/.test(mode ?? "") ? Number(mode) : 0;
  if (category === "nightmare" && stage > 0) {
    return { text: isLayerTwo(instanceName) ? `${t("nm.layer2")} · ${stage}` : `${t("category.nightmare")} ${stage}`, cls: "nm" };
  }
  if (category === "transcendence" && stage > 0) {
    return { text: `${t("category.transcendence")} ${stage}`, cls: "tr" };
  }
  if (category === "ascension" && ["easy", "medium", "hard", "extreme"].includes(mode)) {
    return { text: `${t("category.ascension")} ${t(`mode.${mode}`)}`, cls: "as" };
  }
  if (category === "expedition") {
    const conquest = splitConquest(instanceName);
    if (conquest) {
      return { text: `${t("mode.conquest")} ${conquest.stars.length}${conquest.hard ? ` · ${t("mode.hardSub")}` : ""}`, cls: conquest.hard ? "ch" : "cq" };
    }
    return { text: t("mode.explore"), cls: "ex" };
  }
  if (category === "hideout") {
    return { text: t("category.hideout"), cls: "hi" };
  }
  if (category === "sanctuary") {
    return { text: t("category.sanctuary"), cls: "sa" };
  }
  if (category === "event") {
    return { text: t("category.event"), cls: "sa" };
  }
  return category === "worldboss" ? { text: t("category.worldbossOne"), cls: "wb" } : null;
}


/** The difficulty label as a coloured pill (see difficultyOf); null when the fight has none. */
/** The small orange "Partial" pill on a run row: a boss fight uploaded by someone who joined late (the API's isPartial; absent = not partial). */
export function partialBadge(row) {
  return row?.isPartial === true ? el("span", { className: "partial-pill", title: t("encounter.partialBadgeTip"), textContent: t("encounter.partialBadge") }) : null;
}


// Season 2 began with the patch of 16 December 2026 (00:00 local time of the server's home, 23:00 UTC the day before); every run before it is season 1.
// Skills and their damage changed a lot with it, so a run carries the season it was recorded in. Rankings still mix the seasons.
export const SEASON2_START = Date.parse("2026-12-15T23:00:00Z");

export function seasonOf(startedAt) {
  const at = typeof startedAt === "number" ? startedAt : Date.parse(startedAt);
  return Number.isFinite(at) && at >= SEASON2_START ? 2 : 1;
}

export function seasonBadge(row) {
  const when = row?.startedAt ?? row?.createdAt;
  if (!when) {
    return null;
  }
  const season = seasonOf(when);
  return el("span", { className: `season-pill season-${season}`, title: t(`season.tip${season}`), textContent: t(`season.badge${season}`) });
}


export function diffPill(category, mode, instanceName) {
  const d = difficultyOf(category, mode, instanceName);
  return d ? el("span", { className: `diff-pill diff-${d.cls}`, textContent: d.text }) : null;
}


// Small generic glyphs (not game art, just UI icons) for the homepage's floating stats card -
// copied verbatim from the aiondps_claude_design_pack prototype comparison (index-3.html).
export const ICON_STAT_ENCOUNTERS =
  '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14.5 3.5 20.5 9.5M6 18l-2.5 2.5M9 15l-5.5 5.5M14.5 3.5 5 13l1.5 1.5L16 5l-1.5-1.5z"/><path d="M18 4l2 2"/></svg>';

export const ICON_STAT_PARSES = '<svg viewBox="0 0 24 24" fill="currentColor"><path d="M13 2 3 14h7l-1 8 10-12h-7z"/></svg>';

export const ICON_STAT_PLAYERS =
  '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="8" r="4"/><path d="M4 20c0-4.4 3.6-8 8-8s8 3.6 8 8"/></svg>';


// Footer social icons - real, currently-true destinations (same ones already wired up in
// production nginx as /twitch, /discord, /steam_aion2 redirects). Official brand marks
// (simple-icons project), not hand-drawn approximations.
export const ICON_SOCIAL_TWITCH =
  '<svg viewBox="0 0 24 24" fill="currentColor"><path d="M11.571 4.714h1.715v5.143H11.57zm4.715 0H18v5.143h-1.714zM6 0L1.714 4.286v15.428h5.143V24l4.286-4.286h3.428L22.286 12V0zm14.571 11.143l-3.428 3.428h-3.429l-3 3v-3H6.857V1.714h13.714Z"/></svg>';

export const ICON_SOCIAL_DISCORD =
  '<svg viewBox="0 0 24 24" fill="currentColor"><path d="M20.317 4.3698a19.7913 19.7913 0 00-4.8851-1.5152.0741.0741 0 00-.0785.0371c-.211.3753-.4447.8648-.6083 1.2495-1.8447-.2762-3.68-.2762-5.4868 0-.1636-.3933-.4058-.8742-.6177-1.2495a.077.077 0 00-.0785-.037 19.7363 19.7363 0 00-4.8852 1.515.0699.0699 0 00-.0321.0277C.5334 9.0458-.319 13.5799.0992 18.0578a.0824.0824 0 00.0312.0561c2.0528 1.5076 4.0413 2.4228 5.9929 3.0294a.0777.0777 0 00.0842-.0276c.4616-.6304.8731-1.2952 1.226-1.9942a.076.076 0 00-.0416-.1057c-.6528-.2476-1.2743-.5495-1.8722-.8923a.077.077 0 01-.0076-.1277c.1258-.0943.2517-.1923.3718-.2914a.0743.0743 0 01.0776-.0105c3.9278 1.7933 8.18 1.7933 12.0614 0a.0739.0739 0 01.0785.0095c.1202.099.246.1981.3728.2924a.077.077 0 01-.0066.1276 12.2986 12.2986 0 01-1.873.8914.0766.0766 0 00-.0407.1067c.3604.698.7719 1.3628 1.225 1.9932a.076.076 0 00.0842.0286c1.961-.6067 3.9495-1.5219 6.0023-3.0294a.077.077 0 00.0313-.0552c.5004-5.177-.8382-9.6739-3.5485-13.6604a.061.061 0 00-.0312-.0286zM8.02 15.3312c-1.1825 0-2.1569-1.0857-2.1569-2.419 0-1.3332.9555-2.4189 2.157-2.4189 1.2108 0 2.1757 1.0952 2.1568 2.419 0 1.3332-.9555 2.4189-2.1569 2.4189zm7.9748 0c-1.1825 0-2.1569-1.0857-2.1569-2.419 0-1.3332.9554-2.4189 2.1569-2.4189 1.2108 0 2.1757 1.0952 2.1568 2.419 0 1.3332-.946 2.4189-2.1568 2.4189Z"/></svg>';

export const ICON_SOCIAL_STEAM =
  '<svg viewBox="0 0 24 24" fill="currentColor"><path d="M11.979 0C5.678 0 .511 4.86.022 11.037l6.432 2.658c.545-.371 1.203-.59 1.912-.59.063 0 .125.004.188.006l2.861-4.142V8.91c0-2.495 2.028-4.524 4.524-4.524 2.494 0 4.524 2.031 4.524 4.527s-2.03 4.525-4.524 4.525h-.105l-4.076 2.911c0 .052.004.105.004.159 0 1.875-1.515 3.396-3.39 3.396-1.635 0-3.016-1.173-3.331-2.727L.436 15.27C1.862 20.307 6.486 24 11.979 24c6.627 0 11.999-5.373 11.999-12S18.605 0 11.979 0zM7.54 18.21l-1.473-.61c.262.543.714.999 1.314 1.25 1.297.539 2.793-.076 3.332-1.375.263-.63.264-1.319.005-1.949s-.75-1.121-1.377-1.383c-.624-.26-1.29-.249-1.878-.03l1.523.63c.956.4 1.409 1.5 1.009 2.455-.397.957-1.497 1.41-2.454 1.012H7.54zm11.415-9.303c0-1.662-1.353-3.015-3.015-3.015-1.665 0-3.015 1.353-3.015 3.015 0 1.665 1.35 3.015 3.015 3.015 1.663 0 3.015-1.35 3.015-3.015zm-5.273-.005c0-1.252 1.013-2.266 2.265-2.266 1.249 0 2.266 1.014 2.266 2.266 0 1.251-1.017 2.265-2.266 2.265-1.253 0-2.265-1.014-2.265-2.265z"/></svg>';


/** One item in the homepage's floating stats card (icon + big number + label) - distinct from the
 * generic statCard() above, which other pages (boss/instance stat rows) still use unmodified. */
export function homeStatItem(icon, value, label) {
  return el("div", { className: "home-stat-item" }, [
    el("div", { className: "home-stat-icon", innerHTML: icon }),
    el("div", { className: "home-stat-text" }, [
      el("strong", { textContent: value }),
      el("span", { textContent: label }),
    ]),
  ]);
}


// ---- Group leaderboard: top three as cards, the rest as compact rows; sortable in the browser ----
export const CLASS_EMBLEM = { Gladiator: "gladiator", Templar: "templar", Ranger: "ranger", Assassin: "assassin", Spiritmaster: "elementalist", Sorcerer: "sorcerer", Cleric: "cleric", Chanter: "chanter", Brawler: "fighter" };

export const MEDAL_COLORS = ["#f0b030", "#b9c2cc", "#d08a4a"];


// Duotone filters (one per emblem): the silver/gold emblem keeps its shading, dark -> class colour -> light.
// Added to the page once, on first use; an emblem opts in with `tint` and picks its filter via --tint.
export function ensureEmblemTints() {
  if (document.getElementById("emblem-tints")) {
    return;
  }
  const mixTo = (c, target, a) => c.map((v) => v + (target - v) * a);
  const filters = Object.entries(CLASS_EMBLEM)
    .map(([className, file]) => {
      const hex = classMeta(className).color;
      const c = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255);
      const dark = mixTo(c, 0, 0.62);
      const light = mixTo(c, 1, 0.55);
      const table = (ch) => `${dark[ch].toFixed(3)} ${c[ch].toFixed(3)} ${light[ch].toFixed(3)}`;
      return `<filter id="emblem-tint-${file}" color-interpolation-filters="sRGB"><feColorMatrix type="matrix" values="0.33 0.33 0.33 0 0 0.33 0.33 0.33 0 0 0.33 0.33 0.33 0 0 0 0 0 1 0"/><feComponentTransfer><feFuncR type="table" tableValues="${table(0)}"/><feFuncG type="table" tableValues="${table(1)}"/><feFuncB type="table" tableValues="${table(2)}"/></feComponentTransfer></filter>`;
    })
    .join("");
  const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
  svg.id = "emblem-tints";
  svg.setAttribute("width", "0");
  svg.setAttribute("height", "0");
  svg.setAttribute("aria-hidden", "true");
  svg.style.position = "absolute";
  svg.innerHTML = filters;
  document.body.append(svg);
}


export function classEmblem(className, small, tint) {
  const file = CLASS_EMBLEM[className];
  if (!file) {
    return classIcon(className);
  }
  if (tint) {
    ensureEmblemTints();
  }
  return el("img", { className: `lb-emblem${small ? " sm" : ""}${tint ? " tinted" : ""}`, src: `/images/aion2/classes/${file}.webp`, alt: classLabel(className), title: classLabel(className), loading: "lazy", style: tint ? `--tint:url(#emblem-tint-${file})` : "" });
}


// m:ss - short enough to sit next to "Zeitpunkt"/"App Version" in a two-column meta table, unlike
// the full duration-implying-precision formatting a stopwatch library would produce.
export function formatDuration(totalSeconds) {
  const rounded = Math.round(totalSeconds);
  const minutes = Math.floor(rounded / 60);
  const seconds = rounded % 60;
  return `${minutes}:${String(seconds).padStart(2, "0")}`;
}


// The database stamps its own columns (createdAt, updatedAt) as UTC "2026-10-04 15:35:14", without a zone: a
// browser reads that as LOCAL time, which made a fresh run look two hours old in Germany. Everything the API
// sends as a timestamp goes through this.
export function parseServerTime(value) {
  const text = String(value);
  return new Date(/^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d$/.test(text) ? `${text.replace(" ", "T")}Z` : text);
}


// "vor 2h" style relative time for the homepage's recent-activity feed - real elapsed time from
// the encounter's own createdAt, never a made-up freshness label.
export function formatRelativeTime(iso) {
  const minutes = Math.round((Date.now() - parseServerTime(iso).getTime()) / 60000);
  if (minutes < 1) {
    return t("time.justNow");
  }
  if (minutes < 60) {
    return t("time.minutesAgo", { count: minutes });
  }
  const hours = Math.round(minutes / 60);
  if (hours < 24) {
    return t("time.hoursAgo", { count: hours });
  }
  return t("time.daysAgo", { count: Math.round(hours / 24) });
}


export function renderNotFound() {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("notFound.title")]);
  app.replaceChildren(el("h2", { textContent: t("notFound.title") }), el("p", {}, [link(t("notFound.backHome"), "/")]));
}


export function navigate(path, { replace = false } = {}) {
  keepServerTitleState.value = false;
  path = withLangPrefix(path);
  if (replace) {
    history.replaceState(null, "", path);
  } else {
    history.pushState(null, "", path);
  }
  return route();
}


export async function route() {
  const firstDraw = hydratingState.value;
  if (featuresCleanupState.value) {
    featuresCleanupState.value();
    featuresCleanupState.value = null;
  }
  markActiveNav();
  // Old links such as /instances#nightmare move to the real address of that category.
  if (appPathname().replace(/\/+$/, "") === "/instances" && INSTANCE_TAB_ORDER.includes(location.hash.replace("#", ""))) {
    history.replaceState(null, "", withLangPrefix(`/instances/${location.hash.replace("#", "")}`));
  }
  const path = appPathname().replace(/\/+$/, "") || "/";
  const params = new URLSearchParams(location.search);
  const segments = path.split("/").filter(Boolean);

  let section;
  let param;
  if (segments.length === 0) {
    currentGameState.value = DEFAULT_GAME;
    section = "home";
  } else if (segments[0] === "download") {
    section = "download";
  } else if (segments[0] === "features") {
    section = "features";
  } else if (segments[0] === "changelog") {
    section = "changelog";
  } else if (segments[0] === "twitch-drops") {
    section = "twitch-drops";
  } else if (segments[0] === "legions" || segments[0] === "guilds") {
    section = "guilds";
    param = segments[1];
  } else if (segments[0] === "p" && segments[1]) {
    section = "private-stats";
    param = segments[1];
  } else if (segments[0] === "feedback") {
    section = "feedback";
  } else if (segments[0] === "privacy") {
    section = "privacy";
  } else if (segments[0] === "terms") {
    section = "terms";
  } else if (segments[0] === "aion2") {
    // Old address with the game segment: same page without it.
    location.replace(withLangPrefix(`/${segments.slice(1).join("/") || "instances"}`) + location.search + location.hash);
    return;
  } else if (APP_SECTIONS.includes(segments[0])) {
    section = segments[0];
    param = segments[1];
    if (section === "compare") {
      param = segments[1];
    }
  } else {
    section = "notfound";
  }

  const isHome = section === "home";

  try {
    if (isHome) {
      await renderHome();
    } else if (section === "download") {
      await (await pg("download")).renderDownload();
    } else if (section === "features") {
      (await pg("features")).renderFeatures();
    } else if (section === "aion-2-dps-meter") {
      (await pg("guide")).renderGuide();
    } else if (section === "how-it-works") {
      await (await pg("guide")).renderArticle();
    } else if (section === "changelog") {
      await (await pg("changelog")).renderChangelog();
    } else if (section === "twitch-drops") {
      await (await pg("info")).renderTwitchDrops();
    } else if (section === "stats") {
      await (await pg("info")).renderStats();
    } else if (section === "status") {
      await (await pg("info")).renderStatus();
    } else if (section === "announcements") {
      await (await pg("info")).renderAnnouncements();
    } else if (section === "patchnotes") {
      await (await pg("info")).renderPatchnotes();
    } else if (section === "guilds") {
      await (param ? (await pg("guilds")).renderGuild(param) : (await pg("guilds")).renderGuilds());
    } else if (section === "private-stats") {
      await (await pg("info")).renderStats(param);
    } else if (section === "feedback") {
      (await pg("legal")).renderFeedback();
    } else if (section === "privacy") {
      await (await pg("legal")).renderPrivacy();
    } else if (section === "terms") {
      await (await pg("legal")).renderTerms();
    } else if (section === "about") {
      await (await pg("legal")).renderAbout();
    } else if (section === "worldbosses" && !param) {
      await (await pg("bosses")).renderWorldBosses();
    } else if ((section === "worldbosses" || section === "instances") && param && segments[2] === "statistics") {
      await (await pg("bosses")).renderInstanceStatistics(param, params);
    } else if (section === "worldbosses") {
      await (await pg("bosses")).renderBosses(param, params);
    } else if (section === "instances" && (!param || INSTANCE_TAB_ORDER.includes(param))) {
      await (await pg("bosses")).renderInstances(param, segments[2], segments[3]);
    } else if (section === "instances") {
      await (await pg("bosses")).renderBosses(param, params);
    } else if (section === "bosses" && param) {
      await (await pg("bosses")).renderLeaderboard(param, params, segments[2] === "statistics");
    } else if (section === "encounters" && param) {
      await (await pg("encounter")).renderEncounter(param);
    } else if (section === "participants" && param) {
      await (await pg("encounter")).renderParticipant(param);
    } else if (section === "players" && param) {
      await (await pg("profile")).renderPlayerProfile(param);
    } else if (section === "compare" && param === "runs") {
      await (await pg("compare")).renderCompareRuns(params);
    } else if (section === "compare" && param === "players") {
      await (await pg("compare")).renderComparePlayers(params);
    } else if (section === "search" && params.get("q")) {
      await (await pg("search")).renderSearchResults(params.get("q"));
    } else {
      renderNotFound();
    }
  } catch (err) {
    app.replaceChildren(el("p", { className: "error", role: "alert", textContent: t("general.error", { msg: err.message }) }));
  } finally {
    hydratingState.value = false;
  }

  // Appended once here, after whichever branch above replaced #app's content - every route gets
  // it this way (including the error branch), not just whichever render function remembered to
  // build it itself. See buildSiteFooter's own remarks.
  app.appendChild(buildSiteFooter());
  // A click or the language switcher changes the page without a load: tell screen readers the new title, and put them back at the top of it.
  if (!firstDraw) {
    const status = document.getElementById("route-status");
    if (status) status.textContent = document.title;
  }
}
