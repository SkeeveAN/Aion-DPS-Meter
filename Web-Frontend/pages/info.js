import { LOCALES, formatDate, getLocale, intlTag, t } from "../i18n.js";
import { app, appPathname, classLabel, el, factionIcon, fetchJson, iconLabel, link, regionLabel, serverLabel, setBreadcrumb, showLoading } from "../app-common.js";


// Statistics - English only like the changelog. Without a secret it is the public page (totals
// only); with the secret from the private address it also shows the operator numbers.
export async function renderStats(secret) {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("stats.heading")]);
  showLoading(t("sitestats.loading"));
  const d = await fetchJson(secret ? `/api/private-stats/${encodeURIComponent(secret)}` : "/api/stats/overview");
  const nf = (n) => Number(n).toLocaleString(intlTag());
  const tile = (label, value, sub) => el("div", { className: "stat-tile" }, [
    el("div", { className: "stat-value", textContent: nf(value) }),
    el("div", { className: "stat-label", textContent: label }),
    sub ? el("div", { className: "stat-sub", textContent: sub }) : null,
  ].filter(Boolean));
  const bars = (rows, labelOf, valueOf, title) => {
    const max = Math.max(1, ...rows.map(valueOf));
    return el("section", { className: "stat-block" }, [
      el("h3", { textContent: title }),
      rows.length === 0 ? el("p", { className: "empty", textContent: t("sitestats.noData") }) : el("div", { className: "stat-bars" }, rows.map((r) => el("div", { className: "stat-bar-row" }, [
        el("span", { className: "stat-bar-label" }, [labelOf(r)]),
        el("span", { className: "stat-bar-track" }, [el("span", { className: "stat-bar-fill", style: `width:${(valueOf(r) / max) * 100}%` })]),
        el("span", { className: "stat-bar-value", textContent: nf(valueOf(r)) }),
      ]))),
    ]);
  };
  // Client versions: every bar is split by whether the upload came from the newest release at that moment ("current"),
  // from an older one ("outdated") or from a build that was never released ("unknown"). Release times, not version
  // numbers, decide - the numbers are not in release order.
  const versionBars = (data) => {
    const rows = data.versions;
    const max = Math.max(1, ...rows.map((r) => r.uploads));
    const t = data.versionTotals;
    const all = Math.max(1, t.current + t.outdated + t.unknown);
    const pct = (n) => `${Math.round((n / all) * 100)} %`;
    const day = (iso) => (iso ? iso.slice(0, 10) : "not released");
    return el("section", { className: "stat-block" }, [
      el("h3", { textContent: "Client versions in use (uploads, last 30 days)" }),
      el("p", { className: "stat-sub", textContent: `Newest release at the time of the upload: ${nf(t.current)} uploads (${pct(t.current)}). Older release still in use: ${nf(t.outdated)} (${pct(t.outdated)}).${t.unknown ? ` Not a released version: ${nf(t.unknown)}.` : ""}` }),
      rows.length === 0 ? el("p", { className: "empty", textContent: t("sitestats.noData") }) : el("div", { className: "stat-bars" }, rows.map((r) => el("div", { className: "stat-bar-row" }, [
        el("span", { className: "stat-bar-label", title: `${r.version}, released ${day(r.released)}` }, [`${r.version} · ${day(r.released)} · ${r.uploaders} uploader${r.uploaders === 1 ? "" : "s"}`]),
        el("span", { className: "stat-bar-track version-track", style: `width:${(r.uploads / max) * 100}%` }, [
          r.current ? el("span", { className: "version-seg current", style: `flex:${r.current}`, title: `${r.current} with the newest release` }) : null,
          r.outdated ? el("span", { className: "version-seg outdated", style: `flex:${r.outdated}`, title: `${r.outdated} with an older release` }) : null,
          r.unknown ? el("span", { className: "version-seg unknown", style: `flex:${r.unknown}`, title: `${r.unknown} not a released version` }) : null,
        ].filter(Boolean)),
        el("span", { className: "stat-bar-value", textContent: nf(r.uploads) }),
      ]))),
      el("p", { className: "stat-sub" }, [el("span", { className: "version-key current" }), " newest release at the time   ", el("span", { className: "version-key outdated" }), " older release   ", el("span", { className: "version-key unknown" }), " not released"]),
    ]);
  };
  const out = [
    el("h2", { textContent: secret ? "Statistics (private)" : t("stats.heading") }),
    el("div", { className: "stat-tiles" }, [
      tile(t("sitestats.playersKnown"), d.players, t("sitestats.playersKnownSub")),
      tile(t("sitestats.fullProfile"), d.ownProfiles, t("sitestats.fullProfileSub")),
      tile(t("sitestats.bossFights"), d.encounters),
      tile(t("sitestats.uploads"), d.uploads),
      tile(t("sitestats.downloads"), d.downloads.total, t("sitestats.last30", { n: nf(d.downloads.last30) })),
    ]),
    bars([...d.encountersPerDay].reverse(), (r) => r.day, (r) => r.count, t("sitestats.perDay")),
    bars(d.classes, (r) => classLabel(r.name), (r) => r.count, t("sitestats.perClass")),
    // The difficulty label tells "Ruthilis of Pain (Transcendence 1)" and "Ruthilis of Pain (Transcendence 3)" apart.
    bars(d.topBosses, (r) => (r.label ? `${r.name} (${r.label})` : r.name), (r) => r.count, t("sitestats.topBosses")),
  ];
  // Last block of the public part (on the private page the private blocks follow): it lists every server, so it is the longest one.
  out.push(
    // The server's faction icon sits before its name, as tall as the text.
    bars(d.servers, (r) => iconLabel(factionIcon(r.faction), r.unknown ? `${regionLabel(r.name)} - ${t("stats.unknownServer")}` : serverLabel(r.name)), (r) => r.count, t("sitestats.perServer")),
  );
  if (secret) {
    out.push(
      el("div", { className: "stat-tiles" }, [
        tile("Active uploaders, 24 h", d.activeUploaders.d1),
        tile("Active uploaders, 7 days", d.activeUploaders.d7),
        tile("Active uploaders, 30 days", d.activeUploaders.d30),
        tile("Last upload", 0, d.lastUpload ? `${d.lastUpload} UTC` : "never"),
        tile("Database", Math.round(d.dbBytes / 1048576), "MB"),
      ]),
      bars([...d.uploadsPerDay].reverse(), (r) => `${r.day} · ${r.uploaders} uploader${r.uploaders === 1 ? "" : "s"}`, (r) => r.uploads, "Uploads per day"),
      versionBars(d),
      // How many different uploaders (= people running the client) each server has.
      bars(d.uploaderServers ?? [], (r) => iconLabel(factionIcon(r.faction), serverLabel(r.name)), (r) => r.count, "Unique uploaders per server"),
      bars([...d.downloadsPerDay].reverse(), (r) => `${r.day} · ${r.unique} unique`, (r) => r.clicks, "Downloads per day"),
      bars(d.downloadsByTag, (r) => r.tag, (r) => r.count, `Downloads per version (${nf(d.botDownloads)} bot clicks not counted)`),
      bars(d.gameServers, (r) => `${r.address} · ${r.servers || "?"}`, (r) => r.uploads, "Game servers the clients captured from (uploads)"),
      bars(d.newPlayersPerWeek, (r) => r.week, (r) => r.count, "New players per week"),
      bars(Object.entries(d.uploadStatus), (r) => r[0], (r) => r[1], "Uploads by status"),
      bars(Object.entries(d.ncMatch ?? {}), (r) => r[0], (r) => r[1], "Players checked against NC's character search"),
      bars(
        [["gear", d.ownProfileCompleteness.gear], ["skills", d.ownProfileCompleteness.skills], ["daevanion", d.ownProfileCompleteness.daevanion]],
        (r) => `${r[0]} (of ${d.ownProfileCompleteness.total} own profiles)`, (r) => r[1], "How complete the own profiles are",
      ),
    );
  }
  app.replaceChildren(...out);
}


