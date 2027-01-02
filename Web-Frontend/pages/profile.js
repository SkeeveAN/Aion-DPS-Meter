import { formatDate, formatNumber, getLocale, intlTag, t, translateGameName } from "../i18n.js";
import { SITE_TITLE, app, buildSiteFooter, classIcon, classLabel, diffPill, displayName, el, factionIcon, fetchJson, gp, link, parseServerTime, partialBadge, refreshProfile, seasonBadge, serverLabel, setBreadcrumb, setTitle, showLoading } from "../app-common.js";
import { ICON_BASE, compareButton, compareLink, iconTile, participantHref } from "./shared.js";


// Daevanion stat tokens come from the game data as CamelCase ("CriticalResist"); shown spaced out.
export function statLabel(token) {
  return token
    .replace(/^Pv([PE])/, "Pv$1 ")
    .replace(/([a-z])([A-Z])/g, (m, a, b) => (a === "v" && /^[PE]$/.test(b) ? m : `${a} ${b}`))
    .replace(/ +/g, " ")
    .trim();
}


// Skill names come in the game client's languages (de, en, es, fr, ja, ko, pt, ru); the site's other
// languages (pl, tr, zh, zh-TW) fall back to the English name.
export function localizedSkillName(skill) {
  return skill.names?.[getLocale()] ?? skill.name;
}

// Rarity colours as the game paints them (the grade letters in its UI atlas): silver, green, blue, gold,
// orange; the names are the client's own enum (Legend is the blue one, Unique the gold one).
export const GRADE_COLOR = { 1: "#aab2bd", 2: "#4cc46a", 3: "#3a9be8", 4: "#f0b030", 5: "#f07a20", 6: "#d94f4f", 7: "#2fd0c0" };

export const GRADE_NAME = { 1: "Common", 2: "Rare", 3: "Legend", 4: "Unique", 5: "Epic", 6: "Mythic", 7: "Special" };

export const GEAR_GROUPS = [
  ["armor", ["Helmet", "Shoulder", "Torso", "Gloves", "Pants", "Boots", "Cape", "Belt"]],
  ["accessories", ["Necklace", "Earring", "Ring", "Bracelet", "Amulet", "Brooch", "Pendant"]],
];


// One tooltip for the whole page, shown next to the pointer over anything with a `tip` builder. `enhance` (optional) is asked for
// something fuller while the pointer stays: a promise of the nodes to show instead (or null to keep the first ones).
export function attachTooltip(target, build, enhance) {
  let tip = document.querySelector(".pf-tip");
  if (!tip) {
    tip = el("div", { className: "pf-tip", hidden: true });
    document.body.append(tip);
  }
  let last = null;
  let over = false;
  const place = (e) => {
    last = e;
    const w = tip.offsetWidth;
    const h = tip.offsetHeight;
    tip.style.left = `${Math.min(e.clientX + 16, window.innerWidth - w - 8)}px`;
    tip.style.top = `${Math.max(8, Math.min(e.clientY + 12, window.innerHeight - h - 8))}px`;
  };
  target.addEventListener("mouseenter", (e) => {
    over = true;
    tip.classList.remove("pf-tip-wide");
    tip.replaceChildren(...build());
    tip.hidden = false;
    place(e);
    enhance?.().then((nodes) => {
      if (over && nodes) {
        tip.classList.add("pf-tip-wide");
        tip.replaceChildren(...nodes);
        if (last) {
          place(last);
        }
      }
    });
  });
  target.addEventListener("mousemove", place);
  target.addEventListener("mouseleave", () => {
    over = false;
    tip.hidden = true;
  });
}


// Zenit: the stages above the plain level of the piece (+15 for gold pieces, +20 for Epic ones); the backend sends `zenit` and `plain` (the level without the stages).
export function shownEnchant(g) {
  return typeof g.plain === "number" ? g.plain : g.zenit > 0 ? 15 : g.enchant;
}


export function gearTip(g) {
  const name = localizedSkillName(g);
  const color = GRADE_COLOR[g.grade] ?? GRADE_COLOR[1];
  return [
    el("div", { className: "pf-tip-head", style: `--ico-color:${color}` }, [
      el("div", { className: "pf-tip-title", textContent: name + (g.enchant > 0 ? ` +${shownEnchant(g)}` : "") }),
      el("div", { className: "pf-tip-sub" }, [el("span", { style: `color:${color}`, textContent: `${GRADE_NAME[g.grade] ?? ""}${g.tier > 0 ? ` · ${t("profile.tier")} ${g.tier}` : ""}` }), ` ${g.slotName ? t(`slot.${g.slotName}`) : ""}`]),
      g.itemLevel > 0 ? el("div", { className: "pf-tip-il", textContent: `${t("profile.itemLevel")} ${g.itemLevel}${g.shownLevel > g.itemLevel ? ` (+${g.shownLevel - g.itemLevel})` : ""}` }) : null,
    ].filter((x) => x != null)),
    ...zenitTip(g),
    ...gearTipDetails(g),
  ];
}


// The rolled stats and mana stone slots of a piece (only when the uploader's client read them). A stone's own
// amount is not part of the game's data, so a stone shows its stat, coloured by its tier (1 white, 2 green, 3 blue).
export function zenitTip(g) {
  if (!(g.zenit > 0)) {
    return [];
  }
  const rows = [el("div", { className: "pf-tip-row" }, [el("span", { textContent: `${t("profile.zenit")} ${t("profile.tier")} ${g.zenit}` })])];
  // the orange values of a weapon are derived from the stage (10 / 1 % per stage), see the backend
  if (g.zenitBonus) {
    rows.push(
      el("div", { className: "pf-tip-row pf-tip-orange" }, [el("span", { textContent: t("profile.zenitAttack") }), el("strong", { textContent: String(g.zenitBonus.attack) })]),
      el("div", { className: "pf-tip-row pf-tip-orange" }, [el("span", { textContent: t("profile.zenitBoost") }), el("strong", { textContent: `${g.zenitBonus.damageBoostPercent} %` })]),
    );
  }
  return [el("div", { className: "pf-tip-sec" }, rows)];
}


export function gearTipDetails(g) {
  const locale = getLocale();
  const statName = (x) => x.names?.[locale] ?? x.names?.en ?? x.name;
  const sections = [];
  // The rolled stats and the skill bonuses of a piece are one block, as in the game and in the tooltip built from NC's page: a skill belongs there as much as Might or Critical Hit does.
  const rolled = [
    ...(g.stats ?? []).map((x) => el("div", { className: "pf-tip-row" }, [el("span", { textContent: statName(x) }), el("strong", { textContent: speciesValue(x) })])),
    ...(g.skillBonuses ?? []).map((x) => el("div", { className: "pf-tip-row pf-tip-skill" }, [el("span", { textContent: x.names?.[locale] ?? x.name }), el("strong", { textContent: `${t("profile.levelAbbr")} +${x.level}` })])),
  ];
  if (rolled.length > 0) {
    sections.push(
      el("div", { className: "pf-tip-sec" }, [
        g.stats?.length ? el("div", { className: "pf-tip-sec-title", textContent: t("profile.rolledStats") }) : null,
        ...rolled,
      ].filter((x) => x != null)),
    );
  }
  if (g.stones?.length) {
    sections.push(
      el("div", { className: "pf-tip-sec" }, [
        el("div", { className: "pf-tip-sec-title", textContent: t("profile.stones") }),
        ...g.stones.map((x) => (x.stat > 0
          ? el("div", { className: `pf-tip-row pf-tip-stone q${x.tier}` }, [el("span", { textContent: statName(x) }), x.value != null ? el("strong", { textContent: `+${x.value}` }) : null].filter((n) => n != null))
          : el("div", { className: "pf-tip-row pf-tip-stone empty" }, [el("span", { textContent: t("profile.stoneEmpty") })]))),
      ]),
    );
  }
  if (g.godstone) {
    sections.push(el("div", { className: "pf-tip-sec" }, [el("div", { textContent: g.godstone.names?.[locale] ?? g.godstone.names?.en ?? g.godstone.name })]));
  }
  return sections;
}


// The piece as NC's own item page shows it (base stats with the enchant bonus, soul bind, rolled stats with their range, stone values,
// the god stone's text, where it drops), asked for from the server when the pointer rests on a piece. Only players NC knows have it;
// for everybody else (and while the server's NC budget is used up) the tooltip stays as the player's own client reported it.
export let gearPlayerId = null;

export const ncTipCache = new Map();

export const STONE_Q = { Common: 1, Rare: 2, Legend: 3, Unique: 4 };


export function ncGearTip(g) {
  if (gearPlayerId == null) {
    return Promise.resolve(null);
  }
  const key = `${gearPlayerId}:${g.slot}:${getLocale()}`;
  let hit = ncTipCache.get(key);
  if (!hit) {
    hit = fetch(`/api/players/${gearPlayerId}/items/${g.slot}?lang=${encodeURIComponent(getLocale())}`)
      .then((res) => (res.ok ? res.json() : null))
      .catch(() => null);
    ncTipCache.set(key, hit);
    // a miss (busy, no data) is asked again after a minute, a hit stays
    hit.then((tip) => {
      if (!tip) {
        setTimeout(() => ncTipCache.delete(key), 60_000);
      }
    });
  }
  return hit.then((tip) => (tip ? ncTipNodes(g, tip) : null));
}


