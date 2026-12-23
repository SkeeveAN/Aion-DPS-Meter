import { t } from "../i18n.js";
import { FEATURE_VERSION, SITE_TITLE, app, el, featuresCleanupState, link, setBreadcrumb, setTitle } from "../app-common.js";
import { FEATURE_BG_ALTERNATIVES, FEATURE_BLOCKS, FEATURE_FLIPPED, FEATURE_NO_BACKDROP } from "./shared.js";


export const SVG = (d, size = 30) => `<svg viewBox="0 0 24 24" width="${size}" height="${size}" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${d}</svg>`;

export const FEATURE_CARDS = [
  ["newui", '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M3 9h18M9 9v11"/>'],
  ["dashboard", '<rect x="3" y="3" width="8" height="8" rx="1.5"/><rect x="13" y="3" width="8" height="5" rx="1.5"/><rect x="13" y="10" width="8" height="11" rx="1.5"/><rect x="3" y="13" width="8" height="8" rx="1.5"/>'],
  ["designer", '<rect x="3" y="4" width="18" height="12" rx="2" stroke-dasharray="3 2"/><path d="M9 20h6M12 16v4M7 9h4v3H7z"/>'],
  ["creative", '<path d="M4 7h16M4 12h10M4 17h13"/><path d="m17 13 3 3-3 3"/>'],
  ["modes", '<rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/>'],
  ["meter", '<path d="M5 20V10M12 20V4M19 20v-7"/>'],
  ["details", '<path d="M12 3v9h9"/><path d="M20.5 15A9 9 0 1 1 9 3.5"/>'],
  ["assist", '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3.500 2"/><path d="M12 3v2M3 12h2"/>'],
  ["bossfight", '<path d="M12 3 4 7v5c0 4.500 3.200 7.500 8 9 4.800-1.500 8-4.500 8-9V7z"/><path d="M12 8v4M12 15h.01"/>'],
  ["character", '<circle cx="12" cy="8" r="4"/><path d="M4 21c1-4 4-6 8-6s7 2 8 6"/>'],
  ["checklist", '<rect x="4" y="3" width="16" height="18" rx="2"/><path d="m8 9 1.500 1.500L12 8M8 15l1.500 1.500L12 14M14 9h3M14 15h3"/>'],
  ["map", '<path d="m3 6 6-2 6 2 6-2v14l-6 2-6-2-6 2zM9 4v14M15 6v14"/>'],
  ["farmmap", '<path d="m3 6 6-2 6 2 6-2v14l-6 2-6-2-6 2z"/><circle cx="12" cy="11" r="2.500"/><path d="M12 13.500V16"/>'],
  ["weekpoints", '<circle cx="12" cy="12" r="9"/><path d="M12 12V3.500M12 12l6 3.500"/>'],
  ["petlevel", '<circle cx="7" cy="9" r="2"/><circle cx="12" cy="6" r="2"/><circle cx="17" cy="9" r="2"/><path d="M12 21c-3 0-5-2-5-4.500 0-2 2-4 5-4s5 2 5 4c0 2.500-2 4.500-5 4.500z"/>'],
  ["timetable", '<rect x="3" y="5" width="18" height="16" rx="2"/><path d="M8 3v4M16 3v4M3 10h18"/>'],
  ["worldboss", '<path d="M12 3c-3 0-6 2.5-6 6v4l-2 4h5a3 3 0 0 0 6 0h5l-2-4V9c0-3.500-3-6-6-6z"/>'],
  ["network", '<path d="M2 9a15 15 0 0 1 20 0M5 12.5a10 10 0 0 1 14 0M8.5 16a5 5 0 0 1 7 0"/><path d="M12 19.5h.01"/>'],
  ["hotkeys", '<rect x="2" y="6" width="20" height="12" rx="2"/><path d="M6 10h.01M10 10h.01M14 10h.01M18 10h.01M7 14h10"/>'],
  ["announcements", '<path d="M3 11v3a1 1 0 0 0 1 1h2l4 4V6L6 10H4a1 1 0 0 0-1 1z"/><path d="M15 9a4 4 0 0 1 0 6M18 6a8 8 0 0 1 0 12"/>'],
  ["twitchdrops", '<rect x="3" y="8" width="18" height="4" rx="1"/><path d="M12 8v13M5 12v7a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2v-7M7.5 8a2.5 2.5 0 0 1 0-5C10 3 12 8 12 8s2-5 4.5-5a2.5 2.5 0 0 1 0 5"/>'],
  ["craft", '<path d="m14 4 6 6-3 3-6-6zM11.500 7.500 4 15l-1 5 5-1 7.500-7.500"/>'],
];

