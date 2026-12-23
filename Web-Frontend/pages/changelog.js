import { getLocale, t } from "../i18n.js";
import { CHANGELOG_TEXT, PRE_VERSION } from "./shared.js";
import { app, el, fetchJson, link, setBreadcrumb, showLoading } from "../app-common.js";

export async function renderChangelog() {
  const lang = getLocale() === "de" ? "de" : "en";
  const L = CHANGELOG_TEXT[lang];
  setBreadcrumb([link(t("breadcrumb.home"), "/"), L.title]);
  showLoading(L.loading);
  const [releases, german] = await Promise.all([
    fetchJson("/changelog.json"),
    lang === "de" ? fetchJson("/changelog.de.json").catch(() => ({})) : Promise.resolve({}),
  ]);
  const groups = new Map();
  for (const r of releases) {
    const minor = r.version === "Unreleased" || r.version === PRE_VERSION ? r.version : `${r.version.split(".").slice(0, 2).join(".")}.x`;
    if (!groups.has(minor)) {
      groups.set(minor, []);
    }
    groups.get(minor).push(r);
  }
  const fmt = (d) => new Date(`${d}T00:00:00`).toLocaleDateString(lang === "de" ? "de-DE" : "en-GB", { year: "numeric", month: "short", day: "numeric" });
  const sections = [...groups].map(([minor, list], i) => {
    const first = list[list.length - 1];
    const last = list[0];
    const pre = minor === PRE_VERSION;
    const span = `${fmt(first.date)}${first.date === last.date ? "" : ` – ${fmt(last.date)}`}`;
    return el("details", { className: "changelog-group", open: i === 0 }, [
      el("summary", {}, [
        el("strong", { textContent: pre ? L.before : minor === "Unreleased" ? L.unreleased : minor }),
        el("span", { className: "changelog-range", textContent: pre
          ? `${L.preNote} · ${L.days(list.length)} · ${span}`
          : minor === "Unreleased"
            ? L.changes(list[0].items.length)
            : `${L.releases(list.length)} · ${span}` }),
      ]),
      el("ul", { className: "changelog-list" }, list.flatMap((r) => r.items.map((item, n) => el("li", {}, [
        el("span", { className: "changelog-version", textContent: n === 0 && r.version !== "Unreleased" && !pre ? r.version : "" }),
        el("span", { className: "changelog-date", textContent: n === 0 && r.version !== "Unreleased" ? fmt(r.date) : "" }),
        el("span", { className: "changelog-text" }, [
          ...item.areas.map((a) => el("span", { className: `changelog-tag changelog-tag--${a.toLowerCase()}`, textContent: L.areas[a] ?? a })),
          (german[item.text] ?? item.text).replace(/^./, (c) => c.toUpperCase()),
        ]),
      ])))),
    ]);
  });
  app.replaceChildren(el("h2", { textContent: L.title }), el("p", { className: "download-meta" }, [L.intro, link(L.download, "/download")]), ...sections);
}
