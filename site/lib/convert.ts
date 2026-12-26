// Turns the Markdown of a text page into its HTML. It knows only the Markdown that docs/website.md names and stops at
// anything else, so that nothing reaches a visitor half converted. Astro's own Markdown would let it through.
import { readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { Refused } from "./refused.ts";

export const REPOSITORY = "https://github.com/Sour-Dev-Home/umbrapen";
export const MAIL = /[\w.+-]+@[\w-]+(?:\.[\w-]+)+/;

/** What a link can lead to: the repository's folder, and the texts in it that are pages (file: address). */
export interface Place {
  repository: string;
  pages: Record<string, string>;
}

export interface Converted {
  heading: string;
  /** The page's top: its heading and first words. */
  top: string;
  /** The rest, one part for each `## `. */
  main: string;
}

const PIECE = /`(?<code>[^`]+)`|\*\*(?<bold>[^*]+)\*\*|\[(?<text>[^\[\]]+)\]\((?<link>[^()\s]+)\)/g;
// What is left after the pieces above must be plain words.
const NOT_PLAIN = /[*`\[\]<>\\|~]|(?<![\p{L}\p{N}_])_|_(?![\p{L}\p{N}_])|:\/\/|&#?\w+;/u;

export const escapeHtml = (text: string) => text.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");
const escapeQuoted = (text: string) => escapeHtml(text).replaceAll('"', "&quot;").replaceAll("'", "&#x27;");
const start = (text: string) => text.trim().slice(0, 80);

/** The comments keep Cloudflare from replacing the address with a script of its own. */
export function mailLink(address: string, className = ""): string {
  const words = className ? address.replace("@", "<wbr>@") : address;
  return `<!--email_off--><a ${className && `class="${className}" `}href="mailto:${address}">${words}</a><!--/email_off-->`;
}

