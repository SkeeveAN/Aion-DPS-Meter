import { getLocale, t } from "../i18n.js";
import { ARTICLE, ARTICLE_DE, articleSegments, flowStep } from "../article-data.js";
import { GUIDE_ASOF, GUIDE_FAQ, GUIDE_OSS, GUIDE_ROWS, GUIDE_STRONG, GUIDE_TABLES, GUIDE_WEAK, GUIDE_WHAT } from "../guide-data.js";
import { SITE_TITLE, app, el, link, setBreadcrumb, setTitle } from "../app-common.js";


// /how-it-works: the technical article (article-data.js), English, German and the other site languages (article-i18n/).
export async function renderArticle() {
  const locale = getLocale();
  let ARTICLE_TEXT = locale === "de" ? ARTICLE_DE : ARTICLE;
  if (locale !== "de" && locale !== "en") {
    // the other languages sit in a file each (article-i18n/), loaded only when that language is open; a missing one stays English
    const translated = await import(`../article-i18n/${locale}.js${new URL(import.meta.url).search}`).then((m) => m.default, () => null);
    if (translated) ARTICLE_TEXT = { ...ARTICLE, ...translated };
  }
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("footer.howItWorks")]);
  setTitle(`${ARTICLE_TEXT.title} – ${SITE_TITLE}`);
  const inline = (text) => articleSegments(text).map((s) => (s.href ? link(s.text, s.href) : s.bold ? el("strong", { textContent: s.text }) : document.createTextNode(s.text)));
  const block = ([type, value]) => {
    if (type === "h2") return el("h2", { textContent: value });
    if (type === "ul" || type === "ol") return el(type, { className: "guide-list" }, value.map((item) => el("li", {}, inline(item))));
    if (type === "flow") {
      // the arrow belongs to the step before it, so a line never starts with one when the row wraps
      const steps = value.steps.map(flowStep).map((step, i, all) => el("div", { className: "article-flow-item", role: "listitem" }, [
        el("div", { className: `article-flow-step ${step.kind}`, textContent: step.text }),
        ...(i < all.length - 1 ? [el("span", { className: "article-flow-arrow", textContent: "→", "aria-hidden": "true" })] : []),
      ]));
      return el("figure", { className: "article-flow" }, [el("div", { className: "article-flow-steps", role: "list" }, steps), el("figcaption", { textContent: value.caption })]);
    }
    return el("p", { className: type === "lead" ? "guide-intro" : "" }, inline(value));
  };
  const [lead, ...rest] = ARTICLE_TEXT.blocks;
  app.replaceChildren(el("div", { className: "guide-page article-page" }, [el("h1", { textContent: ARTICLE_TEXT.title }), block(lead), el("div", { className: "article-columns" }, rest.map(block))]));
}


// /aion-2-dps-meter: what the meter does, how to install it and a comparison with other AION 2 meters. The tables come from
// guide-data.js, the same data the server writes into the page for crawlers.
export function renderGuide() {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("guide.breadcrumb")]);
  setTitle(`${t("guide.title")} – ${SITE_TITLE}`);
  const cellText = (value) => (value.startsWith("$") ? t(`guide.c.${value.slice(1)}`) : value);
  const cellClass = (value) => (value === "$yes" ? "guide-yes" : value === "$no" ? "guide-no" : value === "$na" ? "guide-na" : "");
  const list = (keys, prefix) => el("ul", { className: "guide-list" }, keys.map((k) => el("li", { textContent: t(`${prefix}.${k}`) })));
  const table = (spec) => el("div", { className: "guide-table-wrap" }, [
    el("h3", { textContent: t(`guide.t.${spec.id}`) }),
    el("table", { className: "guide-table" }, [
      el("thead", {}, [el("tr", {}, [
        el("th", { scope: "col", textContent: t("guide.rowHead") }),
        ...spec.columns.map((c) => el("th", { scope: "col", className: c.ours ? "guide-ours" : "" }, [
          c.url ? el("a", { href: c.url, target: "_blank", rel: "noopener", textContent: c.name }) : document.createTextNode(c.name),
        ])),
      ])]),
      el("tbody", {}, GUIDE_ROWS.map((row) => el("tr", {}, [
        el("th", { scope: "row", textContent: t(`guide.r.${row}`) }),
        ...spec.columns.map((c) => el("td", { className: `${c.ours ? "guide-ours " : ""}${cellClass(c.cells[row])}`.trim(), textContent: cellText(c.cells[row]) })),
      ]))),
    ]),
  ]);
  app.replaceChildren(el("div", { className: "guide-page" }, [
    el("h1", { textContent: t("guide.title") }),
    el("p", { className: "guide-intro", textContent: t("guide.intro") }),
    el("p", {}, [link(t("guide.download"), "/download", "btn btn-gold"), " ", link(t("guide.allFeatures"), "/features", "btn btn-ghost")]),
    el("h2", { textContent: t("guide.h.what") }), list(GUIDE_WHAT, "guide.what"),
    el("h2", { textContent: t("guide.h.install") }),
    el("p", {}, [`${t("guide.installShort")} `, link(t("guide.download"), "/download")]),
    el("p", { textContent: t("guide.installNote") }),
    el("h2", { textContent: t("guide.h.measure") }),
    ...["p1", "p2", "p3"].map((k) => el("p", { textContent: t(`guide.measure.${k}`) })),
    el("h2", { textContent: t("guide.h.compare") }),
    el("p", { className: "guide-intro", textContent: t("guide.compare.intro", { date: GUIDE_ASOF }) }),
    el("p", { className: "guide-intro", textContent: t("guide.compare.order") }),
    ...GUIDE_TABLES.map(table),
    el("p", { textContent: t("guide.lago") }),
    el("p", { textContent: t("guide.rdpsWhy") }),
    el("p", { textContent: t("guide.also") }),
    el("h2", { textContent: t("guide.h.weak") }), list(GUIDE_WEAK, "guide.weak"),
    el("h2", { textContent: t("guide.h.strong") }), list(GUIDE_STRONG, "guide.strong"),
    el("h2", { textContent: t("guide.h.oss") }), list(GUIDE_OSS, "guide.oss"),
    el("h2", { textContent: t("guide.h.faq") }),
    ...GUIDE_FAQ.flatMap((k) => [el("h3", { textContent: t(`guide.faq.${k}.q`) }), el("p", { textContent: t(`guide.faq.${k}.a`) })]),
  ]));
}
