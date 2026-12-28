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
      if ((word.test(shown) && shown !== "DPS" && !/^\d+ px$/.test(shown)) || /^[hms]$/.test(shown)) {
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

/** Every text typed into a source file, without the values filled in, and where it starts and ends; comments are left out. */
function* textsOf(code: string): Generator<{ at: number; shown: string; end: number }> {
  const after = (sign: string, from: number) => {
    const found = code.indexOf(sign, from);
    return found < 0 ? code.length : found + sign.length - 1;
  };
  for (let i = 0; i < code.length; i++) {
    if (code.startsWith("//", i)) {
      i = after("\n", i);
    } else if (code.startsWith("/*", i)) {
      i = after("*/", i + 2);
    } else if (code[i] === "'" && /^'(?:\\.|[^\\'])'/.test(code.slice(i, i + 4))) {
      i = after("'", i + (code[i + 1] === "\\" ? 3 : 2)); // a single sign: '"'
    } else if (code.startsWith('"""', i)) {
      i = after('"""', i + 3); // a page or a table of a trial
    } else if (code[i] === '"' && /@\$?$/.test(code.slice(Math.max(0, i - 2), i))) {
      do i = after('"', i + 1);
      while (code[++i] === '"'); // @"…": a doubled quote is part of the text
      i--;
    } else if (code[i] === '"') {
      const { shown, end } = textAt(code, i);
      yield { at: i, shown, end };
      i = end;
    }
  }
}

// "2 h 05 min 30 s" is "2시간 05분 30초" in Korean and "2 ч 05 мин 30 с" in Russian, and "02.12." is the 12th of February to an American: lengths of time, distances and days are written by TimeText and
// DistanceText (words in the program's language, day and month in the order of Windows), nobody else types a unit or an order of day and month. Until 2026-12-29 some twenty windows did.
test("client code: units of time and distance and the order of a date are written in one place", () => {
  const typed: string[] = [];
  const sources = readdirSync(CLIENT, { recursive: true, encoding: "utf8" }).filter((f) => f.endsWith(".cs") && !/(^|[\\/])(obj|bin)[\\/]|SelfCheck|ToolRender|StressTest|ViewCheck|Program\.cs|TimeText\.cs/.test(f));
  for (const file of sources) {
    const code = readFileSync(path.join(CLIENT, file), "utf8").replace(/^[ \t]*\/\/.*$/gm, "");
    for (const { at, shown, end } of textsOf(code)) {
      assert.ok(!shown.includes("\n"), `the reader of this test lost its place in ${file}:${lineOf(code, at)}`);
      const unit = /(?:^|[ \d])(?:h|min|s|ms|m|km|kB\/s)(?= |$)/;
      const alone = !/\p{L}{2}/u.test(shown.replace(/\b(?:min|ms|km|kB|in)\b/g, "")); // words around it: a line of a log
      const field = /\bText = $/.test(code.slice(Math.max(0, at - 8), at)) && /^(h|min|s|ms)$/.test(shown);
      const drawing = /^M ?[\d.]/.test(shown); // the path of a symbol: "M 20.3 4.3 a 19.7 …"
      if ((/[ \d]/.test(shown) && unit.test(shown) && alone && !drawing) || field) {
        typed.push(`${file}:${lineOf(code, at)} "${shown}"`);
      }
      if (/(?:^|:)(?:ddd )?dd?\. ?M{1,4}\b/.test(code.slice(at + 1, end)) || /\{[^{}"]*:(?:ddd|dd?\.)[^{}"]*\}/.test(code.slice(at, end))) {
        typed.push(`${file}:${lineOf(code, at)} date "${code.slice(at + 1, end)}"`);
      }
    }
  }
  assert.deepEqual(typed, []);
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

// A copy of the English text counts as "there", but it is no translation: "Main attributes" stood like that in seven languages, the labels of the list's modes in four. In a language with a script of
// its own only names and abbreviations may read as in English. The game has no Chinese texts we could take a name from, and a name is never made up: those stay English in Chinese.
test("client texts: no language with its own script has a copy of the English text", () => {
  const texts = JSON.parse(readFileSync(path.join(CLIENT, "assets", "i18n", "ui_strings.json"), "utf8")) as Record<string, Record<string, string>>;
  const same = /^(?:Δ )?(?:i?DPS|HPS|DTPS|P[Vv][EP]|Ping|Akatsuki Legion)$/;
  const nameWithoutChinese = /^(?:Character\.Lord|Profile\.Board|Checklist\.(?:Region|Pass|DaevaPass)|Settings\.FarmMap|Craft\.Sample|Best\.Layer2)/;
  const copies = Object.entries(texts).flatMap(([key, text]) => {
    const words = text.en.replace(/\{[^}]*\}/g, "");
    if (!/[A-Za-z]{3}/.test(words) || same.test(words)) return [];
    const copied = ["ru", "zh", "zh-TW", "ja", "ko"].filter((language) => text[language] === text.en && !(language.startsWith("zh") && nameWithoutChinese.test(key)));
    return copied.length > 0 ? [`${key} "${text.en}": ${copied.join(" ")}`] : [];
  });
  assert.deepEqual(copies, []);
});

// The tables with names from the game (zones, monsters, pets, events ...) carry the eight languages of the game; the regions of the pets had five of them until 2026-12-29.
test("client data: every name of the game is there in the eight languages of the game", () => {
  const assets = path.join(CLIENT, "assets");
  const incomplete: string[] = [];
  const walk = (value: unknown, where: string) => {
    if (value === null || typeof value !== "object") return;
    const names = value as Record<string, unknown>;
    if (typeof names.en === "string" && typeof names.de === "string") {
      const without = LANGUAGES.filter((language) => !language.startsWith("zh") && !names[language]);
      if (without.length > 0) incomplete.push(`${where} "${names.en}": ${without.join(" ")}`);
      return;
    }
    for (const [key, inner] of Object.entries(names)) walk(inner, `${where}/${key}`);
  };
  for (const file of readdirSync(assets, { recursive: true, encoding: "utf8" }).filter((f) => f.endsWith(".json"))) {
    walk(JSON.parse(readFileSync(path.join(assets, file), "utf8").replace(/^\uFEFF/, "")), file);
  }
  assert.deepEqual(incomplete, []);
});
