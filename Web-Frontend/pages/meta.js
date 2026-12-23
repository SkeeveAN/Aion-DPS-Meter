import { formatDay, formatNumber, t } from "../i18n.js";
import { app, classIcon, classLabel, displayName, el, fetchJson, gp, iconLabel, link, setBreadcrumb, showLoading } from "../app-common.js";
import { modeLabel } from "./shared.js";

// The weekly class meta: the median and the top-tenth iDPS per boss and class, always with the number of runs (n) beside it (Backend/src/classMeta.ts).
// Two views: /meta lists the bosses that had counted fights in a week, /meta/<boss> shows that boss's classes. Both take ?week=2026-W49; the boss page also ?mode=.
// Nothing here ranks classes: below the minimum number of runs a class shows its n and the words "too little data", never a figure.

const pct = (share) => `${share >= 0 ? "+" : "−"}${Math.abs(Math.round(share * 100))} %`;

function hrefWith(path, week, mode) {
  const query = new URLSearchParams();
  if (week) query.set("week", week);
  if (mode) query.set("mode", mode);
  const text = query.toString();
  return gp(text ? `${path}?${text}` : path);
}

/** "Week 49" with its days, as "30 Nov 2026 – 6 Dec 2026"; the dates are plain days, so they stay the same in every time zone. */
function weekHeading(week, current) {
  return el("div", { className: "meta-week" }, [
    el("h2", { className: "meta-week-title" }, [t("meta.week", { week: week.week }), el("span", { className: "meta-year", textContent: ` · ${week.year}` })]),
    el("span", { className: "meta-range", textContent: t("meta.range", { from: formatDay(week.from), to: formatDay(week.to) }) }),
    week.key === current ? el("span", { className: "meta-running", textContent: t("meta.running") }) : null,
  ].filter(Boolean));
}

/** Previous and next week: plain links, so the address always says which week is shown. */
function weekNav(data, path, mode) {
  const step = (week, label, className) =>
    week
      ? el("a", { className: `mode-chip ${className}`, href: hrefWith(path, week.key, mode), rel: className === "meta-prev" ? "prev" : "next" }, [label, el("small", { textContent: t("meta.week", { week: week.week }) })])
      : el("span", { className: `mode-chip disabled ${className}`, "aria-disabled": "true", textContent: label });
  return el("nav", { className: "mode-chips meta-nav", "aria-label": t("meta.weekNav") }, [step(data.previousWeek, `‹ ${t("meta.prev")}`, "meta-prev"), step(data.nextWeek, `${t("meta.next")} ›`, "meta-next")]);
}

function method() {
  return el("section", { className: "meta-method" }, [
    el("h2", { textContent: t("meta.methodTitle") }),
    el("ul", {}, ["meta.method1", "meta.method2", "meta.method3"].map((key) => el("li", { textContent: t(key, { min: 10 }) }))),
  ]);
}

const head = (labels) => el("thead", {}, [el("tr", {}, labels.map((text, i) => el("th", { scope: "col", className: i > 0 ? "num" : "", textContent: text })))]);

/** /meta: the bosses of one week. */
export async function renderMeta(params = new URLSearchParams()) {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("meta.title")]);
  showLoading(t("meta.loading"));
  const data = await fetchJson(`/api/class-meta${params.get("week") ? `?week=${encodeURIComponent(params.get("week"))}` : ""}`);
  const title = el("h1", { className: "page-title", textContent: t("meta.title") });
  const intro = el("div", { className: "meta-intro" }, [el("p", { textContent: t("meta.intro") }), el("p", { className: "meta-note", textContent: t("meta.notRanking") })]);
  if (!data.week) {
    app.replaceChildren(title, intro, el("p", { className: "empty", textContent: t("meta.noData") }), method());
    return;
  }
  setBreadcrumb([link(t("breadcrumb.home"), "/"), `${t("meta.title")} · ${t("meta.week", { week: data.week.week })}`]);
  const rows = data.bosses.map((b) =>
    el("tr", {}, [
      el("th", { scope: "row" }, [el("a", { href: hrefWith(`/meta/${b.slug}`, data.week.key), textContent: displayName(b) }), el("small", { className: "meta-instance", textContent: displayName({ name: b.instanceName, nameEn: b.instanceNameEn }) })]),
      el("td", { className: "num", textContent: formatNumber(b.fights) }),
      el("td", { className: "num", textContent: formatNumber(b.rows) }),
      el("td", { className: "num", textContent: t("meta.classesOf", { n: b.withFigures, total: b.classes }) }),
    ]),
  );
  const table =
    rows.length === 0
      ? el("p", { className: "empty", textContent: t("meta.emptyWeek") })
      : el("table", { className: "ranked-table compact meta-table" }, [
          el("caption", { className: "sr-only", textContent: t("meta.digestCaption", { week: data.week.week }) }),
          head([t("meta.colBoss"), t("meta.colFights"), t("meta.colRows"), t("meta.colClasses")]),
          el("tbody", {}, rows),
        ]);
  app.replaceChildren(title, intro, weekHeading(data.week, data.currentWeek), weekNav(data, "/meta", null), table, method());
}

