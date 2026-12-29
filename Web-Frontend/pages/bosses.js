import { BOSS_IMAGES, INSTANCE_FACTS, INSTANCE_FOCUS, INSTANCE_IMAGES, INSTANCE_MIN_LEVEL, smallPhoto } from "../game-data.js";
import { formatDate, formatDateShort, formatNumber, getLocale, t } from "../i18n.js";
import { buildBossStats, buildGearFilters, buildInstanceStats } from "../boss-stats.js";
import { INSTANCE_TAB_ORDER, MEDAL_COLORS, app, bossCards, classEmblem, classIcon, classLabel, classMeta, currentGameState, diffPill, difficultyOf, displayName, el, factionIcon, fetchJson, formatDuration, gameCrumbs, gp, icon, iconLabel, isLayerTwo, link, partialBadge, seasonBadge, serverLabel, setBreadcrumb, showLoading } from "../app-common.js";
import { EXPEDITION_BOSS_ORDER, crumbInstanceName, crumbWithPill, instanceDiffPill, modeLabel, profileIcon, statCard } from "./shared.js";


// Shared by the instance grid and the boss grid below - a "poster" tile is just a photo (optional),
// a dark scrim for legibility, and a light title overlaid on top, linking somewhere. objectPosition
// defaults to centered (right for a landscape instance photo) but a boss portrait is a tall
// character render - "top" keeps the face in frame instead of centering on the torso.
export function posterCard(href, photo, title, objectPosition, badge) {
  const children = [el("div", { className: "poster-scrim" })];
  if (badge) {
    children.push(el("div", { className: badge.final ? "poster-badge poster-badge--final" : "poster-badge", textContent: badge.text }));
  }
  if (photo) {
    const img = icon(smallPhoto(photo), "poster-photo");
    if (objectPosition) {
      img.style.objectPosition = objectPosition;
    }
    children.unshift(img);
  }
  children.push(el("div", { className: "poster-title", textContent: title }));
  // The title text is always white (matches a real photo's own dark scrim) - without one, the
  // card needs its own fixed dark backdrop instead of the theme's --color-surface, which is
  // near-white on the light theme and would make that white text unreadable (see .poster-card
  // vs .poster-card--no-photo in style.css).
  return el("a", { className: photo ? "poster-card" : "poster-card poster-card--no-photo", href }, children);
}


/** displayName() plus " ( Lv. N )" when INSTANCE_MIN_LEVEL has an entry for this instance - per
 * the user, for the instance grid's own card titles. No suffix (not "Lv. ?" or similar) when the
 * level isn't known, same "don't show, don't guess" rule INSTANCE_IMAGES already follows. */
export function instanceCardLabel(instance) {
  const level = INSTANCE_MIN_LEVEL[instance.name];
  return level === undefined ? displayName(instance) : `${displayName(instance)} ( Lv. ${level} )`;
}


/** Highest minimum level first, unknown-level instances last (not first - an unranked instance is
 * not the same as a confirmed low-level one) - per the user. Stable, so instances that tie (most
 * classic-Aion ones, which have no entry at all yet) keep the API's own name order. */
export function byMinLevelDescending(a, b) {
  const av = INSTANCE_MIN_LEVEL[a.name] ?? -1;
  const bv = INSTANCE_MIN_LEVEL[b.name] ?? -1;
  return bv - av;
}


// World bosses (Verteron, Altgard, Abyss) are their own area (/worldbosses), not an instance category.
export const isWorldBossArea = (instance) => instance?.category === "worldboss";

export const areaPath = (instance) => (isWorldBossArea(instance) ? `/worldbosses/${instance.slug}` : `/instances/${instance.slug}`);


export function areaCrumbs(instance) {
  return isWorldBossArea(instance) ? [link(t("breadcrumb.home"), "/"), link(t("category.worldboss"), gp("/worldbosses"))] : gameCrumbs();
}


export function baseInstanceName(i) {
  return i.name.replace(/ \(Conquest(, Hard)?\)$/, "");
}


/** Card with photo, name and facts (level, players are only shown where the data has them). */
export function instanceFactCard(i, { chips = [], label, noStage = false } = {}) {
  const level = INSTANCE_MIN_LEVEL[i.name];
  const facts = INSTANCE_FACTS[i.name] ?? {};
  const photo = INSTANCE_IMAGES[i.name];
  const pills = [];
  // A card with several difficulties or stages (chips) names no level, players or item level: those differ per entry and the card cannot switch between them.
  if (level !== undefined && chips.length === 0) {
    pills.push(t("instances.levelFrom", { n: level }));
  }
  if (facts.players && chips.length === 0) {
    pills.push(t("instances.playersRange", { n: facts.players.replace("-", "–") }));
  }
  // Since season 2 the expeditions ask for combat power instead of item level (0 = nothing required).
  if (facts.combatPower !== undefined) {
    if (facts.combatPower > 0 && chips.length === 0) {
      pills.push(t("instances.combatPowerPill", { n: formatNumber(facts.combatPower) }));
    }
  } else if (facts.itemLevel && chips.length === 0) {
    pills.push(t("instances.itemLevelPill", { n: formatNumber(facts.itemLevel) }));
  }
  const title = [document.createTextNode(label ?? displayName(i))];
  const stage = noStage ? null : instanceDiffPill(i.category, i.name);
  if (stage) {
    title.push(" ", stage);
  }
  const text = [el("b", {}, title)];
  if (pills.length > 0) {
    text.push(el("div", { className: "ip-meta" }, pills.map((p) => el("span", { className: "ip-pill", textContent: p }))));
  }
  if (chips.length > 0) {
    text.push(el("div", { className: "ip-chips" }, chips.map((c) => el("span", { className: "ip-chip", textContent: c }))));
  }
  return el("a", { className: "ip-card", href: gp(areaPath(i)) }, [photo ? icon(smallPhoto(photo), "ip-photo") : null, el("div", { className: "ip-text" }, text)].filter((x) => x != null));
}


export const CATEGORY_MODE_LIST = {
  ascension: ["easy", "medium", "hard", "extreme"],
  transcendence: ["1", "2", "3", "4"],
};


/** Sanctuaries and events that exist in several difficulties ("X (Easy)", "X", "X (Hard)") count as one place: one card in the overview, three switches on its pages. */
export const VARIANT_CATEGORIES = ["expedition", "sanctuary", "event"];

export const VARIANT_ORDER = ["easy", "normal", "hard", "explore", "conquest", "advanced"];


export function variantInfo(i) {
  if (i.category === "expedition") {
    return { base: baseInstanceName(i), mode: i.variant ?? "explore" };
  }
  const m = /^(.*) \((Easy|Hard)\)$/.exec(i.name);
  return { base: m ? m[1] : i.name, mode: m ? m[2].toLowerCase() : "normal" };
}


