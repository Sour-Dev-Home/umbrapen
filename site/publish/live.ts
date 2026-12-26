// After a release: does umbrapen.com answer with exactly the files that were just published? Run by
// .github/workflows/website-release.yml, without the key and without a package. It imports nothing from outside this folder,
// because the workflow shows and compares only what is in here.
import { createHash } from "node:crypto";
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { setTimeout } from "node:timers/promises";

const ADDRESS = "https://umbrapen.com";
const POLICY = "Content-Security-Policy";
const MISSING = "/nothing"; // No page has this address, so it shows 404.html.
const TRIES = 10; // Cloudflare's servers may need a moment.
const BETWEEN = 15_000;

const hash = (bytes: Uint8Array) => createHash("sha256").update(bytes).digest("hex");

/** Every file with its address and the answer it must give. Only `_headers` has none: Cloudflare reads it and doesn't serve it. */
function expected(folder: string): { path: string; file: string; status: number }[] {
  const files = readdirSync(folder, { recursive: true, withFileTypes: true }).filter((entry) => !entry.isDirectory())
    .map((entry) => join(entry.parentPath, entry.name).slice(join(folder, "/").length).replaceAll("\\", "/"));
  if (!["index.html", "404.html", "_headers"].every((name) => files.includes(name))) throw new Error("the folder isn't a built site");
  return files.filter((file) => file !== "_headers").map((file) => {
    if (file === "404.html") return { path: MISSING, file, status: 404 };
    return { path: file === "index.html" ? "/" : `/${file.replace(/\.html$/, "")}`, file, status: 200 };
  });
}

/** What differs between the address and the folder. Nothing, if the release is there. */
export async function differences(address: string, folder: string): Promise<string[]> {
  const wrong: string[] = [];
  const policy = /^ {2}Content-Security-Policy: (.+)$/m.exec(readFileSync(join(folder, "_headers"), "utf8"))?.[1];
  if (!policy) throw new Error("the folder has no policy");
  for (const { path, file, status } of expected(folder)) {
    const answer = await fetch(address + path, { redirect: "error", cache: "no-store", signal: AbortSignal.timeout(20_000) });
    const bytes = new Uint8Array(await answer.arrayBuffer());
    if (answer.status !== status) wrong.push(`${path}: answers ${answer.status} and not ${status}`);
    else if (hash(bytes) !== hash(readFileSync(join(folder, file)))) wrong.push(`${path}: isn't the file of this release`);
    if (answer.headers.get(POLICY) !== policy) wrong.push(`${path}: comes with another policy`);
  }
  return wrong;
}

if (import.meta.main) {
  const folder = join(import.meta.dirname, "../upload");
  let wrong: string[] = [];
  for (let at = 1; at <= TRIES; at++) {
    if (at > 1) await setTimeout(BETWEEN);
    wrong = await differences(ADDRESS, folder).catch((why: unknown) => [String(why)]);
    if (!wrong.length) break;
    console.log(`Try ${at} of ${TRIES}:\n  ${wrong.join("\n  ")}`);
  }
  if (wrong.length) {
    console.error(`${ADDRESS} doesn't show this release. Look at it now: docs/website.md, "Go back"`);
    process.exitCode = 1;
  } else console.log(`${ADDRESS} shows this release.`);
}