// Server status, in the site language. Login servers and game servers are checked from the website's server by a plain TCP connect every minute
// (GET /api/server-status); the page refreshes itself. A running maintenance (read from NC's notice) turns every "online" into "maintenance",
// because the servers still accept connections while nobody can log in. The game addresses are split by region (read from the server ids of the
// players who connected to them) and shown as one tile per address, grouped by network block.
export const STATUS_REGIONS = ["eu", "latam", "nae", "naw", "asia"];

export let statusTimer = null;

export let statusRegion = null;
 // the tab the visitor picked survives the refresh
export async function renderStatus() {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("status.title")]);
  showLoading(t("status.loading"));
  if (statusTimer) {
    clearInterval(statusTimer);
  }
  const draw = async () => {
    const d = await fetchJson("/api/server-status");
    const intl = intlTag();
    const label = { up: t("status.up"), down: t("status.down"), unknown: t("status.unknown"), maintenance: t("status.maintenance") };
    const ago = (iso) => {
      if (!iso) {
        return t("status.notChecked");
      }
      const sec = Math.max(0, Math.round((Date.now() - Date.parse(iso)) / 1000));
      return sec < 90 ? t("status.secAgo", { n: sec }) : t("status.minAgo", { n: Math.round(sec / 60) });
    };
    const span = (ms) => {
      const min = Math.max(1, Math.round(ms / 60000));
      return min < 90 ? t("status.minutes", { n: min }) : t("status.hours", { n: (Math.round(min / 6) / 10).toLocaleString(getLocale()) });
    };
    const clock = new Intl.DateTimeFormat(intl, { weekday: "short", day: "numeric", month: "numeric", hour: "2-digit", minute: "2-digit", hourCycle: "h23" });
    const hhmm = new Intl.DateTimeFormat(intl, { hour: "2-digit", minute: "2-digit", hourCycle: "h23" });
    const pct = (v) => (v === null ? "–" : `${v.toLocaleString(getLocale())} %`);
    const reached = (x) => x.state === "up" || x.state === "maintenance";
    const worst = (list) => (["down", "maintenance", "unknown", "up"].find((s) => list.some((x) => x.state === s)) ?? "unknown");
    const mean = (list, f) => {
      const v = list.map(f).filter((x) => x !== null && x !== undefined);
      return v.length ? v.reduce((a, b) => a + b, 0) / v.length : null;
    };
    const login = d.servers.filter((x) => x.kind === "login");
    const game = d.servers.filter((x) => x.kind === "game");

    // Banner for a running or announced maintenance, on top of everything.
    const m = d.maintenance;
    const banner = m
      ? el("a", { className: `status-banner ${m.state}`, href: m.url, target: "_blank", rel: "noopener" }, [
          el("i", { className: "status-dot maintenance" }),
          el("strong", { textContent: m.state === "active" ? t("status.maintActiveUntil", { time: hhmm.format(m.end) }) : t("status.maintScheduled") }),
          el("span", { textContent: m.state === "active" ? t("status.maintActiveText") : t("status.maintFrom", { time: clock.format(m.start), left: span(m.start - Date.now()), len: span(m.end - m.start) }) }),
          el("em", { textContent: m.state === "active" ? t("status.maintLeft", { start: hhmm.format(m.start), left: span(m.end - Date.now()) }) : t("status.maintNotice") }),
        ])
      : null;

    // The live line: can players log in right now? From NC's platform when the server knows it, else from the notice and the reachability.
    const lv = d.live;
    const liveBar = lv
      ? el("div", { className: `status-live ${lv.state}` }, [
          el("i", { className: `status-dot ${lv.state === "open" ? "up" : lv.state === "maintenance" ? "maintenance" : "unknown"}` }),
          el("strong", { textContent: lv.state === "open" ? t("status.liveOpen") : lv.state === "maintenance" ? t("status.liveMaint") : t("status.liveUnknown") }),
          ...(lv.since ? [el("span", { textContent: t("status.liveSince", { time: clock.format(Date.parse(lv.since)) }) })] : []),
          el("em", { textContent: lv.source === "platform" ? t("status.liveSourcePlatform") : t("status.liveSourceNotice") }),
        ])
      : null;

    // The four figures.
    const tile = (title, state, big, sub, extra) => el("div", { className: `status-kpi ${state ?? ""}` }, [
      el("small", {}, [...(state ? [el("i", { className: `status-dot ${state}` })] : []), title]),
      el("b", { textContent: big }),
      el("span", { textContent: sub }),
      ...(extra ? [extra] : []),
    ]);
    const upAll = game.filter(reached).length;
    const meter = el("div", { className: `status-meter ${worst(game)}` }, [el("span", { style: `width:${game.length ? Math.round((upAll / game.length) * 100) : 0}%` })]);
    const loginSv = login[0];
    const msAll = mean(game, (x) => x.latencyMs);
    const kpis = el("div", { className: "status-kpis" }, [
      loginSv
        ? tile(t("status.loginAll"), worst(login), label[worst(login)], loginSv.latencyMs === null ? ago(loginSv.checkedAt) : `${loginSv.latencyMs} ms · ${pct(loginSv.uptime24h)} ${t("status.in24")}`)
        : tile(t("status.loginAll"), "unknown", label.unknown, t("status.loginUnknown")),
      game.length ? tile(t("status.gameTotal"), worst(game), `${upAll} / ${game.length}`, t("status.reachableIn", { n: new Set(game.map((x) => x.region)).size }), meter) : tile(t("status.game"), "unknown", label.unknown, t("status.gameNone")),
      tile(t("status.colResponse"), null, msAll === null ? "–" : `${Math.round(msAll)} ms`, t("status.avgAll")),
      tile(t("status.colUptime"), null, pct(mean(game, (x) => x.uptime24h) === null ? null : Math.round(mean(game, (x) => x.uptime24h) * 10) / 10), m?.state === "active" ? t("status.avgMinusMaint") : t("status.avgAll")),
    ]);

    // Region tabs: the five regions in a fixed order, then the addresses whose region is not known.
    const keys = [...STATUS_REGIONS.filter((r) => game.some((x) => x.region === r)), ...(game.some((x) => !x.region) ? ["unknown"] : [])];
    const inRegion = (k) => game.filter((x) => (x.region ?? "unknown") === k);
    if (!keys.includes(statusRegion)) {
      statusRegion = keys[0] ?? null;
    }
    const regionName = (k) => t(`status.region.${k}`);
    const tabs = el("div", { className: "status-tabs" }, keys.map((k) => {
      const list = inRegion(k);
      return el("button", { type: "button", className: `status-tab ${worst(list)}${k === statusRegion ? " on" : ""}`, onclick: () => { statusRegion = k; draw().catch(() => undefined); } }, [
        el("b", {}, [el("i", { className: `status-dot ${worst(list)}` }), regionName(k)]),
        el("small", { textContent: t("status.tabCount", { up: list.filter(reached).length, total: list.length, ms: Math.round(mean(list, (x) => x.latencyMs) ?? 0) }) }),
      ]);
    }));

    // The chosen region in columns: the home servers of the Elyos and of the Asmodians (one fixed address per world, with the world's name), the servers
    // shared by all worlds (dungeons, transcendence, Abyss ...) and the addresses not told yet. Each column is as wide as its number of tiles per row.
    const inChosen = statusRegion ? inRegion(statusRegion) : [];
    const roleOf = (x) => x.role ?? "unknown";
    const columns = [
      { key: "elyos", title: "Elyos", sub: t("status.subHome"), info: t("status.infoHome"), n: 3, list: inChosen.filter((x) => roleOf(x) === "home" && x.faction === "elyos").sort((a, b) => a.serverId - b.serverId) },
      { key: "asmodian", title: "Asmodian", sub: t("status.subHome"), info: t("status.infoHome"), n: 3, list: inChosen.filter((x) => roleOf(x) === "home" && x.faction === "asmodian").sort((a, b) => a.serverId - b.serverId) },
      { key: "instance", title: t("status.colShared"), sub: t("status.subShared"), info: t("status.infoShared"), n: 5, list: inChosen.filter((x) => roleOf(x) === "instance") },
      { key: "unknown", title: t("status.unknown"), sub: t("status.subUnknown"), info: t("status.infoUnknown"), n: 1, list: inChosen.filter((x) => roleOf(x) === "unknown" || (roleOf(x) === "home" && !x.faction)) },
    ].filter((c) => c.list.length);
    const tileOf = (sv, col) => el("div", {
      className: `status-tile ${sv.state} sv-${col.key}`,
      title: `${sv.serverName ? `${serverLabel(sv.serverName)} · ` : ""}${sv.address} · ${label[sv.state]} · ${t("status.colUptime")} ${pct(sv.uptime24h)} · ${ago(sv.checkedAt)}${sv.behavior ? ` · ${t(`status.behavior.${sv.behavior}`)}` : ""}`,
    }, [
      el("b", { textContent: `.${sv.address.split(":")[0].split(".")[3]}` }),
      el("em", { className: "sv-name", textContent: sv.serverName ? serverLabel(sv.serverName) : col.key === "instance" ? t("status.colShared") : t("status.unknown") }),
      el("small", { textContent: sv.latencyMs === null ? label[sv.state] : `${sv.latencyMs} ms` }),
    ]);
    const panel = statusRegion
      ? el("section", { className: "status-panel" }, [
          el("div", { className: "status-panel-head" }, [
            el("h3", { textContent: regionName(statusRegion) }),
            el("span", { textContent: t("status.panelCount", { n: inChosen.length }) }),
          ]),
          el("div", { className: "sv-cols", style: `grid-template-columns:${columns.map((c) => `${c.n}fr`).join(" ")}` }, columns.map((col) => {
            const ok = col.list.filter(reached).length;
            return el("div", { className: `sv-col sv-col-${col.key}`, style: `--n:${col.n}` }, [
              el("div", { className: "status-sec" }, [
                el("strong", { textContent: col.title }),
                el("small", { textContent: t("status.blockCount", { up: ok, total: col.list.length }) }),
                el("div", { className: `status-meter ${worst(col.list)}` }, [el("span", { style: `width:${Math.round((ok / col.list.length) * 100)}%` })]),
              ]),
              el("p", { className: "sv-sub" }, [el("span", { textContent: col.sub }), el("i", { className: "sv-info", tabIndex: 0, title: col.info, textContent: "i" })]),
              el("div", { className: "status-tiles" }, col.list.map((sv) => tileOf(sv, col))),
            ]);
          })),
        ])
      : el("p", { className: "empty", textContent: t("status.gameNone") });

    app.replaceChildren(
      el("h2", { textContent: t("status.title") }),
      ...(liveBar ? [liveBar] : []),
      ...(banner ? [banner] : []),
      kpis,
      tabs,
      panel,
      el("div", { className: "status-legend" }, [
        ...["up", "maintenance", "down"].map((s) => el("span", {}, [el("i", { className: `status-dot ${s}` }), label[s]])),
        el("span", { textContent: t("status.legendTile") }),
      ]),
      el("p", { className: "stat-sub", textContent: t("status.intro", { ago: ago(d.checkedAt) }) }),
      el("p", { className: "stat-sub", textContent: t("status.gameNote") }),
    );
  };
  await draw();
  statusTimer = setInterval(() => {
    if (appPathname() !== "/status") {
      clearInterval(statusTimer);
      statusTimer = null;
      return;
    }
    draw().catch(() => undefined);
  }, 30_000);
}


