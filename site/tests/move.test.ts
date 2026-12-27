// The finished folder gets its name even if Windows refuses for a moment, and a real error isn't hidden.
import assert from "node:assert/strict";
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { test } from "node:test";
import { move, WAITS } from "../lib/move.ts";
import { emptyFolder } from "./copy.ts";

/** A rename that is refused so many times, and the waits between the tries. */
function refused(times: number, code: string) {
  const waits: number[] = [];
  let tries = 0;
  const rename = () => {
    tries += 1;
    if (tries <= times) throw Object.assign(new Error(code), { code });
  };
  const run = () => move("from", "to", rename, async (ms) => waits.push(ms));
  return { run, waits, tries: () => tries };
}

test("a folder is moved with what it holds", async () => {
  const folder = emptyFolder();
  try {
    mkdirSync(join(folder, "a"));
    writeFileSync(join(folder, "a", "page.html"), "text");
    await move(join(folder, "a"), join(folder, "b"));
    assert.equal(readFileSync(join(folder, "b", "page.html"), "utf8"), "text");
    assert.ok(!existsSync(join(folder, "a")));
  } finally {
    rmSync(folder, { recursive: true, force: true, maxRetries: 5 });
  }
});

test("the build moves its folder this way", () => {
  const build = readFileSync(join(import.meta.dirname, "..", "build.ts"), "utf8");
  assert.match(build, /await move\(BUILT, UPLOAD\)/);
  assert.doesNotMatch(build, /\brename(Sync)?\(/);
});

for (const code of["EPERM", "EACCES", "EBUSY"]) {
  test(`${code} for a moment: it waits and tries again`, async () => {
    const { run, waits, tries } = refused(2, code);
    await run();
    assert.equal(tries(), 3);
    assert.deepEqual(waits, WAITS.slice(0, 2));
  });
}

test("a refusal that stays is reported in the end", async () => {
  const { run, waits, tries } = refused(Infinity, "EPERM");
  await assert.rejects(run, { code: "EPERM" });
  assert.equal(tries(), WAITS.length + 1);
  assert.deepEqual(waits, WAITS);
});

test("any other error is reported at once", async () => {
  const { run, tries } = refused(Infinity, "ENOENT");
  await assert.rejects(run, { code: "ENOENT" });
  assert.equal(tries(), 1);
});
