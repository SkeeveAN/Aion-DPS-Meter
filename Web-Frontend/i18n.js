import { GAME_NAME_TRANSLATIONS } from "./game-data.js";
// Supported languages match what the Aion client itself ships with. Flags are shown in the
// language switcher in the header; `intl` is the tag handed to toLocaleString() for numbers/dates.
export const LOCALES = [
  { code: "de", flag: "🇩🇪", label: "Deutsch", intl: "de-DE" },
  { code: "en", flag: "🇬🇧", label: "English", intl: "en-GB" },
  { code: "fr", flag: "🇫🇷", label: "Français", intl: "fr-FR" },
  { code: "es", flag: "🇪🇸", label: "Español", intl: "es-ES" },
  { code: "ru", flag: "🇷🇺", label: "Русский", intl: "ru-RU" },
  { code: "zh", flag: "🇨🇳", label: "中文", intl: "zh-CN" },
  { code: "zh-TW", flag: "🇹🇼", label: "繁體中文", intl: "zh-TW" },
  { code: "pt", flag: "🇧🇷", label: "Português (Brasil)", intl: "pt-BR" },
  { code: "ja", flag: "🇯🇵", label: "日本語", intl: "ja-JP" },
  { code: "ko", flag: "🇰🇷", label: "한국어", intl: "ko-KR" },
];

const SUPPORTED_CODES = LOCALES.map((l) => l.code);

// Strings live in locales/<code>.js, one file per language, so a visitor only downloads the one he reads (plus English as the fallback).
const TRANSLATIONS = {};

// The version of this file's own address (?v=...) goes on to the language files, so they come from the same cache generation (see Backend assetVersion.ts).
const VERSION = new URL(import.meta.url).search;

async function loadLocale(code) {
  if (!TRANSLATIONS[code]) {
    TRANSLATIONS[code] = (await import(`./locales/${code}.js${VERSION}`)).default;
  }
}

// Language addresses: /de/features is the German version of /features, English has no prefix. The address wins over everything
// else, so a link to /fr/download opens in French for everybody - and search engines, which send no language, find each version.
const PREFIX_TO_CODE = { de: "de", fr: "fr", es: "es", ru: "ru", zh: "zh", "zh-tw": "zh-TW", pt: "pt", ja: "ja", ko: "ko" };
const CODE_TO_PREFIX = Object.fromEntries(Object.entries(PREFIX_TO_CODE).map(([prefix, code]) => [code, prefix]));

function prefixOf(path) {
  const match = /^\/([a-z]{2}(?:-[a-z]{2})?)(?=[/?#]|$)/.exec(path);
  return match && PREFIX_TO_CODE[match[1]] ? match[1] : "";
}

/** "/de/features?x=1" -> "/features?x=1"; an address without a language prefix stays as it is. */
export function stripLangPrefix(path) {
  const prefix = prefixOf(path);
  if (!prefix) {
    return path;
  }
  const rest = path.slice(prefix.length + 1);
  return rest === "" || /^[?#]/.test(rest) ? `/${rest}` : rest;
}

let urlPrefix = prefixOf(location.pathname);

/** The address of a page in the language of the address the visitor is on ("/features" -> "/de/features"). */
export function withLangPrefix(path) {
  const bare = stripLangPrefix(path);
  if (!urlPrefix) {
    return bare;
  }
  return bare.startsWith("/?") || bare.startsWith("/#") || bare === "/" ? `/${urlPrefix}${bare.slice(1)}` : `/${urlPrefix}${bare}`;
}

/** The visitor picked a language in the switcher: from now on addresses carry that language (none for English). */
export function setLangPrefix(code) {
  urlPrefix = CODE_TO_PREFIX[code] ?? "";
}

// The language of the address wins; then a stored choice (dpsmeter.locale, written by the switcher); otherwise the first
// supported language from the browser's preference list; otherwise English.
function detectLocale() {
  if (urlPrefix) {
    return PREFIX_TO_CODE[urlPrefix];
  }
  try {
    const stored = localStorage.getItem("dpsmeter.locale");
    if (stored && SUPPORTED_CODES.includes(stored)) {
      return stored;
    }
  } catch {
    // storage blocked - fall through to the browser language
  }
  const preferred = navigator.languages?.length ? navigator.languages : [navigator.language];
  for (const tag of preferred) {
    const lower = String(tag || "").toLowerCase();
    if (lower === "zh-tw" || lower === "zh-hk" || lower === "zh-mo" || lower.startsWith("zh-hant")) {
      return "zh-TW";
    }
    const base = lower.split("-")[0];
    if (SUPPORTED_CODES.includes(base)) {
      return base;
    }
  }
  return "en";
}

let currentLocale = detectLocale();
// An address without a language is the English one. A visitor whose stored choice or browser language is another language is sent
// to that language's address once, so the address, the dropdown and the page always agree (and bookmarks keep the language).
if (!urlPrefix && CODE_TO_PREFIX[currentLocale]) {
  location.replace(`/${CODE_TO_PREFIX[currentLocale]}${location.pathname === "/" ? "" : location.pathname}${location.search}${location.hash}`);
  await new Promise(() => {}); // the page is being replaced; run nothing else
}
// Top-level await: the module (and so every t() call) only runs once the strings are there.
await Promise.all([loadLocale("en"), loadLocale(currentLocale)]);

export function getLocale() {
  return currentLocale;
}

export async function setLocale(code) {
  if (!SUPPORTED_CODES.includes(code)) {
    return;
  }
  await loadLocale(code);
  currentLocale = code;
  try {
    localStorage.setItem("dpsmeter.locale", code);
  } catch {
    // storage blocked - the choice just won't survive the visit
  }
  document.documentElement.lang = code;
}

document.documentElement.lang = currentLocale;

// 24-hour clock for every language (English is en-GB: day-first dates, no AM/PM).
export function intlTag() {
  return LOCALES.find((l) => l.code === currentLocale)?.intl ?? "en-US";
}

export function t(key, params) {
  const raw = TRANSLATIONS[currentLocale]?.[key] ?? TRANSLATIONS.en[key] ?? key;
  if (!params) {
    return raw;
  }
  return raw.replace(/\{(\w+)\}/g, (match, name) => (name in params ? params[name] : match));
}

export function formatNumber(n) {
  return Math.round(n).toLocaleString(intlTag());
}

// The one date format of the website: always in the language chosen in the header, in the visitor's local time.
// formatDate: date and time ("23 Nov 2026, 06:18"); formatDay: the date alone; formatDateShort: day and time without the year.
export function formatDate(date) {
  return new Intl.DateTimeFormat(intlTag(), { dateStyle: "medium", timeStyle: "short", hourCycle: "h23" }).format(date);
}

// A calendar day: a plain "2026-12-23" stays that day in every time zone, a full timestamp becomes the local day.
export function formatDay(value) {
  const plain = /^(\d{4})-(\d\d)-(\d\d)$/.exec(String(value));
  const date = plain ? new Date(Number(plain[1]), Number(plain[2]) - 1, Number(plain[3])) : new Date(value);
  return new Intl.DateTimeFormat(intlTag(), { dateStyle: "medium" }).format(date);
}

export function formatDateShort(date) {
  return new Intl.DateTimeFormat(intlTag(), { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(date);
}


export function translateGameName(rawName) {
  const entry = GAME_NAME_TRANSLATIONS[rawName];
  if (!entry) {
    return rawName;
  }
  return entry[currentLocale] ?? entry.en ?? rawName;
}
