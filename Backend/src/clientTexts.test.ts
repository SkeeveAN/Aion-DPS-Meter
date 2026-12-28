import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const CLIENT = path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "..", "Client");
const UI = path.join(CLIENT, "Ui");
const LANGUAGES = ["en", "de", "fr", "es", "ru", "zh", "zh-TW", "pt", "ja", "ko"];
const lineOf = (text: string, index: number) => text.slice(0, index).split("\n").length;

// The client is there in ten languages. A word typed into a window's markup stays English in all of them ("Time", "Hits" and "Total" in the player details until 2026-12-28), so every text has to
// come from Client/assets/i18n/ui_strings.json ({local:Loc Key}). The same in every language and therefore fine: "DPS" and sizes in pixels.
test("client windows: no text is typed into the markup, every one comes from the language file", () => {
  const word = /\p{L}{2}/u;
  const fixed: string[] = [];
  for (const file of readdirSync(UI, { recursive: true, encoding: "utf8" }).filter((f) => f.endsWith(".xaml"))) {
    const xaml = readFileSync(path.join(UI, file), "utf8").replace(/<!--[\s\S]*?-->/g, (comment) => comment.replace(/[^\n]/g, " "));
    const texts = /(?<![\w.])(?:Text|Header|Content|ToolTip|Title)="([^"]*)"|Property="(?:Text|Header|Content|ToolTip|Title)"\s+Value="([^"]*)"/g;
    for (const match of xaml.matchAll(texts)) {
      const value = match[1] ?? match[2];
      const binding = value.startsWith("{") && !value.startsWith("{}");
      // of a binding only the words around the number count: StringFormat={}{0:F1}% of the total
      const shown = binding ? (/StringFormat=(.*)}$/.exec(value)?.[1] ?? "").replace(/\{[^}]*\}|^[A-Z]\d$/g, "") : value;
      if (word.test(shown) && shown !== "DPS" && !/^\d+ px$/.test(shown)) {
        fixed.push(`${file}:${lineOf(xaml, match.index)} "${shown}"`);
      }
    }
  }
  assert.deepEqual(fixed, []);
});

/** The text that starts with the quote at `quote`, without the values filled in ("{…}" of a $"…"), and where it ends. */
function textAt(code: string, quote: number): { shown: string; end: number } {
  const filled = code[quote - 1] === "$";
  let shown = "";
  let i = quote + 1;
  while (i < code.length && code[i] !== '"') {
    if (code[i] === "\\") {
      shown += " ";
      i += 2;
    } else if (filled && code[i] === "{" && code[i + 1] !== "{") {
      let depth = 1;
      for (i++; depth > 0; i++) {
        if (code[i] === '"') i = textAt(code, i).end;
        else if (code[i] === "{") depth++;
        else if (code[i] === "}") depth--;
      }
      shown += " ";
    } else {
      shown += code[i++];
    }
  }
  return { shown, end: i };
}

/** The texts typed between the bracket at `open` and the one that closes it; the name of a text is none: loc["Key"], Loc("Key"), Say("Key", …). */
function textsInCall(code: string, open: number): string[] {
  const texts: string[] = [];
  let depth = 0;
  for (let i = open; i < code.length; i++) {
    if (code[i] === '"') {
      const { shown, end } = textAt(code, i);
      if (!/(?:\[|\b(?:Loc|Say|T)\()\$?$/.test(code.slice(Math.max(0, i - 8), i))) {
        texts.push(shown);
      }
      i = end;
    } else if (code[i] === "(") {
      depth++;
    } else if (code[i] === ")" && --depth === 0) {
      break;
    }
  }
  return texts;
}

// The same for the code: a question, an error or a hint written as English (or German) words in the source reaches every player in that one language. Until 2026-12-28 these were the buttons "Yes",
// "No" and "Cancel" of every question, the messages of the update check and of the copy buttons, and "Aion DPS konnte nicht starten".
test("client code: no message, hint or file type is typed into the code, every one comes from the language file", () => {
  // the names of the program and what reads the same in every language; windows without a frame carry a title nobody sees (their name for the program itself)
  const same = /Aion DPS( Notice| Shop Cards| Designer Button)?|Daevas Power Suite|aiondps\.com|\b(OK|DPS|BETA|JSON|PVE|PVP)\b|\*\.[\w-]+/g;
  const fixed: string[] = [];
  // without the pictures and trials the tests ask for, which no player sees
  const sources = readdirSync(CLIENT, { recursive: true, encoding: "utf8" }).filter((f) => f.endsWith(".cs") && !/(^|[\\/])(obj|bin)[\\/]|SelfCheck|ToolRender/.test(f));
  for (const file of sources) {
    const code = readFileSync(path.join(CLIENT, file), "utf8").replace(/^[ \t]*\/\/.*$/gm, "");
    const check = (at: number, shown: string) => {
      if (/\p{L}{2}/u.test(shown.replace(same, ""))) {
        fixed.push(`${file}:${lineOf(code, at)} "${shown}"`);
      }
    };
    for (const call of code.matchAll(/\b(?:MessageBox\.Show|ThemedMessageBox\.(?:Show|Build|AskUnsaved|AskOverwrite)|AddButton)\(/g)) {
      for (const shown of textsInCall(code, call.index + call[0].length - 1)) {
        check(call.index, shown);
      }
    }
    for (const set of code.matchAll(/(?<!editor\.\w+\.)\b(?:ToolTip|Content|Text|Header|Title|Filter)\s*=\s*\$?"/g)) {
      check(set.index, textAt(code, set.index + set[0].length - 1).shown);
    }
  }
  assert.deepEqual(fixed, []);
});

// A text without one of the ten languages is shown in English there; 175 of them were like that until 2026-12-28 (the whole dummy test, the network page and the checklist).
test("client texts: every text is there in all ten languages, and none asks for a value the program does not fill in", () => {
  const texts = JSON.parse(readFileSync(path.join(CLIENT, "assets", "i18n", "ui_strings.json"), "utf8")) as Record<string, Record<string, string>>;
  const missing: string[] = [];
  const unfilled: string[] = [];
  const values = (text: string) => [...text.matchAll(/\{(\d+)[^}]*\}/g)].map((m) => m[1]);
  for (const [key, text] of Object.entries(texts)) {
    const without = LANGUAGES.filter((language) => !text[language]?.trim());
    if (without.length > 0) {
      missing.push(`${key}: ${without.join(" ")}`);
    }
    // a language may leave a value out (a weekday that would have to be declined), but a {1} the English text does not have ends in an error when the text is filled in
    const asking = LANGUAGES.filter((language) => values(text[language] ?? "").some((value) => !values(text.en ?? "").includes(value)));
    if (asking.length > 0) {
      unfilled.push(`${key}: ${asking.join(" ")}`);
    }
  }
  assert.deepEqual(missing, []);
  assert.deepEqual(unfilled, []);
});