export const FEATURE_TINTS = { meter: "#ff8a3d", modes: "#4fb4ff", overlay: "#ffc55a", details: "#34d3c0", sessions: "#e0a04a", character: "#ffc55a", map: "#3ee0b0", timetable: "#ffb347", worldboss: "#ff5a4f", hotkeys: "#b08cff", announcements: "#4fd1c5", twitchdrops: "#9146ff", network: "#4fb4ff", bossfight: "#ff5a4f", assist: "#6fb8ff", checklist: "#ffc55a", petlevel: "#7bd88f", craft: "#ff9a55", newui: "#ffb347", creative: "#ff8a3d", dashboard: "#4fb4ff", designer: "#ffba42", weekpoints: "#ffc55a", farmmap: "#7bd88f" };

// Icons of the "And more" cards (shield, upload, clock, refresh, globe, code, target, broadcast, lock).
export const FEATURE_MORE_ICONS = [
  '<path d="M12 3 4 6v6c0 5 3.5 8 8 9 4.5-1 8-4 8-9V6z"/><path d="m9 12 2 2 4-4"/>',
  '<path d="M12 16V4M7 9l5-5 5 5"/><path d="M4 20h16"/>',
  '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',
  '<path d="M20 12a8 8 0 1 1-2.3-5.6"/><path d="M20 4v5h-5"/>',
  '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18"/>',
  '<path d="m8 8-4 4 4 4M16 8l4 4-4 4M14 5l-4 14"/>',
  '<circle cx="12" cy="12" r="8"/><circle cx="12" cy="12" r="3"/><path d="M12 2v3M12 19v3M2 12h3M19 12h3"/>',
  '<rect x="3" y="5" width="18" height="11" rx="2"/><path d="M8 20h8M12 16v4"/>',
  '<rect x="5" y="11" width="14" height="9" rx="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3"/>',
  '<rect x="4" y="3" width="16" height="18" rx="2"/><path d="m8 9 1.5 1.5L12 8M8 15l1.5 1.5L12 14M14 9h3M14 15h3"/>',
  '<circle cx="12" cy="12" r="9"/><circle cx="8.5" cy="10" r="1.3"/><circle cx="12" cy="7.5" r="1.3"/><circle cx="15.5" cy="10" r="1.3"/><path d="M12 21c-1.5 0-2-1.5-1-2.5s0-2.5-2-2.5"/>',
  '<rect x="2" y="6" width="20" height="12" rx="2" stroke-dasharray="3 2"/><path d="M6 10h.01M10 10h.01M14 10h.01M7 14h10"/>',
  '<path d="m12 3 8 4.500v9L12 21l-8-4.500v-9z"/><path d="M12 12v9M12 12 4 7.500M12 12l8-4.500"/>',
  '<rect x="5" y="3" width="14" height="18" rx="2"/><path d="M8 7h8M8 12h2M12 12h2M16 12h.01M8 16h2M12 16h2M16 16h.01"/>',
  '<path d="M3 17l5-6 4 3 5-8 4 5"/><path d="M3 21h18"/>',
  '<rect x="3" y="4" width="18" height="14" rx="2"/><path d="M7 9h5v4H7zM15 8h2M15 12h2M9 21h6"/>',
  '<rect x="3" y="3" width="8" height="8" rx="1.5"/><rect x="13" y="3" width="8" height="5" rx="1.5"/><rect x="13" y="10" width="8" height="11" rx="1.5"/><rect x="3" y="13" width="8" height="8" rx="1.5"/>',
  '<path d="M4 20V10M10 20V4M16 20v-7M22 20H2"/>',
  '<rect x="3" y="7" width="12" height="11" rx="2"/><path d="M9 4h12v11M18 4v0"/>',
  '<rect x="4" y="4" width="16" height="16" rx="2" stroke-dasharray="3 2"/><path d="M8 15l3-4 3 2 3-5"/>',
  '<path d="M12 4v10M9 11l3 3 3-3"/><circle cx="12" cy="18" r="1.500"/><path d="M4 20h16"/>',
  '<path d="M6 3h12v6l-3 3 3 3v6H6v-6l3-3-3-3z"/><path d="M10 8h4M10 16h4"/>',
  '<path d="M3 15c3-6 7-9 12-9l5 3-3 2c0 5-5 9-11 9z"/><circle cx="15" cy="10" r="1"/>',
  '<path d="M12 3 4 6v6c0 5 3.500 8 8 9 4.500-1 8-4 8-9V6z"/><path d="M9 13a4 4 0 0 1 6 0M7 10a7 7 0 0 1 10 0"/>',
  '<path d="M4 20V8M9 20V4M15 20V12M20 20V6"/><path d="M3 20h18"/>',
  '<circle cx="12" cy="9" r="5"/><path d="M10 8h.01M14 8h.01M10 12h4M9 20l3-3 3 3"/>',
  '<path d="M6 3h9l4 4v14H6z"/><path d="M14 3v5h5M9 13h7M9 17h7"/>'
];


