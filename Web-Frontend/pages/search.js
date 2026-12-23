import { t } from "../i18n.js";
import { app, classIcon, classLabel, classMeta, el, factionIcon, fetchJson, gameCrumbs, gp, navigate, serverLabel, setBreadcrumb, showLoading } from "../app-common.js";


export async function renderSearchResults(query) {
  setBreadcrumb([...gameCrumbs(), t("breadcrumb.search", { query })]);
  showLoading(t("loading.search"));

  // Every server at once; each hit says which server it is from (two servers can each have a
  // player of the same name).
  // Our own players of exactly that name come first; the NC search (below) adds every character whose name contains the text, ours among them.
  const results = await fetchJson(`/api/players/search?${new URLSearchParams({ q: query })}`);

  // One list of cards: our own players first (a click opens the profile), then the characters NCSoft lists that we do not hold yet
  // (a click fetches the character from NCSoft). The NC search takes a few seconds, so it is asked after the page is up.
  const list = el("div", { className: "nc-list" }, results.map((p) => searchCard(p, { href: gp(`/players/${p.slug ?? p.id}`) })));
  const head = el("h2", { textContent: results.length > 0 ? t("search.multipleResultsHeading") : t("search.ncHeading") });
  const note = el("p", { className: "empty", textContent: t("search.ncSearching") });
  const status = el("p", { className: "empty", textContent: "" });
  app.replaceChildren(head, list, note, status);
  addNcCards({ list, head, note, status, query, local: results });
}


export const SEARCH_ICONS = {
  chevron: '<svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M9 5l7 7-7 7"/></svg>',
};


/** One result card: portrait, name with the faction sign, class and level, the server (always) and an arrow. A link for our own players, a button for NC's characters. */
export function searchCard(c, { href, portrait }) {
  const faction = c.faction === "Elyos" || c.faction === "Asmodian" ? c.faction : null;
  const avatar = el("span", { className: "nc-avatar" });
  const src = portrait ?? c.portraitUrl;
  if (src) {
    // eager: the pictures of a short list are wanted at once, not when the reader scrolls
    const img = el("img", { alt: "", decoding: "async", src });
    img.addEventListener("error", () => img.remove());
    avatar.append(img);
  }
  const level = c.level > 0 ? `${t("profile.levelAbbr")} ${c.level}` : null;
  // the faction has its own emblem (the same as on the profile), no sun or moon stands in for it
  const mark = faction ? factionIcon(faction) : null;
  if (mark) {
    mark.title = faction;
    mark.alt = faction;
  }
  const classMark = c.className ? classIcon(c.className) : null;
  // a short list is looked at at once: its emblems are not loaded lazily
  for (const img of [mark, classMark]) {
    if (img instanceof HTMLImageElement) {
      img.loading = "eager";
    }
  }
  const classColor = c.className ? classMeta(c.className).color : "inherit";
  const children = [
    avatar,
    el("span", { className: "nc-main" }, [
      el("span", { className: "nc-name" }, [
        el("span", { className: "nc-name-text", textContent: c.name }),
        ...(level ? [el("span", { className: "nc-level", textContent: level })] : []),
      ]),
      ...(c.className ? [el("span", { className: "nc-classline", style: `color: ${classColor};` }, [classMark, el("span", { textContent: classLabel(c.className) })])] : []),
      el("span", { className: "nc-sub" }, [
        ...(mark ? [mark] : []),
        ...serverLabel(c.serverName ?? "").split(" - ").filter(Boolean).map((part) => el("span", { textContent: part })),
        ...(c.guild ? [el("span", { className: "nc-guild", textContent: c.guild })] : []),
      ]),
    ]),
    el("span", { className: "nc-chevron", innerHTML: SEARCH_ICONS.chevron }),
  ];
  const card = href ? el("a", { className: "nc-candidate", href }, children) : el("button", { type: "button", className: "nc-candidate" }, children);
  if (faction) {
    card.classList.add(faction === "Elyos" ? "elyos" : "asmodian");
  }
  return card;
}


/** Asks for the characters NCSoft lists that we do not hold and adds them to the list of cards; a click fetches the character from NCSoft, files it and opens its profile. */
export async function addNcCards({ list, head, note, status, query, local }) {
  const haveLocal = local.length > 0;
  const localCount = local.length;
  // exactly one player and nothing else to choose from: his profile, as before the NC search existed
  const openOnly = () => navigate(gp(`/players/${local[0].slug ?? local[0].id}`), { replace: true });
  const say = (text) => (note.textContent = text);
  let answer;
  try {
    answer = await fetchJson(`/api/players/nc-search?${new URLSearchParams({ q: query })}`);
  } catch (error) {
    if (list.isConnected && localCount === 1) {
      openOnly();
      return;
    }
    if (list.isConnected) {
      // nothing local and NCSoft not reachable: the plain "not found" would claim more than we know
      say(String(error?.message).startsWith("503") ? t("search.ncBusy") : haveLocal ? t("search.ncFailed") : `${t("search.noResults", { query })} ${t("search.ncFailed")}`);
    }
    return;
  }
  if (!list.isConnected) {
    return;
  }
  const localIds = new Set(local.map((p) => p.id));
  // the exact players above are not listed twice
  const candidates = (answer.candidates ?? []).filter((c) => !(c.known && localIds.has(c.known.id)));
  if (candidates.length === 0 && localCount === 1) {
    openOnly();
    return;
  }
  if (candidates.length === 0) {
    note.textContent = "";
    if (!haveLocal) {
      say(answer.incomplete ? `${t("search.noResults", { query })} ${t("search.ncIncomplete")}` : t("search.noResults", { query }));
    } else if (answer.incomplete) {
      say(t("search.ncIncomplete"));
    }
    return;
  }
  const buttons = [];
  for (const c of candidates) {
    const portrait = c.known?.portraitUrl ?? (c.hasPortrait ? `/api/players/nc-portrait?${new URLSearchParams({ serverId: String(c.serverId), name: c.name })}` : null);
    if (c.known) {
      // a player we hold: his profile opens, nothing is fetched
      list.append(searchCard(c, { href: gp(`/players/${c.known.slug ?? c.known.id}`), portrait }));
      continue;
    }
    const button = searchCard(c, { portrait });
    button.addEventListener("click", async () => {
      buttons.forEach((b) => (b.disabled = true));
      status.textContent = t("search.ncAdding", { name: c.name });
      try {
        const res = await fetch("/api/players/nc-add", { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify({ name: c.name, serverId: c.serverId }) });
        if (!res.ok) {
          throw new Error(String(res.status));
        }
        const added = await res.json();
        navigate(gp(`/players/${added.slug ?? added.id}`));
      } catch (error) {
        status.textContent = error?.message === "503" ? t("search.ncBusy") : t("search.ncAddFailed");
        buttons.forEach((b) => (b.disabled = false));
      }
    });
    buttons.push(button);
  }
  list.append(...buttons);
  head.textContent = `${t("search.multipleResultsHeading")} (${localCount + candidates.length})`;
  note.textContent = answer.incomplete ? `${t("search.ncHint")} ${t("search.ncIncomplete")}` : t("search.ncHint");
}
