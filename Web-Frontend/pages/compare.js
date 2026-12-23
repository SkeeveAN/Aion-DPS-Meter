import { formatDate, formatNumber, getLocale, t, translateGameName } from "../i18n.js";
import { buildCurveCompare, qualityBadge, qualityLegend, unavailableCell } from "../encounter-analysis.js";
import { app, assignRoles, classIcon, classLabel, classMeta, el, fetchJson, formatDuration, gameCrumbs, gp, iconLabel, link, partialBadge, renderNotFound, seasonBadge, serverLabel, setBreadcrumb, showLoading } from "../app-common.js";
import { compareLink, iconTile, meterRow, modeLabel, participantHref } from "./shared.js";


// ---- Comparisons: two runs of one boss side by side, and two players on one boss. Both are
// step-by-step pickers driven by the query string (so every step is a shareable link): the page
// shows the next missing choice until everything needed is in the URL, then the comparison.

export function formatDelta(a, b) {
  if (!(b > 0)) {
    return "–";
  }
  const pct = ((a - b) / b) * 100;
  if (Math.abs(pct) > 999) {
    return pct > 0 ? "> +999 %" : "< -999 %";
  }
  return `${pct > 0 ? "+" : ""}${pct.toFixed(1)} %`;
}


/** One metric row: both values, the better one highlighted, and A's difference relative to B. */
export function compareRow(label, a, b, format, higherIsBetter = true) {
  const better = a === b ? 0 : (a > b) === higherIsBetter ? 1 : -1;
  return el("tr", {}, [
    el("td", { textContent: label }),
    el("td", { className: better > 0 ? "cmp-win" : "", textContent: format(a) }),
    el("td", { className: better < 0 ? "cmp-win" : "", textContent: format(b) }),
    el("td", { className: "cmp-delta", textContent: formatDelta(a, b) }),
  ]);
}


export function compareTable(headA, headB, rows) {
  return el("table", { className: "cmp-table" }, [
    el("thead", {}, [el("tr", {}, [el("th", {}), el("th", {}, [headA]), el("th", {}, [headB]), el("th", { textContent: t("compare.difference") })])]),
    el("tbody", {}, rows),
  ]);
}


export function compareSteps(labels, active) {
  return el(
    "ol",
    { className: "cmp-steps" },
    labels.map((label, i) => el("li", { className: i === active ? "active" : i < active ? "done" : "", textContent: label })),
  );
}


export function runCaption(encounter) {
  return `${formatDate(new Date(encounter.startedAt))}${encounter.serverName ? ` · ${serverLabel(encounter.serverName)}` : ""}`;
}


/** A solid dot in the class colour: pale emblem icons were too faint in a row of names. */
export const CMP_CLASS_COLORS = {
  Gladiator: "#3fd7ff",
  Templar: "#3d6bff",
  Assassin: "#b266ff",
  Ranger: "#3ddc84",
  Sorcerer: "#ff7ad9",
  Spiritmaster: "#ff4d6d",
  Cleric: "#ffe27a",
  Chanter: "#ffa31a",
  Brawler: "#ff8c5a",
};

export function classDot(className) {
  return el("span", { className: "cmp-dot", style: `background: ${CMP_CLASS_COLORS[className] ?? classMeta(className).color};`, title: classLabel(className) });
}


/**
 * The run picker: the boss's runs as expandable rows, each with everyone who played in it. Filters: only runs with
 * exactly my group (the players of run A), one player of my group, and the sort order. Both filters run in the API
 * before its limit, so a rarely played group is found even when 100 newer runs of other groups exist.
 */
