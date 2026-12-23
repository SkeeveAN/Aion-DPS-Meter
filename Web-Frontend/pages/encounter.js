import { formatDate, formatNumber, getLocale, t, translateGameName } from "../i18n.js";
import { BOSS_IMAGES, INSTANCE_FOCUS, INSTANCE_IMAGES, smallPhoto } from "../game-data.js";
import { buildAnalysisPlayers, buildBuffUsage, buildDamageCurve, buildTakenSources, qualityLegend } from "../encounter-analysis.js";
import { buildBossDebuffs, buildBuffsPerSkill, buildFocus, buildGroupTimeline } from "../encounter-timeline.js";
import { app, assignRoles, bossCards, classEmblem, classIcon, classLabel, classMeta, diffPill, difficultyOf, el, factionIcon, fetchJson, formatDuration, gameCrumbs, gp, iconLabel, seasonBadge, seasonOf, serverLabel, setBreadcrumb, showLoading } from "../app-common.js";
import { bossCrumbs, compareLink, compareTile, meterRow, modeLabel, participantHref, profileIcon, statCard } from "./shared.js";


// Toggleable Schaden/Heilung ranking - replaces the old flat roster table with meter bars (per
// the user: easier to scan at a glance than a column of raw numbers), and folds the metric switch
// into one panel instead of two separate always-visible tables.
export function meterPanel(roster) {
  assignRoles(roster);
  let metric = "totalDamage";
  const petCount = roster.filter((p) => p.className === "?").length;
  const petsSuffix = petCount > 0 ? t("encounter.petsSuffix", { count: petCount }) : "";

  const titleEl = el("span", { className: "meter-panel-title" });
  const subtitleEl = el("span", { className: "meter-panel-subtitle" });
  const listEl = el("div", { className: "meter-list" });

  // Total damage, iDPS (damage over the whole span from the first to the last hit, pauses count against it) and healing.
  const metrics = [
    { key: "totalDamage", label: () => t("table.damage"), sorted: () => t("encounter.sortedByDamage") },
    { key: "idps", label: () => t("leaderboard.idpsShort"), sorted: () => t("encounter.sortedByIdps") },
    { key: "totalHealing", label: () => t("participant.totalHealing"), sorted: () => t("encounter.sortedByHealing") },
  ];
  const buttons = metrics.map((m) => el("button", { type: "button", textContent: m.label() }));

  function renderRows() {
    const current = metrics.find((m) => m.key === metric);
    const sorted = [...roster].sort((a, b) => (b[metric] ?? 0) - (a[metric] ?? 0));
    const max = Math.max(...sorted.map((p) => p[metric] ?? 0), 1);
    titleEl.textContent = current.label();
    subtitleEl.textContent = t("encounter.rosterSubtitle", { count: roster.length, pets: petsSuffix, sorted: current.sorted() });
    listEl.replaceChildren(...sorted.map((p, i) => meterRow(i + 1, p, metric, max)));
    buttons.forEach((b, i) => {
      const on = metrics[i].key === metric;
      b.classList.toggle("active", on);
      b.setAttribute("aria-pressed", String(on));
    });
  }

  buttons.forEach((b, i) =>
    b.addEventListener("click", () => {
      if (metric !== metrics[i].key) {
        metric = metrics[i].key;
        renderRows();
      }
    }),
  );
  renderRows();

  return el("div", { className: "meter-panel" }, [
    el("div", { className: "meter-panel-header" }, [
      el("div", { className: "meter-panel-heading" }, [titleEl, subtitleEl]),
      el("div", { className: "category-filter" }, buttons),
    ]),
    listEl,
  ]);
}


// ---- Players panel with the buff columns (encounters whose uploads carry buff data) ----------------------------------------------------------------------

export const BUFF_OWN_MAX = 8;

export const BUFF_GROUP_SLOTS = 10;

export const BUFF_SCROLL_SLOTS = 8;

export const BUFF_DIM_BELOW = 300;
 // thousandths: a buff that ran less than 30 % of the fight is shown dimmed