// AION 2 announcements: NCSoft's official notices in the site language (English where NC has no board in it), each with a colored label for its kind
// and a green one once the title says completed / resolved. The list comes from GET /api/announcements; patchnotes are not part of it.
export const ANN_CATEGORIES = ["maintenance", "outage", "newServers", "serverTransfer", "compensation", "account", "twitchDrops", "knownIssues", "other"];

export async function renderAnnouncements() {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("ann.title")]);
  showLoading(t("ann.loading"));
  const d = await fetchJson(`/api/announcements?lang=${encodeURIComponent(getLocale())}`);
  const labelOf = (category) => t(`ann.cat.${ANN_CATEGORIES.includes(category) ? category : "other"}`);
  const intl = intlTag();
  const dayOf = (iso) => new Date(iso).toLocaleDateString("sv-SE"); // local calendar day, sortable
  const dayTitle = new Intl.DateTimeFormat(intl, { weekday: "long", day: "numeric", month: "long", year: "numeric" });
  const card = (x) => el("article", { className: `ann-item cat-${ANN_CATEGORIES.includes(x.category) ? x.category : "other"}` }, [
    el("div", { className: "ann-head" }, [
      el("span", { className: "ann-label", textContent: labelOf(x.category) }),
      ...(x.status === "done" ? [el("span", { className: "ann-label done", textContent: t("ann.done") })] : []),
      el("time", { className: "ann-date", dateTime: x.postedAt, textContent: new Date(x.postedAt).toLocaleTimeString(intl, { hour: "2-digit", minute: "2-digit", hourCycle: "h23" }) }),
    ]),
    el("h3", { className: "ann-title" }, [el("a", { href: x.url, target: "_blank", rel: "noopener", textContent: x.title })]),
    // account notices carry the number of restricted accounts instead of NC's generic opening lines
    ...(typeof x.restricted === "number"
      ? [el("p", { className: "ann-restricted" }, [
        el("strong", { textContent: x.restricted.toLocaleString(intl) }),
        el("span", { textContent: t("ann.restricted") }),
      ])]
      : x.summary ? [el("p", { className: "ann-summary", textContent: x.summary })] : []),
    el("a", { className: "ann-more", href: x.url, target: "_blank", rel: "noopener", textContent: t("ann.read") }),
  ]);
  // One heading per calendar day (the list is newest first), the day's notices in a grid below it.
  const days = [];
  for (const x of d.items) {
    const key = dayOf(x.postedAt);
    if (!days.length || days[days.length - 1].key !== key) {
      days.push({ key, date: new Date(x.postedAt), list: [] });
    }
    days[days.length - 1].list.push(x);
  }
  // The visitor picks the kinds to show (one checkbox per kind, remembered in this browser); the days without a visible notice disappear.
  const STORE_KEY = "dpsmeter.annHidden";
  let hidden = new Set();
  try {
    const stored = JSON.parse(localStorage.getItem(STORE_KEY) ?? "[]");
    hidden = new Set(Array.isArray(stored) ? stored.filter((c) => ANN_CATEGORIES.includes(c)) : []);
  } catch {
    // storage blocked or damaged - everything shown
  }
  const catOf = (x) => (ANN_CATEGORIES.includes(x.category) ? x.category : "other");
  const counts = new Map();
  for (const x of d.items) {
    counts.set(catOf(x), (counts.get(catOf(x)) ?? 0) + 1);
  }
  const present = ANN_CATEGORIES.filter((c) => counts.has(c));
  const daysBox = el("div", { className: "ann-days" });
  const paint = () => {
    const sections = days
      .map((day) => ({ day, list: day.list.filter((x) => !hidden.has(catOf(x))) }))
      .filter((g) => g.list.length > 0)
      .map((g) => el("section", { className: "ann-day" }, [
        el("h3", { className: "ann-day-title", textContent: dayTitle.format(g.day.date) }),
        el("div", { className: "ann-list" }, g.list.map(card)),
      ]));
    daysBox.replaceChildren(...(sections.length ? sections : [el("p", { className: "empty", textContent: t(d.items.length ? "ann.filterEmpty" : "ann.empty") })]));
  };
  const save = () => {
    try {
      localStorage.setItem(STORE_KEY, JSON.stringify([...hidden]));
    } catch {
      // the choice just does not survive the visit
    }
  };
  const boxes = present.map((c) => {
    const input = el("input", { type: "checkbox", checked: !hidden.has(c), onchange: () => {
      if (input.checked) {
        hidden.delete(c);
      } else {
        hidden.add(c);
      }
      save();
      paint();
    } });
    return { c, input, node: el("label", { className: `ann-filter cat-${c}` }, [input, el("span", { textContent: `${labelOf(c)} (${counts.get(c)})` })]) };
  });
  const setAll = (on) => {
    hidden = on ? new Set() : new Set(present);
    boxes.forEach((b) => { b.input.checked = on; });
    save();
    paint();
  };
  const filterBar = el("div", { className: "ann-filters", role: "group", "aria-label": t("ann.filter") }, [
    ...boxes.map((b) => b.node),
    el("button", { type: "button", className: "ann-filter-all", textContent: t("ann.filterAll"), onclick: () => setAll(true) }),
    el("button", { type: "button", className: "ann-filter-all", textContent: t("ann.filterNone"), onclick: () => setAll(false) }),
  ]);
  paint();
  app.replaceChildren(
    el("h2", { textContent: t("ann.title") }),
    el("p", { className: "stat-sub", textContent: t("ann.intro") }),
    ...(d.lang !== getLocale() ? [el("p", { className: "stat-sub", textContent: t("ann.fallback") })] : []),
    ...(d.items.length ? [filterBar] : []),
    daysBox,
  );
}