function plain(text: string): string {
  const found = NOT_PLAIN.exec(text);
  if (found) throw new Refused(`Markdown that the converter doesn't know, at “${found[0]}” in: ${start(text)}`);
  const quoted = text
    .replace(/(^|[\s(])"/g, "$1“").replaceAll('"', "”")
    .replace(/(^|[\s(])'/g, "$1‘").replaceAll("'", "’");
  return escapeHtml(quoted).replace(new RegExp(MAIL, "g"), (address) => mailLink(address));
}

/** With exactly this name: Windows also finds `security.md` for SECURITY.md, and the link would then be dead on GitHub. */
function isFile(repository: string, link: string): boolean {
  let folder = repository;
  for (const name of link.split("/")) {
    if (!statSync(folder).isDirectory() || !readdirSync(folder).includes(name)) return false;
    folder = join(folder, name);
  }
  return statSync(folder).isFile();
}

function addressOf(link: string, place: Place): string {
  const page = Object.hasOwn(place.pages, link) ? place.pages[link] : undefined;
  if (page) return page;
  if (/^https:\/\/[\w.-]+(\/[\w./-]*)?$/.test(link)) return link;
  if (/^[\w./-]+$/.test(link) && isFile(place.repository, link)) {
    return `${REPOSITORY}/blob/main/${link}`;
  }
  throw new Refused(`a link to neither a file in the repository nor an https address: ${link}`);
}

function inline(text: string, place: Place): string {
  let done = "";
  let at = 0;
  for (const piece of text.matchAll(PIECE)) {
    done += plain(text.slice(at, piece.index));
    at = piece.index + piece[0].length;
    const { code, bold, text: words, link } = piece.groups!;
    if (code !== undefined) done += `<code>${escapeQuoted(code)}</code>`;
    else if (bold !== undefined) done += `<b>${inline(bold, place)}</b>`;
    else done += `<a href="${escapeQuoted(addressOf(link!, place))}">${plain(words!)}</a>`;
  }
  return done + plain(text.slice(at));
}

function table(lines: string[], place: Place): string {
  const rows = lines.map((line) => {
    if (!/^\|.*\|$/.test(line)) throw new Refused(`a line in a table that doesn't begin and end with “|”: ${start(line)}`);
    return line.slice(1, -1).split("|").map((cell) => cell.trim());
  });
  const [first = [], rule = [], ...others] = rows;
  if (!others.length || rule.some((cell) => cell !== "---") || new Set(rows.map((row) => row.length)).size !== 1) {
    throw new Refused(`a table without a head, a line of |---| and rows of the same length: ${start(lines[0]!)}`);
  }
  const names = first.map((cell) => inline(cell, place));
  if (names.some((name) => name.includes("<"))) throw new Refused(`a table's head must be plain words: ${start(lines[0]!)}`);
  // The roles stay when the narrow layout turns the rows into cards, which would hide the table from a screen reader.
  const head = names.map((name) => `<th scope="col" role="columnheader">${name}</th>`).join("");
  const body = others.map((row) => `<tr role="row">${row.map((cell, at) =>
    `<td role="cell" data-column="${names[at]}">${inline(cell, place)}</td>`).join("")}</tr>\n`).join("");
  return `<table role="table"><thead role="rowgroup"><tr role="row">${head}</tr></thead>\n<tbody role="rowgroup">\n${body}</tbody></table>`;
}

function bullets(lines: string[], place: Place): string {
  const items: string[] = [];
  for (const line of lines) {
    if (line.startsWith("- ")) items.push(line.slice(2));
    else if (/^  [^\s\-*+#>|]/.test(line)) items.push(`${items.pop()} ${line.slice(2)}`);
    else throw new Refused(`a list with a line that is neither “- ” nor its continuation: ${start(line)}`);
  }
  return `<ul class="lines">${items.map((item) => `<li>${inline(item, place)}</li>`).join("")}</ul>`;
}

interface Block {
  kind: "h1" | "h2" | "p" | "ul" | "table";
  html: string;
}

function readBlock(block: string, place: Place): Block {
  const lines = block.split("\n");
  if (lines.some((line) => line.endsWith("  ") || line.includes("\t"))) {
    throw new Refused(`two spaces at a line's end, or a tab: ${start(lines[0]!)}`);
  }
  const heading = /^(#{1,2}) (\S.*)$/.exec(block);
  if (heading) return { kind: heading[1] === "#" ? "h1" : "h2", html: inline(heading[2]!, place) };
  if (block.startsWith("- ")) return { kind: "ul", html: bullets(lines, place) };
  if (block.startsWith("|")) return { kind: "table", html: table(lines, place) };
  if (lines.some((line) => /^(\s|#|>|[-+*=]|\d+[.)]|\||:)/.test(line) && !line.startsWith("**"))) {
    throw new Refused(`Markdown that the converter doesn't know, in: ${block.slice(0, 120)}`);
  }
  return { kind: "p", html: `<p>${inline(lines.join(" "), place)}</p>` };
}

export function convert(markdown: string, place: Place): Converted {
  const text = markdown.replaceAll("\r\n", "\n").replace(/^\n+|\n+$/g, "");
  const blocks = text.split(/\n(?:[ \t]*\n)+/).map((block) => readBlock(block, place));
  const [title] = blocks;
  if (title?.kind !== "h1" || blocks.filter(({ kind }) => kind === "h1").length !== 1) {
    throw new Refused("the text must begin with its only “# ” heading");
  }
  const second = blocks.findIndex(({ kind }) => kind === "h2");
  const first = second < 0 ? blocks.length : second;
  const lead = blocks.slice(1, first);
  if (lead.some(({ kind }) => kind !== "p")) throw new Refused("only paragraphs can stand before the first “## ” heading");
  const top = `<div class="two"><h1>${title.html}</h1>\n<div class="end">${lead.map(({ html }) => html).join("")}</div></div>`;

  // A table takes both columns. What stands between tables goes together into the right one.
  const parts: string[] = [];
  let cell = "";
  const closeCell = () => {
    if (cell) parts.push(`<div class="rest">${cell}</div>`);
    cell = "";
  };
  for (const { kind, html } of blocks.slice(first)) {
    if (kind === "h2") {
      closeCell();
      parts.push(`${parts.length ? "</div>\n" : ""}<div class="two fact"><h2>${html}</h2>`);
    } else if (kind === "table") {
      closeCell();
      parts.push(html);
    } else cell += html;
  }
  closeCell();
  return { heading: title.html, top, main: `${parts.join("\n")}${parts.length ? "</div>" : ""}` };
}