export function variantLabel(mode) {
  if (mode === "advanced") {
    return `${t("mode.conquest")} · ${t("mode.hardSub")}`;
  }
  return mode === "normal" ? t("mode.normalSub") : t(`mode.${mode}`);
}


/** The instances of one place in the order Easy, Normal, Hard (just the one for a place with a single difficulty). */
export function variantSiblings(instance, all) {
  const base = variantInfo(instance).base;
  return all
    .filter((x) => x.category === instance.category && variantInfo(x).base === base)
    .sort((a, b) => VARIANT_ORDER.indexOf(variantInfo(a).mode) - VARIANT_ORDER.indexOf(variantInfo(b).mode));
}


/** The places of a category, each once (its Normal entry, else the first), with the difficulties it has. */
export function variantGroups(list) {
  const seen = new Map();
  for (const i of list) {
    const base = variantInfo(i).base;
    if (!seen.has(base)) {
      seen.set(base, []);
    }
    seen.get(base).push(i);
  }
  return [...seen.values()].map((members) => {
    const sorted = variantSiblings(members[0], members);
    return { lead: sorted.find((x) => variantInfo(x).mode === "normal") ?? sorted[0], members: sorted };
  });
}


/** The switches above a place's pages (null for a place with one difficulty). */
export function variantSwitch(instance, all, suffix = "") {
  if (!instance || !VARIANT_CATEGORIES.includes(instance.category)) {
    return null;
  }
  const siblings = variantSiblings(instance, all);
  if (siblings.length < 2) {
    return null;
  }
  return el("nav", { className: "mode-chips" }, [
    el("span", { textContent: t("mode.heading") }),
    ...siblings.map((s) => el("a", { className: `mode-chip${s.slug === instance.slug ? " active" : ""}`, href: gp(`/instances/${s.slug}${suffix}`), textContent: variantLabel(variantInfo(s).mode) })),
  ]);
}


/** The difficulty chips and the Bosses / Statistics buttons of a dungeon on one line: chips left, buttons right. */
export function toolbarRow(chips, buttons) {
  if (!chips) {
    return buttons ? [buttons] : [];
  }
  return [el("div", { className: "instance-toolbar" }, [chips, buttons].filter((x) => x != null))];
}


export function variantCardsPane(list) {
  return el("div", { className: "ip-grid" }, variantGroups(list).map((g) => instanceFactCard(g.lead, { chips: g.members.length > 1 ? g.members.map((m) => variantLabel(variantInfo(m).mode)) : [], label: g.lead.category === "expedition" ? displayName({ name: baseInstanceName(g.lead), nameEn: baseInstanceName(g.lead) }) : undefined, noStage: true })));
}


// Season 2 (16 December 2026): Arkanis and Deus have stages 1-2, the Submerged Life Temple 1-3.
export const TRANSCENDENCE_STAGES = { "shattered-arkanis": ["1", "2"], "deus-research-base": ["1", "2"], "submerged-life-temple": ["1", "2", "3"] };


export function modeCardsPane(list, category) {
  const grid = (season) => el("div", { className: "ip-grid" }, list.map((i) => instanceFactCard(i, { chips: ((category === "transcendence" && (season === 2 || i.slug === "submerged-life-temple") && TRANSCENDENCE_STAGES[i.slug]) || CATEGORY_MODE_LIST[category]).map(modeLabel) })));
  if (category !== "transcendence") {
    return grid(2);
  }
  // Transcendence changed with season 2: two buttons (Season 1 / Season 2) like the Nightmare layers.
  const one = grid(1);
  const two = grid(2);
  const tabOne = el("button", { type: "button", className: "ip-tab", textContent: t("season.label", { n: 1 }) });
  const tabTwo = el("button", { type: "button", className: "ip-tab", textContent: t("season.label", { n: 2 }) });
  const show = (second) => {
    one.hidden = second;
    two.hidden = !second;
    tabOne.setAttribute("aria-pressed", String(!second));
    tabTwo.setAttribute("aria-pressed", String(second));
  };
  tabOne.addEventListener("click", () => show(false));
  tabTwo.addEventListener("click", () => show(true));
  show(true);
  return el("div", {}, [el("div", { className: "ip-tabs ip-layer-tabs" }, [tabOne, tabTwo]), one, two]);
}


