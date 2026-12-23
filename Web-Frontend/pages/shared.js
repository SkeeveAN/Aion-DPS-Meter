import { formatNumber, t, translateGameName } from "../i18n.js";
import { classIcon, classMeta, currentGameState, diffPill, displayName, el, factionIcon, gameCrumbs, gp, link, navigate, serverLabel } from "../app-common.js";


// Feature tour: one scene per feature - a generated backdrop, the text on one side and the real client windows (rendered from the client itself,
// images/features/, see the client's render-* modes) on the other. [file, width, height] of each @2x picture; the shown height is set in style.css.
export const FEATURE_BLOCKS = [
  { id: "newui", images: [["settings", 1760, 1238]] },
  { id: "dashboard", images: [["hub-dashboard", 1760, 1238]] },
  { id: "designer", images: [["overlay-designer", 1760, 990]] },
  { id: "creative", images: [["own-look", 1760, 1238], ["theme", 1760, 1100, { h: 300 }]] },
  { id: "modes", images: [["mode-all", 780, 426, { h: 250 }], ["mode-all-compact", 780, 426, { h: 250 }], ["mode-own", 780, 368, { h: 210 }]] },
  { id: "meter", images: [["meter", 1760, 1128]] },
  { id: "details", images: [["analyzer", 2000, 1012]] },
  { id: "assist", images: [["assist", 1760, 1045]] },
  { id: "bossfight", images: [["bossfight", 956, 326, { flat: true }]] },
  { id: "character", images: [["character-gear", 1760, 1375], ["character-skills", 1760, 852]] },
  { id: "checklist", images: [["checklist", 1760, 970]] },
  // the sides of the scenes are tuned one by one in style.css, so they are fixed here and not alternated by position
  { id: "map", images: [["map", 1480, 892, { flat: true }], ["gathering", 1760, 1100]] },
  { id: "farmmap", images: [["farm-outer", 1500, 1253], ["farm-verteron", 1240, 1017, { h: 330 }]] },
  { id: "weekpoints", images: [["weekpoints", 1760, 1045]] },
  { id: "petlevel", images: [["petlevel", 382, 122, { h: 150 }]] },
  { id: "timetable", images: [["timetable", 1760, 770]] },
  { id: "worldboss", images: [["worldboss", 1760, 1100]] },
  { id: "network", images: [["network", 1760, 962, { h: 400 }], ["network-overlay", 770, 414, { h: 200 }]] },
  { id: "hotkeys", images: [["hotkeys", 1760, 770]] },
  // the second picture of these two is the head of the client window with the two buttons that lead here (no frame, fading out at the bottom)
  { id: "announcements", images: [["announcements", 1400, 860, { h: 440 }], ["client-head", 1040, 300, { h: 127, head: true }]] },
  { id: "twitchdrops", images: [["twitchdrops", 1400, 860, { h: 440 }], ["client-head", 1040, 300, { h: 127, head: true }]] },
  // the last scene keeps the alternation of the sides (the one before it is flipped); the window and the overlay are rendered by the client
  { id: "craft", images: [["craft", 1500, 1152, { h: 400 }], ["craft-overlay", 544, 284, { h: 170 }]] },
];

// pictures offered in the designer as alternative backgrounds of a scene (images/features/alt/); the choice is saved as "bg" in feature-layout.json
export const FEATURE_BG_ALTERNATIVES = { announcements: ["announcements-1", "announcements-2", "announcements-3"], twitchdrops: ["twitchdrops-1", "twitchdrops-2", "twitchdrops-3"] };

export const FEATURE_FLIPPED = new Set(["newui", "designer", "farmmap", "modes", "bossfight", "details", "checklist", "petlevel", "worldboss", "hotkeys", "twitchdrops"]);

// scenes whose generated backdrop is not made yet: no request for a picture that is not there
export const FEATURE_NO_BACKDROP = new Set();


// The download page (2026-10-26 redesign): download card, screenshot viewer and latest client changes side by side, then the five install steps and the FAQ.
// The page's own marker class dl-page is what makes the header link and the footer button step back (style.css), so only this page's button stands out.
export const DOWNLOAD_VIEWS = [
  ["tabMeter", "meter"],
  ["tabOverlay", "overlay"],
  ["tabAnalysis", "analyzer"],
  ["tabSettings", "settings"],
  ["tabSessions", "sessions"],
];

