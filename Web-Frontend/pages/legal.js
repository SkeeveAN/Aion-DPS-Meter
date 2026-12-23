import { articleSegments } from "../article-data.js";
import { getLocale, t } from "../i18n.js";
import { SITE_TITLE, app, el, link, scrollToHash, setBreadcrumb, setTitle } from "../app-common.js";


/**
 * Per the user: the Aion DPS client itself should be offered for download right here, with an
 * explanation - reachable without picking a server first, since the client works the same
 * regardless of which server it's pointed at.
 *
 * The download link/version comes from GitHub's own releases list, fetched client-side (GitHub's
 * API sends CORS headers for this, no backend proxy needed) - NOT /releases/latest, which 404s for
 * this repo because every release here is marked prerelease (same trap the client's own
 * Update/UpdateService.cs works around); releases[0] is the newest one regardless of that flag.
 */
/** Shared by renderPrivacy/renderTerms below - both are just a title, an intro paragraph, and a
 * flat run of numbered i18n sections ("legal.<prefix>Section<N>Heading/Body"), stopping at the
 * first missing key. */
/**
 * A section's text as paragraphs and bullet lists: a blank line separates paragraphs, lines that start with "• " are the items of a list (their further lines sit indented
 * under the first word, the way a list is set). A text without line breaks is one paragraph.
 */
export function legalBody(text) {
  const blocks = [];
  let paragraph = [];
  let list = null;
  const flush = () => {
    if (paragraph.length > 0) {
      blocks.push(el("p", {}, articleSegments(paragraph.join(" ")).map((s) => (s.href ? link(s.text, s.href) : s.bold ? el("strong", { textContent: s.text }) : document.createTextNode(s.text)))));
      paragraph = [];
    }
    list = null;
  };
  for (const raw of text.split("\n")) {
    const line = raw.trim();
    if (line === "") {
      flush();
    } else if (line.startsWith("• ")) {
      if (paragraph.length > 0) {
        flush();
      }
      if (list === null) {
        list = el("ul", { className: "legal-list" });
        blocks.push(list);
      }
      list.append(el("li", { textContent: line.slice(2) }));
    } else {
      list = null;
      paragraph.push(line);
    }
  }
  flush();
  return blocks;
}


// Anchors for linking to one section from outside (e.g. /terms#game-rules); the numbers alone would break when a section moves.
export const LEGAL_SECTION_IDS = { terms: ["accept", "fan-project", "no-warranty", "game-rules", "uploads", "fair-use", "availability", "open-source", "liability", "law", "contact"] };


export function renderLegalPage(prefix, titleKey, introKey) {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t(titleKey)]);
  setTitle(`${t(titleKey)} – ${SITE_TITLE}`);
  const sections = [];
  for (let i = 1; ; i++) {
    const headingKey = `legal.${prefix}Section${i}Heading`;
    const bodyKey = `legal.${prefix}Section${i}Body`;
    const heading = t(headingKey);
    if (heading === headingKey) {
      break;
    }
    sections.push(el("section", { className: "legal-section", id: LEGAL_SECTION_IDS[prefix]?.[i - 1] ?? `section-${i}` }, [el("h2", { textContent: heading }), ...legalBody(t(bodyKey))]));
  }
  app.replaceChildren(
    el("div", { className: "legal-page" }, [el("h1", { textContent: t(titleKey) }), el("p", { className: "legal-intro", textContent: t(introKey) }), ...sections]),
  );
  scrollToHash();
}