// AION 2 patch notes: the only place with NC's full text (GET /api/patchnotes answers a small tree of paragraphs, bold/italic text, lists, tables and https links,
// built here with createElement - NC's markup never reaches the page). The newest note is open, older ones fold; every note links to NC's own page.
export const PN_TAGS = { p: "p", strong: "strong", em: "em", u: "u", ul: "ul", ol: "ol", li: "li", br: "br", h: "h4", a: "a", table: "table", tr: "tr", td: "td", th: "th" };

export function patchnoteNodes(nodes) {
  return nodes.map((n) => {
    if (typeof n === "string") {
      return document.createTextNode(n);
    }
    const tag = PN_TAGS[n.tag] ?? "span";
    const props = n.tag === "a" && typeof n.href === "string" && n.href.startsWith("https://") ? { href: n.href, target: "_blank", rel: "noopener" } : {};
    if (n.align === "center" || n.align === "right") {
      props.className = `pn-${n.align}`;
    }
    if (n.tag === "td" || n.tag === "th") {
      if (Number.isInteger(n.rowspan) && n.rowspan > 1) {
        props.rowSpan = n.rowspan;
      }
      if (Number.isInteger(n.colspan) && n.colspan > 1) {
        props.colSpan = n.colspan;
      }
    }
    const node = el(tag, props, tag === "br" ? [] : patchnoteNodes(n.children ?? []));
    return n.tag === "table" ? el("div", { className: "pn-table" }, [node]) : node;
  });
}

export async function renderPatchnotes() {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("pn.title")]);
  showLoading(t("pn.loading"));
  const d = await fetchJson(`/api/patchnotes?lang=${encodeURIComponent(getLocale())}`);
  const notes = d.items.map((x, i) => el("details", { className: "pn-item", open: i === 0 }, [
    el("summary", {}, [
      el("span", { className: "pn-title", textContent: x.title }),
      el("time", { className: "ann-date", dateTime: x.postedAt, textContent: formatDate(new Date(x.postedAt)) }),
    ]),
    el("div", { className: "pn-body" }, patchnoteNodes(x.body)),
    el("a", { className: "ann-more", href: x.url, target: "_blank", rel: "noopener", textContent: t("pn.read") }),
  ]));
  app.replaceChildren(
    el("h2", { textContent: t("pn.title") }),
    el("p", { className: "stat-sub", textContent: t("pn.intro") }),
    ...(d.lang !== getLocale() ? [el("p", { className: "stat-sub", textContent: t("ann.fallback") })] : []),
    notes.length ? el("div", { className: "ann-list" }, notes) : el("p", { className: "empty", textContent: t("pn.empty") }),
  );
}