export function renderRunPicker(a, first, bossName) {
  const mine = first.roster.filter((p) => p.className !== "?");
  const mineIds = new Set(mine.map((p) => p.playerId));
  const baseIdps = first.encounter.groupIDps;
  const state = { group: false, player: null, sort: "newest", search: "" };
  let ticket = 0;

  const countLine = el("p", { className: "cmp-count" });
  const list = el("div", { className: "cmp-run-list" });
  const chips = el("div", { className: "cmp-mine" });
  const groupBtn = el("button", { type: "button", className: "cmp-chip", textContent: t("compare.myGroup") });
  const sortBtns = [
    ["newest", "compare.sortNewest"],
    ["fastest", "compare.sortFastest"],
    ["idps", "compare.sortIdps"],
  ].map(([key, label]) => el("button", { type: "button", className: "cmp-chip", textContent: t(label), onclick: () => { state.sort = key; reload(); } }));
  const sortKeys = ["newest", "fastest", "idps"];
  const search = el("input", { type: "search", className: "cmp-search", placeholder: t("compare.searchPlayer"), autocomplete: "off" });

  function drawChips() {
    const needle = state.search.trim().toLowerCase();
    chips.replaceChildren(
      ...mine
        .filter((p) => needle === "" || p.playerName.toLowerCase().includes(needle))
        .map((p) => el("button", { type: "button", className: "cmp-mem" + (state.player === p.playerId ? " on" : ""), onclick: () => { state.player = state.player === p.playerId ? null : p.playerId; drawChips(); reload(); } }, [classDot(p.className), p.playerName])),
    );
  }

  function memberChip(m) {
    return el("span", { className: "cmp-mem" + (mineIds.has(m.playerId) ? "" : " other") }, [classDot(m.className), m.playerName]);
  }

  function runRow(r) {
    const shared = r.members.filter((m) => mineIds.has(m.playerId)).length;
    const sameGroup = shared === mineIds.size && r.members.length === mineIds.size;
    const diff = r.groupIDps - baseIdps;
    const detail = el("div", { className: "cmp-run-detail", hidden: true }, [
      el("div", { className: "cmp-detail-title", textContent: t("compare.groupOfRun") }),
      el(
        "div",
        { className: "cmp-detail-grid" },
        r.members.map((m) =>
          el("div", { className: "cmp-detail-card" + (mineIds.has(m.playerId) ? "" : " other") }, [
            el("div", { className: "cmp-detail-name" }, [classDot(m.className), m.playerName]),
            el("small", { textContent: classLabel(m.className) }),
            el("strong", { textContent: `${formatNumber(m.idps)} ${t("leaderboard.idpsShort")}` }),
          ]),
        ),
      ),
    ]);
    const toggle = el("button", { type: "button", className: "cmp-toggle", title: t("compare.showGroup"), "aria-label": t("compare.showGroup"), textContent: "▾", onclick: () => { detail.hidden = !detail.hidden; toggle.textContent = detail.hidden ? "▾" : "▴"; } });
    return el("div", { className: "cmp-run" }, [
      el("div", { className: "cmp-run-head" }, [
        el("span", { className: "cmp-run-date" }, [formatDate(new Date(r.startedAt)), ...[r.mode ? el("span", { className: "diff-pill cmp-mode", textContent: modeLabel(r.mode) }) : null, seasonBadge(r), partialBadge(r)].filter((x) => x != null).flatMap((p) => [" ", p])]),
        el("span", { className: "cmp-run-idps", textContent: formatNumber(r.groupIDps) }),
        el("span", { className: diff === 0 ? "cmp-delta" : diff > 0 ? "cmp-up" : "cmp-down", textContent: baseIdps > 0 ? `${diff > 0 ? "▲" : diff < 0 ? "▼" : ""} ${formatDelta(r.groupIDps, baseIdps)}`.trim() : "–" }),
        el("span", { className: "cmp-run-dur", textContent: formatDuration(r.durationSeconds) }),
        el("span", { className: "cmp-run-members" }, [
          ...r.members.map(memberChip),
          el("span", { className: "cmp-overlap" + (sameGroup ? " same" : ""), textContent: sameGroup ? t("compare.yourGroup") : t("compare.groupOverlap", { n: shared, total: mineIds.size }) }),
        ]),
        el("span", { className: "cmp-run-actions" }, [toggle, el("a", { className: "cmp-btn", href: compareLink("/compare/runs", { a, b: r.encounterId }), textContent: t("compare.compareBtn") })]),
      ]),
      detail,
    ]);
  }

  async function reload() {
    const mineTicket = ++ticket;
    groupBtn.classList.toggle("on", state.group);
    sortBtns.forEach((btn, i) => btn.classList.toggle("on", sortKeys[i] === state.sort));
    const query = new URLSearchParams({ limit: "100", sort: state.sort, exclude: a });
    if (state.group) {
      query.set("group", a);
    }
    if (state.player !== null) {
      query.set("player", String(state.player));
    }
    const data = await fetchJson(`/api/bosses/${first.encounter.bossId}/runs?${query}`);
    if (mineTicket !== ticket) {
      return; // a newer filter click already asked for its own list
    }
    const others = data.runs;
    countLine.textContent = t("compare.runsShown", { shown: others.length, total: data.total });
    list.replaceChildren(...(others.length > 0 ? others.map(runRow) : [el("p", { className: "empty", textContent: t(state.group || state.player !== null ? "compare.runsNoneFiltered" : "compare.runsNone") })]));
  }

  groupBtn.onclick = () => { state.group = !state.group; reload(); };
  search.oninput = () => { state.search = search.value; drawChips(); };
  drawChips();
  reload().catch(() => list.replaceChildren(el("p", { className: "empty", textContent: t("compare.runsNone") })));

  return [
    el("h2", { textContent: t("compare.runsPickHeading", { boss: bossName }) }),
    el("p", { className: "pf-sub", textContent: `${t("compare.yourRun")}: ${runCaption(first.encounter)} · ${formatDuration(first.encounter.durationSeconds)} · ${formatNumber(baseIdps)} ${t("leaderboard.idpsShort")}` }),
    chips,
    el("div", { className: "cmp-filters" }, [groupBtn, search, el("span", { className: "cmp-sort-label", textContent: t("compare.sortLabel") }), ...sortBtns]),
    el("div", { className: "cmp-run-cols" }, ["compare.colDate", "compare.colIdps", "compare.colDelta", "compare.colDuration", "compare.colGroup"].map((k) => el("span", { textContent: t(k) })).concat([el("span")])),
    list,
    countLine,
  ];
}