/** "Problem / Improvement" form: POSTs to /api/feedback, which opens a GitHub issue. */
export function renderFeedback() {
  setBreadcrumb([link(t("breadcrumb.home"), "/"), t("feedback.title")]);
  setTitle(`${t("feedback.title")} – ${SITE_TITLE}`);

  const field = (labelKey, control, hintKey, tag = "label") =>
    el(tag, { className: "feedback-field" }, [
      el("span", { className: "feedback-label", textContent: t(labelKey) }),
      control,
      ...(hintKey ? [el("small", { textContent: t(hintKey) })] : []),
    ]);
  // A real <select> opens the OS's own popup, which ignores the theme (dark text on a grey sheet,
  // highlight narrower than the list), so the type picker is a small listbox of its own.
  const typeOptions = [
    ["issue", t("feedback.typeIssue")],
    ["feature", t("feedback.typeFeature")],
    ["improvement", t("feedback.typeImprovement")],
  ];
  const type = { value: "issue" };
  const typeButton = el("button", { type: "button", className: "dropdown-button" });
  typeButton.setAttribute("aria-haspopup", "listbox");
  typeButton.setAttribute("aria-expanded", "false");
  const typeList = el("ul", { className: "dropdown-list", role: "listbox", hidden: true });
  const typeItems = typeOptions.map(([value, label]) => {
    const item = el("li", { role: "option", tabIndex: -1, textContent: label });
    item.addEventListener("click", () => choose(value));
    item.addEventListener("keydown", (event) => {
      if (event.key === "Enter" || event.key === " ") {
        event.preventDefault();
        choose(value);
      } else if (event.key === "ArrowDown") {
        event.preventDefault();
        (item.nextElementSibling ?? typeList.firstElementChild).focus();
      } else if (event.key === "ArrowUp") {
        event.preventDefault();
        (item.previousElementSibling ?? typeList.lastElementChild).focus();
      }
    });
    typeList.appendChild(item);
    return { value, item };
  });
  function setOpen(open) {
    typeList.hidden = !open;
    typeButton.setAttribute("aria-expanded", String(open));
    if (open) {
      typeItems.find((o) => o.value === type.value).item.focus();
    }
  }
  function choose(value) {
    type.value = value;
    typeButton.textContent = typeOptions.find(([v]) => v === value)[1];
    typeItems.forEach((o) => o.item.setAttribute("aria-selected", String(o.value === value)));
    setOpen(false);
    typeButton.focus();
  }
  typeButton.addEventListener("click", () => setOpen(typeList.hidden));
  typeList.addEventListener("keydown", (event) => {
    if (event.key === "Escape") {
      setOpen(false);
      typeButton.focus();
    }
  });
  document.addEventListener("click", (event) => {
    if (!typeList.hidden && !typeList.parentElement?.contains(event.target)) {
      setOpen(false);
    }
  });
  choose("issue");
  const typeControl = el("div", { className: "dropdown" }, [typeButton, typeList]);
  const name = el("input", { type: "text", name: "name", maxLength: 80, required: true, autocomplete: "name" });
  const email = el("input", { type: "email", name: "email", maxLength: 200, autocomplete: "email" });
  const message = el("textarea", { name: "message", rows: 8, maxLength: 5000, required: true, minLength: 10 });
  // Honeypot: hidden from people, tempting to form-filling bots.
  const trap = el("input", { type: "text", name: "website", tabIndex: -1, autocomplete: "off", className: "feedback-trap" });
  const status = el("p", { className: "feedback-status", role: "status" });
  const send = el("button", { type: "submit", className: "feedback-send", textContent: t("feedback.send") });

  const form = el("form", { className: "feedback-form" }, [
    field("feedback.type", typeControl, undefined, "div"),
    field("feedback.name", name),
    field("feedback.email", email, "feedback.emailHint"),
    field("feedback.message", message),
    trap,
    el("div", { className: "feedback-actions" }, [send, status]),
  ]);
  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    send.disabled = true;
    status.className = "feedback-status";
    status.textContent = t("feedback.sending");
    try {
      const response = await fetch("/api/feedback", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({
          type: type.value,
          name: name.value.trim(),
          email: email.value.trim(),
          message: message.value.trim(),
          source: "web",
          lang: getLocale(),
          website: trap.value,
        }),
      });
      if (response.status === 400) {
        status.className = "feedback-status error";
        status.textContent = t("feedback.invalid");
      } else if (!response.ok) {
        throw new Error(String(response.status));
      } else {
        const result = await response.json();
        form.replaceChildren(
          el("p", { className: "feedback-status ok", textContent: t("feedback.sent") }),
          ...(result.issueUrl ? [el("p", {}, [el("a", { href: result.issueUrl, target: "_blank", rel: "noopener", textContent: t("feedback.sentLink") })])] : []),
        );
        return;
      }
    } catch (err) {
      status.className = "feedback-status error";
      status.textContent = t("feedback.failed", { msg: err.message });
    }
    send.disabled = false;
  });

  app.replaceChildren(el("div", { className: "feedback-page" }, [el("h1", { textContent: t("feedback.title") }), el("p", { className: "legal-intro", textContent: t("feedback.intro") }), form]));
}


export async function renderPrivacy() {
  renderLegalPage("privacy", "legal.privacyTitle", "legal.privacyIntro");
}


export async function renderTerms() {
  renderLegalPage("terms", "legal.termsTitle", "legal.termsIntro");
}

export async function renderAbout() {
  renderLegalPage("about", "legal.aboutTitle", "legal.aboutIntro");
  setTitle(t("legal.aboutTitle")); // the name is already in the title of the page
}
