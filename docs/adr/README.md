# Architecture decision records

One record per decision about architecture, tooling, security or cost. Each has a trade-offs table (decision, chosen,
rejected, what we gave up, when to revisit). A record stays **Proposed** until the maintainer approves it.

| # | Decision | Status |
|---|---|---|
| [0001](0001-csharp-agent-swift-app-typescript-page.md) | The Windows agent is C#, the iPad app Swift, the prototype page TypeScript | Accepted |
| [0002](0002-contracts-at-seams-tdd-inside-mutation-over-coverage.md) | Contracts at the seams, test-first inside them, mutation score over line coverage | Accepted |
| [0003](0003-contracts-first.md) | Define the protocol and module contracts before building ([spec v0](../protocol/spec-v0.md)) | Accepted (Q1–Q3 open) |
| [0004](0004-release-through-the-stores-open-core-licence.md) | Release through the two stores, update without a custom updater, open-core licensing | Accepted |
| [0005](0005-public-repo-and-private-app-repo.md) | Two repositories: a public core and a private app that depends on it | Accepted |
| [0006](0006-one-folder-per-runtime-root-swift-manifest.md) | Repository layout: one folder per runtime, Swift manifest at the root | Accepted |
| [0007](0007-crypto-agility-fixed-suites-psk-hedge.md) | Crypto agility: versioned fixed suites, one crypto module, a high-entropy PSK as a hedge | Accepted |
| [0008](0008-name-umbrapen-owner-sour-dev-home.md) | The product is named Umbrapen; repositories live in the Sour-Dev-Home organization | Accepted |
| [0009](0009-v1-scope-and-native-app-before-feel-work.md) | v1 maps the pen absolutely without a hover aid; the native app comes before the feel work | Accepted |

Still to come in Phase 1: the transport, the input path (synthetic pointer now, HID dongle later), the build toolchain
(xtool for development, Mac CI for release), and the security model.