export const DOWNLOAD_FAQ_ICONS = [
  '<path d="M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6z"/><path d="M8.5 12l2.5 2.5L15.5 10"/>',
  '<circle cx="12" cy="12" r="9"/><path d="M12 7v10M9.5 9.5c0-1 1-1.7 2.5-1.7s2.5.7 2.5 1.7-1 1.5-2.5 1.8-2.5.8-2.5 1.9 1 1.7 2.5 1.7 2.5-.7 2.5-1.7"/>',
  '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18"/>',
  '<circle cx="8" cy="14" r="4"/><path d="M11 12l9-9M16 7l3 3M14 9l2 2"/>',
  '<path d="M7 18a4.5 4.5 0 010-9 6 6 0 0111.5 1.5A3.5 3.5 0 0117 18z"/><path d="M4 4l16 16"/>',
];


// Legions: every legion the uploads have shown. A sidebar of regions (collapsible) and servers, the larger legions as cards with
// their class mix, the small ones as a quiet list; everything in alphabetical order.
export const guildUi = { q: "", server: "", closed: new Set() };

export const GUILD_CLASSES = ["Gladiator", "Templar", "Assassin", "Ranger", "Sorcerer", "Spiritmaster", "Cleric", "Chanter", "Brawler"];


// Changelog - English, plus German when the site language is German (texts in changelog.de.json,
// keyed by the English text; anything missing there stays English). The data is changelog.json,
// built from the release commits by Tools/changelog/gen.mjs; releases are grouped by minor version
// (0.10.x) so the long list stays scannable.
export const CHANGELOG_TEXT = {
  en: {
    loading: "Loading changelog…",
    older: "Show older versions",
    loadingMore: "Loading…",
    title: "Changelog",
    intro: "What changed, newest first: the Windows client, the website, the backend and the database. ",
    download: "Download",
    unreleased: "Unreleased",
    before: "Before 0.4.0",
    changes: (n) => `${n} change${n === 1 ? "" : "s"} since the last release`,
    releases: (n) => `${n} release${n === 1 ? "" : "s"}`,
    days: (n) => `${n} day${n === 1 ? "" : "s"}`,
    preNote: "start of the version numbers",
    areas: { Client: "Client", Website: "Website", Backend: "Backend", Database: "Database" },
  },
  de: {
    loading: "Änderungsprotokoll wird geladen…",
    older: "Ältere Versionen anzeigen",
    loadingMore: "Wird geladen…",
    title: "Änderungsprotokoll",
    intro: "Was sich geändert hat, neueste zuerst: der Windows-Client, die Website, das Backend und die Datenbank. ",
    download: "Download",
    unreleased: "Unveröffentlicht",
    before: "Vor 0.4.0",
    changes: (n) => `${n} Änderung${n === 1 ? "" : "en"} seit dem letzten Release`,
    releases: (n) => `${n} Release${n === 1 ? "" : "s"}`,
    days: (n) => `${n} Tag${n === 1 ? "" : "e"}`,
    preNote: "Beginn der Versionsnummern",
    areas: { Client: "Client", Website: "Website", Backend: "Backend", Database: "Datenbank" },
  },
};

export const PRE_VERSION = "Before 0.4.0";


