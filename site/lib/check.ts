// What must be true of the finished folder, whatever made it. build.ts gives nothing away that fails here.
import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { MAIL } from "./convert.ts";
import { rule, scriptHashes, sources } from "./headers.ts";
import { readTags, type Tag } from "./html.ts";
import { Refused } from "./refused.ts";

/** A page with everything it can load. Cloudflare doesn't compress it (no-transform in _headers). */
export const MOST_BYTES = 300_000;
const LONGEST_LINE = 2000; // Cloudflare's limit for a line in _headers
/** The files with an address of their own. Cloudflare would obey some others, such as _redirects and _worker.js. */
const FIXED = ["_headers", "apple-touch-icon.png", "favicon.ico", "gabarito-OFL.txt", "icon.svg", "robots.txt", "social.png"];
/** Files that the build names after their content. No .js: scripts stand in the page. */
const GENERATED = /^assets\/[\w-]+\.[\w-]{8}\.(css|svg|webp|woff2)$/;
const NOT_OUT = /only development builds|not out yet|not released yet|isn[’']t released|being tested|isn[’']t ready yet|the first version will/i;
/** Written here a second time on purpose: a change in _headers alone can't loosen it. */
const policyFor = (hashes: string[]) => `default-src 'none'; script-src ${sources(hashes)}; style-src 'self'; img-src 'self'; `
  + "font-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
const LOADS = ["src", "srcset", "poster", "data", "action", "formaction", "xlink:href", "background"];
const FORBIDDEN = ["style", "iframe", "object", "embed", "base", "form"];

export interface Expected {
  /** Every page but index.html and 404.html, without .html. */
  texts: string[];
  released: boolean;
}

export const filesIn = (folder: string) =>
  readdirSync(folder, { recursive: true, withFileTypes: true })
    .filter((entry) => !entry.isDirectory())
    .map((entry) => join(entry.parentPath, entry.name).slice(join(folder, "/").length).replaceAll("\\", "/"))
    .sort();

