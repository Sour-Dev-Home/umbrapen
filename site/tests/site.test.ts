// The real site: what is on its pages, how it is sent, and what Cloudflare is told.
import assert from "node:assert/strict";
import { cpSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, symlinkSync, writeFileSync } from "node:fs";
import { request, type IncomingHttpHeaders } from "node:http";
import type { AddressInfo } from "node:net";
import { join } from "node:path";
import { after, before, test } from "node:test";
import { filesIn } from "../lib/check.ts";
import { hashOf, rule } from "../lib/headers.ts";
import { readTags } from "../lib/html.ts";
import { serve } from "../lib/serve.ts";
import { readTexts } from "../lib/texts.ts";
import { differences } from "../publish/live.ts";
import { wrongIn } from "../publish/settings.ts";
import { Copy, emptyFolder, REPOSITORY, SITE } from "./copy.ts";

let site: Copy;
const copies: Copy[] = [];
const copy = () => {
  const made = new Copy();
  copies.push(made);
  return made;
};
before(() => {
  site = copy().build();
});
after(() => copies.forEach((one) => one.remove()));

test("the whole text of both files is on their pages, word for word", () => {
  const words = (text: string) => text.replace(/[^\p{L}\p{N}_%/]+/gu, " ").trim();
  for (const [file, page] of [["PRIVACY.md", "privacy.html"], ["SUPPORT.md", "support.html"]] as const) {
    const shown = words(site.read(page).replace(/<[^>]+>/g, " ").replaceAll("&amp;", "&"));
    const text = readFileSync(join(REPOSITORY, file), "utf8").replaceAll("\r\n", "\n").replace(/\]\([^)]*\)/g, "]");
    for (const block of text.split(/\n\n|\n(?=[-|])/)) assert.ok(shown.includes(words(block)), `${file}: ${block}`);
  }
});

test("the menu marks the page that one is on, and no other", () => {
  for (const [name, marked] of [["index", []], ["privacy", ["/privacy"]], ["support", ["/support"]], ["404", []]] as const) {
    const found = readTags(site.read(`${name}.html`)).filter(({ attributes }) => attributes.has("aria-current"));
    assert.deepEqual(found.map(({ attributes }) => [attributes.get("href"), attributes.get("aria-current")]), marked.map((link) => [link, "page"]));
  }
});