export async function nightmarePane(list, startLayerTwo = false) {
  const entries = await Promise.all(
    list.map(async (instance) => {
      const bosses = await fetchJson(`/api/instances/${encodeURIComponent(instance.slug)}/bosses?game=${currentGameState.value}`).catch(() => []);
      return { instance, boss: bosses[0] ?? null };
    }),
  );
  const slots = ["a1", "a2", "b1", "b2", "n1", "n2", "z"];
  const lines = (cls, paths) => {
    const wrap = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    wrap.setAttribute("class", `ip-lines ${cls}`);
    wrap.setAttribute("viewBox", "0 0 110 426");
    wrap.setAttribute("preserveAspectRatio", "none");
    wrap.innerHTML = `<g fill="none" stroke="currentColor" stroke-width="2" vector-effect="non-scaling-stroke">${paths.map((d) => `<path d="${d}" vector-effect="non-scaling-stroke"/>`).join("")}</g>`;
    return wrap;
  };

  const detail = el("aside", { className: "ip-detail" });
  const nodes = [];
  let activeEntry = null;

  async function selectLevel(entry, mode, chip, levelBox, statBox) {
    levelBox.querySelectorAll(".ip-lvl").forEach((x) => x.classList.toggle("sel", x === chip));
    statBox.textContent = "…";
    try {
      const d = await fetchJson(`/api/bosses/${encodeURIComponent(entry.boss.slug)}/leaderboard?game=${currentGameState.value}&mode=${encodeURIComponent(mode)}`);
      const s = d.stats;
      const row = (label, value) => el("div", { className: "ip-row" }, [el("span", { textContent: label }), el("b", { textContent: value })]);
      statBox.replaceChildren(
        el("h4", { textContent: `${displayName(entry.boss)} · ${modeLabel(mode)}` }),
        row(t("nm.runs"), formatNumber(s.runCount)),
        row(t("nm.bestIdps"), s.bestIdps === null ? "–" : formatNumber(s.bestIdps)),
        row(t("nm.avgTime"), s.avgDurationSeconds === null ? "–" : formatDuration(s.avgDurationSeconds)),
        el("a", { className: "ip-open", href: gp(`/bosses/${entry.boss.slug}?mode=${encodeURIComponent(mode)}`), textContent: t("nm.openRanking") }),
      );
    } catch {
      statBox.textContent = "";
    }
  }

  function select(entry, node) {
    activeEntry = entry;
    nodes.forEach((n) => n.classList.toggle("active", n === node));
    const levelBox = el("div", { className: "ip-lvls" });
    const statBox = el("div", { className: "ip-stats" }, [el("p", { className: "ip-hint", textContent: t("nm.pickLevel") })]);
    for (let n = 1; n <= 10; n++) {
      const chip = el("button", { type: "button", className: "ip-lvl", textContent: String(n) });
      chip.addEventListener("click", () => selectLevel(entry, String(n), chip, levelBox, statBox));
      levelBox.append(chip);
    }
    detail.replaceChildren(
      el("div", { className: "ip-loc", textContent: displayName(entry.instance) }),
      el("h3", { textContent: entry.boss ? displayName(entry.boss) : "" }),
      el("div", { className: "ip-challenge", textContent: t("nm.challenge") }),
      levelBox,
      statBox,
    );
  }

  // Layer I (the seven bosses since the beginning) and, since season 2, Layer II (seven more): each has its own tree.
  const buildTree = (tierEntries) => {
    const treeChildren = [];
    tierEntries.forEach((entry, idx) => {
      if (!entry.boss) {
        return;
      }
      const photo = BOSS_IMAGES[entry.boss.name] ?? INSTANCE_IMAGES[entry.instance.name];
      const node = el("button", { type: "button", className: `ip-node ${slots[idx] ?? ""}` }, [
        el("span", { className: "ip-node-text" }, [el("small", { textContent: displayName(entry.instance) }), el("b", { textContent: displayName(entry.boss) })]),
        el("span", { className: "ip-node-pt", style: photo ? `background-image:url(${smallPhoto(photo)})` : "" }),
      ]);
      node.addEventListener("click", () => select(entry, node));
      nodes.push(node);
      treeChildren.push(node);
    });
    treeChildren.splice(4, 0, lines("l1", ["M0 48H55V103H110M0 158H55V103", "M0 268H55V323H110M0 378H55V323"]));
    treeChildren.push(lines("l2", ["M0 103H55V213H110M0 323H55V213"]));
    return el("div", { className: "ip-tree" }, treeChildren);
  };
  const layerOne = entries.filter((e) => !isLayerTwo(e.instance.name));
  const layerTwo = entries.filter((e) => isLayerTwo(e.instance.name));
  const treeOne = buildTree(layerOne);
  const trees = [];
  if (layerTwo.length > 0) {
    // Two buttons on top (Layer I / Layer II), one tree at a time.
    const treeTwo = buildTree(layerTwo);
    const tabOne = el("button", { type: "button", className: "ip-tab", textContent: t("nm.layer1") });
    const tabTwo = el("button", { type: "button", className: "ip-tab", textContent: t("nm.layer2") });
    const show = (two) => {
      treeOne.hidden = two;
      treeTwo.hidden = !two;
      tabOne.setAttribute("aria-pressed", String(!two));
      tabTwo.setAttribute("aria-pressed", String(two));
      const list = two ? layerTwo : layerOne;
      const first = list.find((x) => x.boss);
      const tree = two ? treeTwo : treeOne;
      if (first) {
        select(first, tree.querySelector(".ip-node"));
      }
    };
    // each layer has its own address (/instances/nightmare, /instances/nightmare/layer-2): it survives a reload and can be linked
    const go = (two) => {
      show(two);
      history.replaceState(null, "", gp(two ? "/instances/nightmare/layer-2" : "/instances/nightmare"));
    };
    tabOne.addEventListener("click", () => go(false));
    tabTwo.addEventListener("click", () => go(true));
    trees.push(el("div", { className: "ip-tabs ip-layer-tabs" }, [tabOne, tabTwo]), treeOne, treeTwo);
    treeTwo.hidden = true;
    tabOne.setAttribute("aria-pressed", "true");
    tabTwo.setAttribute("aria-pressed", "false");
    if (startLayerTwo) {
      show(true);
    }
  } else {
    trees.push(treeOne);
  }
  const tree = el("div", { className: "ip-trees" }, trees);
  if (nodes.length > 0 && !(startLayerTwo && layerTwo.length > 0)) {
    select(entries.find((e) => e.boss), nodes[0]);
  }
  return el("div", { className: "ip-nightmare" }, [tree, detail]);
}


export async function renderInstances(categoryParam, variantParam, stepParam) {
  const instances = await (async () => {
    setBreadcrumb([link(t("breadcrumb.home"), "/"), t("breadcrumb.instances")]);
    showLoading(t("loading.instances"));
    return fetchJson(`/api/instances?game=${currentGameState.value}`);
  })();
  if (instances.length === 0) {
    app.replaceChildren(el("h1", { className: "page-title", textContent: t("instances.heading") }), el("p", { className: "empty", textContent: t("instances.emptyNoInstances") }));
    return;
  }

  const groups = new Map();
  for (const i of instances.filter((x) => !isWorldBossArea(x))) {
    const key = i.category ?? "other";
    if (!groups.has(key)) {
      groups.set(key, []);
    }
    groups.get(key).push(i);
  }
  const categories = [...INSTANCE_TAB_ORDER.filter((c) => groups.has(c)), ...[...groups.keys()].filter((c) => !INSTANCE_TAB_ORDER.includes(c))];
  const countOf = (category) => {
    const list = groups.get(category);
    return VARIANT_CATEGORIES.includes(category) ? variantGroups(list).length : list.length;
  };
  const current = categories.includes(categoryParam) ? categoryParam : categories[0];

  // Every category has its own address (/instances/nightmare ...), so it can be linked, shared and found.
  const tabs = el(
    "nav",
    { className: "ip-tabs", "aria-label": t("instances.heading") },
    categories.map((c) => {
      const b = el("a", { className: "ip-tab", href: gp(`/instances/${c}`) }, [t(`category.${c}`), el("small", { textContent: String(countOf(c)) })]);
      b.setAttribute("aria-pressed", String(c === current));
      return b;
    }),
  );
  setBreadcrumb([link(t("breadcrumb.home"), "/"), categoryParam ? link(t("breadcrumb.instances"), gp("/instances")) : t("breadcrumb.instances"), ...(categoryParam ? [t(`category.${current}`)] : [])]);

  const list = [...groups.get(current)].sort((a, b) => a.sortOrder - b.sortOrder);
  let pane;
  if (current === "nightmare") {
    pane = await nightmarePane(list, variantParam === "layer-2");
  } else if (VARIANT_CATEGORIES.includes(current)) {
    pane = variantCardsPane(list);
  } else if (CATEGORY_MODE_LIST[current]) {
    pane = modeCardsPane(list, current);
  } else {
    pane = el("div", { className: "ip-grid" }, list.map((i) => instanceFactCard(i)));
  }
  app.replaceChildren(el("h1", { className: "page-title", textContent: t("instances.heading") }), tabs, el("div", { className: "ip-panel" }, [pane]));
  if (currentGameState.value === "aion2") {
    app.append(el("p", { className: "derived-note", textContent: t("aion2.derivedNote") }));
  }
}


