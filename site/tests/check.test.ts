// The check of the finished folder: a built site passes, and each spoiled copy of it is refused.
import assert from "node:assert/strict";
import { appendFileSync, cpSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { after, before, test } from "node:test";
import { check, MOST_BYTES } from "../lib/check.ts";
import { fillHeaders } from "../lib/headers.ts";
import { Copy, emptyFolder } from "./copy.ts";

const expected = { texts: ["privacy", "support"], released: false };
let site: Copy;
before(() => {
  site = new Copy().build();
});
after(() => site.remove());

/** Copies the built site, spoils the copy and wants it refused. */
function refuses(why: RegExp, spoil: (folder: string) => void): void {
  const folder = emptyFolder();
  try {
    cpSync(site.upload, folder, { recursive: true });
    check(folder, expected);
    spoil(folder);
    assert.throws(() => check(folder, expected), why);
  } finally {
    rmSync(folder, { recursive: true, force: true, maxRetries: 5 });
  }
}
const add = (name: string, text: string) => (folder: string) => appendFileSync(join(folder, name), text);
const write = (name: string, text: string | Uint8Array) => (folder: string) => {
  mkdirSync(dirname(join(folder, name)), { recursive: true });
  writeFileSync(join(folder, name), text);
};
const change = (name: string, old: string | RegExp, changed: string) => (folder: string) => {
  const text = readFileSync(join(folder, name), "utf8");
  assert.notEqual(text.replace(old, changed), text, `${name} doesn't hold ${old}`);
  write(name, text.replace(old, changed))(folder);
};
const styles = (start: string) => {
  const name = readdirSync(join(site.upload, "assets")).find((one) => one.startsWith(start) && one.endsWith(".css"));
  assert.ok(name, start);
  return `assets/${name}`;
};

test("an open question never reaches a visitor", () => {
  const why = /a mark for an open question/;
  // In the text itself: the converter stops at the brackets, and the check at what the converter lets through.
  for (const [mark, stopped] of [
    ["[NEEDS VERIFICATION]", /PRIVACY\.md: Markdown that the converter doesn't know/],
    ["`[NEEDS VERIFICATION]`", /privacy\.html: a mark for an open question/],
    ["**NEEDS VERIFICATION**", /privacy\.html: a mark for an open question/],
  ] as const) {
    const open = new Copy();
    try {
      open.change("PRIVACY.md", "no tracking.", `no tracking. ${mark}`);
      open.refuses(stopped);
    } finally {
      open.remove();
    }
  }
  refuses(why, add("privacy.html", "<p>Words. <b>NEEDS VERIFICATION</b></p>"));
  refuses(why, add("404.html", "<p>[NEEDS\nVERIFICATION]</p>"));
  refuses(why, add(styles("Page"), "/* needs verification */"));
});

test("nothing of a draft or a placeholder is left", () => {
  refuses(/a rest of the draft/, add("index.html", "<p>Draft: later</p>"));
  refuses(/a rest of the draft/, add("index.html", "<p>TODO</p>"));
  refuses(/a placeholder is left/, add("index.html", "<p>{{unknown}}</p>"));
  assert.throws(() => fillHeaders("/*\n  X: y\n", []), /needs {{script hashes}} exactly once/);
});

test("it refuses every policy but the one, with the hashes of the scripts in the pages", () => {
  const why = /the policy for every page must be exactly/;
  refuses(why, change("_headers", /'sha256-[^']+'/, "'sha256-AAAA'"));
  refuses(why, change("_headers", "script-src ", "script-src 'sha256-AAAA' "));
  refuses(why, add("404.html", "<script>1</script>"));
  refuses(why, change("_headers", "style-src 'self'", "style-src 'self' 'unsafe-inline'"));
  refuses(why, change("_headers", "script-src ", "script-src https: "));
  refuses(why, change("_headers", "default-src 'none'; ", ""));
  refuses(why, change("_headers", "; frame-ancestors 'none'", ""));
  refuses(why, change("_headers", "Content-Security-Policy", "X-Policy"));
  refuses(why, change("_headers", "Content-Security-Policy:", "Content-Security-Policy-Report-Only:"));
});

test("it refuses a second place that sets the policy or takes it away", () => {
  const why = /only one line of _headers can name the policy/;
  refuses(why, add("_headers", "\n/privacy\n  ! Content-Security-Policy\n"));
  refuses(why, add("_headers", "\n/*\n  ! content-security-policy\n"));
  refuses(why, add("_headers", "\n/privacy\n  Content-Security-Policy: script-src https:\n"));
  refuses(why, change("_headers", "  Strict-Transport", "  ! Content-Security-Policy\n  Strict-Transport"));
});

test("it refuses a line too long for Cloudflare", () => {
  refuses(/a line of 2000 characters/, add("_headers", `# ${"x".repeat(2000)}`));
});

test("it refuses what loads from another address, or what isn't there", () => {
  for (const text of [
    '<img src="https://example.com/a.png" alt="">',
    '<img src="//example.com/a.png" alt="">',
    "<img alt='' src=https://example.com/a.png>",
    '<link rel="preload" href="https://example.com/a.css">',
    '<script src="https://example.com/a.js"></script>',
    '<img src="data:image/png;base64,AA" alt="">',
    '<img src="/missing.png" alt="">',
  ]) refuses(/loads something that isn't a file of this site/, add("index.html", text));
  refuses(/loads something/, add(styles("Page"), 'p{background:url("https://example.com/a.png")}'));
  refuses(/loads something/, add(styles("noscript"), '@import "https://example.com/a.css";'));
});

test("it refuses a script that names an address or stands outside the page", () => {
  refuses(/the script names an address/, change("index.html", '<script type="module">', "$&fetch('https://example.com');"));
  refuses(/a script outside the page/, (folder) => {
    write("assets/more.12345678.js", "1")(folder);
    add("index.html", '<script src="/assets/more.12345678.js"></script>')(folder);
  });
});

test("it refuses what the policy would block", () => {
  for (const text of ['<p style="color:red">x</p>', '<p onclick="x()">x</p>', "<style>p{}</style>", '<iframe title="x"></iframe>',
    "<form></form>", '<meta http-equiv="refresh" content="1">']) {
    refuses(/the policy forbids|the page can't have/, add("index.html", text));
  }
});

test("it refuses dead links, a second h1, a bare email address and a page that it can't read", () => {
  for (const link of ["/nowhere", "/#nowhere", "#nowhere", "/404", "/privacy.html", "/privacy/", "http://example.com", "javascript:x()"]) {
    refuses(/leads nowhere/, add("index.html", `<a href="${link}">x</a>`));
  }
  refuses(/one h1/, add("index.html", "<h1>x</h1>"));
  refuses(/outside email_off/, add("index.html", "<p>a@example.com</p>"));
  refuses(/a title and a description/, change("support.html", /<title>.*?<\/title>/, ""));
  refuses(/can't read the page/, add("index.html", '<p class="a>x</p>'));
});

test("it refuses a heavy page", () => {
  const picture = readdirSync(join(site.upload, "assets")).find((name) => name.startsWith("light-touch"))!;
  refuses(new RegExp(`index.html with everything it loads has \\d+ bytes, over ${MOST_BYTES}`), write(`assets/${picture}`, new Uint8Array(MOST_BYTES)));
});

test("it refuses files that it doesn't know, and a missing one", () => {
  // Cloudflare would obey the first ones, and publish the others.
  for (const name of ["_redirects", "_worker.js", "_routes.json", "notes.txt", "functions/a.js", ".assetsignore", "assets/old.12345678.webp",
    "more.html"]) refuses(/a file that isn't on the list FIXED/, write(name, "x"));
  refuses(/has no social\.png/, (folder) => rmSync(join(folder, "social.png")));
  refuses(/has no support\.html/, (folder) => rmSync(join(folder, "support.html")));
});