test("a change in the file changes the page, and Markdown it doesn't know stops the build", () => {
  const changed = copy();
  changed.change("SUPPORT.md", "it can take some days", "it can take a <week");
  changed.refuses(/SUPPORT\.md: Markdown that the converter doesn't know/);
  changed.change("SUPPORT.md", "a <week", "a week & more");
  assert.ok(changed.build().read("support.html").includes("it can take a week &amp; more"));
});

test("a Markdown file in texts/ is a new page, and nothing else is needed", () => {
  const more = copy();
  const text = "# Pen & paper\n\nWords.\n\n## More\n\nSee [Privacy](PRIVACY.md) and [this](site/texts/pen-help.md).\n";
  more.write("site/texts/pen-help.md", text);
  more.refuses(/pen-help\.md: must begin with/);
  more.write("site/texts/pen-help.md", `---\ndescription: About the pen.\n---\n${text}`);
  const page = more.build().read("pen-help.html");
  assert.ok(page.includes("<title>Pen &amp; paper: Umbrapen</title>"));
  assert.ok(page.includes('<meta name="description" content="About the pen.">'));
  assert.ok(page.includes('<link rel="canonical" href="https://umbrapen.com/pen-help">'));
  assert.ok(page.includes('<a href="/privacy">Privacy</a> and <a href="/pen-help">this</a>'));
  more.write("site/texts/privacy.md", text);
  more.refuses(/privacy\.md: its name can't be an address/);
});

test("a folder that isn't known by its exact name stops the build, so no text is left out in silence", () => {
  for (const name of ["Texts", "text", "Public"]) {
    const more = copy();
    if (name === "Public") rmSync(join(more.folder, "site/public"), { recursive: true });
    more.write(`site/${name}/pen-help.md`, "---\ndescription: x\n---\n# Pen\n");
    assert.throws(() => readTexts(more.folder), new RegExp(`site/${name}: a folder that isn't known`), name);
  }
  const more = copy();
  more.write("site/texts/pen-help.md", "---\ndescription: x\n---\n# Pen\n");
  assert.deepEqual(readTexts(more.folder).map(({ id }) => id), ["privacy", "support", "pen-help"]);
});

test("a file that Cloudflare would obey stops the build", () => {
  const more = copy();
  more.write("site/public/_redirects", "/* https://example.com 301");
  more.refuses(/_redirects: a file that isn't on the list/);
});

test("an upload folder that is a link is never followed", () => {
  const linked = copy();
  const elsewhere = emptyFolder();
  writeFileSync(join(elsewhere, "mine.txt"), "x");
  symlinkSync(elsewhere, linked.upload, "junction");
  const { code, said } = linked.run();
  const kept = existsSync(join(elsewhere, "mine.txt"));
  rmSync(elsewhere, { recursive: true, force: true });
  assert.equal(code, 1, said);
  assert.match(said, /upload is a link/);
  assert.ok(kept, "a file behind the link is gone");
});

test("the styles name each shared colour once, in tokens.css", () => {
  const colours = (text: string) => (text.match(/#[0-9a-f]{3,8}\b/gi) ?? []).map((colour) => colour.toLowerCase());
  const source = join(SITE, "src");
  const named = colours(readFileSync(join(source, "styles/tokens.css"), "utf8"));
  assert.ok(named.length > 10);
  assert.deepEqual(named, [...new Set(named)], "tokens.css writes a colour twice");
  const others = new Map<string, string>();
  for (const name of filesIn(source).filter((one) => /\.(css|ts|astro)$/.test(one) && one !== "styles/tokens.css")) {
    for (const colour of new Set(colours(readFileSync(join(source, name), "utf8")))) {
      assert.ok(!named.includes(colour), `${name} writes ${colour} again`);
      assert.ok(!others.has(colour), `${name} and ${others.get(colour)} both write ${colour}`);
      others.set(colour, name);
    }
  }
  // Pictures can't read tokens.css. These two show the demo's line, so they must have its colours.
  for (const name of ["line-on-ipad.svg", "line-on-pc.svg"]) {
    const [colour, ...more] = colours(readFileSync(join(source, "images", name), "utf8"));
    assert.ok(named.includes(colour!) && !more.length, name);
  }
});

test("older Safari understands the narrow layouts", () => {
  // It ignores a whole @media with `width<=`, which the build would write by itself.
  const styles = filesIn(site.upload).filter((name) => name.endsWith(".css")).map((name) => site.read(name)).join("");
  assert.doesNotMatch(styles, /@media[^{]*[<>]/);
  assert.match(styles, /@media ?\(max-width: ?999px\)/);
  assert.match(styles, /@media ?\(max-width: ?759px\)/);
  assert.match(styles, /light-dark\(/, "and the colours stay as they are written");
});

test("a build started in another folder leaves nothing there", () => {
  // Astro would put half-finished pages there, and two builds at once would mix theirs.
  const elsewhere = emptyFolder();
  const { code, said } = copy().run({}, elsewhere);
  const left = readdirSync(elsewhere);
  rmSync(elsewhere, { recursive: true, force: true, maxRetries: 5 });
  assert.equal(code, 0, said);
  assert.deepEqual(left, []);
});

test("the policy allows the one script and nothing unsafe", () => {
  const policy = Object.fromEntries(rule(site.read("_headers"), "/*").set)["Content-Security-Policy"]!;
  const scripts = ["index", "privacy", "support", "404"].map((name) =>
    readTags(site.read(`${name}.html`)).filter((tag) => tag.name === "script").map((tag) => `'${hashOf(tag.content)}'`));
  assert.deepEqual(scripts.map((found) => found.length), [1, 0, 0, 0], "PRIVACY.md tells visitors of one script");
  assert.equal(policy, `default-src 'none'; script-src ${scripts[0]![0]}; style-src 'self'; img-src 'self'; font-src 'self'; `
    + "base-uri 'none'; form-action 'none'; frame-ancestors 'none'");
});

test("the font brings its licence", () => {
  const licence = readFileSync(join(REPOSITORY, "agent/src/App/Fonts/Gabarito-OFL.txt"), "utf8");
  assert.equal(site.read("gabarito-OFL.txt").replaceAll("\r\n", "\n"), licence.replaceAll("\r\n", "\n"));
});

test("without JavaScript a drawn line stands in both pictures", () => {
  const link = /<noscript><link rel="stylesheet" href="\/(assets\/noscript\.[^"]+)"><\/noscript>/.exec(site.read("index.html"));
  assert.ok(link);
  assert.match(site.read(link[1]!), /\.js\{display:none!important\}.*line-on-ipad\..*line-on-pc\./s);
});

test("the preview answers like the host", async () => {
  const server = await serve(site.upload, 0);
  const { port, address } = server.address() as AddressInfo;
  assert.equal(address, "127.0.0.1");
  const ask = (path: string) => new Promise<{ status?: number; headers: IncomingHttpHeaders; text: string }>((resolve, reject) => {
    request({ host: "127.0.0.1", port, path, agent: false }, (answer) => {
      let text = "";
      answer.setEncoding("utf8").on("data", (more) => (text += more)).on("end", () => resolve({ status: answer.statusCode, headers: answer.headers, text }));
    }).on("error", reject).end();
  });
  try {
    for (const [path, status, words] of [
      ["/", 200, "Your iPad as a pen tablet"],
      ["/privacy", 200, "<h1>Privacy</h1>"],
      ["/support?x=1", 200, "<h1>Support</h1>"],
      ["/no/such/page", 404, "Nothing is drawn here"],
      ["/_headers", 404, "Nothing is drawn here"],
      ["/../package.json", 404, "Nothing is drawn here"],
    ] as const) {
      const { headers, ...answer } = await ask(path);
      assert.equal(answer.status, status, path);
      assert.ok(answer.text.includes(words), path);
      assert.match(headers["content-security-policy"] as string, /script-src 'sha256-/);
      assert.equal(headers["x-content-type-options"], "nosniff");
      assert.equal(headers["referrer-policy"], "no-referrer");
      assert.equal(headers["strict-transport-security"], "max-age=31536000");
      assert.match(headers["permissions-policy"] as string, /camera=\(\)/);
      assert.equal(headers["cache-control"], "public, max-age=0, must-revalidate, no-transform");
    }
    const style = /href="(\/assets\/Page[^"]+)"/.exec(site.read("index.html"))![1]!;
    assert.equal((await ask(style)).headers["cache-control"], "public, max-age=31536000, immutable, no-transform");
  } finally {
    server.close();
  }
});

test("search engines don't list Cloudflare's own addresses", () => {
  for (const path of ["https://:version.:subdomain.workers.dev/*", "https://:project.pages.dev/*", "https://:version.:project.pages.dev/*"]) {
    assert.deepEqual(rule(site.read("_headers"), path).set, [["X-Robots-Tag", "noindex"]], path);
  }
});

test("a build asks nobody anything", () => {
  const asks = "data:text/javascript," + encodeURIComponent(`
    import net from "node:net";
    const said = (what) => { console.error("ASKED THE NETWORK: " + what); throw new Error("no network in this test"); };
    globalThis.fetch = (what) => said(what);
    net.Socket.prototype.connect = (...what) => said(JSON.stringify(what[0]));
  `);
  // Astro sends nothing in CI anyway, so this pretends to be somebody's PC.
  const pc = { CI: undefined, GITHUB_ACTIONS: undefined, WORKERS_CI: undefined, NODE_OPTIONS: `--import=${asks}` };
  const { code, said } = copy().run(pc);
  assert.equal(code, 0, said);
  assert.doesNotMatch(said, /ASKED THE NETWORK/);
});

test("Cloudflare gets files only, and no address but umbrapen.com", () => {
  // `main` would run a script, `routes` would take the domain away from the dashboard, `account_id` is private, and `build` would
  // run a command beside the key.
  assert.deepEqual(wrongIn(join(SITE, "publish"), true), []);
  const folder = emptyFolder();
  for (const name of ["package.json", "pnpm-lock.yaml", "pnpm-workspace.yaml"]) cpSync(join(SITE, "publish", name), join(folder, name));
  const settings = readFileSync(join(SITE, "publish/wrangler.jsonc"), "utf8");
  const other = /^wrangler\.jsonc says something else/;
  try {
    for (const [old, changed] of [
      ['  "assets": {', '  "build": { "command": "true" },\n  "assets": {'],
      ['  "assets": {', '  "account_id": "0",\n  "assets": {'],
      ['  "assets": {', '  "assets": {"directory": "."},\n  "assets": {'],
      ['"workers_dev": false', '"workers_dev": true'],
      ["  // /privacy", "  /* */ // /privacy"],
      ["  // What Cloudflare", '  // \r "build": {}, // What Cloudflare'],
    ] as const) {
      assert.ok(settings.includes(old), old);
      writeFileSync(join(folder, "wrangler.jsonc"), settings.replace(old, changed));
      const [wrong, ...more] = wrongIn(folder);
      assert.match(wrong!, other, changed);
      assert.equal(more.length, 0);
    }
    writeFileSync(join(folder, "wrangler.jsonc"), settings);
    assert.deepEqual(wrongIn(folder), []);
    // Wrangler reads the first ones before its settings, pnpm runs or obeys the others.
    for (const name of ["wrangler.json", "wrangler.toml", ".env", ".wrangler", ".npmrc", ".pnpmfile.cjs"]) {
      writeFileSync(join(folder, name), "");
      assert.deepEqual(wrongIn(folder), [`${name} doesn't belong here`]);
      rmSync(join(folder, name));
    }
    // A committed one could bring its own Wrangler. Only here, after an install, it may be there.
    mkdirSync(join(folder, "node_modules"));
    assert.deepEqual(wrongIn(folder), ["node_modules doesn't belong here"]);
    assert.deepEqual(wrongIn(folder, true), []);
    // The right name, but a folder.
    mkdirSync(join(folder, "live.ts"));
    assert.deepEqual(wrongIn(folder, true), ["live.ts doesn't belong here"]);
  } finally {
    rmSync(folder, { recursive: true, force: true, maxRetries: 5 });
  }
});

test("what pnpm reads beside the key takes packages from npm only, and runs nothing", () => {
  const folder = emptyFolder();
  const names = ["package.json", "pnpm-lock.yaml", "pnpm-workspace.yaml", "wrangler.jsonc"];
  const integrity = /\{integrity: sha512-[^}]+\}/;
  try {
    for (const name of names) cpSync(join(SITE, "publish", name), join(folder, name));
    assert.deepEqual(wrongIn(folder), []);
    for (const [name, old, changed] of [
      ["pnpm-workspace.yaml", "ignoreScripts: true", "ignoreScripts: true\npnpmfile: ../lib/x.cjs"],
      ["pnpm-workspace.yaml", "ignoreScripts: true", "ignoreScripts: true\nconfigDependencies:\n  x: 1.0.0+sha512-AA"],
      ["pnpm-workspace.yaml", "ignoreScripts: true", "ignoreScripts: false"],
      ["pnpm-workspace.yaml", "10080", "0"],
      ["package.json", '"private": true,', '"private": true,\n  "scripts": { "preinstall": "true" },'],
      ["package.json", /("wrangler": ")/, "$1^"],
      ["package.json", /("wrangler": ")[^"]+/, "$1https://example.com/a.tgz"],
      ["package.json", /("wrangler": "[^"]+")/, '$1,\n    "other": "1.0.0"'],
      ["pnpm-lock.yaml", integrity, "{integrity: sha512-AA==, tarball: https://example.com/a.tgz}"],
      ["pnpm-lock.yaml", integrity, "{tarball: https://example.com/a.tgz}"],
      ["pnpm-lock.yaml", integrity, "{type: git, repo: https://example.com/a, commit: abc}"],
      ["pnpm-lock.yaml", integrity, "{type: directory, directory: ../lib}"],
      ["pnpm-lock.yaml", /resolution: \{integrity: [^}]+\}/, "resolution:\n      tarball: https://example.com/a.tgz"],
      ["pnpm-lock.yaml", /resolution: \{integrity: [^}]+\}/, '"\\x72esolution": {"t\\x61rball": "x"}'],
      ["pnpm-lock.yaml", /(wrangler:\n {8}specifier: .*\n {8}version: ).*/, "$1link:../lib"],
      ["pnpm-lock.yaml", /(wrangler:\n {8}specifier: .*\n {8}version: ).*/, "$1other@1.0.0"],
      ["pnpm-lock.yaml", "configDependencies: {}", "configDependencies:\n      x: 1.0.0"],
    ] as const) {
      const text = readFileSync(join(SITE, "publish", name), "utf8").replaceAll("\r\n", "\n");
      const spoiled = text.replace(old, changed);
      assert.notEqual(spoiled, text, `${name}: ${old}`);
      writeFileSync(join(folder, name), spoiled);
      const wrong = wrongIn(folder);
      assert.ok(wrong.length && wrong.every((one) => one.startsWith(`${name} `)), `${name}: ${changed}\n${wrong}`);
      writeFileSync(join(folder, name), text);
    }
  } finally {
    rmSync(folder, { recursive: true, force: true, maxRetries: 5 });
  }
});

test("every package has an exact version, and no package's own scripts run", () => {
  const pinned: string[][] = [];
  for (const folder of [SITE, join(SITE, "publish")]) {
    const { dependencies, devDependencies } = JSON.parse(readFileSync(join(folder, "package.json"), "utf8"));
    assert.equal(dependencies, undefined);
    pinned.push(Object.keys(devDependencies));
    for (const [name, version] of Object.entries(devDependencies)) assert.match(version as string, /^\d+\.\d+\.\d+$/, name);
    const rules = readFileSync(join(folder, "pnpm-workspace.yaml"), "utf8");
    assert.match(rules, /^ignoreScripts: true$/m);
    assert.match(rules, /^verifyDepsBeforeRun: error$/m);
    // A day, and a week for what runs beside the key.
    assert.match(rules, folder === SITE ? /^minimumReleaseAge: 1440$/m : /^minimumReleaseAge: 10080$/m);
    assert.match(rules, /^minimumReleaseAgeStrict: true$/m);
  }
  assert.ok(!pinned[0]!.includes("wrangler"), "the build doesn't need it");
  assert.deepEqual(pinned[1], ["wrangler"], "nothing else runs beside the key to the Worker");
});

test("after a release, umbrapen.com must answer with exactly its files and its policy", async () => {
  const server = await serve(site.upload, 0);
  const address = `http://127.0.0.1:${(server.address() as AddressInfo).port}`;
  const newer = emptyFolder();
  const differ = async (name: string, old: string) => {
    cpSync(site.upload, newer, { recursive: true });
    const bytes = readFileSync(join(newer, name));
    assert.ok(bytes.includes(old));
    writeFileSync(join(newer, name), name === "_headers" ? bytes.toString().replace(old, `${old} `) : Buffer.concat([bytes, Buffer.from(" ")]));
    return differences(address, newer);
  };
  try {
    assert.deepEqual(await differences(address, site.upload), []);
    const others = filesIn(site.upload).filter((name) => !name.endsWith(".html") && name !== "_headers");
    for (const name of ["robots.txt", "icon.svg", "favicon.ico"]) assert.ok(others.includes(name), name);
    for (const [name, path] of [["index.html", "/"], ["privacy.html", "/privacy"], ["support.html", "/support"], ["404.html", "/nothing"],
      ...others.map((one) => [one, `/${one}`])] as [string, string][]) {
      assert.deepEqual(await differ(name, ""), [`${path}: isn't the file of this release`]);
    }
    const policies = await differ("_headers", "default-src");
    assert.deepEqual(policies.map((one) => one.split(": ")[1]), Array(4 + others.length).fill("comes with another policy"));
    // An address that must not exist, but does.
    cpSync(site.upload, newer, { recursive: true });
    cpSync(join(newer, "404.html"), join(newer, "nothing.html"));
    const wrong = await serve(newer, 0);
    try {
      const there = `http://127.0.0.1:${(wrong.address() as AddressInfo).port}`;
      assert.deepEqual(await differences(there, site.upload), ["/nothing: answers 200 and not 404"]);
    } finally {
      wrong.close();
    }
  } finally {
    server.close();
    rmSync(newer, { recursive: true, force: true, maxRetries: 5 });
  }
  await assert.rejects(differences(address, site.upload), "nobody answers");
});
