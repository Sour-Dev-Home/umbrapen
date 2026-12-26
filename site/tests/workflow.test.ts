// .github/workflows/website-release.yml, as far as reading it can hold it to its rules. Who may approve a run and which branch
// may ask for one stands in GitHub's settings: docs/website.md, "Set up once".
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { test } from "node:test";
import { REPOSITORY } from "./copy.ts";

// Without comments and empty lines. A `#` begins one only at the start of a line or after a space.
const text = readFileSync(join(REPOSITORY, ".github/workflows/website-release.yml"), "utf8")
  .replaceAll("\r\n", "\n").replace(/(^|[ \t]+)#.*$/gm, "").replace(/\n{2,}/g, "\n");

/** The parts that begin with a line of exactly this many spaces, by their first line. */
const parts = (from: string, spaces: number) =>
  from.split(new RegExp(`^(?= {${spaces}}\\S)`, "m")).filter((part) => part.startsWith(`${" ".repeat(spaces)}`) && part.trim());
const top = new Map(parts(text, 0).map((part) => [part.split(":")[0]!, part]));
const jobs = new Map(parts(top.get("jobs")!.replace(/^jobs:\n/, ""), 2).map((part) => [part.trim().split(":")[0]!, part]));
const steps = (job: string) => parts(jobs.get(job)!.split(/^ {4}steps:\n/m)[1]!, 6);
const head = (job: string) => jobs.get(job)!.split(/^ {4}steps:\n/m)[0]!;

test("it starts only by hand, with a commit, and as a dry run unless somebody says otherwise", () => {
  assert.deepEqual([...top.keys()], ["name", "on", "permissions", "concurrency", "jobs"]);
  const on = top.get("on")!;
  assert.deepEqual(parts(on.replace(/^on:\n/, ""), 2).map((part) => part.split("\n")[0]!.trim()), ["workflow_dispatch:"]);
  assert.match(on, /^ {6}dry_run:\n {8}description: .*\n {8}required: true\n {8}type: boolean\n {8}default: true$/m);
  assert.match(on, /^ {6}commit:\n {8}description: .*\n {8}required: true\n {8}type: string$/m);
});

test("it may only read, one run at a time and for a limited time", () => {
  assert.equal(top.get("permissions"), "permissions:\n  contents: read\n");
  assert.equal(top.get("concurrency"), "concurrency:\n  group: website-release\n  cancel-in-progress: false\n");
  assert.deepEqual([...jobs.keys()], ["build", "publish"]);
  for (const name of jobs.keys()) {
    assert.match(head(name), /^ {4}timeout-minutes: \d\d?$/m);
    assert.match(head(name), /^ {4}runs-on: ubuntu-24\.04$/m);
  }
  assert.equal(text.match(/permissions:/g)!.length, 1, "no job gives itself more");
  assert.doesNotMatch(text, /continue-on-error|always\(\)|actions\/cache|^ +cache:/m);
});

test("the approval comes before the key, and the site's packages never run beside it", () => {
  assert.doesNotMatch(jobs.get("build")!, /secrets|environment:/);
  assert.match(head("publish"), /^ {4}needs: build$/m);
  assert.match(head("publish"), /^ {4}environment: website$/m);
  assert.doesNotMatch(head("publish"), /secrets| if:|env:/);
  const publish = steps("publish");
  const naming = publish.filter((step) => step.includes("secrets"));
  assert.equal(naming.length, 2);
  for (const step of naming) assert.match(step, /^ {10}WRANGLER_SEND_METRICS: "false"$/m);
  const [dry, real] = naming as [string, string];
  assert.deepEqual(dry.match(/secrets\.\w+/g), ["secrets.WEBSITE_DUMMY"]);
  assert.match(dry, /^ {8}if: \$\{\{ inputs\.dry_run \}\}$/m);
  assert.match(dry, /node_modules\/\.bin\/wrangler deploy --dry-run --config wrangler\.jsonc\n$/);
  assert.equal(dry.match(/bin\/wrangler/g)!.length, 1);
  assert.deepEqual(real.match(/secrets\.\w+/g), ["secrets.CLOUDFLARE_API_TOKEN", "secrets.CLOUDFLARE_ACCOUNT_ID"]);
  assert.match(real, /^ {8}if: \$\{\{ !inputs\.dry_run \}\}$/m);
  // The log is public, and Wrangler names the account in its errors. So nothing that it says gets out, only its code.
  assert.equal(real.split(/^ {8}run: \|\n/m)[1], [
    "set -euo pipefail",
    "code=0",
    'node_modules/.bin/wrangler deploy --config wrangler.jsonc > "$RUNNER_TEMP/wrangler.txt" 2>&1 || code=$?',
    'if [ "$code" -ne 0 ]; then',
    '  echo "::error::Wrangler stopped with code $code. What it said isn\'t shown, because this log is public: docs/website.md, If a release fails"',
    "  exit 1",
    "fi",
    'echo "Wrangler is done"',
  ].map((line) => `          ${line}\n`).join(""));
  assert.equal(text.match(/wrangler\.txt/g)!.length, 1, "nobody reads or keeps that file");
  assert.equal(text.match(/actions\/upload-artifact/g)!.length, 1);
  assert.doesNotMatch(jobs.get("publish")!, /check\.sh|pnpm (?!install --frozen-lockfile --ignore-scripts$)(?!$)\S/m);
  assert.deepEqual(publish.filter((step) => step.includes("pnpm install")).map((step) => /working-directory: (.*)/.exec(step)?.[1]), ["site/publish"]);
  // Before the first package comes: pnpm would already run a .pnpmfile.cjs.
  const looked = publish.findIndex((step) => /^ {8}run: node site\/publish\/settings\.ts$/m.test(step));
  assert.ok(looked > 0 && looked < publish.findIndex((step) => step.includes("pnpm install")));
});

test("the summary shows what runs beside the key, and another version of it than the commit's is refused", () => {
  const take = steps("build")[1]!;
  const refused = take.indexOf('if ! git diff --quiet "$COMMIT" "$GITHUB_SHA" -- site/publish .github/workflows/website-release.yml; then');
  assert.ok(refused > 0 && take.slice(refused).split("\n")[2]!.trim() === "exit 1");
  assert.match(take, /beside=\$\(git log --format='    %h %cs %s' "\$GITHUB_SHA" -- site\/publish \.github\/workflows \| printable\)/);
  assert.match(take, /^ *echo "## What runs beside the key"$/m);
  assert.doesNotMatch(take, /git log -\d/, "a list that ends somewhere can hide a commit");
  assert.equal(take.match(/git log/g)!.length, take.match(/git log .*\| printable\)/g)!.length);
  assert.match(take, /printable\(\) \{ tr -d '\\000-\\011\\013-\\037\\177'; \}/);
});

