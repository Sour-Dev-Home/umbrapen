# 0001. The Windows agent is C#, the iPad app Swift, the prototype page TypeScript

- Status: **Accepted** (2026-12-21, by the maintainer)
- Deciders: the maintainer
- Changed by: [0019](0019-native-app-through-testflight.md) : xtool is dropped (decided 2026-12-23), so the app can be an
  Xcode project (Proposed). The shared core stays a Swift package

## Context

There are three runtimes:
- an iPad app, which must be a Swift package because xtool can't use `.xcodeproj` (brief);
- a Safari page for milestones 1 to 3;
- a Windows agent that calls Win32 pen injection.

The maintainer knows C#/.NET, TypeScript and Node well; Rust is a stretch goal and Swift is new
(from the project brief). Latency is the product's point. Later there may be a microcontroller dongle.

## Decision

| Component | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Windows agent | **C# on .NET** (current LTS, pinned in `global.json`, roll-forward off; exact version `[NEEDS VERIFICATION]` at setup); Win32 via generated P/Invoke | **Rust** (`windows` crate): no GC, smaller binary, a strong portfolio signal, but a slower start in a new language plus a new Swift app at once. **C++**: no memory safety on a network-facing parser | Deterministic memory: a GC pause could add jitter. Mitigation: no allocations in the hot path, structs and spans, measured from milestone 2 | **p99 inject jitter over 2 ms that is traced to GC** in the latency logs. Then move the hot path, not the whole agent, to Rust |
| Agent UI | Tray icon plus one small settings window; **WinUI 3 vs WPF is a grilling question** | Electron/web UI: a second runtime and a local server (attack surface) | — | — |
| iPad app | **Swift 6**, a SwiftUI shell with **one UIKit view for input**: coalesced, predicted and estimated touches are UIKit APIs (`apple-uikit-pencil-input.md`) | PencilKit (draws strokes; we need raw samples); cross-platform frameworks (no xtool support, an extra layer on the latency path) | Learning Swift and UIKit together | — |
| Shared core on iPad | A plain Swift package (codec, filters, prediction) with **no UIKit import**, tested with `swift test` on WSL and Linux CI | Putting logic in the app target: testable only on a device | One more package boundary | — |
| Prototype page | **TypeScript**, Vite, no framework, served by the agent | React (not needed for one canvas); plain JS (no types shared with the spec) | — | Retire it when the native app reaches feature parity |
| Protocol encoding | **Hand-written fixed binary layout** with shared test vectors (`docs/protocol/spec-v0.md`) | **Protobuf**: three toolchains, varint parsing, a larger fuzz surface. **FlatBuffers**: zero-copy, but a code generator in three languages for about 10 message types | Hand-written codecs in 3 languages (about 150 lines each); vectors keep them honest | More than about 20 message types, or a fourth language |
| Tests | C#: xUnit plus a property-testing library plus Stryker.NET plus a .NET fuzzer. Swift: swift-testing. TS: Vitest (`--maxWorkers=2`). All **candidates, `[NEEDS VERIFICATION]` before adoption** (versions, licences, WSL support) | — | — | — |
| Firmware (milestone 7) | Deferred | — | — | At milestone 7: Rust (embassy) vs C (TinyUSB) |
| CI | GitHub Actions: Windows (agent), Ubuntu (`swift test` of the core, the TS page), macOS (iPad build) | Self-hosted runners: maintenance and a security exposure | macOS minutes cost in a private repo ($0.062/min, `github-actions-billing.md`) | Repo visibility decision in Phase 1 |

## Consequences

- **Every language boundary is a test-vector boundary.** The codec exists three times and all three run the same
  vectors.
- **The C# choice has a measurable exit:** the jitter logs say whether GC matters, so the decision rests on numbers,
  not taste.
- **The design keeps the Rust learning goal**, as either the hot-path rewrite or the firmware, at a point where the
  design is already proven.