// Twitch Drops - English, plus German when the site language is German, like the changelog. Twitch has no public list of drop
// campaigns, so the backend reads them from NC's announcements (tables of watch time, reward and quantity) and adds the channels
// that are live with Drops right now from Twitch's public streams list. Reward names come from the game client's texts
// (twitch-drops-items.json, in the eight client languages); an item the table does not know yet is shown with NC's English name.
export const TWITCH_DROPS_TEXT = {
  en: {
    loading: "Loading Twitch Drops…", title: "Twitch Drops",
    intro: "Watch AION 2 streams on Twitch that have Drops enabled and earn in-game rewards. The campaigns are run by NC; the rewards arrive at the NC account your Twitch account is linked to.",
    live: "Running now", upcoming: "Upcoming", ended: "Ended",
    endsIn: (d, h) => `Ends in ${d} d ${h} h`, startsIn: (d, h) => `Starts in ${d} d ${h} h`,
    period: "Runs", days: "Days (Pacific time)", dateTbd: "Start and end date follow", part: (n) => `Part ${n}`,
    min: "min", hour: "h", total: (h) => `${h} h in total`,
    liveNow: (s, v) => `Live right now with Drops: ${s} streams · ${v} viewers`, liveNone: "No stream with Drops is live right now.",
    claimBy: "Claim your rewards in the Drops Inventory by",
    howTitle: "How it works",
    how: ["Link your Twitch account to your NC account (My Page > Manage Login on the NC website).", "Watch a live stream in the AION 2 category with the “Drops Enabled” tag. Progress counts on every participating channel, but only one stream at a time.", "Open your Drops Inventory on Twitch and claim each reward when it is ready. A missed claim stays possible until the claim deadline."],
    globalOnly: "Rewards are for AION 2 Global server players; the Korea and Taiwan servers are not eligible. If a claimed reward does not arrive, contact NC Support.",
    watchLink: "AION 2 on Twitch", inventoryLink: "Drops Inventory", linkAccount: "Link accounts",
    pastTitle: "Earlier campaigns", empty: "No campaigns found yet.",
    footer: "The campaigns are read from NC's announcements, the live channels from Twitch. Last checked:",
    contains: "Contains",
  },
  de: {
    loading: "Twitch Drops werden geladen…", title: "Twitch Drops",
    intro: "Schau AION-2-Streams auf Twitch mit aktivierten Drops und verdiene Belohnungen im Spiel. Die Kampagnen veranstaltet NC; die Belohnungen kommen auf dem NC-Account an, mit dem dein Twitch-Account verknüpft ist.",
    live: "Läuft gerade", upcoming: "Kommt bald", ended: "Beendet",
    endsIn: (d, h) => `Endet in ${d} T ${h} Std.`, startsIn: (d, h) => `Startet in ${d} T ${h} Std.`,
    period: "Zeitraum", days: "Tage (Pazifikzeit)", dateTbd: "Start und Ende folgen", part: (n) => `Teil ${n}`,
    min: "Min.", hour: "Std.", total: (h) => `${h} Std. insgesamt`,
    liveNow: (s, v) => `Gerade live mit Drops: ${s} Streams · ${v} Zuschauer`, liveNone: "Gerade ist kein Stream mit Drops live.",
    claimBy: "Belohnungen im Drops-Inventar einlösen bis",
    howTitle: "So funktioniert es",
    how: ["Verknüpfe deinen Twitch-Account mit deinem NC-Account (Meine Seite > Login verwalten auf der NC-Webseite).", "Schau einen Live-Stream in der Kategorie AION 2 mit dem Tag „Drops aktiviert“. Der Fortschritt zählt auf jedem teilnehmenden Kanal, aber immer nur in einem Stream gleichzeitig.", "Öffne dein Drops-Inventar auf Twitch und löse jede Belohnung ein, sobald sie bereit ist. Ein verpasstes Einlösen geht bis zur Einlösefrist noch."],
    globalOnly: "Die Belohnungen gibt es nur für Spieler des AION-2-Global-Servers; die Server in Korea und Taiwan sind ausgeschlossen. Kommt ein eingelöster Drop nicht an, wende dich an den NC-Support.",
    watchLink: "AION 2 auf Twitch", inventoryLink: "Drops-Inventar", linkAccount: "Accounts verknüpfen",
    pastTitle: "Frühere Kampagnen", empty: "Noch keine Kampagnen gefunden.",
    footer: "Die Kampagnen werden aus den Ankündigungen von NC gelesen, die Live-Kanäle von Twitch. Zuletzt geprüft:",
    contains: "Enthält",
  },
  fr: {
    loading: "Chargement des Twitch Drops…", title: "Twitch Drops",
    intro: "Regardez des streams AION 2 sur Twitch avec les Drops activés et gagnez des récompenses en jeu. Les campagnes sont organisées par NC ; les récompenses arrivent sur le compte NC lié à votre compte Twitch.",
    live: "En cours", upcoming: "À venir", ended: "Terminée",
    endsIn: (d, h) => `Se termine dans ${d} j ${h} h`, startsIn: (d, h) => `Commence dans ${d} j ${h} h`,
    period: "Période", days: "Jours (heure du Pacifique)", dateTbd: "Dates de début et de fin à venir", part: (n) => `Partie ${n}`,
    min: "min", hour: "h", total: (h) => `${h} h au total`,
    liveNow: (s, v) => `En direct avec Drops : ${s} streams · ${v} spectateurs`, liveNone: "Aucun stream avec Drops n'est en direct pour le moment.",
    claimBy: "Récupérez vos récompenses dans l'inventaire des Drops avant le",
    howTitle: "Comment ça marche",
    how: ["Liez votre compte Twitch à votre compte NC (My Page > Manage Login sur le site de NC).", "Regardez un stream en direct dans la catégorie AION 2 avec le tag « Drops activés ». La progression compte sur chaque chaîne participante, mais dans un seul stream à la fois.", "Ouvrez votre inventaire des Drops sur Twitch et récupérez chaque récompense dès qu'elle est prête. Une récompense manquée reste récupérable jusqu'à la date limite."],
    globalOnly: "Les récompenses sont réservées aux joueurs du serveur Global d'AION 2 ; les serveurs de Corée et de Taïwan ne sont pas concernés. Si une récompense récupérée n'arrive pas, contactez le support NC.",
    watchLink: "AION 2 sur Twitch", inventoryLink: "Inventaire des Drops", linkAccount: "Lier les comptes",
    pastTitle: "Campagnes précédentes", empty: "Aucune campagne trouvée pour le moment.",
    footer: "Les campagnes sont lues dans les annonces de NC, les chaînes en direct sur Twitch. Dernière vérification :",
    contains: "Contient",
  },
  es: {
    loading: "Cargando Twitch Drops…", title: "Twitch Drops",
    intro: "Mira streams de AION 2 en Twitch con los Drops activados y consigue recompensas en el juego. Las campañas las organiza NC; las recompensas llegan a la cuenta de NC vinculada a tu cuenta de Twitch.",
    live: "En curso", upcoming: "Próximamente", ended: "Finalizada",
    endsIn: (d, h) => `Termina en ${d} d ${h} h`, startsIn: (d, h) => `Empieza en ${d} d ${h} h`,
    period: "Periodo", days: "Días (hora del Pacífico)", dateTbd: "Las fechas de inicio y fin se anunciarán", part: (n) => `Parte ${n}`,
    min: "min", hour: "h", total: (h) => `${h} h en total`,
    liveNow: (s, v) => `En directo con Drops: ${s} streams · ${v} espectadores`, liveNone: "Ahora mismo no hay ningún stream con Drops en directo.",
    claimBy: "Reclama tus recompensas en el inventario de Drops antes del",
    howTitle: "Cómo funciona",
    how: ["Vincula tu cuenta de Twitch con tu cuenta de NC (My Page > Manage Login en la web de NC).", "Mira un stream en directo de la categoría AION 2 con la etiqueta «Drops activados». El progreso cuenta en cada canal participante, pero solo en un stream a la vez.", "Abre tu inventario de Drops en Twitch y reclama cada recompensa cuando esté lista. Una recompensa no reclamada se puede reclamar hasta la fecha límite."],
    globalOnly: "Las recompensas son para jugadores del servidor Global de AION 2; los servidores de Corea y Taiwán quedan excluidos. Si una recompensa reclamada no llega, contacta con el soporte de NC.",
    watchLink: "AION 2 en Twitch", inventoryLink: "Inventario de Drops", linkAccount: "Vincular cuentas",
    pastTitle: "Campañas anteriores", empty: "Todavía no se han encontrado campañas.",
    footer: "Las campañas se leen de los anuncios de NC y los canales en directo, de Twitch. Última comprobación:",
    contains: "Contiene",
  },
  pt: {
    loading: "Carregando Twitch Drops…", title: "Twitch Drops",
    intro: "Assista a streams de AION 2 na Twitch com Drops ativados e ganhe recompensas no jogo. As campanhas são da NC; as recompensas chegam à conta NC vinculada à sua conta Twitch.",
    live: "Em andamento", upcoming: "Em breve", ended: "Encerrada",
    endsIn: (d, h) => `Termina em ${d} d ${h} h`, startsIn: (d, h) => `Começa em ${d} d ${h} h`,
    period: "Período", days: "Dias (horário do Pacífico)", dateTbd: "Datas de início e término serão divulgadas", part: (n) => `Parte ${n}`,
    min: "min", hour: "h", total: (h) => `${h} h no total`,
    liveNow: (s, v) => `Ao vivo com Drops: ${s} streams · ${v} espectadores`, liveNone: "Nenhum stream com Drops está ao vivo agora.",
    claimBy: "Resgate suas recompensas no inventário de Drops até",
    howTitle: "Como funciona",
    how: ["Vincule sua conta Twitch à sua conta NC (My Page > Manage Login no site da NC).", "Assista a um stream ao vivo na categoria AION 2 com a tag “Drops ativados”. O progresso conta em todos os canais participantes, mas em um stream por vez.", "Abra seu inventário de Drops na Twitch e resgate cada recompensa quando estiver pronta. Uma recompensa não resgatada pode ser resgatada até o prazo final."],
    globalOnly: "As recompensas são para jogadores do servidor Global de AION 2; os servidores da Coreia e de Taiwan não são elegíveis. Se uma recompensa resgatada não chegar, entre em contato com o suporte da NC.",
    watchLink: "AION 2 na Twitch", inventoryLink: "Inventário de Drops", linkAccount: "Vincular contas",
    pastTitle: "Campanhas anteriores", empty: "Nenhuma campanha encontrada ainda.",
    footer: "As campanhas são lidas dos anúncios da NC e os canais ao vivo, da Twitch. Última verificação:",
    contains: "Contém",
  },
  ru: {
    loading: "Загрузка Twitch Drops…", title: "Twitch Drops",
    intro: "Смотрите стримы AION 2 на Twitch с включёнными дропсами и получайте награды в игре. Кампании проводит NC; награды приходят на аккаунт NC, привязанный к вашему аккаунту Twitch.",
    live: "Идёт сейчас", upcoming: "Скоро", ended: "Завершена",
    endsIn: (d, h) => `Закончится через ${d} д ${h} ч`, startsIn: (d, h) => `Начнётся через ${d} д ${h} ч`,
    period: "Период", days: "Дни (тихоокеанское время)", dateTbd: "Даты начала и окончания будут объявлены", part: (n) => `Часть ${n}`,
    min: "мин", hour: "ч", total: (h) => `${h} ч всего`,
    liveNow: (s, v) => `Сейчас в эфире с дропсами: ${s} стримов · ${v} зрителей`, liveNone: "Сейчас нет стримов с дропсами.",
    claimBy: "Получите награды в инвентаре дропсов до",
    howTitle: "Как это работает",
    how: ["Привяжите аккаунт Twitch к аккаунту NC (My Page > Manage Login на сайте NC).", "Смотрите стрим в категории AION 2 с тегом «Дропсы включены». Прогресс засчитывается на любом участвующем канале, но только в одном стриме одновременно.", "Откройте инвентарь дропсов на Twitch и получите каждую награду, когда она будет готова. Пропущенную награду можно получить до конца срока."],
    globalOnly: "Награды доступны игрокам глобального сервера AION 2; серверы Кореи и Тайваня не участвуют. Если полученная награда не пришла, обратитесь в поддержку NC.",
    watchLink: "AION 2 на Twitch", inventoryLink: "Инвентарь дропсов", linkAccount: "Привязать аккаунты",
    pastTitle: "Прошлые кампании", empty: "Кампании пока не найдены.",
    footer: "Кампании берутся из объявлений NC, прямые эфиры — с Twitch. Последняя проверка:",
    contains: "Содержит",
  },
  ja: {
    loading: "Twitchドロップを読み込み中…", title: "Twitchドロップ",
    intro: "ドロップ有効のAION 2の配信をTwitchで視聴して、ゲーム内報酬を獲得しましょう。キャンペーンはNCが実施し、報酬はTwitchアカウントと連携したNCアカウントに届きます。",
    live: "開催中", upcoming: "近日開催", ended: "終了",
    endsIn: (d, h) => `終了まで${d}日${h}時間`, startsIn: (d, h) => `開始まで${d}日${h}時間`,
    period: "期間", days: "日付（太平洋時間）", dateTbd: "開始日・終了日は後日発表", part: (n) => `第${n}部`,
    min: "分", hour: "時間", total: (h) => `合計${h}時間`,
    liveNow: (s, v) => `ドロップ付きで配信中: ${s}配信 · 視聴者${v}人`, liveNone: "現在ドロップ付きの配信はありません。",
    claimBy: "ドロップのインベントリで報酬を受け取る期限:",
    howTitle: "受け取り方",
    how: ["TwitchアカウントをNCアカウントと連携します（NC公式サイトの My Page > Manage Login）。", "「ドロップ有効」タグ付きのAION 2カテゴリの配信を視聴します。進行状況は対象のどのチャンネルでも加算されますが、同時に視聴できるのは1配信のみです。", "Twitchのドロップのインベントリを開き、準備ができた報酬を受け取ります。受け取り忘れも受け取り期限までは受け取れます。"],
    globalOnly: "報酬はAION 2グローバルサーバーのプレイヤー向けです。韓国・台湾サーバーは対象外です。受け取った報酬が届かない場合はNCサポートにお問い合わせください。",
    watchLink: "TwitchでAION 2", inventoryLink: "ドロップのインベントリ", linkAccount: "アカウント連携",
    pastTitle: "過去のキャンペーン", empty: "キャンペーンはまだ見つかっていません。",
    footer: "キャンペーンはNCのお知らせから、配信中のチャンネルはTwitchから取得しています。最終確認:",
    contains: "中身",
  },
  ko: {
    loading: "트위치 드롭 불러오는 중…", title: "트위치 드롭",
    intro: "드롭이 활성화된 AION 2 방송을 트위치에서 시청하고 게임 내 보상을 받으세요. 캠페인은 NC가 진행하며, 보상은 트위치 계정과 연동된 NC 계정으로 지급됩니다.",
    live: "진행 중", upcoming: "예정", ended: "종료",
    endsIn: (d, h) => `종료까지 ${d}일 ${h}시간`, startsIn: (d, h) => `시작까지 ${d}일 ${h}시간`,
    period: "기간", days: "날짜 (태평양 시간)", dateTbd: "시작일과 종료일은 추후 공지", part: (n) => `${n}부`,
    min: "분", hour: "시간", total: (h) => `총 ${h}시간`,
    liveNow: (s, v) => `드롭 방송 중: ${s}개 방송 · 시청자 ${v}명`, liveNone: "현재 드롭이 있는 방송이 없습니다.",
    claimBy: "드롭 인벤토리에서 보상을 받을 수 있는 기한:",
    howTitle: "이용 방법",
    how: ["트위치 계정을 NC 계정과 연동하세요 (NC 웹사이트의 My Page > Manage Login).", "“드롭 활성화” 태그가 있는 AION 2 카테고리 방송을 시청하세요. 진행도는 참여 채널 어디서나 쌓이지만 동시에 한 방송만 인정됩니다.", "트위치 드롭 인벤토리를 열어 준비된 보상을 받으세요. 놓친 보상도 수령 기한까지는 받을 수 있습니다."],
    globalOnly: "보상은 AION 2 글로벌 서버 플레이어 대상이며, 한국·대만 서버는 해당되지 않습니다. 받은 보상이 도착하지 않으면 NC 고객지원에 문의하세요.",
    watchLink: "트위치에서 AION 2", inventoryLink: "드롭 인벤토리", linkAccount: "계정 연동",
    pastTitle: "지난 캠페인", empty: "아직 캠페인을 찾지 못했습니다.",
    footer: "캠페인은 NC 공지에서, 방송 중인 채널은 트위치에서 가져옵니다. 마지막 확인:",
    contains: "내용물",
  },
  zh: {
    loading: "正在加载 Twitch 掉落…", title: "Twitch 掉落",
    intro: "在 Twitch 观看已开启掉落的 AION 2 直播，即可获得游戏内奖励。活动由 NC 举办，奖励会发放到与你的 Twitch 账号绑定的 NC 账号。",
    live: "进行中", upcoming: "即将开始", ended: "已结束",
    endsIn: (d, h) => `还剩 ${d} 天 ${h} 小时结束`, startsIn: (d, h) => `${d} 天 ${h} 小时后开始`,
    period: "时间", days: "日期（太平洋时间）", dateTbd: "开始和结束日期待公布", part: (n) => `第 ${n} 部分`,
    min: "分钟", hour: "小时", total: (h) => `共 ${h} 小时`,
    liveNow: (s, v) => `当前有掉落的直播：${s} 个 · ${v} 位观众`, liveNone: "目前没有开启掉落的直播。",
    claimBy: "请在掉落库存中领取奖励，截止时间：",
    howTitle: "领取方法",
    how: ["将 Twitch 账号与 NC 账号绑定（NC 官网 My Page > Manage Login）。", "观看 AION 2 分类中带有“已开启掉落”标签的直播。进度在任何参与的频道都会累计，但同一时间只能计入一个直播。", "在 Twitch 打开掉落库存，奖励就绪后领取。错过的奖励在领取截止前仍可领取。"],
    globalOnly: "奖励仅限 AION 2 国际服玩家；韩国和台湾服务器不在范围内。如领取的奖励未到账，请联系 NC 客服。",
    watchLink: "Twitch 上的 AION 2", inventoryLink: "掉落库存", linkAccount: "绑定账号",
    pastTitle: "往期活动", empty: "暂未找到活动。",
    footer: "活动内容来自 NC 公告，直播频道来自 Twitch。上次检查：",
    contains: "内含",
  },
  "zh-TW": {
    loading: "正在載入 Twitch 掉落…", title: "Twitch 掉落",
    intro: "在 Twitch 觀看已開啟掉落的 AION 2 直播，即可獲得遊戲內獎勵。活動由 NC 舉辦，獎勵會發放到與你的 Twitch 帳號綁定的 NC 帳號。",
    live: "進行中", upcoming: "即將開始", ended: "已結束",
    endsIn: (d, h) => `還剩 ${d} 天 ${h} 小時結束`, startsIn: (d, h) => `${d} 天 ${h} 小時後開始`,
    period: "時間", days: "日期（太平洋時間）", dateTbd: "開始與結束日期待公布", part: (n) => `第 ${n} 部分`,
    min: "分鐘", hour: "小時", total: (h) => `共 ${h} 小時`,
    liveNow: (s, v) => `目前有掉落的直播：${s} 個 · ${v} 位觀眾`, liveNone: "目前沒有開啟掉落的直播。",
    claimBy: "請在掉落庫存中領取獎勵，截止時間：",
    howTitle: "領取方式",
    how: ["將 Twitch 帳號與 NC 帳號綁定（NC 官網 My Page > Manage Login）。", "觀看 AION 2 分類中帶有「已開啟掉落」標籤的直播。進度在任何參與的頻道都會累計，但同一時間只能計入一個直播。", "在 Twitch 開啟掉落庫存，獎勵就緒後領取。錯過的獎勵在領取截止前仍可領取。"],
    globalOnly: "獎勵僅限 AION 2 國際服玩家；韓國與台灣伺服器不在範圍內。若領取的獎勵未到帳，請聯絡 NC 客服。",
    watchLink: "Twitch 上的 AION 2", inventoryLink: "掉落庫存", linkAccount: "綁定帳號",
    pastTitle: "過往活動", empty: "尚未找到活動。",
    footer: "活動內容來自 NC 公告，直播頻道來自 Twitch。上次檢查：",
    contains: "內含",
  },
};