test("exactly the files of the first job are sent", () => {
  const hash = /sha256=\$\(find .*\)$/m;
  const made = steps("build").find((step) => step.includes("id: files"))!;
  const publish = steps("publish");
  const compared = publish.findIndex((step) => step.includes("EXPECTED: ${{ needs.build.outputs.sha256 }}"));
  assert.equal(hash.exec(publish[compared]!)![0], hash.exec(made)![0]);
  assert.match(publish[compared]!, /test "\$sha256" = "\$EXPECTED"\n$/);
  // Nothing between the comparison and the two steps with Wrangler.
  assert.deepEqual(publish.slice(compared + 1).map((step) => /name: "?(\w+)/.exec(step)?.[1]), ["Dry", "Put", "Does"]);
  const handed = steps("build").find((step) => step.includes("upload-artifact"))!;
  assert.match(handed, /^ {10}retention-days: 1$/m);
  assert.match(publish.at(-1)!, /^ {8}run: node site\/publish\/live\.ts$/m);
});

test("nothing that somebody typed gets into a command, and the commit is checked first", () => {
  for (const name of jobs.keys()) {
    for (const step of steps(name)) {
      assert.doesNotMatch(step.split(/^ {8}run:/m)[1] ?? "", /\$\{\{/, step);
      assert.doesNotMatch(step, /github\.event|github\.head_ref/);
    }
  }
  const using = steps("build").filter((step) => step.includes("inputs.commit"));
  assert.equal(using.length, 1);
  assert.match(using[0]!, /=~ \^\[0-9a-f\]\{40\}\$ \]\][^]*merge-base --is-ancestor "\$COMMIT" refs\/remotes\/origin\/main;[^]*git checkout --quiet --detach "\$COMMIT"/);
  assert.equal(steps("build").indexOf(using[0]!), 1, "before anything else runs");
});

test("every action is one exact commit, and none keeps the token", () => {
  const used = [...text.matchAll(/uses: (.*)$/gm)].map((found) => found[1]!);
  assert.ok(used.length >= 6);
  for (const action of used) assert.match(action, /^actions\/[\w-]+@[0-9a-f]{40}$/);
  for (const name of jobs.keys()) {
    for (const step of steps(name).filter((one) => one.includes("actions/checkout"))) assert.match(step, /persist-credentials: false/);
  }
});