export function buffLabel(b) {
  return b.names?.[getLocale()] ?? b.names?.en ?? b.name;
}


export function buffTile(b, roster, owner) {
  const label = buffLabel(b);
  const tip =
    t("encounter.buffTip", { name: label, uptime: (b.uptimePermille / 10).toFixed(0), casts: b.casts }) +
    (b.givers.length > 0 ? t("encounter.buffTipGivers", { givers: b.givers.join(", ") }) : "");
  const tile = el("span", { className: "bf-tile" + (b.uptimePermille < BUFF_DIM_BELOW ? " dim" : ""), title: tip });
  const src = b.icon && b.iconKind ? `/images/aion2/icons/${b.iconKind}/${b.icon}.webp` : null;
  if (src) {
    const img = el("img", { className: "bf-icon", src, alt: "", loading: "lazy", width: 64, height: 64 });
    img.addEventListener("error", () => {
      img.remove();
      tile.prepend(el("span", { className: "bf-initials", textContent: label.slice(0, 2) }));
    });
    tile.append(img);
  } else {
    tile.append(el("span", { className: "bf-initials", textContent: label.slice(0, 2) }));
  }
  if (b.casts > 1) {
    tile.append(el("s", { className: "bf-count", textContent: String(Math.min(b.casts, 99)) }));
  }
  if (b.kind === "group") {
    const giver = b.givers.length > 0 ? roster.find((p) => p.playerName === b.givers[0]) : owner;
    if (giver && giver.className !== "?") {
      tile.append(el("u", { className: "bf-badge" }, [classIcon(giver.className)]));
    }
  }
  return tile;
}


// Group and consumable buffs sit in fixed slots, the same buff in the same place for every player (a gap where a player did not have it);
// all buff food shares one slot (only one can be active at a time). Own buffs are class specific and are listed freely.
export function buffSlotKeys(roster, kind) {
  const stats = new Map();
  for (const p of roster) {
    for (const b of p.buffs ?? []) {
      if (b.kind !== kind || (kind === "consumable" && b.food)) {
        continue;
      }
      const e = stats.get(b.name) ?? { n: 0, up: 0 };
      e.n += 1;
      e.up = Math.max(e.up, b.uptimePermille);
      stats.set(b.name, e);
    }
  }
  const keys = [...stats.entries()].sort((a, b) => b[1].n - a[1].n || b[1].up - a[1].up).map(([k]) => k);
  if (kind === "consumable") {
    const hasFood = roster.some((p) => (p.buffs ?? []).some((b) => b.kind === "consumable" && b.food));
    return [...keys.slice(0, BUFF_SCROLL_SLOTS), ...(hasFood ? ["\u0000food"] : [])];
  }
  return keys.slice(0, BUFF_GROUP_SLOTS);
}


export function buffCell(p, roster, kind, slotKeys) {
  const mine = (p.buffs ?? []).filter((b) => b.kind === kind);
  let tiles;
  if (kind === "own") {
    tiles = mine.slice(0, BUFF_OWN_MAX).map((b) => buffTile(b, roster, p));
  } else {
    tiles = slotKeys.map((key) => {
      const pool = key === "\u0000food" ? mine.filter((b) => b.food) : mine.filter((b) => b.name === key && !b.food);
      const b = pool.sort((a, c) => c.uptimePermille - a.uptimePermille)[0];
      return b ? buffTile(b, roster, p) : el("span", { className: "bf-tile bf-gap" });
    });
  }
  return el("td", { className: "pp-buffs" }, [el("div", { className: "bf-cell" }, tiles)]);
}


