// The headers that Cloudflare sends with the pages: site/_headers, with the hashes of the scripts filled in.
import { createHash } from "node:crypto";
import type { Tag } from "./html.ts";
import { Refused } from "./refused.ts";

const PLACE = "{{script hashes}}";

export const hashOf = (script: string) => `sha256-${createHash("sha256").update(script, "utf8").digest("base64")}`;

export const scriptHashes = (pages: Iterable<Tag[]>) =>
  [...new Set([...pages].flat().filter(({ name }) => name === "script").map(({ content }) => hashOf(content)))].sort();

/** The hashes as the policy writes them. */
export const sources = (hashes: string[]) => hashes.map((hash) => `'${hash}'`).join(" ") || "'none'";

export function fillHeaders(template: string, hashes: string[]): string {
  if (template.split(PLACE).length !== 2) throw new Refused(`_headers needs ${PLACE} exactly once`);
  return template.replace(PLACE, sources(hashes));
}

/** What a rule such as `/*` sets, and what it takes away again with `! Name`. */
export function rule(headers: string, path: string): { set: [string, string][]; removed: string[] } {
  const lines = headers.split("\n");
  const from = lines.indexOf(path) + 1;
  const set: [string, string][] = [];
  const removed: string[] = [];
  if (!from) return { set, removed };
  for (const line of lines.slice(from)) {
    const header = /^  (?:! (?<gone>[\w-]+)|(?<name>[\w-]+): (?<value>.+))$/.exec(line)?.groups;
    if (!header) break;
    if (header.gone) removed.push(header.gone);
    else set.push([header.name!, header.value!]);
  }
  return { set, removed };
}
