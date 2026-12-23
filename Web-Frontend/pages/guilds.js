import { formatNumber, getLocale, t } from "../i18n.js";
import { app, classIcon, classLabel, classMeta, el, fetchJson, iconLabel, link, regionLabel, serverLabel, setBreadcrumb, showLoading } from "../app-common.js";
import { GUILD_CLASSES, guildUi, profileIcon } from "./shared.js";


export function guildRegionOf(g) {
  const cut = g.serverName.indexOf(" - ");
  return cut >= 0 ? g.serverName.slice(0, cut) : "";
}

export function guildServerOf(g) {
  const cut = g.serverName.indexOf(" - ");
  return serverLabel(cut >= 0 ? g.serverName.slice(cut + 3) : g.serverName);
}

export const factionDot = (faction) => el("span", { className: `faction-dot${faction === "Elyos" ? " elyos" : faction === "Asmodian" ? " asmodian" : ""}` });


export function guildMixBar(g) {
  const total = GUILD_CLASSES.reduce((sum, c) => sum + (g.classes?.[c] ?? 0), 0);
  if (!total) {
    return el("span", { className: "guild-nomix", textContent: t("guild.noClasses") });
  }
  const title = GUILD_CLASSES.filter((c) => g.classes[c]).map((c) => `${classLabel(c)} ${g.classes[c]}`).join(" · ");
  return el("div", { className: "guild-mix", title, role: "img", "aria-label": title },
    GUILD_CLASSES.filter((c) => g.classes[c]).map((c) => el("i", { style: `width:${(g.classes[c] / total) * 100}%;background:${classMeta(c).color}` })));
}


