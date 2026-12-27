// Node's own fault on Windows is no result of a build, but nothing else may hide behind it.
import assert from "node:assert/strict";
import { test } from "node:test";
import { Copy, type Ended, withoutNodesAbort } from "./copy.ts";

const DONE = "20 files, 133389 bytes\n";
const ABORT = "Assertion failed: !(handle->flags & UV_HANDLE_CLOSING), file src\\win\\async.c, line 94\n";
const abort: Ended = { code: 3221226505, said: DONE + ABORT };
const built: Ended = { code: 0, said: DONE };

/** Runs that end like this, one after the other, and how many were started. */
function runs(...ends: Ended[]) {
  let started = 0;
  const ended = withoutNodesAbort(() => ends[started++]!);
  return { ended, started };
}

test("after Node's abort the build runs again", () => {
  assert.deepEqual(runs(abort, built), { ended: built, started: 2 });
  assert.deepEqual(runs(abort, abort, built), { ended: built, started: 3 });
});

test("an abort that stays is a failure", () => {
  assert.deepEqual(runs(abort, abort, abort, built), { ended: abort, started: 3 });
});

test("a refusal after an abort is a refusal", () => {
  const refused = { code: 1, said: "Not built. upload is a link" };
  assert.deepEqual(runs(abort, refused, built), { ended: refused, started: 2 });
});

test("any other end counts at once", () => {
  for (const other of [
    built,
    { code: 1, said: abort.said },
    { code: abort.code, said: `${DONE}Assertion failed: something else` },
    { code: abort.code, said: ABORT }, // Halfway: the build hadn't reported its end
    { code: abort.code, said: `Not built. upload is a link\n${ABORT}` },
    { code: null, said: "" }, // The time limit
  ]) assert.deepEqual(runs(other, built), { ended: other, started: 1 });
});

test("a real build is run by this rule, and reports its end as the rule expects", () => {
  // The copy's build is replaced: it says and does what an aborted one does, and counts its starts.
  const copy = new Copy();
  try {
    assert.match(copy.build().run().said, /^\d+ files, \d+ bytes$/m);
    copy.write("site/build.ts", `
      import { appendFileSync } from "node:fs";
      appendFileSync(import.meta.dirname + "/starts", "x");
      console.log(${JSON.stringify(abort.said)});
      process.exit(${abort.code});
    `);
    copy.run();
    assert.equal(copy.readSource("site/starts"), process.platform === "win32" ? "xxx" : "x");
  } finally {
    copy.remove();
  }
});