export async function renderCompareRuns(params) {
  const a = params.get("a");
  const b = params.get("b");
  setBreadcrumb([...gameCrumbs(), t("compare.runsTitle")]);
  if (!a) {
    renderNotFound();
    return;
  }
  showLoading(t("compare.runsTitle"));

  const first = await fetchJson(`/api/encounters/${encodeURIComponent(a)}`);
  const bossName = translateGameName(first.encounter.bossName);

  if (!b) {
    app.replaceChildren(...renderRunPicker(a, first, bossName));
    return;
  }

  const second = await fetchJson(`/api/encounters/${encodeURIComponent(b)}`);
  const ea = first.encounter;
  const eb = second.encounter;
  const real = (roster) => roster.filter((p) => p.className !== "?");
  const ra = real(first.roster);
  const rb = real(second.roster);
  const sum = (roster, key) => roster.reduce((acc, p) => acc + p[key], 0);
  // The average combat power of the players who have one (0 where nobody's upload carried it).
  const groupPower = (roster) => {
    const known = roster.filter((p) => p.combatPower > 0);
    return known.length > 0 ? Math.round(known.reduce((acc, p) => acc + p.combatPower, 0) / known.length) : 0;
  };

  const heading = (label, encounter) =>
    el("div", { className: "cmp-head" }, [
      el("strong", { textContent: label }),
      el("a", { href: gp(`/encounters/${encounter.id}`), textContent: runCaption(encounter) }),
    ]);

  const metrics = compareTable(heading(t("compare.runA"), ea), heading(t("compare.runB"), eb), [
    compareRow(t("stats.groupIdps"), ea.groupIDps, eb.groupIDps, formatNumber),
    compareRow(t("encounter.duration"), ea.durationSeconds, eb.durationSeconds, formatDuration, false),
    compareRow(t("stats.totalDamage"), sum(ra, "totalDamage"), sum(rb, "totalDamage"), formatNumber),
    compareRow(t("participant.totalHealing"), sum(ra, "totalHealing"), sum(rb, "totalHealing"), formatNumber),
    ...(groupPower(ra) > 0 && groupPower(rb) > 0 ? [compareRow(t("compare.groupCombatPower"), groupPower(ra), groupPower(rb), formatNumber)] : []),
    compareRow(t("stats.participants"), ra.length, rb.length, (n) => String(n), false),
  ]);

  // Both rosters on ONE bar scale, so a bar means the same amount in either column.
  const sortedA = [...ra].sort((x, y) => y.totalDamage - x.totalDamage);
  const sortedB = [...rb].sort((x, y) => y.totalDamage - x.totalDamage);
  const max = Math.max(...sortedA.map((p) => p.totalDamage), ...sortedB.map((p) => p.totalDamage), 1);
  assignRoles(ra);
  assignRoles(rb);
  const column = (label, sorted) =>
    el("div", { className: "meter-panel" }, [
      el("div", { className: "meter-panel-heading" }, [el("span", { className: "meter-panel-title", textContent: label }), el("span", { className: "meter-panel-subtitle", textContent: t("table.damage") })]),
      el("div", { className: "meter-list" }, sorted.map((p, i) => meterRow(i + 1, p, "totalDamage", max))),
    ]);

  const sameBoss = ea.bossId === eb.bossId;
  const pullBox = el("div", { className: "meter-panel cmp-pull", hidden: true });
  app.replaceChildren(
    el("h2", { textContent: `${t("compare.runsTitle")}: ${bossName}${sameBoss ? "" : ` / ${translateGameName(eb.bossName)}`}` }),
    ...(sameBoss ? [] : [el("p", { className: "error", textContent: t("compare.differentBoss") })]),
    el("div", { className: "cmp-actions" }, [
      link(t("compare.changeRun"), compareLink("/compare/runs", { a })),
      link(t("compare.swap"), compareLink("/compare/runs", { a: b, b: a })),
    ]),
    metrics,
    pullBox,
    el("div", { className: "cmp-columns" }, [column(t("compare.runA"), sortedA), column(t("compare.runB"), sortedB)]),
  );
  // the figures that explain a pull (deaths, time alive, focus, effects, the damage curve) come from the summaries; an older server or fight just leaves them out
  try {
    const [sa, sb] = await Promise.all([fetchJson(`/api/encounters/${encodeURIComponent(a)}/summary`), fetchJson(`/api/encounters/${encodeURIComponent(b)}/summary`)]);
    const deps = { el, t, formatNumber, classLabel, classIcon, iconLabel, getLocale };
    const num = (v) => formatNumber(Math.round(v));
    const pct = (v) => `${(v * 100).toFixed(1)} %`;
    const rows = [
      pullRow(t("compare.pull.killtime"), sa.durationSeconds, sb.durationSeconds, formatDuration, false, "certain"),
      pullRow(t("compare.pull.idps"), sa.groupIDps, sb.groupIDps, num, true, "certain"),
      pullRow(t("compare.pull.deaths"), sa.deaths, sb.deaths, num, false, "certain"),
      pullRow(t("compare.pull.alive"), sa.aliveShare, sb.aliveShare, pct, true, "derived"),
      pullRow(t("compare.pull.focus"), sa.bossFocusShare, sb.bossFocusShare, pct, true, "derived"),
      pullRow(t("compare.pull.buffUsable"), sa.buffUsableShare, sb.buffUsableShare, pct, true, "derived"),
      pullRow(t("compare.pull.bossDamage"), sa.bossDamage, sb.bossDamage, num, null, "certain"),
      pullRow(t("compare.pull.addDamage"), sa.addDamage, sb.addDamage, num, null, "certain"),
    ];
    const table = el("table", { className: "cmp-table" }, [
      el("thead", {}, [el("tr", {}, [el("th", {}), el("th", {}, [heading(t("compare.runA"), ea)]), el("th", {}, [heading(t("compare.runB"), eb)]), el("th", { textContent: t("compare.difference") })])]),
      el("tbody", {}, rows),
    ]);
    pullBox.replaceChildren(
      el("div", { className: "meter-panel-heading" }, [el("span", { className: "meter-panel-title", textContent: t("compare.pull.heading") }), el("span", { className: "meter-panel-subtitle", textContent: t("compare.pull.subtitle") })]),
      table,
      ...[buildCurveCompare(sa, sb, deps)].filter((c) => c !== null),
      qualityLegend(deps),
    );
    pullBox.hidden = false;
  } catch {
    // the table above stays as it is
  }
}