export const PLAYER_METRICS = [
  { key: "totalDamage", label: () => t("table.damage"), sorted: () => t("encounter.sortedByDamage"), danger: false },
  { key: "idps", label: () => t("leaderboard.idpsShort"), sorted: () => t("encounter.sortedByIdps"), danger: false },
  { key: "totalHealing", label: () => t("participant.totalHealing"), sorted: () => t("encounter.sortedByHealing"), danger: false },
  { key: "damageTaken", label: () => t("encounter.aggroHeading"), sorted: () => t("encounter.sortedByTaken"), danger: true },
  // Only for a fight whose uploads carry it (clients that match the boss's stagger bar to the hits).
  { key: "stagger", label: () => t("encounter.staggerShort"), sorted: () => t("encounter.sortedByStagger"), danger: false, optional: true },
];


// Replaces the damage list and the damage-taken list: one row per player with the damage / healing / damage-taken bar (switchable) and the buff columns.
export function playersPanel(roster, encounter = {}) {
  assignRoles(roster);
  const metrics = PLAYER_METRICS.filter((m) => !m.optional || roster.some((p) => (p[m.key] ?? 0) > 0));
  let metric = metrics[0];
  const staggerAssigned = roster.reduce((sum, p) => sum + (p.stagger ?? 0), 0);
  const staggerNote = el("p", { className: "buff-legend" });
  const slots = { group: buffSlotKeys(roster, "group"), consumable: buffSlotKeys(roster, "consumable") };
  const petCount = roster.filter((p) => p.className === "?").length;
  const petsSuffix = petCount > 0 ? t("encounter.petsSuffix", { count: petCount }) : "";

  const titleEl = el("span", { className: "meter-panel-title" });
  const subtitleEl = el("span", { className: "meter-panel-subtitle" });
  const body = el("tbody");
  const buttons = metrics.map((m) => {
    const b = el("button", { type: "button", textContent: m.label() });
    b.addEventListener("click", () => select(m));
    return b;
  });

  function totalOf(p) {
    return metric.danger ? (p.damageTaken ?? 0) + (p.damageAbsorbed ?? 0) : p[metric.key];
  }

  function renderRows() {
    const sorted = [...roster].sort((a, b) => totalOf(b) - totalOf(a));
    const max = Math.max(...sorted.map(totalOf), 1);
    titleEl.textContent = metric.label();
    subtitleEl.textContent = t("encounter.rosterSubtitle", { count: roster.length, pets: petsSuffix, sorted: metric.sorted() });
    body.replaceChildren(
      ...sorted.map((p, i) =>
        el("tr", {}, [
          el("td", { className: "pp-main" }, [meterRow(i + 1, p, metric.key, max, { danger: metric.danger, shareOf: metric.key === "stagger" ? staggerAssigned : 0 })]),
          buffCell(p, roster, "own", []),
          buffCell(p, roster, "group", slots.group),
          buffCell(p, roster, "consumable", slots.consumable),
        ]),
      ),
    );
  }

  function select(m) {
    metric = m;
    buttons.forEach((b, i) => {
      const on = metrics[i] === m;
      b.classList.toggle("active", on);
      b.setAttribute("aria-pressed", String(on));
    });
    // The stagger list says how much of the bar's fall it covers (the rest could not be matched to a hit).
    const covered = encounter.staggerTotal > 0 ? Math.min(100, Math.round((staggerAssigned / encounter.staggerTotal) * 100)) : null;
    staggerNote.hidden = !(m.key === "stagger" && covered != null);
    staggerNote.textContent = covered != null ? t("encounter.staggerNote", { percent: covered }) : "";
    renderRows();
  }

  const table = el("table", { className: "players-table" }, [
    el("thead", {}, [
      el("tr", {}, [
        el("th", { textContent: t("table.player") }),
        el("th", { className: "r", textContent: t("encounter.buffsOwn") }),
        el("th", { className: "r", textContent: t("encounter.buffsGroup") }),
        el("th", { className: "r", textContent: t("encounter.buffsConsumable") }),
      ]),
    ]),
    body,
  ]);
  select(metric);
  return el("div", { className: "meter-panel players-panel" }, [
    el("div", { className: "meter-panel-header" }, [
      el("div", { className: "meter-panel-heading" }, [titleEl, subtitleEl]),
      el("div", { className: "category-filter" }, buttons),
    ]),
    table,
    el("p", { className: "buff-legend", textContent: t("encounter.buffLegend") }),
    staggerNote,
  ]);
}