export function ncTipNodes(g, n) {
  const color = GRADE_COLOR[g.grade] ?? GRADE_COLOR[1];
  const row = (label, value, cls, extra) => el("div", { className: `pf-tip-row${cls ? ` ${cls}` : ""}` }, [el("span", { textContent: label }), value != null ? el("strong", {}, [value, extra ?? ""]) : null].filter((x) => x != null));
  const range = (s) => (s.min && s.max && s.min !== s.max ? el("span", { className: "pf-tip-range", textContent: ` (${s.min}–${s.max}${parseFloat(s.value) >= parseFloat(s.max) ? `, ${t("profile.maxRoll")}` : ""})` }) : "");
  const sections = [];
  const level = n.level ?? g.itemLevel;
  sections.push(
    el("div", { className: "pf-tip-head", style: `--ico-color:${color}` }, [
      el("div", { className: "pf-tip-title", textContent: n.name + (g.enchant > 0 ? ` +${shownEnchant(g)}` : "") }),
      el("div", { className: "pf-tip-sub" }, [el("span", { style: `color:${color}`, textContent: n.gradeName || (GRADE_NAME[g.grade] ?? "") }), ` · ${[n.categoryName, g.slotName ? t(`slot.${g.slotName}`) : null].filter((x) => x).join(" · ")}`]),
      level > 0 ? el("div", { className: "pf-tip-il", textContent: `${t("profile.itemLevel")} ${level}${n.levelBonus != null ? ` (+${n.levelBonus})` : ""}` }) : null,
    ].filter((x) => x != null)),
  );
  if (n.mainStats.length > 0) {
    sections.push(
      el("div", { className: "pf-tip-sec" }, n.mainStats.map((s) => row(s.name, s.min ? `${s.min}–${s.value}` : s.value, null, s.bonus ? el("span", { className: "pf-tip-orange", textContent: ` (+${s.bonus})` }) : ""))),
    );
  }
  sections.push(...zenitTip(g));
  if (n.soulBind != null) {
    sections.push(
      el("div", { className: "pf-tip-sec" }, [
        el("div", { className: "pf-tip-row" }, [el("span", { className: "pf-tip-soul", textContent: t("profile.soulBind") }), el("strong", { className: "pf-tip-gold", textContent: `${n.soulBind.toFixed(1)} %` })]),
        el("div", { className: "pf-tip-bar" }, [el("i", { style: `width:${n.soulBind}%` })]),
      ]),
    );
  }
  if (n.rolled.length > 0 || n.skills.length > 0) {
    sections.push(
      el("div", { className: "pf-tip-sec" }, [
        n.rolled.length > 0 ? el("div", { className: "pf-tip-sec-title", textContent: t("profile.rolledStats") }) : null,
        ...n.rolled.map((s) => row(s.name, s.value, null, range(s))),
        ...n.skills.map((s) => row(s.name, `${t("profile.levelAbbr")} +${s.level}`, "pf-tip-skill")),
      ].filter((x) => x != null)),
    );
  }
  if (n.stones.length > 0) {
    sections.push(
      el("div", { className: "pf-tip-sec" }, [
        el("div", { className: "pf-tip-sec-title", textContent: t("profile.stones") }),
        ...n.stones.map((s) => row(s.name, s.value, `pf-tip-stone q${STONE_Q[s.grade] ?? 1}`)),
      ]),
    );
  }
  for (const god of n.godStones) {
    sections.push(
      el("div", { className: "pf-tip-sec" }, [
        el("div", { className: `pf-tip-stone q${STONE_Q[god.grade] ?? 2}`, style: "font-weight:700", textContent: god.name }),
        el("div", { className: "pf-tip-desc", textContent: god.desc }),
      ]),
    );
  }
  const foot = [];
  if (n.sources.length > 0) {
    foot.push(el("div", { className: "pf-tip-src" }, [el("span", { textContent: t("profile.source") }), el("span", { textContent: n.sources.join(" · ") })]));
  }
  if (n.equipLevel) {
    foot.push(el("div", { className: "pf-tip-src" }, [el("span", { textContent: t("profile.equipLevel") }), el("span", { textContent: String(n.equipLevel) })]));
  }
  const tags = [...n.classNames, n.tradable === false ? t("profile.notTradable") : null].filter((x) => x);
  if (tags.length > 0) {
    foot.push(el("div", { className: "pf-tip-tags" }, tags.map((x) => el("span", { className: "pf-tip-tag", textContent: x }))));
  }
  if (foot.length > 0) {
    sections.push(el("div", { className: "pf-tip-sec" }, foot));
  }
  return sections;
}


