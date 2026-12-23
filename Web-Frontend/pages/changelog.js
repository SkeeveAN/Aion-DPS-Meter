import { getLocale, t } from "../i18n.js";
import { CHANGELOG_TEXT, PRE_VERSION } from "./shared.js";
import { app, el, fetchJson, link, setBreadcrumb, showLoading } from "../app-common.js";

export async function renderChangelog() {
  const lang = getLocale() === "de" ? "de" : "en";
  const L = CHANGELOG_TEXT[lang];
  setBreadcrumb([link(t("breadcrumb.home"), "/"), L.title]);
  showLoading(L.loading);
  // The page opens with the newest groups only (about 13 kB instead of the whole 500 kB file); older ones come with the button below.
  const FIRST = 3;
  const MORE = 10;
  const page = (offset, limit) => fetchJson(`/api/site-changelog?offset=${offset}&limit=${limit}&lang=${lang}`);
  const first = await page(0, FIRST);
  const fmt = (d) => new Date(`${d}T00:00:00`).toLocaleDateString(lang === "de" ? "de-DE" : "en-GB", { year: "numeric", month: "short", day: "numeric" });
  const sections = (data, openFirst) => data.groups.map(({ minor, releases: list }, i) => {
    const german = data.german;
    const first = list[list.length - 1];
    const last = list[0];
    const pre = minor === PRE_VERSION;
    const span = `${fmt(first.date)}${first.date === last.date ? "" : ` – ${fmt(last.date)}`}`;
    return el("details", { className: "changelog-group", open: openFirst && i === 0 }, [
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
  const holder = el("div", { className: "changelog-groups" }, sections(first, true));
  let loaded = first.groups.length;
  const more = el("button", { type: "button", className: "btn btn-ghost changelog-more", textContent: L.older, onclick: async () => {
    more.disabled = true;
    more.textContent = L.loadingMore;
    try {
      const next = await page(loaded, MORE);
      holder.append(...sections(next, false));
      loaded += next.groups.length;
      if (loaded >= next.total) more.remove();
      else { more.disabled = false; more.textContent = L.older; }
    } catch {
      more.disabled = false;
      more.textContent = L.older;
    }
  } });
  app.replaceChildren(el("h2", { textContent: L.title }), el("p", { className: "download-meta" }, [L.intro, link(L.download, "/download")]), holder, ...(loaded < first.total ? [more] : []));
}