export async function renderGuilds() {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("guild.listTitle")]);
  showLoading(t("loading.search"));
  // Sorted once with one collator (15,000+ legions: a localeCompare with options per comparison took longer than the whole request); the filters keep the order.
  const collator = new Intl.Collator(getLocale(), { sensitivity: "base", numeric: true });
  const guilds = (await fetchJson("/api/guilds")).sort((x, y) => collator.compare(x.name, y.name));
  // Only the first cards are drawn (5,000 cards are 60,000 elements); "Show more" adds the next ones.
  const PAGE_BIG = 48;
  const PAGE_SMALL = 120;
  let bigLimit = PAGE_BIG;
  let smallLimit = PAGE_SMALL;
  const filter = el("input", { type: "search", className: "guild-filter", placeholder: t("guild.filter"), autocomplete: "off", value: guildUi.q, "aria-label": t("guild.filter") });
  const side = el("nav", { className: "guild-servers", "aria-label": t("guild.servers") });
  const main = el("div", { className: "guild-main" });

  const serverKey = (g) => g.serverName;
  const drawSide = () => {
    const regions = new Map();
    for (const g of guilds) {
      const region = guildRegionOf(g);
      const servers = regions.get(region) ?? new Map();
      const entry = servers.get(serverKey(g)) ?? { key: serverKey(g), label: guildServerOf(g), faction: g.faction, count: 0 };
      entry.count += 1;
      servers.set(entry.key, entry);
      regions.set(region, servers);
    }
    const pick = (key, label, count, faction) => el("button", { type: "button", className: "guild-server", "aria-pressed": String(guildUi.server === key),
      onclick: () => { guildUi.server = key; drawSide(); drawMain(true); } }, [factionDot(faction), el("span", { textContent: label }), el("small", { textContent: String(count) })]);
    const nodes = [pick("", t("guild.allServers"), guilds.length, "")];
    for (const [region, servers] of [...regions].sort((x, y) => (x[0] === "" ? 1 : y[0] === "" ? -1 : x[0].localeCompare(y[0])))) {
      const list = [...servers.values()].sort((x, y) => y.count - x.count || x.label.localeCompare(y.label, getLocale()));
      const open = !guildUi.closed.has(region);
      const group = el("div", { className: "guild-group-body", id: `guild-region-${region || "other"}`.replace(/\s+/g, "-"), hidden: !open }, list.map((sv) => pick(sv.key, sv.label, sv.count, sv.faction)));
      nodes.push(
        el("button", { type: "button", className: "guild-region", "aria-expanded": String(open), "aria-controls": group.id,
          onclick: () => { if (guildUi.closed.has(region)) guildUi.closed.delete(region); else guildUi.closed.add(region); drawSide(); } }, [
          el("span", { className: "chev" }),
          el("span", { textContent: region ? regionLabel(region) : t("guild.regionOther") }),
          el("small", { textContent: t("guild.regionStats", { servers: list.length, legions: list.reduce((sum, sv) => sum + sv.count, 0) }) }),
        ]),
        group,
      );
    }
    side.replaceChildren(...nodes);
  };

  const card = (g) => el("a", { className: "guild-card", href: `/legions/${g.slug}` }, [
    el("div", { className: "guild-card-top" }, [el("strong", { textContent: g.name }), el("span", { textContent: t("guild.members", { count: g.memberCount }) })]),
    el("span", { className: "guild-chip" }, [factionDot(g.faction), guildServerOf(g)]),
    guildMixBar(g),
    el("div", { className: "guild-card-foot" }, [el("span", { textContent: t("guild.avgItemLevel") }), el("b", { textContent: g.avgItemLevel ? formatNumber(g.avgItemLevel) : "–" })]),
  ]);

  const more = (drawn, total, step) => (drawn < total
    ? el("button", { type: "button", className: "btn guild-more", textContent: t("guild.more", { count: Math.min(step, total - drawn), left: total - drawn }), onclick: () => { if (step === PAGE_BIG) bigLimit += PAGE_BIG; else smallLimit += PAGE_SMALL; drawMain(false); } })
    : null);

  const drawMain = (reset = true) => {
    if (reset) {
      bigLimit = PAGE_BIG;
      smallLimit = PAGE_SMALL;
    }
    const q = guildUi.q.trim().toLowerCase();
    const shown = guilds.filter((g) => (!q || g.name.toLowerCase().includes(q) || serverLabel(g.serverName).toLowerCase().includes(q)) && (!guildUi.server || g.serverName === guildUi.server));
    const big = shown.filter((g) => g.memberCount >= 3);
    const small = shown.filter((g) => g.memberCount < 3);
    const scope = guildUi.server ? serverLabel(guildUi.server) : t("guild.allServers");
    const legend = el("div", { className: "guild-legend" }, GUILD_CLASSES.map((c) => el("span", {}, [el("i", { style: `background:${classMeta(c).color}` }), classLabel(c)])));
    if (shown.length === 0) {
      main.replaceChildren(filter, el("p", { className: "empty", textContent: t("guild.empty") }));
      return;
    }
    main.replaceChildren(
      filter,
      el("div", { className: "guild-sec" }, [el("h3", { textContent: t("guild.bigHeading", { server: scope }) }), el("span", { textContent: t("guild.bigCount", { count: big.length }) })]),
      legend,
      big.length ? el("div", { className: "guild-cards" }, big.slice(0, bigLimit).map(card)) : el("p", { className: "empty", textContent: t("guild.noBig") }),
      more(bigLimit, big.length, PAGE_BIG),
      el("div", { className: "guild-sec" }, [el("h3", { textContent: t("guild.smallHeading") }), el("span", { textContent: t("guild.smallCount", { count: small.length }) })]),
      el("div", { className: "guild-small" }, small.slice(0, smallLimit).map((g) => el("a", { href: `/legions/${g.slug}` }, [el("span", { textContent: g.name }), el("small", { textContent: `${g.memberCount} · ${guildServerOf(g)}` })]))),
      more(smallLimit, small.length, PAGE_SMALL),
    );
  };
  filter.addEventListener("input", () => {
    guildUi.q = filter.value;
    const at = filter.selectionStart;
    drawMain(true);
    filter.focus();
    filter.setSelectionRange(at, at);
  });
  drawSide();
  drawMain();
  app.replaceChildren(el("h1", { className: "page-title", textContent: t("guild.listTitle") }), el("div", { className: "guild-layout" }, [side, main]));
}