/** Best iDPS / avg kill time / run count row (Backend/src/routes/bosses.ts statsForBossIds) - null
 * (never rendered as a zero) with zero runs, since "empty beats wrong" applies to stats exactly
 * like it does to assets: a boss/instance nobody has fought yet shows no stats row at all. */
export function fightStatsRow(stats) {
  if (!stats || stats.runCount === 0) {
    return null;
  }
  const cards = [];
  if (stats.bestIdps !== null) {
    cards.push(statCard(formatNumber(stats.bestIdps), t("stats.bestDps")));
  }
  if (stats.avgDurationSeconds !== null) {
    cards.push(statCard(formatDuration(stats.avgDurationSeconds), t("stats.avgTime")));
  }
  cards.push(statCard(formatNumber(stats.runCount), t("stats.runs")));
  return el("div", { className: "stats-row" }, cards);
}


/** Cinematic hero banner for an instance's boss list (aiondps_design_pack_v1 section 6) - only
 * ever real data: the instance's own photo (INSTANCE_IMAGES) and level (INSTANCE_MIN_LEVEL) when
 * known, the real boss count already fetched, and (once any exist) real best-DPS/run-count pills
 * from /api/instances/:id/stats. No difficulty/player-count pill - the API has no such fields yet,
 * and this project doesn't show a number it can't back with real data. */
export function instanceHero(instance, bossCount, stats) {
  const photo = INSTANCE_IMAGES[instance.name];
  const level = INSTANCE_MIN_LEVEL[instance.name];
  const pills = [];
  // The difficulty and the level differ per entry of a place with switches (the switches name the difficulty): the hero then shows the same pills as every other instance.
  if (level !== undefined && !VARIANT_CATEGORIES.includes(instance.category)) {
    pills.push(el("span", { className: "instance-hero-pill", textContent: `Lv. ${level}` }));
  }
  pills.push(
    el("span", {
      className: "instance-hero-pill",
      textContent: bossCount === 1 ? t("bosses.countLabelOne") : t("bosses.countLabel", { count: bossCount }),
    }),
  );
  if (stats && stats.runCount > 0) {
    if (stats.bestIdps !== null) {
      pills.push(el("span", { className: "instance-hero-pill", textContent: `${t("stats.bestDps")} ${formatNumber(stats.bestIdps)}` }));
    }
    pills.push(el("span", { className: "instance-hero-pill", textContent: `${formatNumber(stats.runCount)} ${t("stats.runs")}` }));
  }

  const children = [el("div", { className: "instance-hero-scrim" })];
  if (photo) {
    // Eager + high priority, unlike icon()'s card photos below the fold (aiondps_design_pack_v1
    // section 16: "Hero-Bilder priorisieren").
    const heroImg = el("img", { src: photo, alt: "", className: "instance-hero-photo", fetchPriority: "high" });
    heroImg.style.objectPosition = INSTANCE_FOCUS[instance.name] ?? "50% 50%";
    children.unshift(heroImg);
  }
  children.push(
    el("div", { className: "instance-hero-content" }, [
      el("h1", { className: "instance-hero-title", textContent: displayName(instance) }),
      el("div", { className: "instance-hero-meta" }, pills),
    ]),
  );
  return el("div", { className: "instance-hero" }, children);
}


/** World bosses: the areas (Verteron, Altgard, Abyss) as cards; each opens its boss list like an instance does. */
export async function renderWorldBosses() {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("category.worldboss")]);
  showLoading(t("loading.instances"));
  const areas = (await fetchJson(`/api/instances?game=${currentGameState.value}`)).filter(isWorldBossArea).sort((a, b) => a.sortOrder - b.sortOrder);
  if (areas.length === 0) {
    app.replaceChildren(el("p", { className: "empty", textContent: t("instances.emptyNoInstances") }));
    return;
  }
  app.replaceChildren(el("h2", { textContent: t("category.worldboss") }), el("div", { className: "ip-panel" }, [el("div", { className: "ip-grid" }, areas.map((i) => instanceFactCard(i)))]));
  if (currentGameState.value === "aion2") {
    app.append(el("p", { className: "derived-note", textContent: t("aion2.derivedNote") }));
  }
}



/** The period of a statistics page from its address: "last" or "current" week, null for all time (anything else is all time). */
function periodOf(params) {
  const week = params.get("week");
  return week === "last" || week === "current" ? week : null;
}

/** The statistics page of a dungeon (/instances/<dungeon>/statistics): every boss with its fight numbers and class medians, and the share of the classes. */
export async function renderInstanceStatistics(instanceSlug, params = new URLSearchParams()) {
  setBreadcrumb([...gameCrumbs(), t("breadcrumb.bosses")]);
  showLoading(t("loading.bosses"));
  const statsQuery = new URLSearchParams({ game: currentGameState.value });
  if (params.get("mode")) {
    statsQuery.set("mode", params.get("mode"));
  }
  if (params.get("gear")) {
    statsQuery.set("gear", params.get("gear"));
  }
  const week = periodOf(params);
  const [bosses, instances, stats, data] = await Promise.all([
    fetchJson(`/api/instances/${encodeURIComponent(instanceSlug)}/bosses?game=${currentGameState.value}`),
    fetchJson(`/api/instances?game=${currentGameState.value}`),
    fetchJson(`/api/instances/${encodeURIComponent(instanceSlug)}/stats?${statsQuery}`),
    fetchJson(`/api/instances/${encodeURIComponent(instanceSlug)}/statistics?${week ? `${statsQuery}&week=${week}` : statsQuery}`),
  ]);
  const instance = instances.find((i) => i.slug === instanceSlug || String(i.id) === String(instanceSlug));
  if (instance) {
    setBreadcrumb([...areaCrumbs(instance), crumbInstanceName(instance.name, instance.nameEn), t("stats.tabStats")]);
  }
  const hero = instance ? [instanceHero(instance, bosses.length, stats)] : [];
  const instancePath = gp(`/${instance && isWorldBossArea(instance) ? "worldbosses" : "instances"}/${instanceSlug}`);
  hero.push(...toolbarRow(instance ? variantSwitch(instance, instances, "/statistics") : null, instanceViewButtons(instancePath, true)));
  const gearHref = (range) => {
    const next = new URLSearchParams(params);
    range ? next.set("gear", range) : next.delete("gear");
    return next.toString() ? `${instancePath}/statistics?${next}` : `${instancePath}/statistics`;
  };
  // The period filter ("last" / "current" week) keeps the rest of the address; all time is the plain address.
  const weekHref = (value) => {
    const next = new URLSearchParams(params);
    value ? next.set("week", value) : next.delete("week");
    return next.toString() ? `${instancePath}/statistics?${next}` : `${instancePath}/statistics`;
  };
  app.replaceChildren(...hero, ...buildInstanceStats(data, { el, t, formatNumber, classLabel, classIcon, displayName, formatDuration, gp, gearHref, weekHref, week }));
}