/** /meta/<boss>: the classes of one boss in one week. */
export async function renderMetaBoss(slug, params = new URLSearchParams()) {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), link(t("meta.title"), gp("/meta")), slug]);
  showLoading(t("meta.loading"));
  const query = new URLSearchParams();
  if (params.get("week")) query.set("week", params.get("week"));
  if (params.get("mode")) query.set("mode", params.get("mode"));
  const data = await fetchJson(`/api/class-meta/${encodeURIComponent(slug)}${query.toString() ? `?${query}` : ""}`);
  const name = displayName(data.boss);
  const path = `/meta/${data.boss.slug}`;
  const mode = data.mode === null ? "" : data.mode || "unknown";
  setBreadcrumb([link(t("breadcrumb.home"), "/"), link(t("meta.title"), hrefWith("/meta", data.week?.key)), `${name} · ${t("meta.title")}`]);
  const title = el("h1", { className: "page-title", textContent: t("meta.bossTitle", { boss: name }) });
  const sub = el("p", { className: "meta-intro meta-note", textContent: displayName({ name: data.boss.instanceName, nameEn: data.boss.instanceNameEn }) });
  const links = el("p", { className: "meta-links" }, [
    link(t("meta.allBosses"), hrefWith("/meta", data.week?.key)),
    " · ",
    link(t("meta.openRanking"), gp(`/bosses/${data.boss.slug}`)),
    " · ",
    link(t("meta.openStats"), gp(`/bosses/${data.boss.slug}/statistics`)),
  ]);
  if (!data.week) {
    app.replaceChildren(title, sub, links, el("p", { className: "empty", textContent: t("meta.noData") }), method());
    return;
  }
  const modeChips =
    data.modes.length > 1 || (data.modes.length === 1 && data.modes[0].mode !== "")
      ? el("nav", { className: "mode-chips", "aria-label": t("mode.heading") }, [
          el("span", { textContent: t("mode.heading") }),
          el("a", { className: `mode-chip${data.mode === null ? " active" : ""}`, href: hrefWith(path, data.week.key, null), textContent: t("mode.all") }),
          ...data.modes.map((m) => el("a", { className: `mode-chip${data.mode === m.mode ? " active" : ""}`, href: hrefWith(path, data.week.key, m.mode || "unknown") }, [modeLabel(m.mode), el("small", { textContent: String(m.fights) })])),
        ])
      : null;

  const cells = (c) => {
    if (!c.enough) {
      return [el("td", { className: "meta-few", colSpan: 3, title: t("meta.tooLittleTitle", { min: data.minRuns }), textContent: t("meta.tooLittle") })];
    }
    const change =
      c.change !== null
        ? [el("span", { className: "meta-change", textContent: pct(c.change) }), el("small", { textContent: t("meta.prevN", { n: formatNumber(c.previous.n) }) })]
        : [el("span", { className: "meta-nochange", title: t("meta.noCompareTitle", { min: data.minRuns }), textContent: t("meta.noCompare") }), ...(c.previous ? [el("small", { textContent: t("meta.prevN", { n: formatNumber(c.previous.n) }) })] : [])];
    return [el("td", { className: "num", textContent: formatNumber(c.median) }), el("td", { className: "num", textContent: formatNumber(c.top) }), el("td", { className: "num meta-change-cell" }, change)];
  };
  const rows = data.classes.map((c) => el("tr", { className: c.enough ? "" : "meta-row-few" }, [el("th", { scope: "row" }, [iconLabel(classIcon(c.className), classLabel(c.className))]), el("td", { className: "num", textContent: formatNumber(c.n) }), ...cells(c)]));
  const body =
    rows.length === 0
      ? el("p", { className: "empty", textContent: t("meta.emptyWeek") })
      : el("table", { className: "ranked-table compact meta-table" }, [
          el("caption", { className: "sr-only", textContent: t("meta.bossCaption", { boss: name, week: data.week.week }) }),
          head([t("meta.colClass"), t("meta.colN"), t("meta.colMedian"), t("meta.colTop"), t("meta.colChange")]),
          el("tbody", {}, rows),
        ]);
  const mixed = data.mode === null && data.modes.length > 1 ? el("p", { className: "meta-note", textContent: t("meta.mixedSteps") }) : null;
  const summary = rows.length === 0 ? null : el("p", { className: "meta-note", textContent: t("meta.summary", { fights: formatNumber(data.fights), rows: formatNumber(data.rows) }) });
  app.replaceChildren(title, sub, links, weekHeading(data.week, data.currentWeek), weekNav(data, path, mode), ...(modeChips ? [modeChips] : []), ...(summary ? [summary] : []), ...(mixed ? [mixed] : []), body, method());
}