// Boss order of the expedition and transcendence dungeons by instance slug, English boss names, the final boss last. sequence: true = the
// bosses have to be killed one after the other in this order, otherwise the ones before the final boss are interchangeable.
export const EXPEDITION_BOSS_ORDER = {
  "urugugu-canyon": { sequence: false, bosses: ["Guardian Captain Raur", "Judge Urahum", "Divine Auldor"] },
  "draupnir": { sequence: false, bosses: ["Phantasmal Lakshmi", "Predator Saraswati", "Transcendent Bakarma"] },
  "krao-cave": { sequence: false, bosses: ["Enhanced Harcon", "Neglected Gadioton", "Ultimate Berk"] },
  "fire-temple": { sequence: false, bosses: ["Black Smoke Murute", "Red Spark Ignus", "Silver Blade Rotan", "Kromede's Desire"] },
  "vakron-sky-island": { sequence: true, bosses: ["Tiere", "Thamon", "Vakron"] },
  "ferocious-horn-den": { sequence: true, bosses: ["Watchdog Kwapo", "Shining Mau Totem", "Necromancer Duanka", "Ferocious Horn Nuakum"] },
  "cradle-of-nihility": { sequence: false, bosses: ["Multiverse Veltiras", "Solemn Valkan", "Afflicted Bakarma"] },
  "hall-of-illusion": { sequence: false, bosses: ["Glassvein", "Nazarak", "Nathara"] },
  "azure-breath-island": { sequence: false, bosses: ["Expanding Xyrepe", "Wise Baumnute", "Awakened Alturadon"] },
  "citadel-of-the-fallen-daeva": { sequence: false, bosses: ["Forbidden Hexbeast Griosa", "Willful Turgen", "Basilus the False"] },
  "consumed-deus-research-base": { sequence: false, bosses: ["Lab Director Zylus", "Overseer Gromkas", "Prideful Atiel"] },
  "shattered-arkanis": { sequence: true, bosses: ["Ruthilis of Pain", "Siliator of Deceit", "Talisra of the Void"] },
  "submerged-life-temple": { sequence: true, bosses: ["Singing Ellyde", "Deep Sea Pydeon", "Submerged Emon"] },
  "noirans-hidden-legacy": { sequence: true, bosses: ["Incomplete Braunt", "Mad Klominster", "Askran"] },
  "abyssal-horn-den": { sequence: true, bosses: ["Kapu", "Dhakan", "Gargaum"] },
  "mirror-of-scarlet-desire": { sequence: true, bosses: ["Rotar", "Robstino", "Ordeal of Love", "Kromede's Desolation"] },
  "deus-research-base": { sequence: true, bosses: ["Gelcos", "Nazmun", "Atiel"] },
};

/** Root crumbs of an instance or world boss area: Home > Instances | Home > World Bosses. */
/** Crumbs down to a boss: root crumbs › its instance (same as the boss page); `e` carries bossId + instance fields. */
export function bossCrumbs(e) {
  const worldBoss = e.instanceCategory === "worldboss";
  const tail = e.instanceSlug
    ? [
        e.instanceCategory === "nightmare"
          ? link(t("category.nightmare"), gp("/instances/nightmare"))
          : crumbWithPill(link(crumbInstanceName(e.instanceName, e.instanceNameEn), gp(`${worldBoss ? "/worldbosses" : "/instances"}/${e.instanceSlug}`)), instanceDiffPill(e.instanceCategory, e.instanceName)),
      ]
    : [];
  return [...(worldBoss ? [link(t("breadcrumb.home"), "/"), link(t("category.worldboss"), gp("/worldbosses"))] : gameCrumbs()), ...tail, el("span", {}, [link(translateGameName(e.bossName), gp(`/bosses/${e.bossSlug ?? e.bossId}${e.mode ? `?mode=${encodeURIComponent(e.mode)}` : ""}`)), ...[diffPill(e.instanceCategory, e.mode, e.instanceName)].filter((x) => x != null).flatMap((p) => [" ", p])])];
}


/** The instance name for a breadcrumb: without the Conquest / Hard suffix, the pill behind it says the difficulty. */
export function crumbInstanceName(name, nameEn) {
  const base = (nameEn ?? name).replace(/ \(Conquest(, Hard)?\)$/, "");
  return displayName({ name: base, nameEn: base });
}


/** A breadcrumb part followed by its label pill (just the part when there is none). */
export function crumbWithPill(part, pill) {
  return pill ? el("span", {}, [part, " ", pill]) : part;
}


/** The Exploration / Conquest label of an expedition instance (they share their names), null for every other category. */
export function instanceDiffPill(category, instanceName) {
  return category === "expedition" ? diffPill(category, null, instanceName) : null;
}


export function modeLabel(mode) {
  if (mode === "") {
    return t("mode.unknown"); // runs whose difficulty step the client could not tell
  }
  return /^\d+$/.test(mode) ? t("mode.stage", { n: mode }) : t(`mode.${mode}`);
}


/** One compact KPI card (aiondps_design_pack_v1 section 8) - a big real number over a short label. */
export function statCard(value, label, note) {
  const valueChildren = [document.createTextNode(value)];
  if (note) {
    valueChildren.push(el("span", { className: "stat-card-note", textContent: note }));
  }
  return el("div", { className: "stat-card" }, [
    el("div", { className: "stat-card-value" }, valueChildren),
    el("div", { className: "stat-card-label", textContent: label }),
  ]);
}