export const DROP_ITEM_LOCALES = ["en", "de", "es", "fr", "ja", "ko", "pt", "ru"];

// "Skin Chest x10 (Bound)" -> "skin chest x10", "Cyber Glasses (Skin: Eyewear) (Bound)" -> "cyber glasses": the key of twitch-drops-items.json
export const dropKey = (name) => name.replace(/\((?!Unique\)|Heroic\))[^)]*\)/gi, "").replace(/\s+/g, " ").trim().toLowerCase();

export function dropReward(items, reward) {
  const entry = items[dropKey(reward.name)];
  const code = getLocale();
  const name = entry?.names?.[DROP_ITEM_LOCALES.includes(code) ? code : "en"] ?? entry?.names?.en ?? reward.name.replace(/\s*\(Bound\)\s*$/i, "");
  // a chest lists what it holds (from the game's files): "Resurrection Spiritstone ×15, Battle Enhance Scroll ×10, ..."
  const contents = (entry?.contains ?? []).map(([key, qty]) => {
    const inner = items[key];
    const innerName = inner?.names?.[DROP_ITEM_LOCALES.includes(code) ? code : "en"] ?? inner?.names?.en ?? key;
    return qty > 1 ? `${innerName} ×${qty.toLocaleString(code === "de" ? "de-DE" : "en-US")}` : innerName;
  });
  return { name: reward.qty > 1 ? `${name} ×${reward.qty.toLocaleString(code === "de" ? "de-DE" : "en-US")}` : name, icon: entry?.icon ?? null, contents };
}