/** The two views of a dungeon, as on a boss page: its bosses and its statistics. */
export function instanceViewButtons(instancePath, statsView) {
  const ICONS = {
    bosses: '<svg viewBox="0 0 24 24" width="26" height="26" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/></svg>',
    stats: '<svg viewBox="0 0 24 24" width="26" height="26" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3v3M12 18v3M7 6h10v12H7zM7 12h10"/></svg>',
  };
  const button = (label, href, active, key) => {
    const a = el("a", { href, className: `view-button${active ? " active" : ""}`, title: label, innerHTML: ICONS[key] });
    a.setAttribute("aria-label", label);
    if (active) {
      a.setAttribute("aria-current", "page");
    }
    return a;
  };
  return el("nav", { className: "view-buttons dungeon-view-buttons" }, [button(t("stats.tabBosses"), instancePath, !statsView, "bosses"), button(t("stats.tabStats"), `${instancePath}/statistics`, statsView, "stats")]);
}


export async function renderBosses(instanceSlug, params = new URLSearchParams()) {
  setBreadcrumb([...gameCrumbs(), t("breadcrumb.bosses")]);
  showLoading(t("loading.bosses"));

  // Combined across the servers, like a boss leaderboard (see renderLeaderboard).
  const statsQuery = new URLSearchParams({ game: currentGameState.value });
  if (params.get("mode")) {
    statsQuery.set("mode", params.get("mode"));
  }

  // The bosses endpoint doesn't carry the instance's own name (see Backend/src/routes/instances.ts)
  // - fetched separately (the instances list is tiny) rather than adding a field there just for
  // this. Falls back to the instance's own photo only for a boss BOSS_IMAGES has no dedicated
  // portrait for (see that const's own remarks) - better than no image at all, but a real per-boss
  // photo always wins when one exists.
  const [bosses, instances, stats] = await Promise.all([
    fetchJson(`/api/instances/${encodeURIComponent(instanceSlug)}/bosses?game=${currentGameState.value}`),
    fetchJson(`/api/instances?game=${currentGameState.value}`),
    fetchJson(`/api/instances/${encodeURIComponent(instanceSlug)}/stats?${statsQuery}`),
  ]);
  const instance = instances.find((i) => i.slug === instanceSlug || String(i.id) === String(instanceSlug));
  if (instance) {
    setBreadcrumb([...areaCrumbs(instance), crumbInstanceName(instance.name, instance.nameEn)]);
  }

  const hero = instance ? [instanceHero(instance, bosses.length, stats)] : [];
  const dungeonPath = gp(`/${instance && isWorldBossArea(instance) ? "worldbosses" : "instances"}/${instanceSlug}`);
  const viewButtons = instance && stats.runCount > 0 ? instanceViewButtons(dungeonPath, false) : null;
  // Difficulty steps of Transcendence / Ascension / Nightmare instances: the chosen one narrows the figures above and
  // the boss cards open that step's ranking.
  const instancePath = gp(`/${instance && isWorldBossArea(instance) ? "worldbosses" : "instances"}/${instanceSlug}`);
  const modeQuery = stats.selectedMode ? `?mode=${encodeURIComponent(stats.selectedMode)}` : "";
  // Places with several entries per difficulty (expeditions, sanctuaries): the switches sit where the difficulty chips of the stepped dungeons sit, below the picture.
  let chipBar = instance ? variantSwitch(instance, instances) : null;
  if (stats.modes?.length) {
    chipBar = (
      el("nav", { className: "mode-chips" }, [
        el("span", { textContent: t("mode.heading") }),
        el("a", { className: `mode-chip${stats.selectedMode ? "" : " active"}`, href: instancePath, textContent: t("mode.all") }),
        ...stats.modes.map((m) => el("a", { className: `mode-chip${m.mode === stats.selectedMode ? " active" : ""}`, href: `${instancePath}?mode=${encodeURIComponent(m.mode)}` }, [modeLabel(m.mode), el("small", { textContent: String(m.runs) })])),
      ])
    );
  }
  hero.push(...toolbarRow(chipBar, viewButtons));
  if (bosses.length === 0) {
    app.replaceChildren(...hero, el("p", { className: "empty", textContent: t("bosses.emptyNoBosses") }));
    return;
  }

  const instancePhoto = instance ? INSTANCE_IMAGES[instance.name] : undefined;

  // Per the user: Sauro's two keyed bosses must show 1-key before 2-key - the API's own ordering
  // is alphabetical on the raw (untranslated) name, which happens to put Sheba's ahead of
  // Ahuradim's. A tiny curated override rather than a general boss-ordering feature.
  const BOSS_SORT_OVERRIDE = { "Gardenführer Achradim": 0, "Brigade General Sheba": 1 };
  // Expedition runs (explore and conquest share the bosses): the final boss always comes last. `sequence` says the bosses
  // must be killed in exactly this order; without it the ones before the final boss may be taken in any order. The
  // badges on the cards show which case applies.
  const dungeonOrder = EXPEDITION_BOSS_ORDER[(instance?.slug ?? instanceSlug).replace(/-conquest(-hard)?$/, "")];
  const orderIndex = (b) => dungeonOrder?.bosses.indexOf(b.nameEn ?? b.name) ?? -1;
  const sortedBosses = [...bosses].sort((a, b) => {
    if (dungeonOrder && orderIndex(a) !== orderIndex(b)) {
      return orderIndex(a) - orderIndex(b);
    }
    const priority = (BOSS_SORT_OVERRIDE[a.name] ?? Infinity) - (BOSS_SORT_OVERRIDE[b.name] ?? Infinity);
    return priority !== 0 ? priority : a.name.localeCompare(b.name);
  });
  const bossBadge = (b) => {
    const index = orderIndex(b);
    if (!dungeonOrder || index < 0 || sortedBosses.length !== dungeonOrder.bosses.length) {
      return undefined;
    }
    if (index === dungeonOrder.bosses.length - 1) {
      return { text: t("boss.finalBoss"), final: true };
    }
    return { text: dungeonOrder.sequence ? t("boss.orderStep", { n: index + 1 }) : t("boss.anyOrder") };
  };

  const grid = el(
    "div",
    { className: "poster-grid" },
    sortedBosses.map((b) => posterCard(gp(`/bosses/${b.slug}${modeQuery}`), bossCards[b.name] ?? BOSS_IMAGES[b.name] ?? instancePhoto, displayName(b), bossCards[b.name] ? "center" : BOSS_IMAGES[b.name] ? "64% center" : "top", bossBadge(b))),
  );
  app.replaceChildren(...hero, el("h2", { textContent: t("bosses.heading") }), grid);
}


