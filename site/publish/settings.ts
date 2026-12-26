// What Wrangler finds in this folder must be exactly this, before it is installed and gets the key. Another file or setting could
// run a command beside the key (`build`, .pnpmfile.cjs) or send the key elsewhere (.env). Run by
// .github/workflows/website-release.yml, without the key and without a package.
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";

const FILES = ["live.ts", "package.json", "pnpm-lock.yaml", "pnpm-workspace.yaml", "settings.ts", "wrangler.jsonc"];
const SETTINGS = {
  $schema: "node_modules/wrangler/config-schema.json",
  name: "umbrapen",
  compatibility_date: "2026-12-26",
  workers_dev: false,
  preview_urls: false,
  send_metrics: false,
  assets: { directory: "../upload", html_handling: "auto-trailing-slash", not_found_handling: "404-page" },
};

const PNPM = `ignoreScripts: true
verifyDepsBeforeRun: error
minimumReleaseAge: 10080
minimumReleaseAgeStrict: true
overrides:
  "sharp": "-"`;
/** Only the two versions may change. */
const packageJson = (pnpm: string, wrangler: string) => `${JSON.stringify({
  name: "umbrapen-site-publish",
  private: true,
  type: "module",
  packageManager: `pnpm@${pnpm}`,
  engines: { node: "^22.23.4 || ^24.0.0 || >=26.0.0" },
  devDependencies: { wrangler },
}, null, 2)}\n`;

/** Every package must come from npm and have a hash. A backslash could write any of these words in another way. */
const wrongInLock = (lock: string, wrangler: string) =>
  !lock.includes(`\n      wrangler:\n        specifier: ${wrangler}\n        version: ${wrangler}\n`)
  || /\\|tarball|\b(link|file|git|github|https?|workspace):|configDependencies(?!: \{\}\n)/.test(lock)
  || lock.split("\n").some((line) => line.includes("resolution") && !/^ {4}resolution: \{integrity: sha512-[\w+/]+=*\}$/.test(line));

/** What is wrong with the folder. Nothing, if Wrangler may run there. */
export function wrongIn(folder: string, installed = false): string[] {
  const wrong = readdirSync(folder, { withFileTypes: true })
    .filter((entry) => !(entry.isFile() ? FILES.includes(entry.name) : installed && entry.name === "node_modules"))
    .map(({ name }) => `${name} doesn't belong here`);
  // Compared as text, so that no two programs can read it differently. Whole lines of comment go first.
  const read = (name: string, comment?: string) => {
    const text = readFileSync(join(folder, name), "utf8").replaceAll("\r\n", "\n");
    if (!/^[\n\x20-\x7e]*$/.test(text)) return ""; // A character that could hide something: then nothing below fits.
    return comment ? text.split("\n").filter((line) => line.trim() && !line.trim().startsWith(comment)).join("\n") : text;
  };
  if (read("wrangler.jsonc", "//").replace(/[ \n]/g, "") !== JSON.stringify(SETTINGS)) wrong.push("wrangler.jsonc says something else than settings.ts");
  if (read("pnpm-workspace.yaml", "#") !== PNPM) wrong.push("pnpm-workspace.yaml says something else than settings.ts");
  const text = read("package.json");
  const [pnpm = "", wrangler = ""] = [...text.matchAll(/"(?:pnpm@|wrangler": ")(\d+\.\d+\.\d+)"/g)].map((found) => found[1]!);
  if (text !== packageJson(pnpm, wrangler)) wrong.push("package.json says something else than settings.ts");
  else if (wrongInLock(read("pnpm-lock.yaml"), wrangler)) wrong.push("pnpm-lock.yaml takes something from elsewhere than npm, or without a hash");
  return wrong;
}

// In the run nothing is installed yet, so a node_modules can only have been committed.
if (import.meta.main) {
  const wrong = wrongIn(import.meta.dirname);
  for (const one of wrong) console.error(`site/publish: ${one}`);
  if (wrong.length) process.exitCode = 1;
  else console.log("site/publish holds only what it should.");
}