// Faction + class icon + name in one cell - matches myaion.eu's own combined "Player" column
// rather than the three separate ones the old accordion-based rosterTable used. Used for a single
// person (an encounter's own roster, or one solo attempt) - see groupPlayersCell below for the
// boss leaderboard's group rows, which need to show every member, not just one.
// A small round mark behind a player's name that opens the character profile - only for players
// who have one (the API says so with hasProfile). profileKind says whose upload the profile is
// ("self" = the player's own, "seen" = taken from another player's client) and profileNc whether
// NC's official character page added data; see .profile-link in style.css.
export const ICON_PROFILE =
  '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"><circle cx="12" cy="8" r="4"/><path d="M4 21c0-4.4 3.6-7 8-7s8 2.6 8 7"/></svg>';


export function profileTitle(player) {
  if (!player.profileKind) {
    return t("player.openProfile");
  }
  const origin = t(player.profileKind === "self" ? "player.profileSelf" : "player.profileSeen");
  return player.profileNc ? `${t("player.openProfile")} · ${origin} · ${t("player.profileNc")}` : `${t("player.openProfile")} · ${origin}`;
}


export function profileMarkAttrs(player) {
  const title = profileTitle(player);
  const kind = player.profileKind ? ` pf-${player.profileKind}` : "";
  return { className: `profile-link${kind}`, title, "aria-label": title, innerHTML: ICON_PROFILE + (player.profileNc ? '<i class="pf-nc"></i>' : "") };
}


export function profileIcon(player) {
  if (!player || !player.hasProfile || !player.playerId) {
    return null;
  }

  return el("a", { ...profileMarkAttrs(player), href: gp(`/players/${player.playerSlug ?? player.playerId}`) });
}


export function hexToRgba(hex, alpha) {
  const v = hex.replace("#", "");
  const r = parseInt(v.substring(0, 2), 16);
  const g = parseInt(v.substring(2, 4), 16);
  const b = parseInt(v.substring(4, 6), 16);
  return `rgba(${r}, ${g}, ${b}, ${alpha})`;
}


export const ROLE_LABEL_KEYS = {
  healer: "participant.roleHealer",
  tank: "participant.roleTank",
  dd: "participant.roleDd",
  companion: "participant.roleCompanion",
};


export function roleLabel(role) {
  return t(ROLE_LABEL_KEYS[role] ?? ROLE_LABEL_KEYS.dd);
}


// One ranked row of the encounter's own Schaden/Heilung meter (see meterPanel) - the whole row is
// the link (to that participant's own breakdown), not just the name, for a bigger click target
// than the old roster table had. Bar fill width is relative to the CURRENT metric's top value
// (recomputed by meterPanel on every toggle), never a fixed scale.
// The meter row is one big link to the participant's fight page, so its profile icon cannot be a
// nested anchor - it navigates on its own click instead.
export function meterProfileLink(p) {
  if (!p.hasProfile || !p.playerId) {
    return null;
  }

  const target = gp(`/players/${p.playerId}`);
  const icon = el("span", { ...profileMarkAttrs(p), role: "link", tabindex: "0" });
  const open = (event) => {
    event.preventDefault();
    event.stopPropagation();
    navigate(target);
  };
  icon.addEventListener("click", open);
  icon.addEventListener("keydown", (event) => {
    if (event.key === "Enter") {
      open(event);
    }
  });
  return icon;
}


