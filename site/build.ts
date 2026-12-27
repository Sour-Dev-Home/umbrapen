// Makes the finished website in site/upload/, which Cloudflare gets (docs/website.md). In site/:
//
//   pnpm run build       builds and checks it
//   pnpm run preview     and shows it on this PC, with the headers of `_headers` really sent
//   pnpm run typecheck   writes Astro's types first, then asks TypeScript
//
// After a refusal there is no site/upload/, so that an old or a wrong one can't go online.
import { lstatSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { check, filesIn, weight } from "./lib/check.ts";
import { fillHeaders, scriptHashes } from "./lib/headers.ts";
import { readTags } from "./lib/html.ts";
import { move } from "./lib/move.ts";
import { Refused } from "./lib/refused.ts";
import { readRelease } from "./lib/release.ts";
import { serve } from "./lib/serve.ts";
import { readTexts } from "./lib/texts.ts";
import { settings } from "./settings.ts";

// Astro would report to its makers what is built and on which kind of computer. Before Astro is loaded, for everybody.
process.env.ASTRO_TELEMETRY_DISABLED = "1";

const SITE = import.meta.dirname;
process.chdir(SITE); // Astro puts half-finished pages into the folder where it was started.
const BUILT = join(SITE, ".built"); // outDir in astro.config.ts
const UPLOAD = join(SITE, "upload");
const PORT = 8737;

const remove = (folder: string) => rmSync(folder, { recursive: true, force: true, maxRetries: 5 });

async function build(): Promise<void> {
  if (lstatSync(UPLOAD, { throwIfNoEntry: false })?.isSymbolicLink()) throw new Refused("upload is a link. Remove it");
  remove(UPLOAD);
  remove(BUILT);
  try {
    // First, so that a mistake in a text or a setting is named before Astro runs.
    const { released } = readRelease(settings);
    const texts = readTexts(join(SITE, "..")).map(({ id }) => id);
    const astro = await import("astro");
    await astro.build({ root: SITE, logLevel: "warn" });
    const pages = filesIn(BUILT).filter((name) => name.endsWith(".html"));
    const tags = pages.map((name) => readTags(readFileSync(join(BUILT, name), "utf8")));
    const template = readFileSync(join(SITE, "_headers"), "utf8").replaceAll("\r\n", "\n");
    writeFileSync(join(BUILT, "_headers"), fillHeaders(template, scriptHashes(tags)));
    check(BUILT, { texts, released });
    await move(BUILT, UPLOAD);
    report(released);
  } finally {
    remove(BUILT);
  }
}

function report(released: boolean): void {
  const files = filesIn(UPLOAD);
  let total = 0;
  console.log(`Built as ${released ? "released" : "not out yet"}, in site/upload/:`);
  for (const name of files) {
    const { size } = statSync(join(UPLOAD, name));
    total += size;
    const whole = name.endsWith(".html") ? `, ${weight(UPLOAD, name)} with everything it loads` : "";
    console.log(`  ${name.padEnd(36)}${String(size).padStart(7)} bytes${whole}`);
  }
  console.log(`${files.length} files, ${total} bytes`);
}

const [task, ...others] = process.argv.slice(2);
if (others.length || (task && !["--preview", "--types"].includes(task))) {
  console.error("usage: node build.ts [--preview | --types]");
  process.exit(2);
}
try {
  if (task === "--types") {
    const astro = await import("astro");
    await astro.sync({ root: SITE, logLevel: "warn" });
  } else await build();
  if (task === "--preview") {
    await serve(UPLOAD, PORT);
    console.log(`Look at it: http://127.0.0.1:${PORT}/ (Ctrl+C ends it)`);
  }
} catch (why) {
  console.error("Not built.", why instanceof Refused ? why.message : why);
  process.exitCode = 1;
}