export function gearSlot(g) {
  const name = localizedSkillName(g);
  const color = GRADE_COLOR[g.grade] ?? GRADE_COLOR[1];
  const slot = el("div", { className: "pf-slot", style: `--ico-color:${color}` }, [
    iconTile("item", g.icon, name, { color, badge: g.enchant > 0 ? `+${shownEnchant(g)}` : "", zenit: g.zenit }),
    el("div", {}, [
      el("div", { className: "pf-slot-name", textContent: name }),
      el("div", { className: "pf-slot-sub", textContent: `${g.slotName ? t(`slot.${g.slotName}`) : `#${g.slot}`}${g.itemLevel > 0 ? ` · ${t("profile.itemLevelShort")} ${g.itemLevel}${g.shownLevel > g.itemLevel ? ` (+${g.shownLevel - g.itemLevel})` : ""}` : ""}` }),
      g.grade >= 4 && g.tier > 0 ? el("span", { className: "pf-tier", textContent: `${GRADE_NAME[g.grade] ?? ""} ${t("profile.tier")} ${g.tier}` }) : null,
    ].filter((x) => x != null)),
  ]);
  attachTooltip(slot, () => gearTip(g), () => ncGearTip(g));
  return slot;
}


export function renderEquipmentTab(profile) {
  const rank = (names, g) => {
    const i = names.indexOf(g.slotName);
    return i < 0 ? 99 : i;
  };
  const groups = { armor: [], accessories: [], other: [] };
  for (const g of profile.gear.filter((x) => x.slotName !== "Arcana")) {
    const home = GEAR_GROUPS.find(([, names]) => names.includes(g.slotName));
    groups[home ? home[0] : "other"].push(g);
  }
  for (const [key, names] of GEAR_GROUPS) {
    groups[key].sort((a, b) => rank(names, a) - rank(names, b) || a.slot - b.slot);
  }
  const col = (items) => el("div", { className: "pf-col" }, items.map(gearSlot));
  return el("div", { className: "pf-doll" }, [
    col(groups.armor),
    el("div", { className: "pf-center" }, [
      el("div", { className: "pf-center-badge" }, [profile.className ? classIcon(profile.className) : null].filter((x) => x != null)),
      el("div", { className: "pf-center-num", textContent: String(profile.averageItemLevel ?? "–") }),
      el("div", { className: "pf-sub", textContent: t("profile.avgShort") }),
      el("div", { className: "pf-sub small", textContent: t("profile.hoverHint") }),
    ]),
    col(groups.accessories),
    groups.other.length > 0 ? el("div", { className: "pf-weapons" }, groups.other.map(gearSlot)) : null,
  ].filter((x) => x != null));
}


// The five arcana slots are ordinary items in the inspect gear list (slots 25-29); the number on the
// tile is the arcana's level (+N).
// The own ranks the game's ranking window showed (Abyss, Nightmare ...): rank, how it changed, the points and the stats beside them. As of the moment the uploader opened that window.
export const RANK_TYPES = { 1: "abyss", 3: "nightmare", 4: "transcendence", 5: "arena1", 6: "arena5", 21: "ascension" };

export const RANK_STATS = ["kill_count", "death_count", "assist_count", "play_count", "win_count", "lose_count"];


export function renderRanksTab(profile) {
  const rows = profile.ranks.map((r) => {
    const name = t(`ranks.type.${RANK_TYPES[r.type] ?? "other"}`, { n: r.type });
    const scope = t(r.scope === 0 ? "ranks.scopeAll" : "ranks.scopeClass");
    const change = r.change === 0 ? "–" : r.change > 0 ? `▲ ${formatNumber(r.change)}` : `▼ ${formatNumber(-r.change)}`;
    const stats = r.stats ? RANK_STATS.filter((k) => k in r.stats).map((k) => `${t(`ranks.stat.${k}`)} ${formatNumber(r.stats[k])}`).join(" · ") : "";
    return el("tr", {}, [
      el("td", { textContent: name }),
      el("td", { textContent: scope }),
      el("td", { textContent: `#${formatNumber(r.rank)}` }),
      el("td", { className: r.change > 0 ? "rank-up" : r.change < 0 ? "rank-down" : "", textContent: change }),
      el("td", { textContent: formatNumber(r.points) }),
      el("td", { textContent: stats }),
      el("td", { textContent: formatDate(new Date(r.at)) }),
    ]);
  });
  return el("div", {}, [
    el("table", { className: "ranked-table compact" }, [
      el("thead", {}, [el("tr", {}, ["ranks.content", "ranks.scope", "ranks.rank", "ranks.change", "ranks.points", "ranks.stats", "ranks.asOf"].map((k) => el("th", { textContent: t(k) })))]),
      el("tbody", {}, rows),
    ]),
    el("p", { className: "profile-source", textContent: t("ranks.note") }),
  ]);
}


// The own Pantheon, drawn the way the game's window shows it: twelve paintings on the outer ring (slot 1-2 top right, then clockwise in pairs), four statues in
// hexagons, the colossus in the middle; beside it the sums of the decorations set up (one setup at a time), the decorations by slot and, folded away, the whole
// collection. Names, effects and icons come from the game's tables on the server; a decoration it does not know shows its number.
export const PANTHEON_FRAME_ANGLES = [36, 53, 82, 98, 127, 144, 216, 233, 262, 278, 307, 324];

export const PANTHEON_STATUE_SPOTS = { 13: [33, 33], 14: [33, 67], 15: [67, 67], 16: [67, 33] };


export function renderPantheon(pan) {
  const locale = getLocale();
  const pick = (names) => names?.[locale] ?? names?.en ?? "";
  const statName = (stat) => pick(pan.statNames[stat]) || stat;
  const effectsText = (effects) => effects.map((e) => `${statName(e.stat)} ${e.value}`).join(" · ");
  const decoName = (d) => pick(d.names) || `#${d.id}`;
  const kinds = ["frame", "statue", "colossus"];

  const ring = el("div", { className: "pf-pan-ring" });
  const drawRing = (preset) => {
    const bySlot = new Map(preset.slots.map((d) => [d.slot, d]));
    const nodes = [];
    for (let slot = 1; slot <= 17; slot++) {
      const d = bySlot.get(slot);
      const kind = slot <= 12 ? "frame" : slot <= 16 ? "statue" : "colossus";
      const [x, y] = slot <= 12
        ? [50 + 44.5 * Math.sin((PANTHEON_FRAME_ANGLES[slot - 1] * Math.PI) / 180), 50 - 44.5 * Math.cos((PANTHEON_FRAME_ANGLES[slot - 1] * Math.PI) / 180)]
        : slot <= 16 ? PANTHEON_STATUE_SPOTS[slot] : [50, 50];
      const node = el("div", { className: `pf-pan-slot ${kind}${d ? "" : " empty"}` });
      node.style.left = `${x}%`;
      node.style.top = `${y}%`;
      if (d) {
        node.style.setProperty("--g", GRADE_COLOR[d.grade] ?? "#8a93a0");
        if (d.icon) {
          node.append(el("img", { src: `/images/aion2/pantheon/${d.icon}.webp`, alt: decoName(d), loading: "lazy" }));
        } else {
          node.append(el("span", { textContent: decoName(d).replace(/^[^:：]*[:：]\s*/, "").slice(0, 2) }));
        }

        attachTooltip(node, () => [
          el("div", { className: "pf-tip-title", textContent: decoName(d) }),
          ...d.effects.map((e) => el("div", { className: "pf-tip-row" }, [el("span", { textContent: `${statName(e.stat)} ${e.value}` })])),
        ]);
      }

      nodes.push(node);
    }

    ring.replaceChildren(...nodes);
  };

  const sums = el("div", { className: "pf-pan-sums" });
  const slotsBox = el("div", { className: "pf-pan-slots" });
  const draw = (preset) => {
    drawRing(preset);
    sums.replaceChildren(
      el("h4", { textContent: t("pantheon.effects") }),
      preset.totals.length > 0
        ? el("table", { className: "pf-pan-totals" }, [el("tbody", {}, preset.totals.map((x) => el("tr", {}, [el("td", { textContent: pick(x.names) || x.stat }), el("td", { textContent: String(x.value) })])))])
        : el("p", { className: "profile-source", textContent: t("pantheon.empty") }),
    );
    slotsBox.replaceChildren(
      ...kinds
        .map((kind) => [kind, preset.slots.filter((d) => d.kind === kind).sort((a, b) => a.slot - b.slot)])
        .filter(([, list]) => list.length > 0)
        .map(([kind, list]) => el("div", { className: "pf-pan-group" }, [
          el("h4", { textContent: `${t(`pantheon.kind.${kind}`)} (${list.length})` }),
          ...list.map((d) => el("div", { className: "pf-pan-row" }, [el("span", { textContent: decoName(d) }), el("small", { textContent: effectsText(d.effects) })])),
        ])),
    );
  };

  const buttons = pan.presets.map((preset) =>
    el("button", { type: "button", textContent: t("pantheon.preset", { n: preset.preset }) }, [el("small", { textContent: String(preset.slots.length) })]),
  );
  const choose = (i) => {
    buttons.forEach((b, k) => b.setAttribute("aria-selected", String(k === i)));
    draw(pan.presets[i]);
  };
  buttons.forEach((b, i) => b.addEventListener("click", () => choose(i)));
  const placedCount = pan.owned.filter((d) => d.placed).length;
  const collection = pan.owned.length > 0
    ? el("details", { className: "pf-pan-owned" }, [
      el("summary", { textContent: t("pantheon.owned", { n: pan.owned.length, placed: placedCount }) }),
      ...kinds.map((kind) => [kind, pan.owned.filter((d) => d.kind === kind).sort((a, b) => decoName(a).localeCompare(decoName(b), locale))]).filter(([, list]) => list.length > 0).map(([kind, list]) =>
        el("div", { className: "pf-pan-group" }, [
          el("h4", { textContent: `${t(`pantheon.kind.${kind}`)} (${list.length})` }),
          ...list.map((d) => el("div", { className: `pf-pan-row${d.placed ? " placed" : ""}` }, [el("span", { textContent: decoName(d) }), el("small", { textContent: effectsText(d.effects) })])),
        ])),
    ])
    : null;
  if (pan.presets.length > 0) {
    choose(0);
  }

  return el("section", { className: "pf-pan" }, [
    pan.presets.length > 1 ? el("div", { className: "pf-pan-tabs", role: "tablist" }, buttons) : null,
    el("div", { className: "pf-pan-body" }, [ring, sums, slotsBox]),
    collection,
    el("p", { className: "profile-source", textContent: t("pantheon.note") }),
  ].filter((x) => x != null));
}


// What the game's tables say about arcana (arcana.json, Tools/aion2-dat/build_arcana.py): the experience a piece needs per level (only the five
// base card types, Grail to Mirror) and the effects of the sets, in the game client's languages. Loaded when the tab is drawn; until it arrived the
// pieces simply show their experience without a limit and no set effect.
export let arcanaTables = { data: null, pending: null };


export function loadArcanaTables() {
  arcanaTables.pending ??= fetch("/arcana.json")
    .then((r) => (r.ok ? r.json() : null))
    .then((data) => {
      arcanaTables.data = data;
    })
    .catch(() => {
      arcanaTables.data = null;
    });
  return arcanaTables.pending;
}


export const LORD_KEYS = { 7: "justice", 8: "freedom", 9: "illusion", 10: "life", 11: "time", 13: "destruction", 14: "death", 15: "wisdom", 16: "destiny", 17: "space" };


export function renderArcanaTab(profile) {
  const list = profile.gear.filter((g) => g.slotName === "Arcana").sort((a, b) => a.slot - b.slot);
  // Experience, god stat and skill bonuses come from the character's own client; for everybody else NC's item pages give them (no experience).
  // Until they are there (or when NC has none) the plain tiles show.
  const body = el("div", { className: "pf-arc" });
  const draw = () => body.replaceChildren(...(list.some((g) => g.arcana) ? arcanaBlocks(profile, list) : [el("div", { className: "pf-arcana" }, list.map(gearSlot))]));
  draw();
  if (!list.some((g) => g.arcana) && list.length > 0 && gearPlayerId) {
    fetch(`/api/players/${gearPlayerId}/arcana`)
      .then((r) => (r.ok ? r.json() : null))
      .then((data) => {
        for (const p of data?.pieces ?? []) {
          const g = list.find((x) => x.slot === p.slot);
          if (g) {
            g.arcana = p.arcana;
          }
        }
        draw();
      })
      .catch(() => {});
  }
  if (!arcanaTables.data) {
    loadArcanaTables().then(() => arcanaTables.data && draw());
  }
  return body;
}


/** Every god stat of an arcana piece, the first first: [{ god, value }]. */
export function arcanaGods(a) {
  return [{ god: a.god, value: a.godValue }, ...(a.extraGods ?? [])];
}


export function arcanaBlocks(profile, list) {
  const locale = getLocale();
  const tables = arcanaTables.data;
  const lang = tables?.sets && ["de", "en", "es", "fr", "ja", "ko", "pt", "ru"].includes(locale) ? locale : "en";
  const sumBonus = (pieces) => {
    const total = new Map();
    for (const g of pieces) {
      for (const b of g.arcana?.skillBonuses ?? g.skillBonuses ?? []) {
        total.set(b.skill, (total.get(b.skill) ?? 0) + b.level);
      }
    }
    return total;
  };
  const arcanaBonus = sumBonus(list);
  const gearBonus = sumBonus(profile.gear.filter((g) => g.slotName !== "Arcana"));
  const trained = new Map((profile.skills ?? []).map((k) => [k.id, k]));
  const skillName = (id, names, name) => names?.[locale] ?? name;
  const names = new Map(list.flatMap((g) => (g.arcana?.skillBonuses ?? []).map((b) => [b.skill, b])));

  // the final level of a skill is its trained level plus the equipment, the arcana and further sources; without the skill list only the parts known from the pieces
  const skillTip = (id) => {
    const known = trained.get(id);
    const fromGear = gearBonus.get(id) ?? 0;
    const fromArcana = arcanaBonus.get(id) ?? 0;
    const entry = names.get(id);
    const rows = [el("div", { className: "pf-tip-title", textContent: skillName(id, entry?.names, entry?.name ?? String(id)) })];
    const line = (text) => el("div", { className: "pf-tip-row" }, [el("span", { textContent: text })]);
    if (known) {
      rows.push(line(t("arcana.tipTotal", { n: known.level })), line(t("arcana.tipBase", { n: known.baseLevel > 0 ? known.baseLevel : known.level })));
    }
    rows.push(line(t("arcana.tipGear", { n: fromGear })), line(t("arcana.tipArcana", { n: fromArcana })));
    const other = known && known.baseLevel > 0 ? known.level - known.baseLevel - fromGear - fromArcana : 0;
    if (other > 0) {
      rows.push(line(t("arcana.tipOther", { n: other })));
    }
    return rows;
  };

  const skillRow = (b, level) => {
    const row = el("div", { className: "pf-arc-skill" }, [
      el("span", { className: "pf-arc-skname", textContent: skillName(b.skill, b.names, b.name) }),
      el("strong", { className: level >= 3 ? "hi" : "", textContent: `${t("profile.levelAbbr")} +${level}` }),
    ]);
    attachTooltip(row, () => skillTip(b.skill));
    return row;
  };

  const expLimit = (g) => {
    const card = Math.floor(g.itemId / 100000) % 100;
    if (!tables || Math.floor(g.itemId / 10_000_000) !== 81 || card < 1 || card > 10) {
      return { limit: null, maxed: false };
    }
    const row = tables.expPerLevel?.[String(g.grade)];
    const value = row?.[g.enchant];
    return { limit: value > 0 ? value : null, maxed: Array.isArray(row) && value === 0 };
  };

  const piece = (g) => {
    const a = g.arcana;
    const color = GRADE_COLOR[g.grade] ?? GRADE_COLOR[1];
    const name = localizedSkillName(g);
    const head = el("div", { className: "pf-arc-head" }, [
      iconTile("item", g.icon, name, { color, badge: g.enchant > 0 ? `+${shownEnchant(g)}` : "" }),
      el("div", {}, [
        el("div", { className: "pf-slot-name", textContent: name }),
        el("div", { className: "pf-slot-sub", textContent: g.itemLevel > 0 ? `${t("slot.Arcana")} · ${t("profile.itemLevelShort")} ${g.itemLevel}` : t("slot.Arcana") }),
      ]),
    ]);
    attachTooltip(head, () => gearTip(g));
    const card = el("div", { className: "pf-slot pf-arc-card", style: `--ico-color:${color}` }, [head]);
    if (a) {
      const { limit, maxed } = expLimit(g);
      if (a.exp !== null || maxed) card.append(
        el("div", { className: "pf-arc-exp" }, [
          el("span", { textContent: t("arcana.reinforcement") }),
          el("strong", { textContent: maxed ? t("arcana.max") : limit ? `${formatNumber(a.exp)} / ${formatNumber(limit)}` : formatNumber(a.exp) }),
        ]),
      );
      if (limit && a.exp !== null) {
        card.append(el("div", { className: "pf-arc-bar" }, [el("i", { style: `width:${Math.min(100, (a.exp / limit) * 100)}%` })]));
      }
      // one line per god stat (the pieces of level 90 carry two)
      for (const [i, gs] of arcanaGods(a).entries()) {
        const lord = LORD_KEYS[gs.god];
        if (lord) {
          card.append(
            el("div", { className: `pf-arc-god${i > 0 ? " next" : ""}` }, [
              el("span", {}, [el("strong", { textContent: t(`attr.${lord}`) }), el("small", { textContent: ` [${t(`lord.${lord}`)}]` })]),
              el("strong", { textContent: String(gs.value) }),
            ]),
          );
        }
      }
      card.append(...a.skillBonuses.map((b) => skillRow(b, b.level)));
    }
    return card;
  };

  // the effects of the sets the pieces belong to; a set counts the pieces of it that are worn
  const sets = new Map();
  for (const g of list) {
    const key = g.itemId % 10000;
    sets.set(key, (sets.get(key) ?? 0) + 1);
  }
  const setCards = [...sets]
    .map(([key, count]) => [tables?.sets?.[String(key).padStart(3, "0")], count])
    .filter(([set]) => set)
    .map(([set, count]) =>
      el("div", { className: "pf-arc-set" }, [
        el("div", { className: "pf-arc-set-title" }, [el("h3", { textContent: set.name[lang] ?? set.name.en }), el("span", { textContent: `${count} / ${list.length}` })]),
        ...set.effects.map((e) =>
          el("div", { className: `pf-arc-eff${count >= e.pieces ? "" : " off"}` }, [el("em", { textContent: String(e.pieces) }), el("span", { textContent: e.text[lang] ?? e.text.en })]),
        ),
      ]),
    );
  const lords = list.filter((g) => g.arcana).flatMap((g) => arcanaGods(g.arcana).filter((gs) => LORD_KEYS[gs.god]));
  const top = el("div", { className: `pf-arc-top${setCards.length > 1 ? " three" : ""}` }, [
    ...setCards,
    lords.length > 0
      ? el("div", { className: "pf-card pf-arc-lords" }, [
          el("h4", { textContent: t("profile.attrLords") }),
          el("div", { className: "pf-arc-lordrow" }, lords.map((g) => {
            const key = LORD_KEYS[g.god];
            return el("div", { title: `${t(`attr.${key}`)} [${t(`lord.${key}`)}]` }, [el("div", { className: "pf-arc-lord-ib" }, [attrIcon(key, true), el("strong", { textContent: String(g.value) })]), el("small", { textContent: t(`attr.${key}`) })]);
          })),
        ])
      : null,
  ].filter((x) => x != null));

  const sum = [...arcanaBonus].sort((x, y) => y[1] - x[1] || skillName(x[0], names.get(x[0])?.names, names.get(x[0])?.name).localeCompare(skillName(y[0], names.get(y[0])?.names, names.get(y[0])?.name), locale));
  const sumCard = el("div", { className: "pf-card pf-arc-sum" }, [
    el("h4", { textContent: t("arcana.sum") }),
    ...sum.map(([id, level]) => skillRow(names.get(id) ?? { skill: id, name: String(id) }, level)),
  ]);
  return [top, el("div", { className: "pf-arc-grid" }, [el("div", { className: "pf-arc-pieces" }, list.map(piece)), sumCard])];
}


// The three lists the skills tab shows; the tab counts and the header count use the same lists.
export function visibleSkills(profile, skills = profile.skills) {
  const hasBar = skills.some((s) => s.equipped);
  return {
    // With a skill bar in the profile only the equipped actives are listed, as in the game's skill window.
    // five stone slots mark a stigma even where its flag is missing (the preset does not have it socketed)
    active: skills.filter((s) => !s.passive && !s.stigma && s.stones?.length !== 5 && (!hasBar || s.equipped)),
    // ids like 11000000 are the class's weapon-equip entry, not a skill the player trains
    passive: skills.filter((s) => s.passive && s.id % 1000000 !== 0),
    // a stigma at level 0 is one the player has not learned: the game's list carries it, the page does not show it
    stigma: skills.filter((s) => s.stigma && s.level > 0),
  };
}


export function visibleSkillCount(profile) {
  const v = visibleSkills(profile);
  return v.active.length + v.passive.length + v.stigma.length;
}


// ---- Specialisation texts: the five stones of an active skill and the effects of a stigma (levels 5, 10, 15, 20), from the game
// client's own texts (Web-Frontend/skill-spec/<language>.json, { skill id: [text x 5] }). Loaded when the skills tab is drawn;
// a tooltip opened before it arrived simply lacks that part.
export const SPEC_LANGUAGES = ["de", "en", "es", "fr", "ja", "ko", "pt", "ru"];

export const STONE_BASE = "/images/aion2/stones";

export const STIGMA_EFFECT_LEVELS = [5, 10, 15, 20];

// A slot of an active skill opens with the skill's level 8, 12 and 20 (only the third one is known to stay shut below its level).
export let skillSpec = { lang: "", data: null, pending: null };


export function loadSkillSpec() {
  const lang = SPEC_LANGUAGES.includes(getLocale()) ? getLocale() : "en";
  if (skillSpec.lang !== lang) {
    skillSpec = { lang, data: null, pending: null };
  }
  skillSpec.pending ??= fetch(`/skill-spec/${lang}.json`)
    .then((r) => (r.ok ? r.json() : {}))
    .then((data) => {
      skillSpec.data = data;
    })
    .catch(() => {
      skillSpec.data = {};
    });
  return skillSpec.pending;
}


export function skillSpecTexts(skill) {
  return skillSpec.data?.[String(skill.id)] ?? null;
}


// The stones carry the emblem of the class (the game's stigma icons per class); a class without a set shows the Gladiator one.
export const STONE_CLASSES = ["gladiator", "templar", "ranger", "assassin", "spiritmaster", "sorcerer", "cleric", "chanter"];

export let stoneClass = "";


export function stoneImg(number, size) {
  const dir = STONE_CLASSES.includes(stoneClass) ? `${STONE_BASE}/${stoneClass}` : STONE_BASE;
  return el("img", { className: "pf-stone-img", src: `${dir}/stone${number}.webp`, alt: "", width: size, height: size, loading: "lazy" });
}


// The three slots of an active skill as small shields under its icon: a stone, an empty slot or (the third) a shut one.
export function stoneSlotState(skill, index) {
  const stone = skill.stones?.[index] ?? 0;
  if (stone > 0) {
    return "stone";
  }
  return index === 2 && skill.level < 20 ? "locked" : "empty";
}


export function stoneRow(skill, name, mini = false) {
  const row = el("div", { className: mini ? "pf-stones mini" : "pf-stones" });
  for (let i = 0; i < 3; i++) {
    const state = stoneSlotState(skill, i);
    const slot = el("span", { className: `pf-stone ${state}` }, state === "stone" ? [stoneImg(skill.stones[i], mini ? 14 : 17)] : []);
    if (state === "stone") {
      attachTooltip(slot, () => stoneTip(skill, name, i));
    }
    row.append(slot);
  }
  return row;
}


export function stoneText(skill, stone) {
  return skillSpecTexts(skill)?.[stone - 1] || "";
}


export function stoneTip(skill, name, index) {
  const stone = skill.stones[index];
  return [
    el("div", { className: "pf-tip-head", style: "--ico-color:#f0a030" }, [
      el("div", { className: "pf-tip-stonehead" }, [
        stoneImg(stone, 24),
        el("div", {}, [
          el("div", { className: "pf-tip-title", textContent: stoneText(skill, stone) || `${t("profile.skillSpecial")} ${stone}` }),
          el("div", { className: "pf-tip-sub", textContent: `${name} · ${t("profile.specialSlot", { n: index + 1 })}` }),
        ]),
      ]),
    ]),
  ];
}


// The tooltip of a skill: name, base level with the bonus beside it, and what its specialisations do. An active skill lists its
// three slots and all five stones (the chosen ones lit); a stigma lists the four effects it unlocks by level.
export function skillTip(skill, name) {
  const base = skill.baseLevel > 0 ? skill.baseLevel : skill.level;
  const bonus = skill.level - base;
  const sections = [
    el("div", { className: "pf-tip-head", style: `--ico-color:${skill.passive ? "#3fcf55" : "#f0a030"}` }, [
      el("div", { className: "pf-tip-title", textContent: name }),
      el("div", { className: "pf-tip-sub" }, [
        `${t("profile.skillLevelLong")} ${base}`,
        bonus > 0 ? el("b", { className: "pf-tip-bonus", textContent: ` (+${bonus})` }) : null,
      ].filter((x) => x != null)),
    ]),
  ];
  const texts = skillSpecTexts(skill);
  if (skill.stigma && texts) {
    sections.push(
      el("div", { className: "pf-tip-sec" }, STIGMA_EFFECT_LEVELS.map((need, i) => {
        const on = skill.level >= need;
        return el("div", { className: `pf-spec-row gold ${on ? "on" : "off"}` }, [
          el("span", { className: "pf-eff" }, [
            el("img", { src: `${STONE_BASE}/effect.webp`, alt: "", width: 20, height: 20 }),
            on ? null : el("b", { textContent: String(need) }),
          ].filter((x) => x != null)),
          el("span", { className: "pf-spec-text", textContent: texts[i] || "" }),
          on ? null : el("img", { className: "pf-spec-lock", src: `${STONE_BASE}/lock.webp`, alt: "", width: 16, height: 16 }),
        ].filter((x) => x != null));
      })),
    );
  } else if (!skill.passive && !skill.stigma && skill.stones && texts) {
    const slots = [0, 1, 2].map((i) => {
      const state = stoneSlotState(skill, i);
      return el("span", { className: `pf-slot-box ${state}` }, [
        state === "stone" ? stoneImg(skill.stones[i], 34) : state === "locked" ? el("img", { src: `${STONE_BASE}/lock.webp`, alt: "", width: 34, height: 34 }) : null,
      ].filter((x) => x != null));
    });
    sections.push(
      el("div", { className: "pf-tip-sec" }, [
        el("div", { className: "pf-tip-sec-title", textContent: t("profile.skillSpecial") }),
        el("div", { className: "pf-slot-boxes" }, slots),
        ...[1, 2, 3, 4, 5].map((n) =>
          el("div", { className: `pf-spec-row ${skill.stones.includes(n) ? "on" : "off"}` }, [
            stoneImg(n, 18),
            el("span", { className: "pf-spec-text", textContent: texts[n - 1] || "" }),
          ]),
        ),
      ]),
    );
  }
  return sections;
}


export function skillTile(s) {
  const name = localizedSkillName(s);
  const tile = el("div", { className: "pf-skill" }, [
    iconTile("skill", s.icon, name, { color: s.passive ? "#3fcf55" : "#f0a030", badge: `${t("profile.levelShort")} ${s.level}`, badgeClass: s.level > s.baseLevel ? "bonus" : "" }),
    el("span", { className: "pf-skill-name", textContent: name }),
  ]);
  for (const target of [...tile.children]) {
    // the wide tooltip (the same builder asked again) for the ones that list specialisations
    attachTooltip(target, () => skillTip(s, name), () => Promise.resolve(skillSpecTexts(s) && (s.stigma || s.stones) ? skillTip(s, name) : null));
  }
  if (!s.passive && !s.stigma && s.stones) {
    tile.append(stoneRow(s, name));
  }
  return tile;
}


export function skillCard(title, list, cls) {
  return el("div", { className: "pf-card" }, [
    el("h4", {}, [el("span", { className: `pf-dot ${cls}` }), `${title} · ${list.length}`]),
    el("div", { className: "pf-skill-grid" }, list.map(skillTile)),
  ]);
}


// The three blocks of one skill list: active | passive | stigma (the stigma block only exists once a profile carries the flag;
// the game lets a player equip only four of them).
export function skillBlocks(profile, skills) {
  const v = visibleSkills(profile, skills);
  const blocks = [
    skillCard(t("profile.skillsActive"), v.active, "active"),
    skillCard(t("profile.skillsPassive"), v.passive, "passive"),
    v.stigma.length > 0 ? skillCard(t("profile.skillsStigma"), v.stigma, "stigma") : null,
  ].filter((x) => x != null);
  return el("div", { className: "pf-skills", style: `--blocks:${blocks.length}` }, blocks);
}


// ---- Skills tab with the action bars: one row per skill preset - the action bar, then Active, Passive and Stigma, every block the same height.
// The bar has the game's twelve slots (0-7, 20-23) in the order its window draws them; a slot shows the skill that is cast first (row 0) and, above it,
// the skills that step in when it is not ready (rows 1-3: the game picks the one with the lowest row number that is ready).
export const BAR_SLOT_ORDER = [2, 3, 4, 5, 20, 21, 22, 23, 6, 7, 0, 1];

export const BAR_ROWS = 4;


export function rowIcon(skill, extra = {}) {
  const name = localizedSkillName(skill);
  const icon = iconTile("skill", skill.icon, name, { color: "#f0a030", badge: skill.level > 0 ? `${t("profile.levelShort")} ${skill.level}` : "" });
  icon.classList.add("pr-ico");
  const full = { passive: false, stigma: false, stones: null, ...skill, ...extra };
  // the wide tooltip with the stone texts (stigma effects), as on the skill cards
  attachTooltip(icon, () => skillTip(full, name), () => Promise.resolve(skillSpecTexts(full) && (full.stigma || full.stones) ? skillTip(full, name) : null));
  if (!full.passive && !full.stigma && full.stones) {
    icon.append(stoneRow(full, name, true));
  }
  return icon;
}


export function actionBarGrid(page, skills) {
  // the bar entries carry no stones: take them from the preset's skill list
  const stonesOf = new Map((skills ?? []).filter((k) => k.stones).map((k) => [k.id, k.stones]));
  const slots = new Map((page?.slots ?? []).map((k) => [k.slot, k]));
  const cells = [];
  for (let row = BAR_ROWS - 1; row >= 0; row--) {
    for (const slot of BAR_SLOT_ORDER) {
      const entry = slots.get(slot);
      const skill = entry ? [entry.skill, ...entry.fallbacks][row] : null;
      // an empty slot shows as an empty place in the bottom row; above a shorter stack there is nothing to draw
      cells.push(skill ? rowIcon(skill, stonesOf.has(skill.id) ? { stones: stonesOf.get(skill.id) } : {}) : el("span", { className: `pr-ico pr-empty${row === 0 ? "" : " pr-hidden"}` }));
    }
    // the hint sits on the row number only: on the whole bar its browser tooltip covered the skill tooltips
    cells.push(el("span", { className: "pr-rown", textContent: String(row), title: t("profile.actionBarHint") }));
  }
  return el("div", { className: "pr-bar" }, cells);
}


// The ability macro of a preset (the game's "Fäh.-Makros" window): the skills on the quick slots it presses, in order, with the delay before the next step.
export function macroList(page) {
  const steps = (page?.macro ?? []).map((m, i) => {
    const icon = m.skill ? rowIcon(m.skill) : el("span", { className: "pr-ico pr-empty" });
    return el("div", { className: "pr-macro-step" }, [
      el("span", { className: "pr-macro-n", textContent: String(i + 1), title: t("profile.macroHint") }),
      el("div", { className: "pr-macro-ico" }, [icon, el("span", { className: "pr-macro-delay", textContent: `${m.delayMs} ms` })]),
    ]);
  });
  return el("div", { className: "pr-macro" }, steps);
}


export function skillColumn(list, cls) {
  return el("div", { className: "pr-grid" }, list.map((s) => {
    const name = localizedSkillName(s);
    const icon = rowIcon(s, { passive: cls === "passive", stigma: cls === "stigma" });
    icon.style.setProperty("--ico-color", s.passive ? "#3fcf55" : "#f0a030");
    return el("div", { className: "pr-skill" }, [icon, el("span", { className: "pr-name", textContent: name })]);
  }));
}


export function presetRow(profile, preset, page, skills) {
  const v = visibleSkills(profile, skills);
  const block = (title, cls, count, body, extra = "") =>
    el("div", { className: `pf-card pr-block${extra ? ` ${extra}` : ""}` }, [el("h4", {}, [el("span", { className: `pf-dot ${cls}` }), `${title}${count == null ? "" : ` · ${count}`}`]), body]);
  const blocks = [
    page ? block(t("profile.actionBar"), "bar", null, actionBarGrid(page, skills)) : null,
    page?.macro?.length > 0 ? block(t("profile.macro"), "macro", null, macroList(page), "pr-macro-block") : null,
    block(t("profile.skillsActive"), "active", v.active.length, skillColumn(v.active, "active")),
    block(t("profile.skillsPassive"), "passive", v.passive.length, skillColumn(v.passive, "passive")),
    v.stigma.length > 0 ? block(t("profile.skillsStigma"), "stigma", v.stigma.length, skillColumn(v.stigma, "stigma")) : null,
  ].filter((x) => x != null);
  return el("section", { className: "pf-preset" }, [
    preset
      ? el("div", { className: "pf-preset-head" }, [
          el("h3", { textContent: `${t("profile.skillPreset")} ${preset.index}` }),
          el("span", { className: `pf-preset-chip${preset.active ? " on" : ""}`, textContent: preset.active ? t("profile.presetActive") : t("profile.presetSaved") }),
          preset.seenAt && !preset.active ? el("span", { className: "pf-preset-seen", textContent: t("profile.presetSeen", { when: formatDate(new Date(preset.seenAt)) }) }) : null,
        ].filter((x) => x != null))
      : null,
    el("div", { className: `pr-row${page ? " with-bar" : ""}${page?.macro?.length > 0 ? " with-macro" : ""}` }, blocks),
  ].filter((x) => x != null));
}


export function renderSkillsTab(profile) {
  loadSkillSpec();
  stoneClass = (profile.className ?? "").toLowerCase();
  const pages = (profile.actionBars?.pages ?? []).filter((p) => p.slots.length > 0);
  let body;
  if (pages.length > 0) {
    // With action bars: a row per preset (the skills of a preset the game has not shown yet are missing, its bar is still drawn). Only presets with a bar or skills.
    const presets = profile.presets?.length > 1 ? profile.presets : [];
    const rows =
      presets.length > 0
        ? presets.map((preset) => presetRow(profile, preset, pages.find((p) => p.page === preset.index) ?? null, preset.skills))
        : [presetRow(profile, null, pages[0], profile.skills)];
    body = el("div", { className: "pf-presets" }, rows);
  } else {
    // A character with several skill presets gets the three blocks once per preset, headed with the preset's number (the game
    // sends only the active one, so the others are as they were when last active).
    body =
      profile.presets?.length > 1
        ? el("div", { className: "pf-presets" }, profile.presets.map((preset) =>
            el("section", { className: "pf-preset" }, [
              el("div", { className: "pf-preset-head" }, [
                el("h3", { textContent: `${t("profile.skillPreset")} ${preset.index}` }),
                el("span", { className: `pf-preset-chip${preset.active ? " on" : ""}`, textContent: preset.active ? t("profile.presetActive") : t("profile.presetSaved") }),
                preset.seenAt && !preset.active ? el("span", { className: "pf-preset-seen", textContent: t("profile.presetSeen", { when: formatDate(new Date(preset.seenAt)) }) }) : null,
              ].filter((x) => x != null)),
              skillBlocks(profile, preset.skills),
            ]),
          ))
        : skillBlocks(profile, profile.skills);
  }
  // the bonus colour of the level is only used in the cards below; the rows with action bars show every level alike (the bonus is in the tooltip)
  return el("div", {}, [body, pages.length > 0 ? null : el("p", { className: "profile-source" }, [el("i", { className: "pf-key bonus" }), ` ${t("profile.legendBonus")}`])].filter((x) => x != null));
}


// Species knowledge (pet window): one card per species with its level and the analysed effects. Percent
// stats arrive in hundredths (145 = 1.45 %) and are shown with one decimal, as the game does.
export function speciesValue(effect) {
  if (!effect.percent) {
    return formatNumber(effect.value);
  }
  // like the game: "2 %" and "1,2 %", no trailing zero
  const text = (effect.value / 100).toFixed(1).replace(/\.0$/, "");
  const decimal = (1.1).toLocaleString(getLocale()).charAt(1);
  return `${text.replace(".", decimal)} %`;
}


// The pet circles of the game's growth overview: one per species, a ring of dots coloured by the quality of each
// effect slot (1 white, 2 green, 3 blue, 4 gold, 5 orange, 0 empty). The game runs the ring counter-clockwise.
export const PET_GLYPHS = {
  cognia: '<path d="M30 40l6-10 8 6 8-6 6 10-6 14H36z"/>',
  fera: '<path d="M44 28l14 26H30z"/>',
  natura: '<circle cx="44" cy="44" r="12"/>',
  varia: '<path d="M44 28a16 16 0 1 0 0 32 12 12 0 1 1 0-24z"/>',
  specia: '<path d="M44 26l6 14 14 4-14 4-6 14-6-14-14-4 14-4z"/>',
};


export function petCircle(pet) {
  // Nine places (a species level 10 has nine effect slots); the ones a lower level has not unlocked stay dark. The right side
  // of the game's ring is left open for its runes.
  const dots = Array.from({ length: Math.max(9, pet.kinds.length) }, (_, i) => {
    const kind = pet.kinds[i] ?? 0;
    const angle = (i / 12) * Math.PI * 2 - Math.PI / 2 - 0.4;
    return `<circle class="pf-pet-dot q${kind}" cx="${(44 - 34 * Math.cos(angle)).toFixed(1)}" cy="${(44 + 34 * Math.sin(angle)).toFixed(1)}" r="4.2"/>`;
  });
  const holder = el("div", { className: "pf-pet" });
  // Built from numbers and fixed strings only (kinds are integers from the API, the glyph comes from the table above).
  holder.innerHTML = `<svg viewBox="0 0 88 88" aria-hidden="true"><circle class="pf-pet-disc" cx="44" cy="44" r="42"/><g class="pf-pet-glyph">${PET_GLYPHS[pet.key] ?? ""}</g>${dots.join("")}</svg>`;
  const name = pet.names[getLocale()] ?? pet.names.en ?? pet.key;
  holder.append(el("span", { textContent: t("profile.speciesLevel", { level: pet.level }) }));
  holder.title = `${name} · ${t("profile.speciesLevel", { level: pet.level })}`;
  return holder;
}


// Another player's Daevanion boards: only the number of activated nodes is known, no map.
export function renderBoardSummary(profile) {
  const rows = profile.boards.map((b) => {
    const percent = b.total > 0 ? Math.round((b.count / b.total) * 100) : 0;
    return el("div", { className: "pf-card pf-board-sum" }, [
      el("h4", {}, [el("span", { textContent: b.name }), el("em", { textContent: `${b.count} / ${b.total || "?"} · ${percent} %` })]),
      el("div", { className: "pf-bar" }, [el("i", { style: `width:${percent}%` })]),
    ]);
  });
  return el("div", { className: "pf-species" }, rows);
}


// The tab bar scrolls sideways on a narrow screen: the edge where more tabs are hidden fades out (class pf-more-start /
// pf-more-end), and the active tab is scrolled into view when it is picked.
function watchTabBar(bar) {
  const update = () => {
    bar.classList.toggle("pf-more-start", bar.scrollLeft > 4);
    bar.classList.toggle("pf-more-end", bar.scrollLeft + bar.clientWidth < bar.scrollWidth - 4);
  };
  bar.addEventListener("scroll", update, { passive: true });
  if (typeof ResizeObserver === "function") {
    new ResizeObserver(update).observe(bar);
  }
  requestAnimationFrame(update);
}

function revealTab(bar, button) {
  if (!bar || bar.scrollWidth <= bar.clientWidth) {
    return;
  }
  bar.scrollLeft = Math.max(0, button.offsetLeft - (bar.clientWidth - button.offsetWidth) / 2);
}

export function renderTitleChips(profile) {
  if (!(profile?.titles?.length > 0)) {
    return null;
  }
  const locale = getLocale();
  // Entries without a name (older cached data: "Title <id>") are not shown.
  const known = profile.titles.filter((x) => x.names?.[locale] ?? (x.name && !/^Title \d+$/.test(x.name)));
  if (known.length === 0) {
    return null;
  }
  return el(
    "div",
    { className: "pf-titles" },
    known.map((x) => el("span", { className: `pf-title g-${x.grade ?? "Common"}`, textContent: x.names[locale] ?? x.name })),
  );
}


// Wing, wing skin and active pet of the own character (character window), behind the titles, set off by a thin divider.
export function renderLookChips(profile) {
  const locale = getLocale();
  const chip = (item, base, { badge, level } = {}) => {
    const holder = el("span", { className: `pf-chip${item.grade ? ` g-${item.grade}` : ""}` });
    if (item.icon) {
      const img = el("img", { src: `${base === "pet" ? "/images/aion2/pets" : `${ICON_BASE}/${base}`}/${item.icon}.webp`, alt: "", width: 30, height: 30, loading: "lazy" });
      img.addEventListener("error", () => img.remove());
      holder.append(img);
    }
    holder.append(el("span", { textContent: item.names?.[locale] ?? item.name }));
    if (badge) {
      holder.append(el("span", { className: "pf-pill", textContent: badge }));
    }
    if (level != null) {
      holder.append(el("span", { className: "pf-chip-lvl", textContent: `Lv ${level}` }));
    }
    return holder;
  };
  const chips = [
    profile?.wing ? chip(profile.wing, "item") : null,
    profile?.wingSkin ? chip(profile.wingSkin, "item", { badge: t("profile.wingSkin") }) : null,
    profile?.activePet ? chip(profile.activePet, "pet", { level: profile.activePet.level }) : null,
  ].filter((x) => x != null);
  return chips.length > 0 ? el("div", { className: "pf-looks" }, [el("span", { className: "pf-vsep" }), ...chips]) : null;
}


// Character tab (from the player's own client or NC's official character page): main attributes, the ring of lord values around the six main attributes, the lord list.
export const ATTR_ICON = "/images/aion2/stats";

export function attrIcon(key, lord) {
  return el("img", { className: "pf-attr-ico", src: `${ATTR_ICON}/${lord ? "lords_" : ""}${key === "con" ? "constitution" : key}.webp`, alt: "", width: 48, height: 48, loading: "lazy" });
}


export function renderCharacterTab(profile) {
  const { main, lords } = profile.attributes;
  const top = Math.max(1, ...main.map((a) => a.value));
  const attrName = (a) => t(`attr.${a.key}`);
  const lordName = (a) => `${attrName(a)} [${t(`lord.${a.key}`)}]`;

  const bars = el("div", { className: "pf-card pf-char-main" }, [
    profile.portraitUrl ? el("div", { className: "pf-portrait" }, [portraitImg(profile.portraitUrl)]) : null,
    el("h4", {}, [el("span", { textContent: t("profile.attrMain") })]),
    ...main.map((a) =>
      el("div", { className: `pf-stat${a.value === 0 ? " zero" : ""}` }, [
        attrIcon(a.key, false),
        el("span", { textContent: attrName(a) }),
        el("i", {}, [el("b", { style: `width:${Math.round((a.value / top) * 100)}%` })]),
        el("em", { textContent: String(a.value) }),
      ]),
    ),
  ].filter((x) => x != null));
  if (profile.portraitUrl) {
    bars.classList.add("has-portrait");
  }

  // Ring positions are percentages of the ring box (600 x 600 design size), laid out like the in-game window: 10 lords on r=228
  // clockwise, the first one half a step left of the top; the six main attributes as a hexagon on r=112, Might on top.
  const pos = (index, count, radius, offset = 0) => {
    const angle = ((index + offset) / count) * Math.PI * 2;
    return `left:${(50 + (Math.sin(angle) * radius) / 6).toFixed(2)}%;top:${(50 - (Math.cos(angle) * radius) / 6).toFixed(2)}%`;
  };
  const ring = el("div", { className: "pf-ring" }, [
    // Two guide circles: fixed SVG shapes, no data in them.
    el("div", { className: "pf-ring-guides", innerHTML: '<svg viewBox="0 0 600 600" aria-hidden="true"><circle cx="300" cy="300" r="235" class="pf-ring-c1"/><circle cx="300" cy="300" r="220" class="pf-ring-c3"/><circle cx="300" cy="300" r="160" class="pf-ring-c2"/><path class="pf-ring-spokes" d="M300 270V140M326 285L413 210M326 315L413 390M300 330V460M274 315L187 390M274 285L187 210"/></svg><i class="pf-ring-core"></i>' }),
    ...lords.map((a, i) =>
      el("div", { className: "pf-lord-node", style: pos(i, lords.length, 228, -0.5), title: lordName(a) }, [
        el("div", { className: "pf-lord-ib" }, [attrIcon(a.key, true), el("strong", { textContent: String(a.value) })]),
        el("span", { textContent: attrName(a) }),
      ]),
    ),
    ...main.map((a, i) =>
      el("div", { className: "pf-hex-node", style: pos(i, main.length, 112), title: attrName(a) }, [attrIcon(a.key, false), el("span", { textContent: attrName(a) }), el("strong", { textContent: String(a.value) })]),
    ),
  ]);

  const list = el("div", { className: "pf-card pf-lord-list" }, [
    el("h4", {}, [el("span", { textContent: t("profile.attrLords") })]),
    ...lords.map((a) =>
      el("div", { className: "pf-lord-row" }, [
        el("span", { className: "pf-lord-name" }, [attrIcon(a.key, true), el("span", {}, [el("span", { textContent: attrName(a) }), el("small", { textContent: t(`lord.${a.key}`) })])]),
        el("strong", { textContent: String(a.value) }),
      ]),
    ),
  ]);
  return el("div", { className: "pf-char" }, [
    bars,
    el("div", { className: "pf-card pf-char-ring" }, [el("h4", {}, [el("span", { textContent: t("profile.attrLords") })]), ring]),
    list,
    profile.characterSource
      ? el("p", {
          className: "profile-source pf-char-source",
          textContent: characterSourceText(profile),
        })
      : null,
  ].filter((x) => x != null));
}


export function renderSpeciesTab(profile) {
  const locale = getLocale();
  const cards = profile.species.map((k) => {
    const maxed = k.progress === 0 && k.level >= 10;
    // Only the first page: the nine analysis slots the game shows (a second page the game sends is not shown in the game).
    const rows = k.effects.filter((e) => (e.page ?? 1) === 1).map((e) =>
      el("li", {}, [
        el("span", { className: `pf-sp-stat q${e.kind ?? 0}`, textContent: (e.names?.[locale] ?? e.names?.en ?? e.name) }),
        el("strong", { textContent: speciesValue(e) }),
      ]),
    );
    const card = el("div", { className: "pf-card pf-species-card" }, [
      el("h4", {}, [el("span", { textContent: k.names[locale] ?? k.names.en ?? k.key }), el("em", { textContent: t("profile.speciesLevel", { level: k.level }) })]),
      el("div", { className: "pf-sp-sub", textContent: maxed ? t("profile.speciesMax") : `${t("profile.speciesProgress")}: ${formatNumber(k.progress)}` }),
      el("ul", { className: "pf-sp-list" }, rows),
    ]);
    // The species' circle sits centred above its table.
    const pet = profile.pets?.find((p) => p.species === k.id);
    return el("div", { className: "pf-species-col" }, [pet ? petCircle(pet) : null, card].filter((x) => x != null));
  });
  const shown = new Set(profile.species.map((k) => k.id));
  const loose = (profile.pets ?? []).filter((p) => !shown.has(p.species));
  return el("div", {}, [
    loose.length > 0 ? el("div", { className: "pf-pets" }, loose.map(petCircle)) : null,
    cards.length > 0 ? el("div", { className: "pf-species" }, cards) : null,
    cards.length > 0 ? el("p", { className: "profile-source", textContent: t("profile.speciesNote") }) : null,
  ].filter((x) => x != null));
}


// The board tiles are the game's own node art, picked by the node's rarity (common = grey rune, rare =
// blue, legend = green, unique = orange); a node that is not unlocked uses the dark "disabled" variant.
export const NODE_ART = { 1: "common", 2: "rare", 3: "legend", 4: "unique" };


// The start node shows the class emblem; Spiritmaster is the client's "Elementalist". A class without its own
// art (not extracted yet) falls back to the plain start tile.
export const START_ART = { gladiator: "start-gladiator", templar: "start-templar", ranger: "start-ranger", assassin: "start-assassin", spiritmaster: "start-elementalist", sorcerer: "start-sorcerer", cleric: "start-cleric", chanter: "start-chanter" };


export function boardView(board, skillsById, className) {
  const rows = board.cells.map((c) => c[0]);
  const cols = board.cells.map((c) => c[1]);
  const [r0, r1, c0, c1] = [Math.min(...rows), Math.max(...rows), Math.min(...cols), Math.max(...cols)];
  const width = c1 - c0 + 1;
  const grid = Array.from({ length: (r1 - r0 + 1) * width }, () => el("i", { className: "pf-cell empty" }));
  for (const [row, col, kind, ref, active, grade, value] of board.cells) {
    const art = kind === 0 ? (START_ART[String(className).toLowerCase()] ?? "start") : (NODE_ART[grade] ?? "common") + (active ? "" : "-off");
    const cell = el("i", { className: `pf-cell${active ? " on" : ""}` }, [el("img", { src: `/images/aion2/daevanion/${art}.webp`, alt: "", loading: "lazy" })]);
    attachTooltip(cell, () => {
      let title = t("profile.legendStart");
      let sub = "";
      if (kind === 1) {
        title = `${statLabel(ref)} +${value}`;
        sub = t("profile.legendStat");
      } else if (kind === 2) {
        const skill = skillsById.get(ref);
        title = skill ? localizedSkillName(skill) : String(ref);
        sub = `${t("profile.legendSkill")} +${value}`;
      }
      return [el("div", { className: "pf-tip-head" }, [el("div", { className: "pf-tip-title", textContent: title }), sub ? el("div", { className: "pf-tip-sub", textContent: sub }) : null].filter((x) => x != null))];
    });
    grid[(row - r0) * width + (col - c0)] = cell;
  }
  return el("div", { className: "pf-board", style: `--cols:${width}` }, grid);
}


export function renderBoardTab(profile) {
  const skillsById = new Map(profile.skills.map((s) => [s.id, s]));
  const holder = el("div", { className: "pf-board-wrap" });
  const buttons = profile.daevanion.map((b) => {
    const total = b.totalPoints;
    const percent = total > 0 ? ` · ${Math.round((b.activePoints / total) * 100)} %` : "";
    return el("button", { type: "button", className: "pf-pill" }, [b.name, el("b", { textContent: ` ${b.activePoints} / ${total || "?"}${percent}` })]);
  });
  const show = (i) => {
    const b = profile.daevanion[i];
    buttons.forEach((x, j) => x.setAttribute("aria-selected", String(i === j)));
    const bonuses = b.skillBonuses.map((x) => `${localizedSkillName(x)} +${x.value}`).join(", ");
    const stats = Object.entries(b.stats)
      .sort((x, y) => y[1] - x[1])
      .map(([token, value]) => `${statLabel(token)} +${value}`)
      .join(", ");
    holder.replaceChildren(
      boardView(b, skillsById, profile.className),
      bonuses ? el("p", { className: "pf-sub", textContent: t("profile.skillBonuses", { list: bonuses }) }) : null,
      stats ? el("p", { className: "pf-sub small", textContent: stats }) : null,
    );
  };
  buttons.forEach((x, i) => x.addEventListener("click", () => show(i)));
  show(0);
  return el("div", {}, [el("div", { className: "pf-pills" }, buttons), el("div", { className: "pf-card" }, [holder])]);
}


// ---- Thumbs on a character's Daevanion boards and skill build (the API is routes/setups.ts on the server).
// The reader is recognised by a random number the page keeps in the browser's local storage (next to the theme and the language) and sends in a header;
// the server keeps only a hash of it. Without that storage (a private window that blocks it) the thumbs can be seen but not given.
export const VOTER_KEY = "dpsmeter.voter";


export function voterId() {
  try {
    let id = localStorage.getItem(VOTER_KEY);
    if (!/^[0-9a-f]{32}$/.test(id ?? "")) {
      id = Array.from(crypto.getRandomValues(new Uint8Array(16)), (b) => b.toString(16).padStart(2, "0")).join("");
      localStorage.setItem(VOTER_KEY, id);
    }
    return id;
  } catch {
    return null;
  }
}


export async function setupApi(method, url) {
  const id = voterId();
  const response = await fetch(url, { method, headers: id ? { "X-Voter": id } : {} });
  const body = await response.json().catch(() => ({}));
  if (!response.ok) {
    throw Object.assign(new Error(body.error ?? "error"), { code: body.error ?? "error" });
  }
  return body;
}


// Wraps the board tab or the skills tab: a bar with the thumb on top, and the notes about earlier states of this character that kept their thumbs
// (with a button to look at them and, when the reader had given a thumb to one, to move it to the current state).
export function withThumbs(kind, render, profile, playerId) {
  const holder = el("div", { className: "pf-setup" });
  const bar = el("div", { className: "pf-thumbs" });
  const body = el("div", {}, [render(profile)]);
  holder.append(bar, body);
  let state = null;
  let viewing = null;
  const canVote = voterId() !== null;

  const showCurrent = () => {
    viewing = null;
    body.replaceChildren(render(profile));
    draw();
  };
  const showEarlier = async (earlier) => {
    const detail = await setupApi("GET", `/api/setups/${earlier.id}`);
    viewing = earlier.id;
    const view = kind === "board" ? { ...profile, daevanion: detail.daevanion } : { ...profile, skills: detail.skills, presets: [], actionBars: null };
    body.replaceChildren(el("p", { className: "pf-sub pf-setup-earlier", textContent: t("setups.viewing") }), render(view));
    draw();
  };
  const fail = (error) => {
    bar.querySelector(".pf-thumbs-error")?.remove();
    bar.append(el("span", { className: "pf-thumbs-error", textContent: error.code === "address_limit" ? t("setups.errLimit") : t("setups.err") }));
  };
  const reload = async () => {
    state = (await setupApi("GET", `/api/players/${playerId}/setups`))[kind];
    draw();
  };

  const draw = () => {
    if (!state) {
      return;
    }
    const nodes = [];
    const current = state.current;
    if (current) {
      const button = el("button", {
        type: "button",
        className: `pf-thumb${current.voted ? " on" : ""}`,
        disabled: !canVote,
        title: t(current.voted ? "setups.take" : "setups.give"),
        "aria-pressed": String(current.voted),
      }, [el("span", { className: "pf-thumb-icon", textContent: "👍" }), el("b", { textContent: String(current.thumbs) }), el("span", { className: "pf-thumb-label", textContent: t(kind === "board" ? "setups.labelBoard" : "setups.labelSkills") })]);
      button.addEventListener("click", async () => {
        button.disabled = true;
        try {
          const result = await setupApi(current.voted ? "DELETE" : "POST", `/api/setups/${current.id}/thumb`);
          current.thumbs = result.thumbs;
          current.voted = result.voted;
          draw();
        } catch (error) {
          draw();
          fail(error);
        }
      });
      nodes.push(button, el("span", { className: "pf-sub small", textContent: canVote ? t("setups.hint") : t("setups.noStorage") }));
    }
    for (const earlier of state.earlier) {
      const row = el("div", { className: "pf-thumbs-earlier" }, [
        el("span", { className: "pf-sub", textContent: t(kind === "board" ? "setups.earlierBoard" : "setups.earlierSkills", { n: earlier.thumbs, when: formatDate(new Date(`${earlier.supersededAt.replace(" ", "T")}Z`)) }) }),
      ]);
      if (viewing === earlier.id) {
        const back = el("button", { type: "button", className: "pf-pill", textContent: t("setups.back") });
        back.addEventListener("click", showCurrent);
        row.append(back);
      } else {
        const show = el("button", { type: "button", className: "pf-pill", textContent: t("setups.show") });
        show.addEventListener("click", () => showEarlier(earlier).catch(fail));
        row.append(show);
      }
      if (earlier.voted && current && canVote) {
        const move = el("button", { type: "button", className: "pf-pill", textContent: t("setups.move") });
        move.addEventListener("click", async () => {
          move.disabled = true;
          try {
            await setupApi("POST", `/api/setups/${earlier.id}/transfer`);
            viewing = null;
            body.replaceChildren(render(profile));
            await reload();
          } catch (error) {
            move.disabled = false;
            fail(error);
          }
        });
        row.append(move);
      }
      nodes.push(row);
    }
    bar.replaceChildren(...nodes);
  };

  reload().catch(() => {});
  return holder;
}


// The runs tab: the fights grouped into runs (same instance and step, at most 40 minutes between two fights, no boss twice), newest
// first, only the newest one open. Each fight is a tile with its iDPS measured against the player's best for that boss.
export const RUN_SESSION_GAP_MS = 40 * 60 * 1000;

export const RUN_SESSIONS_PER_PAGE = 14;

export const RUN_KINDS = ["conquest", "expedition", "transcendence", "ascension", "nightmare", "other"];


export function runKind(h) {
  if (/\(Conquest/.test(h.instanceName ?? "")) {
    return "conquest";
  }
  return RUN_KINDS.includes(h.instanceCategory) ? h.instanceCategory : "other";
}


export function runKindLabel(kind) {
  return kind === "conquest" ? t("mode.conquest") : kind === "other" ? t("runs.other") : t(`category.${kind}`);
}


// Runs in the order given (newest first) cut into sessions, each one real run (3-4 bosses); the data has no run id, so a
// fight joins the open session when it is the same instance and step, starts less than the gap after the session's last
// fight and is a boss the session has not had yet. A boss that comes round again starts the next run, also in the same instance.
export function runSessions(runs) {
  const sessions = [];
  for (const r of [...runs].reverse()) {
    const cur = sessions.at(-1);
    if (cur && cur.instance === r.h.instanceName && cur.mode === r.h.mode && r.t - cur.end <= RUN_SESSION_GAP_MS && !cur.bosses.has(r.h.bossName)) {
      cur.runs.push(r);
      cur.bosses.add(r.h.bossName);
      cur.end = r.t;
    } else {
      sessions.push({ instance: r.h.instanceName, mode: r.h.mode, runs: [r], bosses: new Set([r.h.bossName]), start: r.t, end: r.t });
    }
  }
  for (const s of sessions) {
    s.runs.reverse();
  }
  return sessions.reverse();
}


export function renderRunsTab(history, party = {}, selfId = null) {
  if (history.length === 0) {
    return el("p", { className: "empty", textContent: t("player.emptyNoFights") });
  }
  const runs = history
    .map((h) => ({ h, t: Date.parse(h.startedAt), ok: h.totalDamage > 0 && h.idps > 0, kind: runKind(h), key: `${h.instanceName}|${h.mode}|${h.bossName}` }))
    .sort((a, b) => b.t - a.t);
  const best = new Map();
  for (const r of runs) {
    if (r.ok && r.h.idps > (best.get(r.key) ?? 0)) {
      best.set(r.key, r.h.idps);
    }
  }
  for (const r of runs) {
    r.record = r.ok && r.h.idps === best.get(r.key);
  }

  const intl = intlTag();
  const dayFormat = new Intl.DateTimeFormat(intl, { weekday: "short", day: "numeric", month: "numeric", year: "numeric" });
  const clockFormat = new Intl.DateTimeFormat(intl, { hour: "2-digit", minute: "2-digit", hourCycle: "h23" });
  const compact = new Intl.NumberFormat(intl, { notation: "compact", maximumFractionDigits: 2 });
  const stat = (value, label, accent = false) => el("div", {}, [el("strong", { className: accent ? "accent" : "", textContent: value }), el("span", { textContent: label })]);

  const tile = (r) => {
    const h = r.h;
    const pct = r.ok ? Math.min(100, (h.idps / best.get(r.key)) * 100) : 0;
    return el("a", { className: `run-tile${r.record ? " record" : ""}${r.ok ? "" : " empty-run"}`, href: participantHref(h.playerSlug, h.participantId), title: `${dayFormat.format(r.t)} ${clockFormat.format(r.t)}` }, [
      r.record ? el("span", { className: "run-star", textContent: "★", title: t("runs.record") }) : null,
      el("div", { className: "run-boss" }, [translateGameName(h.bossName), ...[seasonBadge(h), partialBadge(h)].filter((x) => x != null).flatMap((p) => [" ", p])]),
      el("div", { className: "run-idps" }, [r.ok ? formatNumber(h.idps) : "–", el("small", { textContent: " iDPS" })]),
      el("div", { className: "run-meter" }, [el("i", { style: `width:${pct}%` })]),
      el("div", { className: "run-meta" }, [
        el("span", { textContent: r.ok ? compact.format(h.totalDamage) : t("runs.noData") }),
        el("span", { textContent: r.ok ? t("runs.crit", { n: Math.round(h.critRatePercent) }) : clockFormat.format(r.t) }),
      ]),
    ].filter((x) => x != null));
  };

  // The group of a run: everyone who fought in it, the player first and then the ones present in most of its fights. The same name
  // and class counts once (one fight can have the player under another server's entry).
  const groupRow = (s) => {
    const seen = new Map();
    for (const r of s.runs) {
      for (const m of party[r.h.encounterId] ?? []) {
        const key = `${m.name.toLowerCase()}|${m.className}`;
        const entry = seen.get(key) ?? { m, n: 0 };
        entry.n++;
        seen.set(key, entry);
      }
    }
    if (seen.size === 0) {
      return null;
    }
    const entries = [...seen.values()].sort((a, b) => (b.m.id === selfId) - (a.m.id === selfId) || b.n - a.n);
    const members = entries.map(({ m }) =>
      el(m.deleted ? "span" : "a", { className: `run-member${m.id === selfId ? " self" : ""}`, ...(m.deleted ? {} : { href: gp(`/players/${m.slug ?? m.id}`) }) }, [classIcon(m.className), m.name]),
    );
    return el("div", { className: "run-group" }, [el("span", { className: "run-group-label", textContent: t("runs.group") }), ...members]);
  };

  const sessionCard = (s, open) => {
    const ok = s.runs.filter((r) => r.ok);
    const avg = ok.length > 0 ? ok.reduce((sum, r) => sum + r.h.idps, 0) / ok.length : 0;
    const top = ok.reduce((m, r) => Math.max(m, r.h.idps), 0);
    const records = s.runs.filter((r) => r.record).length;
    const first = s.runs[0].h;
    const openLink = el("a", { className: "run-open", href: gp(`/encounters/${s.runs.at(-1).h.encounterId}`), textContent: t("runs.view") });
    const group = groupRow(s);
    return el("details", { className: "run-session", open }, [
      el("summary", { className: "run-head" }, [
        el("span", { className: "run-time", textContent: `${clockFormat.format(s.start)} – ${clockFormat.format(s.end)}` }),
        el("h3", { textContent: displayName({ name: s.instance }) }),
        diffPill(first.instanceCategory, first.mode, first.instanceName),
        records > 0 ? el("span", { className: "diff-pill diff-cq", textContent: t("runs.records", { n: records }) }) : null,
      ].filter((x) => x != null)),
      el("div", { className: "run-bar" }, [openLink, el("div", { className: "run-stats" }, [stat(formatNumber(s.runs.length), t("runs.fights")), stat(formatNumber(avg), t("runs.avgIdps")), stat(formatNumber(top), t("runs.bestIdps"), true)])]),
      group,
      el("div", { className: "run-tiles" }, [...s.runs].reverse().map(tile)),
    ]);
  };

  const kinds = RUN_KINDS.filter((k) => runs.some((r) => r.kind === k));
  const filters = el("div", { className: "pf-pills run-filters" });
  const list = el("div", { className: "run-list" });
  const more = el("button", { type: "button", className: "pf-pill run-more" });
  let kind = "all";
  let sessions = [];
  let shown = 0;
  let lastDay = "";

  // Appends the next sessions to the list, with a day heading whenever the calendar day changes.
  const addSessions = () => {
    const from = shown;
    shown = Math.min(sessions.length, shown + RUN_SESSIONS_PER_PAGE);
    for (let i = from; i < shown; i++) {
      const day = dayFormat.format(sessions[i].end);
      if (day !== lastDay) {
        list.append(el("div", { className: "run-day", textContent: day }));
        lastDay = day;
      }
      list.append(sessionCard(sessions[i], i === 0));
    }
    more.hidden = shown >= sessions.length;
    more.textContent = t("runs.more", { n: sessions.length - shown });
  };
  const pick = (k) => {
    kind = k;
    filterButtons.forEach(([id, b]) => b.setAttribute("aria-selected", String(id === k)));
    sessions = runSessions(runs.filter((r) => k === "all" || r.kind === k));
    list.replaceChildren();
    shown = 0;
    lastDay = "";
    addSessions();
  };
  const filterButtons = ["all", ...kinds].map((k) => {
    const count = k === "all" ? runs.length : runs.filter((r) => r.kind === k).length;
    const b = el("button", { type: "button", className: "pf-pill" }, [k === "all" ? t("runs.all") : runKindLabel(k), el("b", { textContent: ` ${count}` })]);
    b.addEventListener("click", () => pick(k));
    return [k, b];
  });
  filters.append(...filterButtons.map(([, b]) => b));
  more.addEventListener("click", addSessions);
  pick(kind);
  return el("div", { className: "runs" }, [filters, list, more]);
}


// Official character portrait (cut out on the server, any player on a European server once it has been fetched); hides itself
// when the picture does not load, so a missing file never leaves a broken image.
export function portraitImg(url) {
  const img = el("img", { src: url, alt: "", loading: "lazy", decoding: "async" });
  img.addEventListener("error", () => {
    const holder = img.closest(".pf-avatar, .pf-portrait");
    holder?.closest(".pf-char-main")?.classList.remove("has-portrait");
    holder?.classList.add("failed");
    img.remove();
  });
  return img;
}


// Left end of the player strip: the round portrait with the class symbol as a small badge on its corner; without a portrait
// (not fetched yet, nothing found, no European server) the class symbol alone as before.
export function stripEmblem(profile, player) {
  const badge = profile?.className ? el("div", { className: "pf-badge", title: classLabel(profile.className) }, [classIcon(profile.className)]) : null;
  if (!player.portraitUrl) {
    return badge;
  }
  const avatar = el("div", { className: "pf-avatar" }, [el("div", { className: "pf-avatar-pic" }, [portraitImg(player.portraitUrl)]), badge].filter((x) => x != null));
  return avatar;
}


// The player strip: shown above every tab.
export function renderPlayerStrip(profile, player, character) {
  // The class is only shown as the badge on the portrait (tooltip carries its name), so the line under the name is just the level.
  const sub = profile?.level ? [`${t("guild.level")} ${profile.level}`] : [];
  // Item level (own client), gear power and combat power come last; the gear power and combat power are from NC's official character page
  // (the player's own client does not send them). The big number on the right is the combat power.
  const stat = (value, label, accent = false) => el("div", {}, [el("strong", { className: accent ? "accent" : "", textContent: formatNumber(value) }), el("span", { textContent: label })]);
  const numbers = [
    profile?.averageItemLevel ? stat(profile.averageItemLevel, t("profile.avgShort")) : null,
    character?.itemLevel ? stat(character.itemLevel, t("profile.gearPowerShort")) : null,
    character?.combatPower ? stat(character.combatPower, t("profile.combatPowerShort"), true) : null,
  ].filter((x) => x != null);
  return el("div", { className: "pf-strip" }, [
    stripEmblem(profile, player),
    // Name, class and the faction/legion/server line stay together in one column, so the badges and the numbers fit in one row.
    el("div", { className: "pf-id" }, [
      el("div", { className: "pf-name" }, [profile?.faction ? factionIcon(profile.faction) : null, player.name].filter((x) => x != null)),
      sub.length > 0 ? el("div", { className: "pf-sub", textContent: sub.join(" · ") }) : null,
      el("div", { className: "pf-meta" }, [
        player.guild ? el("span", {}, [`${t("profile.guild")}: `, player.guildSlug ? link(player.guild, `/legions/${player.guildSlug}`) : player.guild]) : null,
        player.serverName ? el("span", { textContent: serverLabel(player.serverName) }) : null,
      ].filter((x) => x != null)),
    ].filter((x) => x != null)),
    renderTitleChips(profile),
    renderLookChips(character),
    el("div", { className: "pf-numbers" }, numbers),
  ].filter((x) => x != null));
}


// Where the shown data comes from and when it was read.
const characterSourceText = (c) => t(c.characterSource === "nc" ? "profile.charSourceNc" : "profile.charSourceClient", { date: formatDate(parseServerTime(c.characterFetchedAt)) });
const profileSourceText = (p) => p.ncAt ? t("profile.charSourceNc", { date: formatDate(parseServerTime(p.ncAt)) }) : t(p.source === "self" ? "profile.sourceSelf" : p.source === "nc" ? "profile.charSourceNc" : "profile.sourceSeen", { date: formatDate(parseServerTime(p.updatedAt)) });

// The data the profile on the page was drawn from. A look that found nothing new changes only its times: the page stays as it is (an open board, a chosen
// preset) and only the lines that show a time are written again.
let drawn = null;
const contentOf = ({ version, character, profile, ...rest }) =>
  JSON.stringify([rest, { ...character, characterFetchedAt: null }, profile && { ...profile, characterFetchedAt: null, updatedAt: null, ncAt: null }]);

// `version` is given when the page is open already and the server holds newer data (see refreshProfile): the page is then drawn again in place.
export async function renderPlayerProfile(playerId, version = null) {
  const path = location.pathname;
  if (version === null) {
    setBreadcrumb([link(t("breadcrumb.home"), "/"), t("breadcrumb.playerProfile")]);
    showLoading(t("loading.playerProfile"));
  }

  // The version in the address keeps the server from giving an answer it has kept from before.
  const data = await fetchJson(`/api/players/${encodeURIComponent(playerId)}${version === null ? "" : `?v=${encodeURIComponent(version)}`}`);
  if (version !== null && location.pathname !== path) {
    return;
  }
  if (version !== null && contentOf(data) === contentOf(drawn)) {
    drawn.character.characterFetchedAt = data.character.characterFetchedAt; // a tab that is opened later reads it from here
    app.querySelector(".pf-char-source")?.replaceChildren(characterSourceText(data.character));
    app.querySelector(".pf-own-source")?.replaceChildren(data.profile ? profileSourceText(data.profile) : "");
    return;
  }
  drawn = data;
  setBreadcrumb([link(t("breadcrumb.home"), "/"), data.player.name]);
  // Reached through an old numeric link: show the name address instead (no reload, no history entry).
  if (data.player.slug && decodeURIComponent(location.pathname.split("/").pop()) !== data.player.slug) {
    history.replaceState(history.state, "", `${gp(`/players/${data.player.slug}`)}${location.search}${location.hash}`);
  }
  document.querySelector(".pf-tip")?.remove();
  gearPlayerId = data.player.id;

  const profile = data.profile;
  // Attributes, wing and pet from the player's client and/or NC; also there when the player has no profile at all.
  const character = data.character ?? profile;
  const strip = renderPlayerStrip(profile, data.player, character);
  // The tab title says what the page's own head says (class, level, faction, server), not just the name: it is also the bookmark label.
  const titleFacts = [
    [profile?.level ? `${t("guild.level")} ${profile.level}` : "", profile?.className ?? "", profile?.faction ? `(${profile.faction})` : ""].filter(Boolean).join(" "),
    data.player.serverName ? serverLabel(data.player.serverName) : "",
  ].filter(Boolean);
  setTitle(titleFacts.length > 0 ? `${data.player.name} – ${titleFacts.join(", ")} – ${SITE_TITLE}` : document.title);
  const tabs = [["runs", t("profile.tabRuns"), data.history.length, () => renderRunsTab(data.history, data.party, data.player.id)]];
  if (profile?.gear.length > 0) {
    tabs.push(["equipment", t("profile.tabEquipment"), profile.gear.filter((g) => g.slotName !== "Arcana").length, () => renderEquipmentTab(profile)]);
  }
  if (profile && visibleSkillCount(profile) > 0) {
    tabs.push(["skills", t("profile.tabSkills"), visibleSkillCount(profile), () => withThumbs("skills", renderSkillsTab, profile, data.player.id)]);
  }
  if (profile?.daevanion.length > 0) {
    tabs.push(["daevanion", t("profile.tabBoard"), profile.daevanion.reduce((s, b) => s + b.activePoints, 0), () => withThumbs("board", renderBoardTab, profile, data.player.id)]);
  }
  if (!(profile?.daevanion.length > 0) && profile?.boards?.length > 0) {
    tabs.push(["daevanion", t("profile.tabBoard"), profile.boards.reduce((s, b) => s + b.count, 0), () => renderBoardSummary(profile)]);
  }
  if (profile?.species?.length > 0 || profile?.pets?.length > 0) {
    tabs.push(["species", t("profile.tabSpecies"), profile.species.length || profile.pets.length, () => renderSpeciesTab(profile)]);
  }
  if (character?.attributes) {
    tabs.unshift(["character", t("profile.tabCharacter"), character.attributes.main.length + character.attributes.lords.length, () => renderCharacterTab({ ...character, portraitUrl: data.player.portraitUrl })]);
  }
  if (profile?.gear.some((g) => g.slotName === "Arcana")) {
    tabs.push(["arcana", t("slot.Arcana"), profile.gear.filter((g) => g.slotName === "Arcana").length, () => renderArcanaTab(profile)]);
  }
  // The Pantheon only exists for a character whose own client uploaded it.
  if (profile?.pantheon) {
    tabs.push(["pantheon", t("profile.tabPantheon"), profile.pantheon.presets[0]?.slots.length ?? 0, () => renderPantheon(profile.pantheon)]);
  }
  if (profile?.ranks?.length > 0) {
    tabs.push(["ranks", t("profile.tabRanks"), profile.ranks.length, () => renderRanksTab(profile)]);
  }

  const scrollY = window.scrollY;
  const panel = el("div", { className: "pf-panel" });
  const tabBar = tabs.length > 1 ? el("div", { className: "pf-tabs", role: "tablist" }) : null;
  const buttons = tabs.map(([id, label, count]) =>
    el("button", { type: "button", role: "tab", textContent: label }, [el("small", { textContent: String(count) })]),
  );
  buttons.forEach((b, i) => {
    b.dataset.tab = tabs[i][0];
  });
  // Only a tab the reader picked goes into the address: the tab shown by default must stay free to change when
  // the character data arrives later and the Character tab becomes the first one.
  const show = (index, picked = true) => {
    buttons.forEach((b, i) => b.setAttribute("aria-selected", String(i === index)));
    panel.replaceChildren(tabs[index][3]());
    revealTab(tabBar, buttons[index]);
    if (picked) {
      history.replaceState(history.state, "", `${location.pathname}${location.search}#${tabs[index][0]}`);
    }
  };
  buttons.forEach((b, i) => b.addEventListener("click", () => show(i)));
  const wanted = tabs.findIndex(([id]) => id === location.hash.slice(1));

  const source = profile
    ? el("p", { className: "profile-source pf-own-source", textContent: profileSourceText(profile) })
    : null;
  // a player the website has just filed from a search at NC: nothing of him is there yet, the server fetches it (first in its queue) and refreshProfile draws it
  const fetching = !profile && !character?.attributes && data.history.length === 0;
  app.replaceChildren(
    ...(fetching ? [el("p", { className: "pf-fetching", textContent: t("profile.fetching") })] : []),
    el("div", { className: "pf-hero" }, [strip, tabBar ? (tabBar.append(...buttons), watchTabBar(tabBar), tabBar) : null].filter((x) => x != null)),
    ...(data.history.length > 0 ? [compareButton(t("compare.ctaPlayers"), compareLink("/compare/players", { a: data.player.id }))] : []),
    panel,
    ...(source ? [source, el("p", { className: "profile-source", textContent: t("profile.note") })] : []),
  );
  show(wanted >= 0 ? wanted : 0, wanted >= 0);
  if (version !== null) {
    // Drawing again rebuilds the page outside route(), which is what normally appends the footer;
    // and the reader must stay where they were scrolled to.
    app.appendChild(buildSiteFooter());
    window.scrollTo(0, scrollY);
  }

  if (version === null) {
    refreshProfile(data.player.id, data.version, (newer) => renderPlayerProfile(data.player.id, newer)).catch(() => {});
  }
}
