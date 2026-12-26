// Reads the tags of a finished page, for the check. It stops at anything it can't read, so nothing is overlooked.
import { Refused } from "./refused.ts";

export interface Tag {
  name: string;
  attributes: Map<string, string>;
  /** What stands in a <script> or <style>. */
  content: string;
}

const PIECE = /<!--[^]*?-->|<!doctype html>|<\/[a-z][\w-]*\s*>|<(?<name>[a-z][\w-]*)(?<attributes>(?:\s+[^\s=>"'/]+(?:\s*=\s*(?:"[^"]*"|'[^']*'|[^\s"'=<>`]+))?)*)\s*\/?>|</gi;
const ATTRIBUTE = /([^\s=>"'/]+)(?:\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s"'=<>`]+)))?/g;

export function readTags(page: string): Tag[] {
  const tags: Tag[] = [];
  PIECE.lastIndex = 0;
  for (let found = PIECE.exec(page); found; found = PIECE.exec(page)) {
    if (found[0] === "<") throw new Refused(`the check can't read the page at: ${page.slice(found.index, found.index + 80)}`);
    const name = found.groups?.name?.toLowerCase();
    if (!name) continue;
    const attributes = new Map<string, string>();
    for (const [, key, ...values] of found.groups!.attributes!.matchAll(ATTRIBUTE)) {
      attributes.set(key!.toLowerCase(), (values.find((value) => value !== undefined) ?? "").replaceAll("&amp;", "&"));
    }
    let content = "";
    if (name === "script" || name === "style") {
      const end = page.toLowerCase().indexOf(`</${name}`, PIECE.lastIndex);
      if (end < 0) throw new Refused(`a <${name}> without an end`);
      content = page.slice(PIECE.lastIndex, end);
      PIECE.lastIndex = end;
    }
    tags.push({ name, attributes, content });
  }
  return tags;
}