export async function renderTwitchDrops() {
  const code = getLocale();
  const L = TWITCH_DROPS_TEXT[code] ?? TWITCH_DROPS_TEXT.en;
  const loc = LOCALES.find((x) => x.code === code)?.intl ?? "en-US";
  const num = (n) => n.toLocaleString(loc);
  const hours = (m) => (m < 60 ? `${m} ${L.min}` : `${m / 60} ${L.hour}`);
  setBreadcrumb([link(t("breadcrumb.home"), "/"), L.title]);
  showLoading(L.loading);
  const [data, items] = await Promise.all([fetchJson("/api/twitch-drops"), fetchJson("/twitch-drops-items.json")]);
  const now = Date.now();
  const stateOf = (c) => (!c.startAt ? "upcoming" : Date.parse(c.startAt) > now ? "upcoming" : c.endAt && Date.parse(c.endAt) > now ? "live" : c.endAt ? "ended" : "live");
  const fmt = (iso) => new Intl.DateTimeFormat(loc, { dateStyle: "medium", timeStyle: "short" }).format(new Date(iso));
  const fmtDay = (iso) => new Intl.DateTimeFormat(loc, { dateStyle: "medium", timeZone: "America/Los_Angeles" }).format(new Date(iso));
  const left = (iso) => { const ms = Math.max(0, Date.parse(iso) - now); return [Math.floor(ms / 86400000), Math.floor((ms % 86400000) / 3600000)]; };

  const campaignCard = (c, state) => {
    const last = c.rewards[c.rewards.length - 1];
    let period = L.dateTbd;
    if (c.startAt && c.endAt) {
      period = c.dateOnly ? `${L.days}: ${fmtDay(c.startAt)} – ${fmtDay(new Date(Date.parse(c.endAt) - 60000))}` : `${L.period}: ${fmt(c.startAt)} – ${fmt(c.endAt)}`;
    }
    return el("article", { className: `td-campaign td-campaign--${state}` }, [
      el("header", { className: "td-head" }, [
        el("div", {}, [
          el("h3", {}, [c.name, c.part ? ` · ${L.part(c.part)}` : "", " ", el("span", { className: `td-badge td-badge--${state}`, textContent: L[state] })]),
          el("p", { className: "td-period", textContent: period }),
          ...(state === "live" && c.endAt ? [el("p", { className: "td-countdown", textContent: L.endsIn(...left(c.endAt)) })] : []),
          ...(state === "upcoming" && c.startAt ? [el("p", { className: "td-countdown", textContent: L.startsIn(...left(c.startAt)) })] : []),
          el("p", { className: "stat-sub", textContent: L.total(last.minutes / 60) }),
        ]),
      ]),
      el("ul", { className: "td-drops" }, c.rewards.map((r) => {
        const { name, icon, contents } = dropReward(items, r);
        return el("li", { className: "td-drop" }, [
          icon ? el("img", { className: "td-drop-icon", src: `/${icon}`, alt: "", width: 64, height: 64, loading: "lazy" }) : el("span", { className: "td-drop-icon td-drop-icon--blank", "aria-hidden": "true" }),
          el("span", { className: "td-drop-name", textContent: name }),
          ...(contents.length ? [el("span", { className: "td-drop-contains", textContent: `${L.contains}: ${contents.join(", ")}` })] : []),
          el("span", { className: "td-drop-time", textContent: hours(r.minutes) }),
        ]);
      })),
    ]);
  };

  const sorted = data.campaigns.map((c) => [c, stateOf(c)]);
  const current = sorted.filter(([, s]) => s !== "ended").reverse(); // newest start first, like the past ones
  const past = sorted.filter(([, s]) => s === "ended").reverse();
  const liveBlock = data.live
    ? el("section", { className: "td-live" }, [
        el("p", { className: "td-live-head", textContent: data.live.streams ? L.liveNow(num(data.live.streams), num(data.live.viewers)) : L.liveNone }),
        ...(data.live.channels.length ? [el("ul", { className: "td-live-list" }, data.live.channels.map((ch) =>
          el("li", {}, [el("a", { href: `https://www.twitch.tv/${encodeURIComponent(ch.login)}`, target: "_blank", rel: "noopener", textContent: ch.name }), el("span", { className: "stat-sub", textContent: ` ${num(ch.viewers)}` })])))] : []),
      ])
    : null;

  app.replaceChildren(
    el("h2", { textContent: L.title }),
    el("p", { className: "stat-sub", textContent: L.intro }),
    el("p", { className: "td-links" }, [
      el("a", { className: "td-link td-link--primary", href: "https://www.twitch.tv/directory/category/aion-2", target: "_blank", rel: "noopener", textContent: `${L.watchLink} ↗` }),
      el("a", { className: "td-link", href: "https://www.twitch.tv/drops/inventory", target: "_blank", rel: "noopener", textContent: `${L.inventoryLink} ↗` }),
      el("a", { className: "td-link", href: "https://id.plaync.com/account/connect/twitch?appGroupCode=aion2global", target: "_blank", rel: "noopener", textContent: `${L.linkAccount} ↗` }),
    ]),
    ...(liveBlock ? [liveBlock] : []),
    ...(data.claimBy ? [el("p", { className: "stat-sub", textContent: `${L.claimBy} ${fmt(data.claimBy)}.` })] : []),
    ...(sorted.length === 0 ? [el("p", { className: "empty", textContent: L.empty })] : []),
    ...current.map(([c, s]) => campaignCard(c, s)),
    el("section", { className: "td-how" }, [
      el("h3", { textContent: L.howTitle }),
      el("ol", {}, L.how.map((x) => el("li", { textContent: x }))),
      el("p", { className: "stat-sub", textContent: L.globalOnly }),
    ]),
    ...(past.length ? [el("h3", { textContent: L.pastTitle }), ...past.map(([c, s]) => campaignCard(c, s))] : []),
    el("p", { className: "stat-sub", textContent: `${L.footer} ${data.checkedAt ? fmt(data.checkedAt) : "–"}` }),
  );
}
