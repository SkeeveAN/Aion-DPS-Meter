import { ARTICLE_DE } from "../../../Web-Frontend/article-data.js";
import { LOCALIZED_HOME, LOCALIZED_DOWNLOAD, LOCALIZED_FEATURES, LOCALIZED_ABOUT, LOCALIZED_META, type LangText } from "./localizedMeta.js";
import type { PageMeta } from "./meta.js";

/**
 * Language addresses: /de/features is the German version of /features. English stays without a prefix and is the default.
 * The browser shows the language of the address (Web-Frontend/i18n.js); here the server gives the page its own title,
 * description, <html lang> and hreflang links.
 */
export interface UrlLang {
  /** First segment of the address (lower case, so /zh-tw). */
  url: string;
  /** The file name under Web-Frontend/locales and Web-Frontend/article-i18n. */
  locale: string;
  /** hreflang value for search engines. */
  hreflang: string;
  /** og:locale */
  og: string;
}

export const URL_LANGS: readonly UrlLang[] = [
  { url: "de", locale: "de", hreflang: "de", og: "de_DE" },
  { url: "fr", locale: "fr", hreflang: "fr", og: "fr_FR" },
  { url: "es", locale: "es", hreflang: "es", og: "es_ES" },
  { url: "ru", locale: "ru", hreflang: "ru", og: "ru_RU" },
  { url: "zh", locale: "zh", hreflang: "zh-CN", og: "zh_CN" },
  { url: "zh-tw", locale: "zh-TW", hreflang: "zh-TW", og: "zh_TW" },
  { url: "pt", locale: "pt", hreflang: "pt-BR", og: "pt_BR" },
  { url: "ja", locale: "ja", hreflang: "ja", og: "ja_JP" },
  { url: "ko", locale: "ko", hreflang: "ko", og: "ko_KR" },
];

const BY_URL = new Map(URL_LANGS.map((l) => [l.url, l]));

/** "/de/features?x=1" -> { lang: de, base: "/features?x=1" }; an address without a language prefix has lang null. */
export function splitLang(path: string): { lang: UrlLang | null; base: string } {
  const match = /^\/([a-z]{2}(?:-[a-z]{2})?)(?=\/|\?|$)/.exec(path);
  const lang = match ? BY_URL.get(match[1]!) : undefined;
  if (!lang) {
    return { lang: null, base: path };
  }
  const rest = path.slice(match![0].length);
  return { lang, base: rest === "" || rest.startsWith("?") ? `/${rest}` : rest };
}

// The guide's title and description and the article's come from the translations the website already has (read once at start).
const GUIDE: Record<string, LangText> = {};
const HOW_IT_WORKS: Record<string, LangText> = {};
const STRINGS: Record<string, Record<string, string>> = {};
for (const l of URL_LANGS) {
  const strings = (await import(`../../../Web-Frontend/locales/${l.locale}.js`)).default as Record<string, string>;
  STRINGS[l.url] = strings;
  if (strings["guide.title"] && strings["guide.metaDesc"]) {
    GUIDE[l.url] = { title: strings["guide.title"], description: strings["guide.metaDesc"] };
  }
  const article = l.locale === "de" ? ARTICLE_DE : ((await import(`../../../Web-Frontend/article-i18n/${l.locale}.js`)).default as { title?: string; description?: string });
  if (article.title && article.description) {
    HOW_IT_WORKS[l.url] = { title: `${article.title} – Aion DPS`, description: article.description };
  }
}

/** The pages that have a translated title and description and are linked to each other with hreflang. Every other page under a language
 *  prefix shows the right language in the browser but points its canonical address at the English page (no duplicate, no hreflang). */
const TEXTS: Record<string, Record<string, LangText>> = {
  "/": LOCALIZED_HOME,
  "/download": LOCALIZED_DOWNLOAD,
  "/features": LOCALIZED_FEATURES,
  "/about": LOCALIZED_ABOUT,
  "/meta": LOCALIZED_META,
  "/aion-2-dps-meter": GUIDE,
  "/how-it-works": HOW_IT_WORKS,
};

/** The interface texts of the website in the language of an address (null: English), for the parts of a page the server draws itself. */
export function stringsFor(requestedPath: string): Record<string, string> | null {
  const { lang } = splitLang(requestedPath);
  return lang ? (STRINGS[lang.url] ?? null) : null;
}

export function langPath(lang: UrlLang | null, base: string): string {
  if (!lang) {
    return base;
  }
  return base === "/" ? `/${lang.url}` : `/${lang.url}${base}`;
}

function alternatesFor(base: string): { hreflang: string; path: string }[] {
  return [
    { hreflang: "en", path: base },
    ...URL_LANGS.filter((l) => TEXTS[base]![l.url]).map((l) => ({ hreflang: l.hreflang, path: langPath(l, base) })),
    { hreflang: "x-default", path: base },
  ];
}

/** What a page looks like to a search engine under its address: its own language for the translated pages, the English address as canonical for the rest. */
export function localizeMeta(meta: PageMeta, requestedPath: string): PageMeta {
  const { lang, base } = splitLang(requestedPath);
  const basePath = base.split("?")[0]!;
  const translated = Object.hasOwn(TEXTS, basePath) && meta.canonicalPath === basePath && !meta.noindex;
  if (!lang) {
    return translated ? { ...meta, alternates: alternatesFor(basePath) } : meta;
  }
  const text = translated ? TEXTS[basePath]![lang.url] : undefined;
  if (!text) {
    return { ...meta, htmlLang: lang.locale, ogLocale: lang.og };
  }
  return {
    ...meta,
    title: text.title,
    description: text.description,
    canonicalPath: langPath(lang, basePath),
    alternates: alternatesFor(basePath),
    htmlLang: lang.locale,
    ogLocale: lang.og,
  };
}

/** For the sitemap: every translated address. */
export function localizedPaths(): string[] {
  return Object.keys(TEXTS).flatMap((base) => URL_LANGS.filter((l) => TEXTS[base]![l.url]).map((l) => langPath(l, base)));
}
