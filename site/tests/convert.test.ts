// The Markdown of the text pages: what becomes of it, and what stops the build.
import assert from "node:assert/strict";
import { test } from "node:test";
import { convert, REPOSITORY as GITHUB, type Place } from "../lib/convert.ts";
import { Refused } from "../lib/refused.ts";
import { REPOSITORY } from "./copy.ts";

const place: Place = { repository: REPOSITORY, pages: { "PRIVACY.md": "/privacy", "site/texts/pen.md": "/pen" } };
const html = (markdown: string) => {
  const { top, main } = convert(`# Title\n\nLead.\n\n## Part\n\n${markdown}`, place);
  return top + main;
};

test("it converts what the texts use", () => {
  for (const [markdown, expected] of [
    ["One\ntwo **bold `x`** end.", "<p>One two <b>bold <code>x</code></b> end.</p>"],
    ["- a\n  more\n- **b:** c", '<ul class="lines"><li>a more</li><li><b>b:</b> c</li></ul>'],
    ["| A | B |\n|---|---|\n| `c` | d |", '<td role="cell" data-column="A"><code>c</code></td>'],
    ["Say \"yes\" ('no'), it's Windows' own.", "Say “yes” (‘no’), it’s Windows’ own."],
    ['`a"b`', "<code>a&quot;b</code>"],
    ["Tom & Ann", "Tom &amp; Ann"],
    ["`<b>&`", "<code>&lt;b&gt;&amp;</code>"],
    ["Write to a@example.com.", '<!--email_off--><a href="mailto:a@example.com">a@example.com</a><!--/email_off-->.'],
  ] as const) assert.ok(html(markdown).includes(expected), `${markdown}\n${html(markdown)}`);
});

test("Windows' line ends change nothing", () => {
  const text = "# Title\n\nLead.\n\n## Part\n\n- a\n  b\n\nWords\nmore.\n";
  assert.deepEqual(convert(text.replaceAll("\n", "\r\n"), place), convert(text, place));
});

test("links lead to the site or to GitHub", () => {
  for (const [link, expected] of [
    ["PRIVACY.md", "/privacy"],
    ["site/texts/pen.md", "/pen"],
    ["SECURITY.md", `${GITHUB}/blob/main/SECURITY.md`],
    ["docs/troubleshooting.md", `${GITHUB}/blob/main/docs/troubleshooting.md`],
    ["https://example.com/a", "https://example.com/a"],
  ]) assert.ok(html(`[x](${link})`).includes(`<a href="${expected}">x</a>`), link);
});

test("it refuses every other link", () => {
  for (const link of ["missing.md", "docs", "../x.md", "/etc/x", "http://example.com", "javascript:alert", "#part", "//example.com",
    "docs/../SECURITY.md", 'https://example.com/"x', "constructor",
    // Windows finds these, but GitHub and the site wouldn't.
    "privacy.md", "security.md", "Docs/troubleshooting.md", "docs//troubleshooting.md", "docs/./troubleshooting.md", "SECURITY.md."]) {
    assert.throws(() => html(`[x](${link})`), Refused, link);
  }
});

test("it refuses Markdown it doesn't know", () => {
  for (const markdown of ["### Third level", "> quote", "1. one", "2) two", "* star", "+ plus", "---", "Title\n===", "```\ncode\n```",
    "    code", "- a\n  - nested", "- a\nlazy", "text\n- list at once", "a *b*", "a _b_", "a ~~b~~", "![x](y.png)", "[x][y]",
    "<b>x</b>", "a \\* b", "a &amp; b", "see https://example.com", "two  \nlines", "a\tb", "`open", "**open",
    "| A |\n|---|\n| a | b |", "| A |\n|:--|\n| a |", "| A |\n|---|", "|a|\ntext", "# Second title", "[x]: y", "Wait. [LATER]"]) {
    assert.throws(() => html(markdown), Refused, markdown);
  }
});

test("a text begins with its one title, and with words before the first part", () => {
  for (const text of ["", "Words", "## Part\n\n# Title", "# Title\n\n- a list\n\n## Part"]) {
    assert.throws(() => convert(text, place), Refused, text);
  }
  assert.equal(convert("# Only a title", place).main, "");
});
