# The Safari prototype page (TypeScript)

A development tool, never released, to be replaced by the native app (ADR 0001). Keep it small.

- **Check:** `bash scripts/check.sh web` from the repository root: frozen install, type check, tests, build.
- **`src/protocol`, `src/input/capture.ts`, `src/input/taps.ts`, `src/input/pinch.ts`, `src/page/viewPlace.ts`,
  `src/page/viewMover.ts`, `src/frame` and `src/session` are pure:** no DOM, no clock; the time, the randomness and the socket are passed in. `session/transport.ts` wraps the WebSocket it is given.
  `input/listen.ts`, `page/main.ts`, `page/network.ts`, `page/mirrorView.ts` and `page/mirrorWorker.ts` are the only
  code that touches the browser, and stay thin.
- **The only network traffic is one WebSocket** to the page's own host, on `/pen`, plus, only when a development build
  of the agent offers a mirroring (ADR 0016), a second one on `/mirror`, opened by `page/mirrorWorker.ts`. No external
  resource. The dev server stays on localhost: never `--host`.
- **Keys stay in memory:** no storage, cookies, logs or globals. Only the bar's place and the hand that draws
  are stored, never a key.
  Randomness is `crypto.getRandomValues` or nothing.
- **The target is [`spec-v0.md`](../docs/protocol/spec-v0.md)** §2 to §5; the code rules are in
  [`code-design.md`](../docs/agents/code-design.md). The codec runs every vector in `docs/protocol/vectors/`, and the
  handshake both files in `docs/protocol/vectors/noise/`.
- **A change to `frameBuilder.ts`, `taps.ts`, `barRules.ts`, `pinch.ts`, `viewMover.ts` or `viewPlace.ts` begins in
  `docs/protocol/vectors/input/`:** the iPad app runs the same cases, so its rules change with it.
- **Vitest** runs once, with `--maxWorkers=2`, never in watch mode.
- **A new package** needs a row in `DEPENDENCIES.md`, an exact version, and no install script.