// Lead sentence big, the remaining sentences as a check list (no extra translations needed).
export function featureText(block) {
  const [lead, ...rest] = t(`features.${block.id}.text`).split(/(?<=[。！？])|(?<=[.!?])\s+/).map((x) => x.trim()).filter(Boolean);
  return el("div", { className: "fx-copy" }, [
    block.badge ? el("span", { className: "fx-badge", textContent: t(`features.${block.badge}`) }) : null,
    el("h2", { textContent: t(`features.${block.id}.title`) }),
    el("p", { className: "lead", textContent: lead }),
    rest.length ? el("ul", {}, rest.map((x) => el("li", { textContent: x }))) : null,
  ].filter(Boolean));
}


export function renderFeatures() {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("breadcrumb.features")]);
  setTitle(`${t("features.title")} – ${SITE_TITLE}`);
  const scenes = FEATURE_BLOCKS.map((block, index) =>
    el("section", {
      id: `feature-${block.id}`,
      className: `fx-scene${FEATURE_FLIPPED.has(block.id) ? " flip" : ""}`,
      // The backdrop is a real picture in .fx-bg (not a CSS variable set by script: browser add-ons such as Dark Reader rewrite those and drop the picture); the browser loads it lazily, all of them together are 1.6 MB.
      style: `--tint:${FEATURE_TINTS[block.id]}`,
    }, [
      el("div", { className: "fx-bg" }, FEATURE_NO_BACKDROP.has(block.id) ? [] : [
        el("img", { className: "fx-bgimg", src: `/images/features/scene-${block.id}.webp?v=${FEATURE_VERSION}`, width: 1792, height: 576, alt: "", loading: index < 2 ? "eager" : "lazy", decoding: "async" }),
      ]),
      el("div", { className: "fx-inner" }, [
        featureText(block),
        el("div", { className: "fx-stage" }, block.images.map(([name, width, height, opt], n) =>
          el("img", {
            className: `fx-win${opt?.head ? " fx-head" : ""}${opt?.flat ? " fx-flat" : ""}`,
            src: `/images/features/${name}@2x.webp?v=${FEATURE_VERSION}`,
            width, height,
            loading: index === 0 ? "eager" : "lazy",
            alt: n === 0 ? t(`features.${block.id}.title`) : "",
            // Shown height per role: the main window and the second one next to it (flat overlay pictures are smaller); style.css fine-tunes each scene.
            style: `--h:${opt?.h ?? (block.images.length === 1 ? 440 : n === 0 ? 400 : 300)}px;--r:${(width / height).toFixed(4)};--w:${Math.round(((opt?.h ?? (block.images.length === 1 ? 440 : n === 0 ? 400 : 300)) * width) / height * 1.5)}px`,
          }),
        )),
      ]),
    ]),
  );
  // Jump bar: stays at the top while scrolling; the entry of the scene in view lights up (at the very end always the last one).
  const jump = el("nav", { className: "fx-jump" }, FEATURE_CARDS.map(([id, icon]) => {
    const a = el("a", { href: `#feature-${id}` }, [el("span", { className: "fx-ico", innerHTML: SVG(icon, 16) }), t(`features.card.${id}.title`)]);
    a.dataset.id = id;
    return a;
  }));
  const links = [...jump.querySelectorAll("a")];
  const spy = () => {
    const line = window.innerHeight * 0.35;
    let current = -1;
    scenes.forEach((s, i) => { if (s.getBoundingClientRect().top <= line) current = i; });
    if (window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 8) current = scenes.length - 1;
    links.forEach((a, i) => a.classList.toggle("on", i === current));
  };
  // At most one run per frame, however many scroll events the browser sends.
  let spyFrame = 0;
  const spyLater = () => {
    if (!spyFrame) {
      spyFrame = requestAnimationFrame(() => {
        spyFrame = 0;
        spy();
      });
    }
  };
  window.addEventListener("scroll", spyLater, { passive: true });
  window.addEventListener("resize", spyLater);
  // Backdrops load when a scene is within a few screens of the viewport; without IntersectionObserver all load at once, as before.
  // The next route() calls this: the page's window listeners must not outlive it (each visit would add a pair).
  featuresCleanupState.value = () => {
    window.removeEventListener("scroll", spyLater);
    window.removeEventListener("resize", spyLater);
    if (spyFrame) cancelAnimationFrame(spyFrame);
  };
  jump.addEventListener("click", (e) => {
    const a = e.target.closest("a");
    if (!a) return;
    e.preventDefault();
    document.getElementById(`feature-${a.dataset.id}`)?.scrollIntoView({ behavior: "smooth", block: "start" });
    history.replaceState(history.state, "", `${location.pathname}${location.search}#feature-${a.dataset.id}`);
  });
  const more = el("div", { className: "fx-mores" }, [1, 2, 3, 4, 5, 6, 8, 9, 12, 13, 14, 15, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27].map((n) => // 7 (boss fight overlay), 10 (checklist), 11 (design editor) and 16 (overlay designer) have scenes of their own or are part of one now
    el("div", { className: "fx-more-card" }, [
      el("span", { className: "fx-more-ico", innerHTML: SVG(FEATURE_MORE_ICONS[n - 1]) }),
      el("div", {}, [el("h3", { textContent: t(`features.more${n}.title`) }), el("p", { textContent: t(`features.more${n}.text`) })]),
    ]),
  ));
  app.replaceChildren(
    el("div", { className: "fx-page" }, [
      // The page's one heading is for search engines and screen readers; the scenes below carry the visible headings.
      el("h1", { className: "fx-sr", textContent: t("features.title") }),
      jump,
      ...scenes,
      el("section", { className: "fx-more" }, [el("h2", { textContent: t("features.more.heading") }), more]),
    ]),
  );
  spy();
  if (location.hash.startsWith("#feature-")) document.getElementById(location.hash.slice(1))?.scrollIntoView();
  // Layout designer (localhost only): /features?design drags the texts and pictures and saves them to feature-layout.json
  applyFeatureLayout(scenes).then(() => {
    if (/[?&]design\b/.test(location.search) && ["127.0.0.1", "localhost"].includes(location.hostname)) import("/feature-designer.js").then((m) => m.startDesigner(scenes));
  });
}