export function meterRow(rank, p, metric, max, opts = {}) {
  const meta = classMeta(p.className);
  const value = p[metric];
  const pct = max > 0 ? (value / max) * 100 : 0;
  // Damage taken: a red bar (the group shields' share is hatched behind the part that got through, see aggroPanel), not the class colour.
  const absorbed = opts.danger ? (p.damageAbsorbed ?? 0) : 0;
  const fills = opts.danger
    ? [
        el("div", { className: "meter-row-fill meter-row-fill-danger", style: `width: ${pct.toFixed(1)}%;` }),
        absorbed > 0 ? el("div", { className: "meter-row-fill meter-row-fill-shield", style: `left: ${pct.toFixed(1)}%; width: ${max > 0 ? ((absorbed / max) * 100).toFixed(1) : 0}%;` }) : null,
      ].filter((x) => x != null)
    : [el("div", { className: "meter-row-fill", style: `width: ${pct.toFixed(1)}%; background: ${hexToRgba(meta.color, 0.28)};` })];
  const isPet = p.className === "?";
  const serverTag = currentGameState.value === "aion2" && p.serverName ? el("span", { className: "server-tag", textContent: serverLabel(p.serverName), title: serverLabel(p.serverName) }) : null;

  return el(
    "a",
    { className: "meter-row" + (isPet ? " meter-row-pet" : ""), href: participantHref(p.playerSlug, p.participantId) },
    [
      ...fills,
      el("div", { className: "meter-row-content" }, [
        el("span", { className: "meter-rank" + (rank === 1 ? " meter-rank-top" : ""), textContent: `${rank}` }),
        ...[factionIcon(p.faction), classIcon(p.className)].filter((x) => x != null),
        el("span", { className: "meter-name", textContent: p.playerName }),
        meterProfileLink(p),
        serverTag,
        // The combat power the player had in this fight (the party list's value; empty where the uploader did not know it).
        p.combatPower > 0 ? el("span", { className: "meter-power", title: t("encounter.combatPower"), textContent: `\u2694 ${formatNumber(p.combatPower)}` }) : null,
        (p.role ?? meta.role)
          ? el("span", { className: "meter-role-badge", style: `color: ${meta.color}; background: ${hexToRgba(meta.color, 0.16)};`, textContent: roleLabel(p.role ?? meta.role) })
          : null,
        // Damage and iDPS always show both numbers (the other one smaller, in front): iDPS is the figure that compares the classes fairly, so it is never hidden behind a switch.
        metric === "totalDamage" || metric === "idps"
          ? el("span", { className: "meter-sub", title: t("encounter.idpsHint"), textContent: metric === "idps" ? `${formatNumber(p.totalDamage)} ${t("table.damage")}` : `${formatNumber(p.idps ?? 0)} ${t("leaderboard.idpsShort")}` })
          : null,
        // Stagger: the player's share of the stagger that could be credited at all (opts.shareOf), beside the bar's own numbers.
        metric === "stagger" && opts.shareOf > 0
          ? el("span", { className: "meter-sub", textContent: `${((value / opts.shareOf) * 100).toFixed(0)} %` })
          : null,
        el("span", { className: "meter-value", textContent: formatNumber(value) }),
      ].filter((x) => x != null)),
    ],
  );
}


/** A fight-detail address: "<player slug>-<participant id>" (name and server make it readable, the id picks the fight). */
export function participantHref(slug, participantId) {
  return gp(`/participants/${slug ? `${slug}-` : ""}${participantId}`);
}


// ---- Player page (Aion 2): the character strip stays on top, the content below is split into tabs
// (runs, equipment, skills, Daevanion boards). Everything is resolved server-side from ids (see
// Backend/src/profile.ts); skills and Daevanion only exist when the player's own client uploaded
// them. Icons are the game's own textures (images/aion2/icons); an id without one gets a tile with
// the name's initials instead.
export const ICON_BASE = "/images/aion2/icons";


// A square item/skill tile: the real icon when there is one, initials otherwise. `badge` is the
// small number in the corner (enchant level, skill level).
export function iconTile(kind, icon, name, { color, badge, badgeClass, zenit } = {}) {
  const tile = el("span", { className: "pf-ico", style: color ? `--ico-color:${color}` : "" });
  if (icon) {
    const img = el("img", { src: `${ICON_BASE}/${kind}/${icon}.webp`, alt: "", loading: "lazy", width: 128, height: 128 });
    img.addEventListener("error", () => {
      img.remove();
      tile.classList.add("noimg");
      tile.dataset.initials = name.slice(0, 2);
    });
    tile.append(img);
  } else {
    tile.classList.add("noimg");
    tile.dataset.initials = name.slice(0, 2);
  }
  if (badge != null && badge !== "") {
    tile.append(el("b", { className: `pf-badge-num ${badgeClass ?? ""}`, textContent: String(badge) }));
  }
  if (zenit > 0) {
    tile.append(el("b", { className: "pf-zenit", textContent: String(zenit) }));
  }
  return tile;
}


export function compareLink(path, params) {
  return gp(`${path}?${new URLSearchParams(params)}`);
}


/** The compare-with-someone button shown on encounter and player pages. */
export function compareButton(text, href) {
  return el("div", { className: "cmp-cta" }, [el("a", { className: "cmp-btn", href, textContent: text })]);
}


/** The icon-only compare tile (two opposite arrows) with a CSS tooltip; sits at the right end of a stats row. */
export function compareTile(text, href) {
  return el("a", {
    className: "stat-card cmp-tile",
    href,
    title: text,
    "aria-label": text,
    innerHTML: '<svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M4 7h13"/><path d="M13 3l4 4-4 4"/><path d="M20 17H7"/><path d="M11 13l-4 4 4 4"/></svg>',
  });
}
