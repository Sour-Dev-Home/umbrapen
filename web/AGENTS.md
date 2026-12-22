# The Safari prototype page (TypeScript)

A development tool, never released, to be replaced by the native app (ADR 0001). Keep it small.

- **Check:** `bash scripts/check.sh web` from the repository root: frozen install, type check, tests, build.
- **`src/protocol`, `src/input/capture.ts` and `src/frame` are pure:** no DOM, no clock; the time is passed in.
  `input/listen.ts` and `page/main.ts` are the only DOM code and stay thin.
- **No network code yet,** and no external resource. The dev server stays on localhost: never `--host`.
- **The target is [`spec-v0.md`](../docs/protocol/spec-v0.md)** §2 to §4; the code rules are in
  [`code-design.md`](../docs/agents/code-design.md). The codec runs every vector in `docs/protocol/vectors/`.
- **Vitest** runs once, with `--maxWorkers=2`, never in watch mode.
- **A new package** needs a row in `DEPENDENCIES.md`, an exact version, and no install script.