// feature-layout.json holds the hand-placed offsets (px at 1920 width) of each scene's text ("copy") and pictures ("win0", "win1"), written by the designer.
export function setFeatureOffset(node, pos) {
  node.style.setProperty("--dx", `${pos?.[0] ?? 0}px`);
  node.style.setProperty("--dy", `${pos?.[1] ?? 0}px`);
}

export async function applyFeatureLayout(scenes) {
  let layout = {};
  try {
    const res = await fetch("/feature-layout.json", { cache: "no-store" });
    if (res.ok) layout = await res.json();
  } catch { /* no saved layout yet */ }
  window.fxLayout = layout;
  window.fxBgAlternatives = FEATURE_BG_ALTERNATIVES;
  window.fxVersion = FEATURE_VERSION;
  for (const scene of scenes) {
    const saved = layout[scene.id.replace("feature-", "")];
    if (!saved) continue;
    if (saved.bg && FEATURE_BG_ALTERNATIVES[scene.id.replace("feature-", "")]?.includes(saved.bg)) scene.querySelector(".fx-bgimg").src = `/images/features/alt/${saved.bg}.webp?v=${FEATURE_VERSION}`;
    const copy = scene.querySelector(".fx-copy");
    if (copy && saved.copy) setFeatureOffset(copy, saved.copy);
    scene.querySelectorAll(".fx-win").forEach((win, n) => { if (saved[`win${n}`]) setFeatureOffset(win, saved[`win${n}`]); });
  }
}
