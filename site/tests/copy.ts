// A copy of the site and the texts it uses, which a test can spoil and build. It stands in site/.tests/, where Node still
// finds site/node_modules.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { cpSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";

export const SITE = join(import.meta.dirname, "..");
export const REPOSITORY = join(SITE, "..");
const PLACE = join(SITE, ".tests");
const NOT_COPIED = ["node_modules", "upload", "tests", "publish",".built", ".astro", ".tests", ".wrangler"];

export function emptyFolder(): string {
  mkdirSync(PLACE, { recursive: true });
  return mkdtempSync(join(PLACE, "t-"));
}

export interface Ended {
  code: number | null;
  said: string;
}

/**
 * A fault of Node on Windows, not of the build: it can abort while it closes, after all work is done
 * (docs/raw-sources/node-abort-on-exit.md). Only then, and only if the build had reported its end, the run is repeated,
 * twice at most. Everything else is a result. It covers what `Copy.run` starts, not the build of scripts/check.sh.
 */
export function withoutNodesAbort(start: () => Ended): Ended {
  for (let again = 0; again < 2; again++) {
    const ended = start();
    const aborted = ended.code === 0xc0000409 && ended.said.includes("Assertion failed: !(handle->flags & UV_HANDLE_CLOSING)");
    if (!aborted || !/^\d+ files, \d+ bytes$/m.test(ended.said)) return ended;
    console.warn("Node aborted while closing. The build runs again.");
  }
  return start();
}

export class Copy {
  readonly folder = emptyFolder();
  readonly upload = join(this.folder, "site/upload");

  constructor() {
    for (const name of ["PRIVACY.md", "SUPPORT.md", "SECURITY.md", "docs/troubleshooting.md"]) {
      cpSync(join(REPOSITORY, name), join(this.folder, name));
    }
    for (const name of readdirSync(SITE)) {
      if (!NOT_COPIED.includes(name)) cpSync(join(SITE, name), join(this.folder, "site", name), { recursive: true });
    }
  }

  write(name: string, text: string): void {
    mkdirSync(dirname(join(this.folder, name)), { recursive: true });
    writeFileSync(join(this.folder, name), text);
  }

  change(name: string, old: string, changed: string): void {
    const text = readFileSync(join(this.folder, name), "utf8");
    assert.ok(text.includes(old), `${name} doesn't hold: ${old}`);
    this.write(name, text.replace(old, () => changed));
  }

  /** Both links, and PRIVACY.md without the two sentences that a release makes untrue. A test can leave one of them in. */
  release(appStore = "https://apps.apple.com/app/id1", left = ""): void {
    this.settings(true, appStore);
    for (const [untrue, changed] of [
      ["It is not released yet, and this page", "This page"],
      [" Only development builds have this so far.", ""],
    ] as const) if (!left || !untrue.includes(left)) this.change("PRIVACY.md", untrue, changed);
  }

  settings(released: boolean, appStore: string, microsoftStore = "https://apps.microsoft.com/detail/abc123"): void {
    this.write("site/settings.ts", `export const settings = ${JSON.stringify({ released, microsoftStore, appStore })};\n`);
  }

  /** What `pnpm run build` does, with what it said. */
  run(environment: Record<string, string | undefined> = {}, cwd = SITE): Ended {
    return withoutNodesAbort(() => {
      const { status, stdout, stderr } = spawnSync(process.execPath, [join(this.folder, "site/build.ts")], {
        encoding: "utf8",
        cwd,
        env: { ...process.env, ...environment },
        timeout: 60_000,
      });
      return { code: status, said: stdout + stderr };
    });
  }

  build(): this {
    const { code, said } = this.run();
    assert.equal(code, 0, said);
    return this;
  }

  refuses(why: RegExp): void {
    const { code, said } = this.run();
    assert.equal(code, 1, said);
    assert.match(said, why);
    assert.ok(!existsSync(this.upload), "a refused build left a folder that could go online");
  }

  readSource(name: string): string {
    return readFileSync(join(this.folder, name), "utf8");
  }

  read(name: string): string {
    return readFileSync(join(this.upload, name), "utf8");
  }

  remove(): void {
    rmSync(this.folder, { recursive: true, force: true, maxRetries: 5 });
  }
}
