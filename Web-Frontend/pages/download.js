import { LOCALES, formatDay, getLocale, intlTag, t } from "../i18n.js";
import { DOWNLOAD_CIRCLE_SVG, GITHUB_REPO, app, el, fetchJson, link, scrollToHash, setBreadcrumb, showLoading } from "../app-common.js";
import { DOWNLOAD_FAQ_ICONS, DOWNLOAD_VIEWS } from "./shared.js";


export function svgIcon(paths, size = 22) {
  return el("span", { className: "dl-ico", innerHTML: `<svg viewBox="0 0 24 24" width="${size}" height="${size}" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${paths}</svg>` });
}


export const COPY_ICON = '<rect x="9" y="9" width="11" height="11" rx="2"/><path d="M5 15V6a2 2 0 012-2h9"/>';

export const CHECK_ICON = '<path d="M5 12.5l4.5 4.5L19 7.5"/>';


// Icon-only copy button: shows a check mark for two seconds after copying.
export function copyButton(getText, className = "dl-copy") {
  const btn = el("button", { type: "button", className, title: t("download.copy"), "aria-label": t("download.copy") });
  const draw = (paths) => { btn.innerHTML = `<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${paths}</svg>`; };
  draw(COPY_ICON);
  btn.addEventListener("click", async () => {
    try {
      await navigator.clipboard.writeText(getText());
      draw(CHECK_ICON);
      btn.classList.add("done");
      btn.title = t("download.copied");
      setTimeout(() => { draw(COPY_ICON); btn.classList.remove("done"); btn.title = t("download.copy"); }, 2000);
    } catch {
      // no clipboard access: the text can still be selected by hand
    }
  });
  return btn;
}


// The "?" next to the SHA-256: what it is and how to check it on Windows. Opens on hover, focus or click.
export function shaHelp(installerName) {
  const code = (text) => el("div", { className: "dl-cmd" }, [el("code", { textContent: text }), copyButton(() => text)]);
  const pop = el("span", { className: "dl-pop", role: "tooltip" }, [
    el("strong", { textContent: t("download.shaHelpTitle") }),
    el("span", { textContent: t("download.shaHelpText") }),
    el("strong", { textContent: t("download.shaHowTitle") }),
    el("span", { textContent: t("download.shaHow1") }),
    el("span", { textContent: t("download.shaHow2") }),
    code(`Get-FileHash .\\${installerName} -Algorithm SHA256`),
    el("span", { textContent: t("download.shaHow3") }),
    el("span", { className: "dl-pop-alt", textContent: t("download.shaAlt") }),
    code(`certutil -hashfile ${installerName} SHA256`),
  ]);
  const q = el("button", { type: "button", className: "dl-q", textContent: "?", "aria-label": t("download.shaHelpTitle") });
  const wrap = el("span", { className: "dl-qwrap" }, [q, pop]);
  q.addEventListener("click", () => wrap.classList.toggle("open"));
  q.addEventListener("blur", () => wrap.classList.remove("open"));
  return wrap;
}


// Latest client changes, one line each: from changelog.json (German texts from changelog.de.json when the site is German, otherwise English).
export async function downloadReleaseRows() {
  const german = getLocale() === "de";
  const [releases, texts] = await Promise.all([
    fetchJson("/changelog.json"),
    german ? fetchJson("/changelog.de.json").catch(() => ({})) : Promise.resolve({}),
  ]);
  const fmt = formatDay;
  return releases
    .filter((r) => r.version !== "Unreleased")
    .map((r) => ({ r, items: r.items.filter((i) => i.areas.includes("Client")).slice(0, 2) }))
    .filter(({ items }) => items.length > 0)
    .slice(0, 4)
    .map(({ r, items }) => el("div", { className: "dl-rel" }, [
      el("div", { className: "dl-rel-head" }, [el("b", { textContent: r.version }), el("span", { textContent: fmt(r.date) })]),
      ...items.map((i) => {
        const text = texts[i.text] ?? i.text;
        return el("p", { textContent: text.charAt(0).toUpperCase() + text.slice(1), title: text });
      }),
    ]));
}