export function playerCell(faction, className, name, href, serverName, player) {
  // Aion 2 rankings mix servers (per the user: cross-server runs exist there), so the server rides
  // along as a tag; classic Aion's pages are always scoped to one server and need none.
  const tag = currentGameState.value === "aion2" && serverName ? el("span", { className: "server-tag", textContent: serverLabel(serverName), title: serverLabel(serverName) }) : null;
  return el(
    "span",
    { className: "icon-label" },
    [factionIcon(faction), classIcon(className), href ? link(name, href) : name, profileIcon(player), tag].filter((x) => x != null),
  );
}


// Per the user: a top-10-groups row must show every group member, not just one "face of this
// run" - each name still links to the same encounter (there's no single-player page a group row
// could point at instead).
export function groupPlayersCell(roster, encounterId) {
  return el(
    "span",
    { className: "group-players" },
    (roster ?? []).map((p) => playerCell(p.faction, p.className, p.playerName, gp(`/encounters/${encounterId}`), p.serverName, p)),
  );
}


// Real reinforcements (see the client's ChatLog/BuffCastEvent and Backend/src/skills/topBuffs.ts)
// - icon + cast count per buff, ranked by how often it was cast. Per the user: this must be actual
// buffs, not a damage/heal skill breakdown (the roster table already has that).
export function buffsCell(buffs) {
  return el(
    "span",
    { className: "buffs-row" },
    (buffs ?? []).map((b) => el("span", { className: "buff-count", title: b.skillName, textContent: `${b.skillName} ${b.casts}` })),
  );
}


// One ranked entry - either one of a boss's top 10 groups, one member of a single encounter's own
// roster, or one solo attempt; all three need the same rank/player-cell/DPS/DMG/Heal shape, so all
// three render through this one row and its table wrapper. playerCellNode is a prebuilt DOM node
// (playerCell for one person, groupPlayersCell for a whole group) rather than raw fields, since a
// group row's "player" column is structurally different (many people, not one).
//
// showBuffs defaults to true but every call site currently passes false, hiding the column
// everywhere (leaderboards, and the encounter roster table it used to show on) - per the user, buff
// tracking is not reliable enough yet to keep showing it. Flip a call site back to true (or drop this default) once that's solid again -
// buffsCell/topBuffs/groupBuffs themselves are untouched, this only stops rendering the column.
export function rankedRow(rank, playerCellNode, dps, dmg, heal, buffs, showBuffs = true) {
  return el("tr", {}, [
    el("td", { textContent: `${rank}` }),
    el("td", {}, [playerCellNode]),
    el("td", { textContent: formatNumber(dps) }),
    el("td", { textContent: formatNumber(dmg) }),
    el("td", { textContent: formatNumber(heal) }),
    ...(showBuffs ? [el("td", {}, [buffsCell(buffs)])] : []),
  ]);
}


export function rankedTable(rows, showBuffs = true) {
  return el("table", { className: "ranked-table" }, [
    el("thead", {}, [
      el("tr", {}, [
        el("th", { textContent: "#" }),
        el("th", { textContent: t("table.player") }),
        el("th", { textContent: t("participant.dps") }),
        el("th", { textContent: t("table.damage") }),
        el("th", { textContent: t("participant.totalHealing") }),
        ...(showBuffs ? [el("th", { textContent: t("table.buffs") })] : []),
      ]),
    ]),
    el("tbody", {}, rows),
  ]);
}


// One tab per server that has fights for this boss (per the user: never merged across servers -
// gear standards differ completely). Tabs are real links (?server=slug), so every server's
// ranking has its own shareable address.
export function serverTabs(data, bossPath) {
  if (data.servers.length === 0 || currentGameState.value === "aion2") {
    return null;
  }
  return el("nav", { className: "server-tabs" }, [
    el("span", { className: "server-tabs-label", textContent: t("leaderboard.servers") }),
    ...data.servers.map((s) => {
      const href = s.slug ? `${bossPath}?server=${encodeURIComponent(s.slug)}` : `${bossPath}?serverId=${s.id}`;
      const a = link(s.name ?? t("serverIndicator.number", { id: s.id }), href);
      if (s.id === data.selectedServerId) {
        a.className = "active";
        a.setAttribute("aria-current", "page");
      }
      return a;
    }),
  ]);
}


/** Cinematic hero for a boss detail page (aiondps_design_pack_v1 section 7) - same real-photo-or-
 * nothing rule as instanceHero: the boss's own portrait when one exists, else its instance's photo
 * (same fallback renderBosses already uses for a boss's poster-card), else no image at all. Level
 * comes from the instance (INSTANCE_MIN_LEVEL has no per-boss entries); isSolo is real schema data,
 * not a guess. No difficulty pill - that field doesn't exist in the API yet. */
export function bossHero(data, statsView = false) {
  const boss = data.boss;
  const photo = BOSS_IMAGES[boss.name] ?? INSTANCE_IMAGES[boss.instanceName];
  const level = INSTANCE_MIN_LEVEL[boss.instanceName];
  const pills = [];
  const stage = difficultyOf(boss.instanceCategory, data.selectedMode, boss.instanceName);
  if (stage) {
    pills.push(el("span", { className: "instance-hero-pill", textContent: stage.text }));
  }
  if (level !== undefined) {
    pills.push(el("span", { className: "instance-hero-pill", textContent: `Lv. ${level}` }));
  }
  if (boss.isSolo) {
    pills.push(el("span", { className: "instance-hero-pill", textContent: t("bosses.soloPill") }));
  }

  const children = [el("div", { className: "instance-hero-scrim" })];
  if (photo) {
    // "top", not centered: a boss portrait is a tall character render (see posterCard's own
    // objectPosition remarks) - centering would crop the face out of frame.
    const img = el("img", { src: photo, alt: "", className: "instance-hero-photo", fetchPriority: "high" });
    // The Nightmare boss banners are wide strips with the boss right of centre; other portraits are tall renders.
    img.style.objectPosition = BOSS_IMAGES[boss.name] ? "64% center" : (INSTANCE_FOCUS[boss.instanceName] ?? "50% 50%");
    children.unshift(img);
  }
  // Nightmare bosses lead back to the category's boss tree, like the breadcrumb (see renderLeaderboard).
  const isNightmare = boss.instanceCategory === "nightmare";
  const instanceLink = el("a", {
    href: isNightmare ? gp("/instances/nightmare") : gp(`${boss.instanceCategory === "worldboss" ? "/worldbosses" : "/instances"}/${boss.instanceSlug}`),
    textContent: isNightmare ? t("category.nightmare") : displayName({ name: boss.instanceName, nameEn: boss.instanceNameEn }),
    className: "instance-hero-subtitle",
  });
  children.push(
    el("div", { className: "instance-hero-content" }, [
      instanceLink,
      // The difficulty step and the statistics view are told apart in the heading for readers and search engines (the same boss has one address per
      // step and view), without changing the look: the addition is visually hidden, the pill beside it says the same in the open.
      el("h1", { className: "instance-hero-title" }, [displayName(boss), ...(stage || statsView ? [el("span", { className: "fx-sr", textContent: ` – ${[stage?.text, statsView ? t("stats.tabStats") : null].filter(Boolean).join(", ")}` })] : [])]),
      el("div", { className: "instance-hero-meta" }, pills),
    ]),
  );
  // The wide boss banners (1920x272) show whole at their own proportions instead of being zoomed into the taller photo hero.
  return el("div", { className: BOSS_IMAGES[boss.name] ? "instance-hero instance-hero--banner" : "instance-hero" }, children);
}