function cssLoads(css: string): string[] {
  const text = css.replace(/\/\*[^]*?\*\//g, "");
  return [...text.matchAll(/url\(\s*["']?([^"')]*)/g)].map((found) => found[1]!).concat(text.match(/@import[^;]*/g) ?? []);
}

const pageLoads = (tags: Tag[]) => tags.flatMap(({ name, attributes }) => {
  const loads = LOADS.flatMap((key) => attributes.get(key) ?? []);
  const href = attributes.get("href");
  const loaded = href !== undefined && !["a", "area"].includes(name) && attributes.get("rel") !== "canonical";
  return loaded ? [...loads, href] : loads;
});

export function check(folder: string, { texts, released }: Expected): void {
  const wrong: string[] = [];
  const files = filesIn(folder);
  const pageNames = ["index", "404", ...texts].map((name) => `${name}.html`);
  const missing = [...FIXED, ...pageNames].filter((name) => !files.includes(name));
  if (missing.length) throw new Refused(`the finished folder has no ${missing.join(", ")}`);

  const read = (name: string) => readFileSync(join(folder, name), "utf8");
  const pages = new Map(pageNames.map((name) => [name, { text: read(name), tags: readTags(read(name)) }]));
  const styles = new Map(files.filter((name) => name.endsWith(".css")).map((name) => [name, cssLoads(read(name))]));

  // ---------- only files that we know, and each of them used ----------
  const used = new Set<string>();
  const load = (where: string, names: string[]) => {
    for (const name of names) {
      if (/^\/[\w./-]+$/.test(name) && files.includes(name.slice(1))) used.add(name.slice(1));
      else wrong.push(`${where}: loads something that isn't a file of this site: ${name.slice(0, 80)}`);
    }
  };
  for (const [name, { tags }] of pages) load(name, pageLoads(tags));
  for (const [name, loads] of styles) load(name, loads);
  for (const name of files) {
    if (FIXED.includes(name) || pageNames.includes(name) || (GENERATED.test(name) && used.has(name))) continue;
    wrong.push(`${name}: a file that isn't on the list FIXED in lib/check.ts and that no page uses`);
  }

  // ---------- the headers ----------
  const headers = read("_headers");
  const policy = policyFor(scriptHashes([...pages.values()].map(({ tags }) => tags)));
  if (rule(headers, "/*").set.find(([name]) => name === "Content-Security-Policy")?.[1] !== policy) {
    wrong.push(`_headers: the policy for every page must be exactly: ${policy}`);
  }
  // Cloudflare joins what two rules set, and takes away what a later one names with `!`, in small letters too.
  if (headers.match(/content-security-policy/gi)?.length !== 1) wrong.push("_headers: only one line of _headers can name the policy");
  if (headers.split("\n").some((line) => line.length >= LONGEST_LINE)) {
    wrong.push(`_headers: a line of ${LONGEST_LINE} characters or more, which Cloudflare refuses`);
  }

  // ---------- nothing unfinished ----------
  for (const name of files) {
    if (!/\.(html|css|svg|txt)$|^_headers$/.test(name) || name === "gabarito-OFL.txt") continue;
    const text = read(name);
    if (/NEEDS[\s_-]*VERIFICATION/i.test(text)) wrong.push(`${name}: a mark for an open question would reach visitors`);
    if (/\{\{[\w ]*\}\}/.test(text)) wrong.push(`${name}: a placeholder is left`);
    if (/\bdraft\b|\bTODO\b/i.test(text)) wrong.push(`${name}: a rest of the draft is left`);
  }

  // ---------- each page ----------
  const idsOf = (name: string) => pages.get(name)?.tags.map(({ attributes }) => attributes.get("id")) ?? [];
  for (const [name, { text, tags }] of pages) {
    for (const tag of tags) {
      for (const key of tag.attributes.keys()) {
        if (key === "style" || key.startsWith("on")) wrong.push(`${name}: the policy forbids ${key}= in <${tag.name}>`);
      }
      if (FORBIDDEN.includes(tag.name) || tag.attributes.has("http-equiv")) wrong.push(`${name}: the page can't have <${tag.name}>`);
      if (tag.name === "script" && tag.attributes.has("src")) wrong.push(`${name}: a script outside the page, which the policy forbids`);
      if (tag.name === "script" && tag.content.includes("://")) wrong.push(`${name}: the script names an address`);
      const link = ["a", "area"].includes(tag.name) ? tag.attributes.get("href") : undefined;
      if (link === undefined || /^https:\/\/[\w.-]+(\/|$)|^mailto:/.test(link)) continue;
      const [place = "", part] = link.split("#");
      const target = place === "" ? name : place === "/" ? "index.html" : `${place.slice(1)}.html`;
      const known = pages.has(target) && target !== "404.html" && /^(\/[\w-]*)?$/.test(place);
      if ((!known && place) || (part !== undefined && !idsOf(target).includes(part))) {
        wrong.push(`${name}: a link that leads nowhere: ${link.slice(0, 80)}`);
      }
    }
    if (tags.filter((tag) => tag.name === "h1").length !== 1 || !text.includes('<html lang="en">')) {
      wrong.push(`${name}: needs one h1 and its language`);
    }
    if (!/<title>[^<]+<\/title>/.test(text) || !/name="description" content="[^"]+"/.test(text)) {
      wrong.push(`${name}: needs a title and a description`);
    }
    if (MAIL.test(text.replace(/<!--email_off-->[^]*?<!--\/email_off-->/g, ""))) {
      wrong.push(`${name}: an email address outside email_off, which Cloudflare could replace`);
    }
    const notOut = released && NOT_OUT.exec(text);
    if (notOut) wrong.push(`${name}: says “${notOut[0]}”, but released is true`);
  }
  // Only now is everything that a page loads a file here.
  if (!wrong.length) {
    for (const name of pageNames) {
      const total = weight(folder, name);
      if (total > MOST_BYTES) wrong.push(`${name} with everything it loads has ${total} bytes, over ${MOST_BYTES}`);
    }
  }
  if (wrong.length) throw new Refused(["the finished pages aren't right:", ...wrong].join("\n  "));
}

/** A page with everything it can load, uncompressed, also what only a browser without JavaScript needs. */
export function weight(folder: string, page: string): number {
  const read = (name: string) => readFileSync(join(folder, name), "utf8");
  const names = new Set(pageLoads(readTags(read(page))));
  for (const name of [...names]) {
    if (name.endsWith(".css")) for (const loaded of cssLoads(read(name))) names.add(loaded);
  }
  return [page, ...names].reduce((sum, name) => sum + statSync(join(folder, name)).size, 0);
}
