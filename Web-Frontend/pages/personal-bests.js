import { formatDay, formatNumber, intlTag, t, translateGameName } from "../i18n.js";
import { classIcon, classLabel, diffPill, displayName, el, fetchJson, seasonBadge } from "../app-common.js";
import { participantHref } from "./shared.js";

// The "Personal bests" tab of the player page: for each boss and difficulty step the player's best fight (iDPS = damage over the time from the first to
// the last hit, pauses included), the fight with the most damage, the latest fights as a small trace, and where the best iDPS stands among the same class
// on that boss (median and top tenth of the players' bests). The server sends the class figures only from 10 players on; below that the card says so.
const CARDS_PER_PAGE = 24;

const compact = () => new Intl.NumberFormat(intlTag(), { notation: "compact", maximumFractionDigits: 2 });

function duration(seconds) {
  const s = Math.round(seconds);
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, "0")}`;
}

// The latest fights as a line (SVG, no library). The reader gets the numbers as text, the picture itself is decoration.
export function sparkline(trace) {
  if (trace.length < 2) {
    return null;
  }
  const values = trace.map((p) => p[2]);
  const lo = Math.min(...values);
  const hi = Math.max(...values);
  const w = 120;
  const h = 30;
  const pad = 3;
  const x = (i) => pad + (i * (w - 2 * pad)) / (values.length - 1);
  const y = (v) => (hi === lo ? h / 2 : h - pad - ((v - lo) * (h - 2 * pad)) / (hi - lo));
  const NS = "http://www.w3.org/2000/svg";
  const svg = document.createElementNS(NS, "svg");
  svg.setAttribute("viewBox", `0 0 ${w} ${h}`);
  svg.setAttribute("class", "pb-trace-svg");
  svg.setAttribute("role", "img");
  svg.setAttribute("aria-label", t("pb.traceLabel", { n: values.length, from: formatNumber(values[0]), to: formatNumber(values.at(-1)), min: formatNumber(lo), max: formatNumber(hi) }));
  const line = document.createElementNS(NS, "polyline");
  line.setAttribute("points", values.map((v, i) => `${x(i).toFixed(1)},${y(v).toFixed(1)}`).join(" "));
  line.setAttribute("class", "pb-trace-line");
  const best = document.createElementNS(NS, "circle");
  const at = values.indexOf(hi);
  best.setAttribute("cx", x(at).toFixed(1));
  best.setAttribute("cy", y(hi).toFixed(1));
  best.setAttribute("r", "2.6");
  best.setAttribute("class", "pb-trace-best");
  const last = document.createElementNS(NS, "circle");
  last.setAttribute("cx", x(values.length - 1).toFixed(1));
  last.setAttribute("cy", y(values.at(-1)).toFixed(1));
  last.setAttribute("r", "2.6");
  last.setAttribute("class", "pb-trace-last");
  svg.append(line, best, last);
  return el("div", { className: "pb-trace" }, [el("span", { className: "pb-label", textContent: t("pb.trace", { n: values.length }) }), svg]);
}

// A scale from 0 to the larger of the player's best and the class's top tenth, with ticks for the class median and top tenth and a dot for the player.
function classScale(stat, own) {
  const top = Math.max(own, stat.top10) * 1.04;
  const pos = (v) => `${Math.min(100, (v / top) * 100).toFixed(1)}%`;
  return el("div", { className: "pb-scale", "aria-hidden": "true" }, [
    el("i", { className: "pb-tick", style: `left:${pos(stat.median)}`, title: `${t("pb.median")}: ${formatNumber(stat.median)}` }),
    el("i", { className: "pb-tick top", style: `left:${pos(stat.top10)}`, title: `${t("pb.top10")}: ${formatNumber(stat.top10)}` }),
    el("i", { className: "pb-own", style: `left:${pos(own)}`, title: `${t("pb.bestIdps")}: ${formatNumber(own)}` }),
  ]);
}

function classBlock(b, minSamples) {
  const stat = b.classStat;
  const cls = el("span", { className: "pb-class" }, [classIcon(stat.className), classLabel(stat.className)]);
  if (stat.median === undefined) {
    return el("div", { className: "pb-compare" }, [
      el("div", { className: "pb-compare-head" }, [cls, el("span", { className: "pb-n", textContent: t("pb.n", { n: stat.n }) })]),
      el("p", { className: "pb-few", textContent: t("pb.tooFew", { n: stat.n, min: minSamples }) }),
    ]);
  }
  const own = b.bestIdps.idps;
  const diff = Math.round((own / stat.median - 1) * 100);
  const verdict = diff === 0 ? t("pb.atMedian") : diff > 0 ? t("pb.aboveMedian", { pct: diff }) : t("pb.belowMedian", { pct: -diff });
  return el("div", { className: "pb-compare" }, [
    el("div", { className: "pb-compare-head" }, [cls, el("span", { className: "pb-n", textContent: t("pb.n", { n: stat.n }) })]),
    classScale(stat, own),
    el("dl", { className: "pb-figures" }, [
      el("div", {}, [el("dt", { textContent: t("pb.median") }), el("dd", { textContent: formatNumber(stat.median) })]),
      el("div", {}, [el("dt", { textContent: t("pb.top10") }), el("dd", { textContent: formatNumber(stat.top10) })]),
      el("div", {}, [el("dt", { textContent: t("pb.rank") }), el("dd", { textContent: t("pb.rankOf", { rank: stat.rank, n: stat.n }) })]),
    ]),
    el("p", { className: `pb-verdict${diff >= 0 ? " up" : ""}`, textContent: verdict }),
  ]);
}

function runFacts(run) {
  return [formatDay(run.startedAt), t("pb.group", { n: run.groupSize }), duration(run.durationSeconds)].join(" · ");
}

function card(b, slug, minSamples) {
  const best = b.bestIdps;
  const kind = [seasonBadge(best), diffPill(b.instanceCategory, b.mode, b.instanceName)].filter((x) => x != null);
  const more = b.bestDamage
    ? el("p", { className: "pb-damage" }, [
        el("span", { className: "pb-label", textContent: t("pb.mostDamage") }),
        el("b", { textContent: ` ${compact().format(b.bestDamage.totalDamage)}` }),
        ` · ${runFacts(b.bestDamage)} `,
        el("a", { href: participantHref(slug, b.bestDamage.participantId), textContent: t("pb.viewRun") }),
      ])
    : null;
  return el("article", { className: "pb-card" }, [
    el("header", { className: "pb-head" }, [
      el("div", {}, [
        el("h3", { className: "pb-boss", textContent: translateGameName(b.bossName) }),
        el("p", { className: "pb-instance" }, [displayName({ name: b.instanceName }), ...kind.flatMap((k) => [" ", k])]),
      ]),
      el("span", { className: "pb-runs", textContent: t("pb.runs", { n: b.runs }) }),
    ]),
    el("div", { className: "pb-best" }, [
      el("span", { className: "pb-label", textContent: t("pb.bestIdps") }),
      el("strong", { className: "pb-value" }, [formatNumber(best.idps), el("small", { textContent: " iDPS" })]),
      el("p", { className: "pb-facts" }, [
        `${runFacts(best)} · ${compact().format(best.totalDamage)} `,
        el("a", { href: participantHref(slug, best.participantId), textContent: t("pb.viewRun") }),
      ]),
    ]),
    classBlock(b, minSamples),
    sparkline(b.trace),
    more,
  ].filter((x) => x != null));
}

/** The tab: loads the figures when it is opened. `kindOf` / `kindLabel` / `kinds` are the run kinds of the runs tab (same filter pills). */
export function renderBestsTab(player, { kindOf, kindLabel, kinds }) {
  const root = el("div", { className: "pb" });
  root.append(el("p", { className: "pb-loading", role: "status", textContent: t("pb.loading") }));
  fetchJson(`/api/players/${player.id}/personal-bests`)
    .then((data) => root.replaceChildren(...draw(data, player, { kindOf, kindLabel, kinds })))
    .catch(() => root.replaceChildren(el("p", { className: "empty", role: "alert", textContent: t("pb.error") })));
  return root;
}

function draw(data, player, { kindOf, kindLabel, kinds }) {
  const all = data.bosses;
  if (all.length === 0) {
    return [el("p", { className: "empty", textContent: t("pb.empty") })];
  }
  const withKind = all.map((b) => ({ b, kind: kindOf(b) }));
  const list = el("div", { className: "pb-grid" });
  const more = el("button", { type: "button", className: "pf-pill run-more" });
  const filters = el("div", { className: "pf-pills run-filters", role: "group", "aria-label": t("pb.filter") });
  let kind = "all";
  let items = [];
  let shown = 0;
  const addCards = () => {
    const from = shown;
    shown = Math.min(items.length, shown + CARDS_PER_PAGE);
    list.append(...items.slice(from, shown).map(({ b }) => card(b, player.slug, data.minSamples)));
    more.hidden = shown >= items.length;
    more.textContent = t("pb.more", { n: items.length - shown });
  };
  const pick = (k) => {
    kind = k;
    buttons.forEach(([id, b]) => b.setAttribute("aria-pressed", String(id === k)));
    items = withKind.filter((x) => kind === "all" || x.kind === kind);
    list.replaceChildren();
    shown = 0;
    addCards();
  };
  const buttons = ["all", ...kinds.filter((k) => withKind.some((x) => x.kind === k))].map((k) => {
    const n = k === "all" ? withKind.length : withKind.filter((x) => x.kind === k).length;
    const b = el("button", { type: "button", className: "pf-pill" }, [k === "all" ? t("runs.all") : kindLabel(k), el("b", { textContent: ` ${n}` })]);
    b.addEventListener("click", () => pick(k));
    return [k, b];
  });
  filters.append(...buttons.map(([, b]) => b));
  more.addEventListener("click", addCards);
  pick(kind);
  return [el("p", { className: "pb-intro", textContent: t("pb.intro", { min: data.minSamples }) }), filters, list, more];
}