// Damage TAKEN from the boss, i.e. aggro/tanking - a different question from the Schaden panel
// above (who hit the boss) and kept visually distinct (compact rows, danger-tinted bars, its own
// subheading) so the two are never mistaken for the same ranking, unlike the old page's two
// same-looking bar charts. damageTaken is 0 for every row from a client older than the field
// itself (see uploadSchema.ts) - such an encounter just renders an all-zero list rather than
// erroring.
export function aggroPanel(roster, protectionOnly = false) {
  // Group shields (Chanter, Templar): damageAbsorbed is what the shields on a player soaked up, drawn
  // as a hatched blue section behind the part that got through. Empty until the client reports it;
  // without any absorbed damage the panel looks exactly as before.
  const withShield = roster.some((p) => (p.damageAbsorbed ?? 0) > 0);
  const totalOf = (p) => p.damageTaken + (p.damageAbsorbed ?? 0);
  const sorted = [...roster].sort((a, b) => totalOf(b) - totalOf(a));
  const max = Math.max(...sorted.map(totalOf), 1);
  const rows = sorted.map((p) => {
    const absorbed = p.damageAbsorbed ?? 0;
    const label = absorbed > 0 ? t("encounter.absorbedLabel", { amount: formatNumber(absorbed), pct: Math.round((absorbed / totalOf(p)) * 100) }) : "";
    return el("a", { className: "meter-row meter-row-compact", href: participantHref(p.playerSlug, p.participantId), title: label ? `${formatNumber(p.damageTaken)} · ${label}` : "" }, [
      el("div", { className: "meter-row-fill meter-row-fill-danger", style: `width: ${((p.damageTaken / max) * 100).toFixed(1)}%;` }),
      absorbed > 0 ? el("div", { className: "meter-row-fill meter-row-fill-shield", style: `left: ${((p.damageTaken / max) * 100).toFixed(1)}%; width: ${((absorbed / max) * 100).toFixed(1)}%;` }) : null,
      el("div", { className: "meter-row-content" }, [
        el("span", { className: "meter-name", textContent: p.playerName }),
        el("span", { className: "meter-value", textContent: formatNumber(p.damageTaken) }),
      ]),
    ].filter((x) => x != null));
  });
  const legend = withShield
    ? el("div", { className: "shield-legend" }, [
        el("span", {}, [el("i", { className: "sl-taken" }), t("encounter.legendTaken")]),
        el("span", {}, [el("i", { className: "sl-shield" }), t("encounter.legendShield")]),
      ])
    : null;
  const panels = protectionOnly ? [] : [
    el("div", { className: "meter-panel" }, [
      el("div", { className: "meter-panel-heading" }, [
        el("span", { className: "meter-panel-title", textContent: t("encounter.aggroHeading") }),
        el("span", { className: "meter-panel-subtitle", textContent: t("encounter.aggroSubheading") }),
      ]),
      legend,
      el("div", { className: "meter-list meter-list-compact", style: "margin-top: 14px" }, rows),
    ].filter((x) => x != null)),
  ];

  // Who cast shields and on whom - only players who actually did; nothing at all when no one did.
  const casters = roster.filter((p) => (p.shieldsGiven ?? []).some((g) => g.amount > 0));
  if (casters.length > 0) {
    panels.push(
      el("div", { className: "meter-panel" }, [
        el("div", { className: "meter-panel-heading" }, [
          el("span", { className: "meter-panel-title", textContent: t("encounter.protectionHeading") }),
          el("span", { className: "meter-panel-subtitle", textContent: t("encounter.protectionSub") }),
        ]),
        el("div", { className: "shield-cards" }, casters.map((p) => {
          const given = [...p.shieldsGiven].sort((a, b) => b.amount - a.amount);
          const sum = given.reduce((s, g) => s + g.amount, 0);
          return el("div", { className: "shield-card" }, [
            el("div", { className: "shield-card-head" }, [classIcon(p.className), el("b", { textContent: p.playerName })]),
            el("div", { className: "shield-card-sum", textContent: formatNumber(sum) }),
            el("ul", {}, given.map((g) => el("li", {}, [el("span", { textContent: g.playerName }), el("span", { textContent: formatNumber(g.amount) })]))),
          ]);
        })),
      ]),
    );
  }
  return el("div", {}, panels);
}