export const GROUP_SORTS = {
  idps: (a, b) => b.groupIDps - a.groupIDps,
  damage: (a, b) => b.totalDamage - a.totalDamage,
  time: (a, b) => a.durationSeconds - b.durationSeconds,
};


export function memberHref(p, encounterId) {
  return p.hasProfile && p.playerId ? gp(`/players/${p.playerId}`) : gp(`/encounters/${encounterId}`);
}


export function renderGroupBoard(groups) {
  const holder = el("div", { className: "lb" });
  let sortKey = "idps";

  const draw = () => {
    const list = [...groups].sort(GROUP_SORTS[sortKey]);
    const seg = el(
      "div",
      { className: "lb-seg", role: "group" },
      [["idps", "leaderboard.sortIdps"], ["damage", "leaderboard.sortDamage"], ["time", "leaderboard.sortFastest"]].map(([key, label]) => {
        const b = el("button", { type: "button", textContent: t(label) });
        b.setAttribute("aria-selected", String(key === sortKey));
        b.addEventListener("click", () => {
          sortKey = key;
          draw();
        });
        return b;
      }),
    );

    const card = (g, i) =>
      el("article", { className: "lb-card", style: `--medal:${MEDAL_COLORS[i]}` }, [
        el("div", { className: "lb-card-head" }, [
          el("b", { className: "lb-rank", textContent: `#${i + 1}` }),
          link(formatDate(new Date(g.startedAt)), gp(`/encounters/${g.encounterId}`), "lb-open"),
          ...[seasonBadge(g), partialBadge(g)].filter((x) => x != null),
          el("div", { className: "lb-big" }, [el("strong", { textContent: formatNumber(g.groupIDps) }), el("span", { textContent: t("leaderboard.groupIdps") })]),
        ]),
        el("div", { className: "lb-meta" }, [
          el("span", {}, [`${t("leaderboard.time")} `, el("b", { textContent: formatDuration(g.durationSeconds) })]),
          el("span", {}, [`${t("table.damage")} `, el("b", { textContent: formatNumber(g.totalDamage) })]),
          el("span", {}, [`${t("leaderboard.healing")} `, el("b", { textContent: formatNumber(g.totalHealing) })]),
        ]),
        el(
          "div",
          { className: "lb-chips" },
          (g.roster ?? []).map((p) =>
            el("a", { className: "lb-chip", href: memberHref(p, g.encounterId), style: `--cc:${classMeta(p.className).color}`, title: `${p.playerName} · ${p.className} · ${formatNumber(p.totalDamage)}` }, [
              classEmblem(p.className, false, true),
              el("span", { className: "lb-name", textContent: p.playerName }),
            ]),
          ),
        ),
      ]);

    const row = (g, i) =>
      el("div", { className: "lb-row" }, [
        el("span", { className: "lb-rank-small", textContent: `#${i + 4}` }),
        el("span", { className: "lb-strip" }, (g.roster ?? []).map((p) => classEmblem(p.className, true, true))),
        el("span", { className: "lb-names" }, (g.roster ?? []).flatMap((p, k) => [k > 0 ? ", " : "", link(p.playerName, memberHref(p, g.encounterId))])),
        el("span", { className: "lb-score" }, [
          el("b", { textContent: formatNumber(g.groupIDps) }),
          ` ${t("leaderboard.idpsShort")}`,
          el("br"),
          el("small", {}, [link(`${formatDuration(g.durationSeconds)} · ${formatDateShort(new Date(g.startedAt))}`, gp(`/encounters/${g.encounterId}`), "lb-open"), ...[seasonBadge(g), partialBadge(g)].filter((x) => x != null).map((p) => [" ", p]).flat()]),
        ]),
        el("span", { className: "lb-totals" }, [`${formatNumber(g.totalDamage)} ${t("leaderboard.dmgShort")}`, el("br"), `${formatNumber(g.totalHealing)} ${t("leaderboard.healShort")}`]),
      ]);

    holder.replaceChildren(
      el("div", { className: "lb-bar" }, [el("span", { className: "lb-bar-label", textContent: t("leaderboard.sortBy") }), seg]),
      el("section", { className: "lb-podium" }, list.slice(0, 3).map(card)),
      ...(list.length > 3 ? [el("section", { className: "lb-rest", style: `--strip-n: ${Math.max(5, ...list.slice(3).map((g) => (g.roster ?? []).length))}` }, list.slice(3).map(row))] : []),
    );
  };

  draw();
  return holder;
}


