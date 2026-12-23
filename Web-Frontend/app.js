import { LOCALES, getLocale, setLangPrefix, setLocale, stripLangPrefix, t, withLangPrefix } from "./i18n.js";
import { initThemeSwitcher } from "./theme.js";
import { APP_SECTIONS, el, gp, hydratingState, keepServerTitleState, navigate, route } from "./app-common.js";


// Links shared before the URL change (#/bosses/12, #/download, …) still land where they used to:
// the hash is translated to the new path once, and the server then 301s numeric ids to slugs.
(function redirectLegacyHash() {
  const match = location.hash.match(/^#\/?(.*)$/);
  if (!match) {
    return;
  }
  const [section, param] = match[1].split("/");
  let target = null;
  if (!section) {
    target = "/instances";
  } else if (section === "download") {
    target = "/download";
  } else if (["instances", "bosses", "players", "encounters", "participants"].includes(section) && param) {
    target = `/${section}/${param}`;
  } else if (section === "search" && param) {
    target = `/search?q=${param}`;
  }
  if (target) {
    location.replace(target);
  }
})();

keepServerTitleState.value = hydratingState.value && stripLangPrefix(location.pathname) !== location.pathname && !!document.querySelector("link[rel=alternate][hreflang]");


// Language switcher in the header - persists via i18n.setLocale(), then re-renders the static
// header text and the current route so everything reflects the new language immediately.
function setupLanguageSwitcher() {
  const select = document.getElementById("lang-switcher");
  select.replaceChildren(
    ...LOCALES.map((l) => el("option", { value: l.code, textContent: `${l.flag} ${l.label}` })),
  );
  select.value = getLocale();
  select.addEventListener("change", async () => {
    await setLocale(select.value);
    // The address carries the language: /features becomes /de/features (English has none), as the links of the page do.
    setLangPrefix(select.value);
    keepServerTitleState.value = false;
    history.replaceState(history.state, "", withLangPrefix(location.pathname) + location.search + location.hash);
    localizeAnchors(document);
    applyStaticTranslations();
    initThemeSwitcher(t);
    drawSiteMaintenance();
    route();
  });
}


function applyStaticTranslations() {
  document.getElementById("search-input").placeholder = t("nav.searchPlaceholder");
  document.getElementById("search-button").textContent = t("nav.searchButton");
  document.getElementById("feedback-link").textContent = t("nav.feedback");
  document.getElementById("nav-features").textContent = t("nav.features");
  document.getElementById("nav-guilds").textContent = t("guild.listTitle");
  document.getElementById("nav-stats").textContent = t("stats.heading");
  document.getElementById("nav-twitch-drops").textContent = "Twitch Drops";
  document.getElementById("nav-status").textContent = t("status.title");
  document.getElementById("nav-announcements").textContent = t("ann.title");
  document.getElementById("nav-patchnotes").textContent = t("pn.title");
  document.getElementById("nav-toggle").setAttribute("aria-label", t("nav.menu"));
  document.getElementById("search-label").textContent = t("nav.searchLabel");
  document.getElementById("skip-link").textContent = t("a11y.skip");
  document.getElementById("nav-main").setAttribute("aria-label", t("nav.main"));
  document.getElementById("breadcrumb").setAttribute("aria-label", t("nav.breadcrumb"));
  document.getElementById("theme-switcher").setAttribute("aria-label", t("nav.theme"));
  document.getElementById("lang-switcher").setAttribute("aria-label", t("nav.language"));
}


// Mobile hamburger/drawer (aiondps_design_pack_v1 section 15) - see index.html's #nav-toggle and
// style.css's 720px breakpoint. Above that breakpoint #header-controls is always visible and this
// button is hidden, so the .open class simply never matters there.
function setupNavToggle() {
  const toggle = document.getElementById("nav-toggle");
  const controls = document.getElementById("header-controls");
  toggle.addEventListener("click", () => {
    const isOpen = controls.classList.toggle("open");
    toggle.setAttribute("aria-expanded", String(isOpen));
  });
  // A link inside the drawer (game switch, download, server picker) navigates the page - the
  // drawer should close rather than stay open over the new page underneath it.
  controls.addEventListener("click", (e) => {
    if (e.target.closest("a")) {
      controls.classList.remove("open");
      toggle.setAttribute("aria-expanded", "false");
    }
  });
}


// /download/latest is not a page of the app but the server's redirect to the installer: a click on it must reach the server (the app would
// swallow it, show the download page again and only a reload - which asks the server - started the download).
const SERVER_PATHS = ["/download/latest"];


function isAppPath(pathname) {
  pathname = stripLangPrefix(pathname);
  if (SERVER_PATHS.includes(pathname.replace(/\/+$/, ""))) {
    return false;
  }

  return pathname === "/" || APP_SECTIONS.includes(pathname.split("/")[1]);
}


// Every link of the page carries the language of the address (/de/features), however it was built: the static header and footer, the
// pages drawn by the code and anything added later. Crawlers follow these links, and so a language version leads to its own pages.
function localizeAnchor(a) {
  const href = a.getAttribute("href");
  if (!href || !href.startsWith("/") || href.startsWith("//")) {
    return;
  }
  const bare = stripLangPrefix(href);
  if (!isAppPath(bare.split(/[?#]/)[0])) {
    return;
  }
  const next = withLangPrefix(bare);
  if (next !== href) {
    a.setAttribute("href", next);
  }
}

function localizeAnchors(root) {
  if (root.matches?.("a[href]")) {
    localizeAnchor(root);
  }
  root.querySelectorAll("a[href^='/']").forEach(localizeAnchor);
}

new MutationObserver((records) => {
  for (const record of records) {
    for (const node of record.addedNodes) {
      if (node.nodeType === 1) {
        localizeAnchors(node);
      }
    }
  }
}).observe(document.body, { childList: true, subtree: true });

localizeAnchors(document);


// Internal links navigate in place (History API) instead of reloading; anything else - external
// links, modifier-clicks for a new tab, downloads, static files - keeps the browser's default.
document.addEventListener("click", (e) => {
  const anchor = e.target.closest("a[href]");
  if (!anchor || anchor.target === "_blank" || anchor.hasAttribute("download") || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) {
    return;
  }
  const url = new URL(anchor.href, location.href);
  if (url.origin !== location.origin || !isAppPath(url.pathname)) {
    return;
  }
  e.preventDefault();
  if (url.hash && url.pathname + url.search === location.pathname + location.search) {
    const target = document.getElementById(url.hash.slice(1));
    target?.scrollIntoView({ behavior: "smooth", block: "start" });
    // the skip link (and any link to a block that cannot take focus by itself) moves the keyboard along
    if (target?.getAttribute("tabindex") === "-1") target.focus({ preventScroll: true });
    return;
  }
  if (url.pathname + url.search !== location.pathname + location.search) {
    navigate(url.pathname + url.search);
  }
});


document.getElementById("search-form").addEventListener("submit", (e) => {
  e.preventDefault();
  const query = document.getElementById("search-input").value.trim();
  if (query) {
    navigate(gp(`/search?q=${encodeURIComponent(query)}`));
  }
});


// A running maintenance is shown on every page: a bar under the header that leads to the server status page (details there). It asks the same small answer the
// desktop meter uses (GET /api/server-status/live) once a minute and shows nothing while the login is open or the state is not known.
let siteMaintLive = null;

function drawSiteMaintenance() {
  document.getElementById("site-maint")?.remove();
  if (siteMaintLive?.state !== "maintenance") {
    return;
  }
  const bar = el("a", { id: "site-maint", className: "site-maint", href: gp("/status") }, [
    el("i", { className: "status-dot maintenance" }),
    el("strong", { textContent: t("status.liveMaint") }),
    el("span", { textContent: t("status.siteMaintLink") }),
  ]);
  document.querySelector("header")?.after(bar);
}

async function refreshSiteMaintenance() {
  try {
    const res = await fetch("/api/server-status/live", { headers: { Accept: "application/json" } });
    siteMaintLive = res.ok ? await res.json() : null;
  } catch {
    siteMaintLive = null;
  }
  drawSiteMaintenance();
}

setInterval(() => void refreshSiteMaintenance(), 60_000);

void refreshSiteMaintenance();


window.addEventListener("popstate", () => {
  keepServerTitleState.value = false;
  route();
});

setupLanguageSwitcher();

initThemeSwitcher(t);

setupNavToggle();

applyStaticTranslations();

route();