export async function renderEncounter(encounterId) {
  setBreadcrumb([...gameCrumbs(), t("loading.encounter")]);
  showLoading(t("loading.encounter"));

  const data = await fetchJson(`/api/encounters/${encodeURIComponent(encounterId)}`);
  setBreadcrumb([...bossCrumbs(data.encounter), t("breadcrumb.run", { id: data.encounter.id })]);

  const bossName = translateGameName(data.encounter.bossName);
  const pills = [
    el("span", { className: "instance-hero-pill", textContent: formatDate(new Date(data.encounter.startedAt)) }),
    el("span", { className: "instance-hero-pill", title: t(`season.tip${seasonOf(data.encounter.startedAt)}`), textContent: t(`season.badge${seasonOf(data.encounter.startedAt)}`) }),
    el("span", {
      className: "instance-hero-pill",
      textContent: `${t("encounter.appVersion")} ${data.encounter.appVersion ?? t("encounter.appVersionUnknown")}`,
    }),
  ];
  // The difficulty label (Nightmare 10, Conquest 3, World Boss, ...) leads the pills.
  const difficulty = difficultyOf(data.encounter.instanceCategory, data.encounter.mode, data.encounter.instanceName);
  if (difficulty) {
    pills.unshift(el("span", { className: "instance-hero-pill", textContent: difficulty.text }));
  } else if (data.encounter.mode && !["explore", "conquest"].includes(data.encounter.mode)) {
    pills.unshift(el("span", { className: "instance-hero-pill", textContent: modeLabel(data.encounter.mode) }));
  }
  // Same picture as the boss page: the boss's own banner, else the instance photo.
  const bossBanner = BOSS_IMAGES[data.encounter.bossName];
  const photo = bossBanner ?? INSTANCE_IMAGES[data.encounter.instanceName] ?? null;
  const heroChildren = [el("div", { className: "instance-hero-scrim" })];
  if (photo) {
    const img = el("img", { src: photo, alt: "", className: "instance-hero-photo", fetchPriority: "high" });
    img.style.objectPosition = bossBanner ? "64% center" : (INSTANCE_FOCUS[data.encounter.instanceName] ?? "50% 50%");
    heroChildren.unshift(img);
  }
  heroChildren.push(
    el("div", { className: "instance-hero-content" }, [
      el("h1", { className: "instance-hero-title", textContent: bossName }),
      el("div", { className: "instance-hero-meta" }, pills),
    ]),
  );
  const hero = el("div", { className: bossBanner ? "instance-hero instance-hero--banner" : "instance-hero" }, heroChildren);

  const realPlayerCount = data.roster.filter((p) => p.className !== "?").length;
  const petCount = data.roster.length - realPlayerCount;
  const totalDamage = data.roster.reduce((sum, p) => sum + p.totalDamage, 0);
  const statsRow = el("div", { className: "stats-row" }, [
    statCard(formatNumber(data.encounter.groupIDps), t("stats.groupIdps")),
    statCard(`${realPlayerCount}`, t("stats.participants"), petCount > 0 ? t("stats.participantsNote", { count: petCount }) : undefined),
    statCard(formatDuration(data.encounter.durationSeconds), t("encounter.duration")),
    statCard(formatNumber(totalDamage), t("stats.totalDamage")),
  ]);
  // A fight uploaded by someone who joined late: one orange card with the share of the boss's health the recorder saw (old data without the fields is simply not partial).
  if (data.encounter.isPartial === true) {
    const share = typeof data.encounter.hpSeenShare === "number" ? data.encounter.hpSeenShare : null;
    const realMax = data.encounter.bossRealMaxHp > 0 ? data.encounter.bossRealMaxHp : null;
    let tip = t("encounter.partialTipPlain");
    if (share !== null) {
      const pct = (share * 100).toFixed(1);
      tip = realMax !== null
        ? t("encounter.partialTip", { pct, seen: formatNumber(Math.round(share * realMax)), max: formatNumber(realMax) })
        : t("encounter.partialTipNoHp", { pct });
    }
    const card = statCard(share !== null ? `${(share * 100).toFixed(1)} %` : t("encounter.partialBadge"), t("encounter.partialLabel"));
    card.classList.add("partial");
    card.title = tip;
    statsRow.append(card);
  }
  // A crowded world boss: the damage is partly estimated, so the share of the boss's hit points the list adds up to is shown (the server asks for 75 %).
  if (data.encounter.bossMaxHp > 0 && data.roster.some((p) => p.estimated)) {
    statsRow.append(statCard(`${((totalDamage / data.encounter.bossMaxHp) * 100).toFixed(0)}%`, t("stats.bossHpCovered"), t("stats.bossHpCoveredNote")));
  }

  // An encounter whose uploads carry buff data gets the players panel with the buff columns (it also holds the damage-taken list);
  // an older one keeps the damage list with the damage-taken panel beside it.
  const hasBuffs = data.roster.some((p) => (p.buffs ?? []).length > 0);
  const grid = hasBuffs
    ? el("div", { className: "encounter-stack" }, [playersPanel(data.roster, data.encounter), aggroPanel(data.roster, true)])
    : el("div", { className: "encounter-grid" }, [meterPanel(data.roster), el("div", { className: "encounter-side-col" }, [aggroPanel(data.roster)])]);

  // The compare link is an icon tile at the far end of the stats row.
  statsRow.append(compareTile(t("compare.ctaRuns"), compareLink("/compare/runs", { a: data.encounter.id })));
  // The other bosses of the same run as tabs above the lists; a tab is the page of that boss's fight.
  const run = data.run ?? [];
  const bossTabs = run.length > 1
    ? el("nav", { className: "boss-tabs", "aria-label": t("encounter.runBosses") }, run.map((r) => {
        const photo = bossCards[r.bossNameEn] ?? bossCards[r.bossName] ?? BOSS_IMAGES[r.bossNameEn] ?? BOSS_IMAGES[r.bossName];
        return el("a", { className: "boss-tab", href: gp(`/encounters/${r.encounterId}`), "aria-current": r.encounterId === data.encounter.id ? "page" : null }, [
          el("span", { className: "boss-tab-thumb", style: photo ? `background-image:url('${smallPhoto(photo)}')` : "" }),
          el("span", {}, [el("b", { textContent: translateGameName(r.bossName) }), el("small", { textContent: `${formatDuration(r.durationSeconds)} · ${formatNumber(r.groupIDps)} iDPS` })]),
        ]);
      }))
    : null;
  app.replaceChildren(...[hero, statsRow, bossTabs, grid].filter((x) => x != null));

  // Fights whose uploads carry a time axis get the group timeline and the buffs per skill below the lists (a failed request just leaves them out).
  if (data.encounter.hasTimeline) {
    try {
      const timeline = await fetchJson(`/api/encounters/${encodeURIComponent(encounterId)}/timeline`);
      const deps = { el, t, formatNumber, classLabel, classColor: (name) => classMeta(name).color, classIcon, iconLabel, getLocale };
      // The health curve is thousandths of the highest reading the recorder saw, so it starts at 100 % even when they joined late;
      // a partial fight draws it against the boss's real health instead (the seen share is where it starts).
      if (data.encounter.isPartial === true && typeof data.encounter.hpSeenShare === "number" && Array.isArray(timeline.bossHp)) {
        timeline.bossHp = timeline.bossHp.map(([s, permille]) => [s, Math.round(permille * data.encounter.hpSeenShare)]);
      }
      const estimated = data.roster.some((p) => p.estimated);
      const analysisPanels = [buildDamageCurve(timeline, deps, estimated), buildAnalysisPlayers(timeline, data.roster, deps), buildTakenSources(timeline, deps), buildBuffUsage(timeline, deps)].filter((p) => p !== null);
      const panels = [buildGroupTimeline(timeline, deps), ...analysisPanels, buildFocus(timeline, deps), buildBossDebuffs(timeline, deps), buildBuffsPerSkill(timeline, deps)].filter((p) => p !== null);
      if (analysisPanels.length > 0) {
        panels.push(qualityLegend(deps));
      }
      grid.after(...panels);
    } catch {
      // the lists above stay as they are
    }
  }
}