export async function renderGuild(slug) {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), link(t("guild.listTitle"), "/legions"), slug]);
  showLoading(t("loading.search"));
  let data;
  try {
    data = await fetchJson(`/api/guilds/${encodeURIComponent(slug)}`);
  } catch {
    app.replaceChildren(el("p", { className: "empty", textContent: t("guild.notFound") }));
    return;
  }
  const { guild, members } = data;
  setBreadcrumb([link(t("breadcrumb.home"), "/"), link(t("guild.listTitle"), "/legions"), guild.name]);
  // Sortable by a click on the heading: text columns start ascending, number columns descending; a second click reverses.
  const columns = [
    { label: t("guild.player"), text: true, value: (m) => m.name },
    { label: t("guild.class"), text: true, value: (m) => (m.className ? classLabel(m.className) : "") },
    { label: t("guild.level"), value: (m) => m.level },
    { label: t("guild.gearScore"), title: t("guild.gearScoreHint"), value: (m) => m.gearScore },
    { label: t("profile.combatPowerShort"), value: (m) => m.combatPower },
    { label: t("guild.avgItemLevel"), title: t("guild.avgItemLevelHint"), value: (m) => m.avgItemLevel },
    // Odyle energy: the energy now, the part from stones and the energy still lying in items; sorted by the sum.
    { label: t("guild.odyle"), icon: "/images/aion2/odyle-energy.webp", title: t("guild.odyleHint"), value: (m) => (m.odyle ? m.odyle.count + m.odyle.bonus + m.odyle.items : null) },
  ];
  const odyleCell = (o) => {
    if (!o) {
      return el("td", { textContent: "–" });
    }
    return el("td", { className: "odyle-cell" }, [
      String(o.count),
      o.bonus > 0 ? el("span", { className: "odyle-stones", textContent: ` (+${formatNumber(o.bonus)})` }) : null,
      o.items > 0 ? el("span", { className: "odyle-items", textContent: ` (+${formatNumber(o.items)})` }) : null,
      o.complete ? null : el("span", { className: "odyle-stale", title: t("guild.odyleStale"), innerHTML: '<svg viewBox="0 0 24 24" width="15" height="15" aria-hidden="true"><path d="M12 2.5 22.5 21h-21z" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/><path d="M12 9.5v5.5" stroke="currentColor" stroke-width="2" stroke-linecap="round"/><circle cx="12" cy="18" r="1.2" fill="currentColor"/></svg>' }),
    ].filter((x) => x !== null));
  };
  const cells = (m) => [
    el("td", {}, [link(m.name, `/players/${m.slug ?? m.id}`), profileIcon({ ...m, hasProfile: m.profileKind != null, playerId: m.id, playerSlug: m.slug })]),
    el("td", {}, [m.className ? iconLabel(classIcon(m.className), classLabel(m.className)) : ""]),
    el("td", { textContent: m.level ?? "" }),
    el("td", { textContent: m.gearScore ? formatNumber(m.gearScore) : "–" }),
    el("td", { textContent: m.combatPower ? formatNumber(m.combatPower) : "–" }),
    el("td", { textContent: m.avgItemLevel ? formatNumber(m.avgItemLevel) : "–" }),
    odyleCell(m.odyle),
  ];
  let sortIndex = 2;
  let sortDesc = true;
  const tbody = el("tbody", {});
  const headers = columns.map((c, i) => el("th", { className: "sortable", textContent: c.icon ? "" : c.label, title: c.title ?? "", onclick: () => {
    sortDesc = sortIndex === i ? !sortDesc : !c.text;
    sortIndex = i;
    draw();
  } }));
  columns.forEach((c, i) => {
    if (c.icon) {
      headers[i].append(el("img", { className: "odyle-head-icon", src: c.icon, alt: "", width: 20, height: 20 }), ` ${c.label}`);
    }
  });
  function draw() {
    const { value, text } = columns[sortIndex];
    const dir = sortDesc ? -1 : 1;
    const sorted = [...members].sort((x, y) => {
      const a = value(x);
      const b = value(y);
      // Players without a value always sit at the bottom, whichever way it is sorted.
      if ((a == null || a === "") !== (b == null || b === "")) {
        return a == null || a === "" ? 1 : -1;
      }
      const diff = text ? String(a).localeCompare(String(b)) : (a ?? 0) - (b ?? 0);
      return diff * dir || x.name.localeCompare(y.name);
    });
    tbody.replaceChildren(...sorted.map((m) => el("tr", {}, cells(m))));
    headers.forEach((h, i) => {
      h.setAttribute("aria-sort", i === sortIndex ? (sortDesc ? "descending" : "ascending") : "none");
      h.dataset.arrow = i === sortIndex ? (sortDesc ? "▼" : "▲") : "";
    });
  }
  draw();
  app.replaceChildren(
    el("h2", { textContent: guild.name }),
    el("p", { className: "download-meta", textContent: `${serverLabel(guild.serverName)} · ${t("guild.members", { count: members.length })}` }),
    el("table", { className: "guild-table" }, [el("thead", {}, [el("tr", {}, headers)]), tbody]),
  );
}