export async function renderLeaderboard(bossSlug, params, statisticsPage = false) {
  setBreadcrumb([...gameCrumbs(), t("breadcrumb.leaderboard")]);
  showLoading(t("loading.leaderboard"));

  // An explicit ?server=/?serverId= in the address (a shared link or a tab click) narrows the
  // leaderboard to that server; otherwise it is combined across the servers.
  const query = new URLSearchParams({ game: currentGameState.value });
  if (params.get("server")) {
    query.set("server", params.get("server"));
  } else if (params.get("serverId")) {
    query.set("serverId", params.get("serverId"));
  }
  if (params.get("mode")) {
    query.set("mode", params.get("mode"));
  }
  if (params.get("gear")) {
    query.set("gear", params.get("gear"));
  }
  const data = await fetchJson(`/api/bosses/${encodeURIComponent(bossSlug)}/leaderboard?${query}`);
  const bossPath = gp(`/bosses/${data.boss.slug}`);
  const bossName = displayName(data.boss);
  // Nightmare bosses are reached through the category's boss tree, so the way back leads there
  // (/instances/nightmare), not to the single "instance" (Root Cellar ...); every other category keeps the instance.
  const worldBoss = data.boss.instanceCategory === "worldboss";
  const instanceCrumb =
    data.boss.instanceCategory === "nightmare"
      ? link(t("category.nightmare"), gp("/instances/nightmare"))
      : crumbWithPill(link(crumbInstanceName(data.boss.instanceName, data.boss.instanceNameEn), gp(`${worldBoss ? "/worldbosses" : "/instances"}/${data.boss.instanceSlug}`)), instanceDiffPill(data.boss.instanceCategory, data.boss.instanceName));
  setBreadcrumb([...(worldBoss ? [link(t("breadcrumb.home"), "/"), link(t("category.worldboss"), gp("/worldbosses"))] : gameCrumbs()), instanceCrumb, el("span", {}, [bossName, ...[diffPill(data.boss.instanceCategory, data.selectedMode, data.boss.instanceName)].filter((x) => x != null).flatMap((p) => [" ", p])])]);

  const hero = bossHero(data, statisticsPage || params.get("view") === "stats");
  // Difficulty steps (Nightmare level, Ascension difficulty, ...): each one is ranked on its own.
  const modeChips = data.modes?.length
    ? el("nav", { className: "mode-chips" }, [
        el("span", { textContent: t("mode.heading") }),
        ...data.modes.map((m) => {
          const a = el("a", { className: `mode-chip${m.mode === data.selectedMode ? " active" : ""}`, href: `${bossPath}?mode=${encodeURIComponent(m.mode || "unknown")}` }, [modeLabel(m.mode), el("small", { textContent: String(m.runs) })]);
          return a;
        }),
      ])
    : null;
  const tabs = serverTabs(data, bossPath);
  const stats = fightStatsRow(data.stats);

  // Two views of one boss: the ranking (default) and the statistics (iDPS box plot per class, top 10 of each class). The two
  // switches sit at the right of the fight numbers, boxes of the same size.
  const statsView = statisticsPage || params.get("view") === "stats";
  if (params.get("view") === "stats" && !statisticsPage) {
    // the old ?view=stats address: the statistics have a path of their own now
    const keep = new URLSearchParams(params);
    keep.delete("view");
    history.replaceState(null, "", `${bossPath}/statistics${keep.toString() ? `?${keep}` : ""}`);
  }
  // The period filter of the statistics view keeps the rest of the address (difficulty step, server, gear range).
  const weekHref = (value) => {
    const next = new URLSearchParams(params);
    next.delete("view");
    value ? next.set("week", value) : next.delete("week");
    return next.toString() ? `${bossPath}/statistics?${next}` : `${bossPath}/statistics`;
  };
  const viewHref = (view) => {
    const next = new URLSearchParams(params);
    next.delete("view");
    const base = view === "stats" ? `${bossPath}/statistics` : bossPath;
    return next.toString() ? `${base}?${next}` : base;
  };
  // The gear score filter keeps everything else of the address (difficulty step, server) and stays on the view that is open.
  const gearHref = (range) => {
    const next = new URLSearchParams(params);
    next.delete("view");
    range ? next.set("gear", range) : next.delete("gear");
    const base = statsView ? `${bossPath}/statistics` : bossPath;
    return next.toString() ? `${base}?${next}` : base;
  };
  // Icons with a tooltip: a podium for the ranking, a box plot for the statistics.
  const VIEW_ICONS = {
    ranking: '<svg viewBox="0 0 24 24" width="26" height="26" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 21h18M4 21v-7h5v7M9.5 21V6h5v15M15 21v-10h5v10"/></svg>',
    stats: '<svg viewBox="0 0 24 24" width="26" height="26" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3v3M12 18v3M7 6h10v12H7zM7 12h10"/></svg>',
  };
  const viewButton = (label, href, active, iconKey) => {
    const a = el("a", { href, className: `view-button${active ? " active" : ""}`, title: label, innerHTML: VIEW_ICONS[iconKey] });
    a.setAttribute("aria-label", label);
    if (active) {
      a.setAttribute("aria-current", "page");
    }
    return a;
  };
  const viewButtons = el("nav", { className: "view-buttons" }, [viewButton(t("stats.tabRanking"), viewHref(null), !statsView, "ranking"), viewButton(t("stats.tabStats"), viewHref("stats"), statsView, "stats")]);
  // the tiles (best iDPS, kill time, runs) count all time: with a week chosen they would contradict the numbers below, so they stay away
  const statsBar = el("div", { className: "stats-bar" }, [statsView && periodOf(params) ? el("div") : (stats ?? el("div")), viewButtons]);
  const sections = [hero, ...(modeChips ? [modeChips] : []), statsBar];
  if (tabs) {
    sections.push(tabs);
  }

  if (statsView) {
    const statsQuery = new URLSearchParams(query);
    if (data.selectedMode !== null && data.selectedMode !== undefined) {
      statsQuery.set("mode", data.selectedMode || "unknown");
    }
    const week = periodOf(params);
    if (week) {
      statsQuery.set("week", week);
    }
    const bossStats = await fetchJson(`/api/bosses/${encodeURIComponent(bossSlug)}/stats?${statsQuery}`);
    app.replaceChildren(...sections, ...buildBossStats(bossStats, { el, t, formatNumber, classLabel, classIcon, iconLabel, playerCell, rankedRow, rankedTable, gp, getLocale, gearHref, weekHref, week }));
    return;
  }

  // Per the user: a real group fight and a solo practice target (e.g. Training Dummy) are never
  // both at once, so the page shows exactly one of these two rankings, never both - "top 10 per
  // class" only makes sense (and only appears) for a solo boss.
  if (data.boss.isSolo) {
    const classNames = Object.keys(data.topByClass).sort();
    if (classNames.length === 0) {
      app.replaceChildren(...sections, el("p", { className: "empty", textContent: t("leaderboard.emptyNoFights") }));
      return;
    }

    const classSection = el("section", {}, [
      el("h2", { textContent: t("leaderboard.topByClassHeading") }),
      el(
        "div",
        { className: "class-grid" },
        classNames.map((className) => {
          const rows = data.topByClass[className].map((p, i) =>
            rankedRow(
              i + 1,
              playerCell(p.faction, className, p.playerName, gp(`/encounters/${p.encounterId}`), p.serverName, p),
              p.idps,
              p.totalDamage,
              p.totalHealing,
              p.topBuffs,
              false,
            ),
          );
          return el("div", { className: "class-block" }, [
            el("h3", {}, [iconLabel(classIcon(className), classLabel(className))]),
            rankedTable(rows, false),
          ]);
        }),
      ),
    ]);

    app.replaceChildren(...sections, classSection);
    return;
  }

  const gearBars = buildGearFilters(data, gearHref, { el, t, formatNumber });
  if (data.topGroups.length === 0) {
    app.replaceChildren(...sections, ...gearBars, el("p", { className: "empty", textContent: t(data.gear?.selected || data.power?.selected ? "gear.empty" : "leaderboard.emptyNoFights") }));
    return;
  }

  app.replaceChildren(...sections, el("h3", {}, [t("leaderboard.topGroupsHeading", { n: data.topGroups.length })]), ...gearBars, renderGroupBoard(data.topGroups));
}