export function skillTable(skills) {
  const rows = skills.map((s) =>
    el("tr", {}, [
      el("td", { textContent: s.skillName }),
      el("td", { textContent: formatNumber(s.hits) }),
      el("td", { textContent: formatNumber(s.critHits) }),
      el("td", { textContent: s.hits > 0 ? `${((s.critHits / s.hits) * 100).toFixed(1)}%` : "-" }),
      el("td", { textContent: formatNumber(s.totalDamage) }),
      el("td", { textContent: s.hits > 0 ? formatNumber(s.totalDamage / s.hits) : "-" }),
      el("td", { textContent: formatNumber(s.maxHit) }),
    ]),
  );
  return el("table", {}, [
    el("thead", {}, [
      el("tr", {}, [
        el("th", { textContent: t("skillTable.skill") }),
        el("th", { textContent: t("skillTable.hits") }),
        el("th", { textContent: t("skillTable.crits") }),
        el("th", { textContent: t("skillTable.critPercent") }),
        el("th", { textContent: t("skillTable.total") }),
        el("th", { textContent: t("skillTable.avg") }),
        el("th", { textContent: t("skillTable.max") }),
      ]),
    ]),
    el("tbody", {}, rows),
  ]);
}


// One skill as a table row: game icon (initials when the client has none), hit statistics, share
// bar relative to the strongest skill and the total.
export function skillRow(s, total, top, heal) {
  const hits = s.hits > 0 ? s.hits : 1;
  const name = s.names?.[getLocale()] ?? s.skillName;
  const tile = el("span", { className: "pt-ico" });
  if (s.icon) {
    const img = el("img", { src: `/images/aion2/icons/skill/${s.icon}.webp`, alt: "", loading: "lazy", width: 128, height: 128 });
    img.addEventListener("error", () => {
      img.remove();
      tile.textContent = name.slice(0, 2);
    });
    tile.append(img);
  } else {
    tile.textContent = name.slice(0, 2);
  }
  const num = (text) => el("span", { className: "num", textContent: text });
  return el("div", { className: "pt-tr" }, [
    tile,
    el("b", { textContent: name }),
    num(formatNumber(s.hits)),
    num(`${s.hits > 0 ? ((s.critHits / s.hits) * 100).toFixed(0) : 0}%`),
    num(formatNumber(s.totalDamage / hits)),
    num(formatNumber(s.maxHit)),
    num(`${total > 0 ? ((s.totalDamage / total) * 100).toFixed(1) : "0.0"}%`),
    el("div", { className: `pt-bar${heal ? " heal" : ""}` }, [el("i", { style: `width:${top > 0 ? (s.totalDamage / top) * 100 : 0}%` })]),
    el("b", { className: "num", textContent: formatNumber(s.totalDamage) }),
  ]);
}