/** One pull-comparison row. A figure the fight has no data for is "not available" (never a 0) and carries no difference; `higherIsBetter` null = no side is highlighted. */
export function pullRow(label, a, b, format, higherIsBetter, level) {
  const has = (v) => typeof v === "number" && Number.isFinite(v);
  const deps = { el, t };
  const cell = (v, win) => el("td", { className: win ? "cmp-win" : "" }, has(v) ? [format(v), " ", qualityBadge(level, deps)] : [unavailableCell(deps)]);
  if (!has(a) || !has(b)) {
    return el("tr", {}, [el("td", { textContent: label }), cell(a, false), cell(b, false), el("td", { className: "cmp-delta", textContent: "–" })]);
  }
  const better = higherIsBetter === null || a === b ? 0 : (a > b) === higherIsBetter ? 1 : -1;
  return el("tr", {}, [el("td", { textContent: label }), cell(a, better > 0), cell(b, better < 0), el("td", { className: "cmp-delta", textContent: formatDelta(a, b) })]);
}


export async function renderComparePlayers(params) {
  const a = params.get("a");
  const bossParam = params.get("boss");
  const b = params.get("b");
  setBreadcrumb([...gameCrumbs(), t("compare.playersTitle")]);
  if (!a) {
    renderNotFound();
    return;
  }
  showLoading(t("compare.playersTitle"));

  const steps = [t("compare.stepPlayer"), t("compare.stepBoss"), t("compare.stepOpponent")];

  // Step 2: which boss (only those the first player has data for).
  if (!bossParam) {
    const [data, bossList] = await Promise.all([fetchJson(`/api/players/${encodeURIComponent(a)}`), fetchJson(`/api/players/${encodeURIComponent(a)}/bosses`)]);
    const name = data.player.name;
    const rows = bossList.map((r) =>
      el("a", { className: "cmp-pick", href: compareLink("/compare/players", { a, boss: r.bossId }) }, [
        el("span", { className: "cmp-pick-main", textContent: translateGameName(r.bossName) }),
        el("span", { className: "cmp-pick-sub", textContent: `${translateGameName(r.instanceName)} · ${t("compare.runsCount", { count: r.runs })}` }),
        el("span", { className: "cmp-pick-value", textContent: `${formatNumber(r.bestIdps)} ${t("leaderboard.idpsShort")}` }),
      ]),
    );
    app.replaceChildren(
      compareSteps(steps, 1),
      el("h2", { textContent: t("compare.pickBoss", { name }) }),
      rows.length > 0 ? el("div", { className: "cmp-pick-list" }, rows) : el("p", { className: "empty", textContent: t("compare.noBosses", { name }) }),
    );
    return;
  }

  // Step 3: which opponent (only players with data for that boss).
  if (!b) {
    const [data, candidates] = await Promise.all([
      fetchJson(`/api/players/${encodeURIComponent(a)}`),
      fetchJson(`/api/bosses/${encodeURIComponent(bossParam)}/players?exclude=${encodeURIComponent(a)}`),
    ]);
    const bossRow = (await fetchJson(`/api/players/${encodeURIComponent(a)}/bosses`)).find((r) => String(r.bossId) === String(bossParam));
    const bossName = bossRow ? translateGameName(bossRow.bossName) : "";
    const filterInput = el("input", { type: "search", className: "instance-search", placeholder: t("compare.filterPlayers") });
    const list = el("div", { className: "cmp-pick-list" });
    const draw = () => {
      const needle = filterInput.value.trim().toLowerCase();
      const shown = candidates.filter((c) => !needle || c.name.toLowerCase() === needle);
      list.replaceChildren(
        ...(shown.length > 0
          ? shown.map((c) =>
              el("a", { className: "cmp-pick", href: compareLink("/compare/players", { a, boss: bossParam, b: c.playerId }) }, [
                el("span", { className: "cmp-pick-main" }, [iconLabel(c.className ? classIcon(c.className) : null, c.name)]),
                el("span", { className: "cmp-pick-sub", textContent: [serverLabel(c.serverName), c.guild, t("compare.runsCount", { count: c.runs })].filter((x) => x).join(" · ") }),
                el("span", { className: "cmp-pick-value", textContent: `${formatNumber(c.bestIdps)} ${t("leaderboard.idpsShort")}` }),
              ]),
            )
          : [el("p", { className: "empty", textContent: candidates.length === 0 ? t("compare.noOpponents", { name: data.player.name }) : t("search.noResults", { query: filterInput.value }) })]),
      );
    };
    filterInput.addEventListener("input", draw);
    draw();
    app.replaceChildren(
      compareSteps(steps, 2),
      el("h2", { textContent: t("compare.pickOpponent", { name: data.player.name, boss: bossName }) }),
      ...(candidates.length > 0 ? [el("div", { className: "instances-toolbar" }, [filterInput])] : []),
      list,
    );
    return;
  }

  // The comparison.
  const data = await fetchJson(`/api/compare/players?${new URLSearchParams({ a, b, boss: bossParam })}`);
  const bossName = translateGameName(data.boss.name);
  setBreadcrumb([...gameCrumbs(), link(bossName, gp(`/bosses/${data.boss.slug ?? data.boss.id}`)), t("compare.playersTitle")]);

  const head = (x) =>
    el("div", { className: "cmp-head" }, [
      el("strong", {}, [iconLabel(classIcon(x.best.className), x.player.name)]),
      el("a", { href: gp(`/players/${x.player.id}`), textContent: [serverLabel(x.player.serverName), x.player.guild].filter((v) => v).join(" · ") || t("compare.openProfile") }),
    ]);
  const A = data.a;
  const B = data.b;
  const pct = (n) => `${n.toFixed(1)} %`;

  const metrics = compareTable(head(A), head(B), [
    compareRow(t("compare.bestIdps"), A.best.idps, B.best.idps, formatNumber),
    compareRow(t("compare.avgIdps"), A.averages.idps, B.averages.idps, formatNumber),
    compareRow(t("compare.bestDamage"), A.best.totalDamage, B.best.totalDamage, formatNumber),
    compareRow(t("compare.avgDamage"), A.averages.totalDamage, B.averages.totalDamage, formatNumber),
    // Only when both players have a combat power (older uploads carry none).
    ...(A.best.combatPower > 0 && B.best.combatPower > 0 ? [compareRow(t("compare.bestCombatPower"), A.best.combatPower, B.best.combatPower, formatNumber)] : []),
    ...(A.averages.combatPower > 0 && B.averages.combatPower > 0 ? [compareRow(t("compare.avgCombatPower"), A.averages.combatPower, B.averages.combatPower, formatNumber)] : []),
    compareRow(t("compare.avgCrit"), A.averages.critRatePercent, B.averages.critRatePercent, pct),
    compareRow(t("compare.avgHps"), A.averages.hps, B.averages.hps, formatNumber),
    compareRow(t("compare.runs"), A.runs, B.runs, (n) => String(n)),
    compareRow(t("compare.bestRunDuration"), A.best.durationSeconds, B.best.durationSeconds, formatDuration, false),
  ]);

  // Skill split of each player's best run: share of that player's own damage, so a player with a
  // higher total isn't automatically "ahead" in every row.
  const skillMap = (x) => {
    const total = x.skills.reduce((acc, s) => acc + s.totalDamage, 0);
    return new Map(x.skills.map((s) => [s.skillName, { share: total > 0 ? (s.totalDamage / total) * 100 : 0, damage: s.totalDamage, icon: s.icon, names: s.names }]));
  };
  const skillsA = skillMap(A);
  const skillsB = skillMap(B);
  const names = [...new Set([...skillsA.keys(), ...skillsB.keys()])].sort(
    (x, y) => (skillsB.get(y)?.damage ?? 0) + (skillsA.get(y)?.damage ?? 0) - ((skillsB.get(x)?.damage ?? 0) + (skillsA.get(x)?.damage ?? 0)),
  );
  const skillCell = (m, name) => {
    const v = m.get(name);
    return el("td", { textContent: v ? `${v.share.toFixed(1)} % · ${formatNumber(v.damage)}` : "–" });
  };
  const skills =
    names.length > 0
      ? el("div", {}, [
          el("h3", { textContent: t("compare.skillsHeading") }),
          el("table", { className: "cmp-table" }, [
            el("thead", {}, [el("tr", {}, [el("th", { textContent: t("skillTable.skill") }), el("th", { textContent: A.player.name }), el("th", { textContent: B.player.name })])]),
            el("tbody", {}, names.map((n) => {
              const info = skillsA.get(n) ?? skillsB.get(n);
              return el("tr", {}, [el("td", {}, [el("span", { className: "cmp-skill" }, [iconTile("skill", info.icon, n), info.names?.[getLocale()] ?? n])]), skillCell(skillsA, n), skillCell(skillsB, n)]);
            })),
          ]),
        ])
      : null;

  app.replaceChildren(
    compareSteps(steps, 3),
    el("h2", { textContent: `${A.player.name} ${t("compare.vs")} ${B.player.name} – ${bossName}` }),
    el("div", { className: "cmp-actions" }, [
      link(t("compare.changeOpponent"), compareLink("/compare/players", { a, boss: bossParam })),
      link(t("compare.changeBoss"), compareLink("/compare/players", { a })),
      link(t("compare.swap"), compareLink("/compare/players", { a: b, boss: bossParam, b: a })),
    ]),
    metrics,
    el("p", { className: "pf-sub", textContent: t("compare.bestRunNote") }),
    ...(skills ? [skills] : []),
    el("p", { className: "cmp-actions" }, [
      link(`${A.player.name}: ${t("compare.bestRun")}`, participantHref(A.player.slug, A.best.participantId)),
      link(`${B.player.name}: ${t("compare.bestRun")}`, participantHref(B.player.slug, B.best.participantId)),
    ]),
  );
}