export async function renderDownload() {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("breadcrumb.download")]);
  showLoading(t("loading.version"));

  let latest = null;
  let setupAsset = null;
  let loadError = null;
  try {
    const releases = await fetchJson(`https://api.github.com/repos/${GITHUB_REPO}/releases`);
    // a tag with a suffix ("v1.0.0-alpha.1") is a test release: never offered here
    latest = releases.find((r) => !r.draft && !r.tag_name.includes("-"));
    setupAsset = latest?.assets?.find((a) => a.name.endsWith("-Setup.exe"));
  } catch (err) {
    loadError = err;
  }
  const releaseRows = await downloadReleaseRows().catch(() => []);

  // --- left: the download card ---
  const left = el("div", { className: "dl-card dl-main" });
  if (latest && setupAsset) {
    const body = latest.body ?? "";
    const sha = /SHA-256 of the installer \([^)]*\): ([0-9a-f]{64})\b/.exec(body)?.[1];
    const vt = /VirusTotal scan of the installer: (\d+\/\d+) detections - (https:\/\/www\.virustotal\.com\/gui\/file\/[0-9a-f]{64})/.exec(body);
    const published = formatDay(latest.published_at);
    const size = (setupAsset.size / (1024 * 1024)).toLocaleString(intlTag(), { maximumFractionDigits: 1 });
    left.append(
      el("span", { className: "dl-pill", textContent: `● ${latest.tag_name} · ${published}` }),
      el("h1", {}, ["Aion DPS", el("br"), el("span", { textContent: t("download.forWindows") })]),
      el("p", { className: "dl-lead", textContent: t("download.heroDescription") }),
      el("a", { className: "dl-cta", href: "/download/latest" }, [
        el("span", { innerHTML: DOWNLOAD_CIRCLE_SVG, "aria-hidden": "true" }),
        el("span", { textContent: `${t("download.buttonLabel")} · ${size} MB` }),
      ]),
      el("div", { className: "dl-tiles" }, [
        ...(vt ? [el("a", { href: vt[2], target: "_blank", rel: "noopener", title: t("download.vtReportLink") }, [el("b", { textContent: vt[1] }), el("span", { textContent: t("download.tileVt") })])] : []),
        el("div", {}, [el("b", { textContent: "MIT" }), el("span", { textContent: t("download.tileOpen") })]),
        el("div", {}, [el("b", { textContent: String(LOCALES.length) }), el("span", { textContent: t("download.tileLanguages") })]),
      ]),
      el("ul", { className: "dl-checks" }, [1, 2, 3].map((n) => el("li", { textContent: t(`download.check${n}`) }))),
    );
    if (sha) {
      const copy = copyButton(() => sha);
      left.append(el("div", { className: "dl-sha" }, [
        el("span", { textContent: "SHA-256" }),
        shaHelp(setupAsset.name),
        el("code", { textContent: sha, title: sha }),
        copy,
      ]));
    }
  } else if (loadError) {
    left.append(el("h1", { textContent: "Aion DPS" }), el("p", { className: "error", textContent: t("download.versionLoadError", { msg: loadError.message }) }));
  } else {
    left.append(el("h1", { textContent: "Aion DPS" }), el("p", { className: "empty", textContent: t("download.noInstallerFound") }));
  }

  // --- middle: screenshot viewer ---
  const shotSrc = (name) => `/images/features/${name}@2x.webp`;
  const stageImg = el("img", { src: shotSrc(DOWNLOAD_VIEWS[0][1]), alt: t(`download.${DOWNLOAD_VIEWS[0][0]}`) });
  const tabs = [];
  const thumbs = [];
  const show = (n) => {
    const [key, name] = DOWNLOAD_VIEWS[n];
    stageImg.src = shotSrc(name);
    stageImg.alt = t(`download.${key}`);
    tabs.forEach((x, i) => x.classList.toggle("on", i === n));
    thumbs.forEach((x, i) => x.classList.toggle("on", i === n));
  };
  DOWNLOAD_VIEWS.forEach(([key, name], n) => {
    const tab = el("button", { type: "button", className: n === 0 ? "on" : "", textContent: t(`download.${key}`) });
    tab.addEventListener("click", () => show(n));
    tabs.push(tab);
    const thumb = el("button", { type: "button", className: n === 0 ? "on" : "", "aria-label": t(`download.${key}`) }, [el("img", { src: shotSrc(name), alt: "", loading: "lazy" })]);
    thumb.addEventListener("click", () => show(n));
    thumbs.push(thumb);
  });
  const middle = el("div", { className: "dl-card dl-stage" }, [
    el("div", { className: "dl-tabs" }, tabs),
    el("div", { className: "dl-view" }, [stageImg]),
    el("div", { className: "dl-thumbs" }, thumbs),
  ]);

  // --- right: latest client changes and requirements ---
  const right = el("div", { className: "dl-card dl-side" }, [
    el("h2", { textContent: t("download.releasesHeading") }),
    el("p", { className: "dl-sub", textContent: t("download.releasesSub") }),
    ...releaseRows,
    el("p", { className: "dl-all" }, [link(t("download.allChanges"), "/changelog")]),
    el("h3", { textContent: t("download.requirementsHeading") }),
    el("p", { className: "dl-sub", textContent: t("download.requirementsText") }),
  ]);

  // --- below: install steps and FAQ ---
  const steps = el("div", { className: "dl-steps" }, [1, 2, 3, 4, 5].map((n) => el("div", { className: "dl-card dl-step" }, [
    el("span", { className: "dl-num", textContent: String(n) }),
    el("div", {}, [
      el("b", { textContent: t(`download.s${n}T`) }),
      el("span", { textContent: t(`download.s${n}D`) }),
      // Npcap has no "latest" download link, so step 2 points to its download section
      ...(n === 2 ? [el("a", { className: "dl-step-link", href: "https://npcap.com/#download", target: "_blank", rel: "noopener", textContent: "npcap.com/#download ↗" })] : []),
    ]),
  ])));
  const faq = el("div", { className: "dl-faq" }, [1, 2, 3, 4, 5].map((n) => el("div", { className: "dl-card dl-faq-card", id: n === 1 ? "faq-safe" : `faq-${n}` }, [
    el("span", { className: "dl-faq-ico" }, [svgIcon(DOWNLOAD_FAQ_ICONS[n - 1])]),
    el("b", { textContent: t(`download.faq${n}Q`) }),
    el("span", { textContent: t(`download.faq${n}A`) }),
  ])));
  const note = el("p", { className: "download-meta" }, [
    t("download.vtNote") + " ",
    el("a", { href: `https://github.com/${GITHUB_REPO}/releases/latest`, target: "_blank", rel: "noopener", textContent: t("download.vtLink") }),
    " · ",
    t("download.repoLinkPrefix"),
    el("a", { href: `https://github.com/${GITHUB_REPO}`, textContent: `github.com/${GITHUB_REPO}`, target: "_blank", rel: "noopener" }),
  ]);

  app.replaceChildren(el("div", { className: "dl-page" }, [
    el("div", { className: "dl-top" }, [left, middle, right]),
    steps,
    el("h2", { className: "dl-faq-head", textContent: t("download.faqHeading") }),
    faq,
    note,
  ]));
  scrollToHash();
}