export async function renderParticipant(param) {
  setBreadcrumb([...gameCrumbs(), t("loading.participant")]);
  showLoading(t("loading.participant"));

  // The address is "<player slug>-<participant id>" (name and server make it readable, the id picks the fight); a bare id still works.
  const participantId = /(\d+)$/.exec(param)?.[1] ?? param;
  const data = await fetchJson(`/api/participants/${encodeURIComponent(participantId)}`);
  setBreadcrumb([...bossCrumbs(data.encounter), data.participant.playerName]);
  // Reached through a bare-id link: show the name address instead (no reload, no history entry).
  const wanted = data.participant.playerSlug ? `${data.participant.playerSlug}-${data.participant.id}` : String(data.participant.id);
  if (decodeURIComponent(location.pathname.split("/").pop()) !== wanted) {
    history.replaceState(history.state, "", `${participantHref(data.participant.playerSlug, data.participant.id)}${location.search}${location.hash}`);
  }

  const p = data.participant;
  const e = data.encounter;
  const minutes = Math.floor(e.durationSeconds / 60);
  const seconds = String(Math.round(e.durationSeconds % 60)).padStart(2, "0");
  const tags = [el("span", { className: "pt-tag", textContent: p.className })];
  if (p.faction) {
    tags.push(el("span", { className: "pt-tag" }, [factionIcon(p.faction), p.faction]));
  }
  if (p.serverName) {
    tags.push(el("span", { className: "pt-tag", textContent: serverLabel(p.serverName) }));
  }
  const stat = (label, value, cls) => el("div", { className: "pt-sk" }, [el("span", { textContent: label }), el("b", { className: cls ?? "", textContent: value })]);
  const side = el("aside", { className: "pt-side" }, [
    el("span", { className: "pt-emb" }, [classEmblem(p.className, false)]),
    el("h2", {}, [p.playerName, profileIcon({ hasProfile: !p.playerDeleted, playerId: p.playerId, playerSlug: p.playerSlug, profileKind: p.profileKind, profileNc: p.profileNc })]),
    el("div", { className: "pt-tags" }, tags),
    el("div", { className: "pt-sub" }, [translateGameName(e.bossName), " ", diffPill(e.instanceCategory, e.mode, e.instanceName), ` · ${formatDate(new Date(e.startedAt))} · ${minutes}:${seconds} · `, seasonBadge(e)].filter((x) => x != null)),
    stat(t("participant.dps"), formatNumber(p.dps), "accent"),
    stat(t("table.damage"), formatNumber(p.totalDamage)),
    stat(t("participant.critRate"), `${p.critRatePercent.toFixed(1)}%`),
    stat(t("participant.hps"), formatNumber(p.hps), "heal"),
    stat(t("participant.totalHealing"), formatNumber(p.totalHealing)),
    el("a", { className: "cmp-btn pt-cmp", href: compareLink("/compare/players", { a: p.playerId, boss: e.bossId }), textContent: `⇄ ${t("compare.ctaPlayers")}` }),
  ]);
  const main = el("div", { className: "pt-maincol" });
  const group = (heading, list, heal) => {
    const total = list.reduce((sum, s) => sum + s.totalDamage, 0);
    const top = list.reduce((m, s) => Math.max(m, s.totalDamage), 0);
    const th = (label, num) => el("span", { className: num ? "num" : "", textContent: label });
    main.append(
      el("h3", { className: `pt-mh${heal ? " heal" : ""}`, textContent: heading }),
      el("div", { className: "pt-tbl" }, [
        el("div", { className: "pt-tr pt-th" }, [el("span"), th(t("skillTable.skill")), th(t("skillTable.hits"), true), th(t("skillTable.critPercent"), true), th(t("skillTable.avg"), true), th(t("skillTable.max"), true), th(t("skillTable.share"), true), el("span"), th(t("skillTable.total"), true)]),
        ...list.map((s) => skillRow(s, total, top, heal)),
      ]),
    );
  };
  if (data.damageSkills.length > 0) {
    group(t("participant.damageSkillsHeading"), data.damageSkills, false);
  }
  if (data.healSkills.length > 0) {
    group(t("participant.healSkillsHeading"), data.healSkills, true);
  }

  app.replaceChildren(el("div", { className: "pt-lay" }, [el("div", { className: "pt-sidecol" }, [el("div", { className: "pt-lh", textContent: t("participant.playerHeading") }), side]), main]));
}
