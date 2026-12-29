# Architecture decision records

One record per decision about architecture, tooling, security or cost. Each has a trade-offs table (decision, chosen,
rejected, what we gave up, when to revisit). A record stays **Proposed** until the maintainer approves it.

| # | Decision | Status |
|---|---|---|
| [0001](0001-csharp-agent-swift-app-typescript-page.md) | The Windows agent is C#, the iPad app Swift, the prototype page TypeScript | Accepted |
| [0002](0002-contracts-at-seams-tdd-inside-mutation-over-coverage.md) | Contracts at the seams, test-first inside them, mutation score over line coverage | Accepted |
| [0003](0003-contracts-first.md) | Define the protocol and module contracts before building ([spec v0](../protocol/spec-v0.md)) | Accepted |
| [0004](0004-release-through-the-stores-open-core-licence.md) | Release through the two stores, update without a custom updater, open-core licensing | Accepted |
| [0005](0005-public-repo-and-private-app-repo.md) | Two repositories: a public core and a private app that depends on it | Accepted |
| [0006](0006-one-folder-per-runtime-root-swift-manifest.md) | Repository layout: one folder per runtime, Swift manifest at the root | Accepted |
| [0007](0007-crypto-agility-fixed-suites-psk-hedge.md) | Crypto agility: versioned fixed suites, one crypto module, a high-entropy PSK as a hedge | Accepted |
| [0008](0008-name-umbrapen-owner-sour-dev-home.md) | The product is named Umbrapen; repositories live in the Sour-Dev-Home organization | Accepted |
| [0009](0009-v1-scope-and-native-app-before-feel-work.md) | v1 maps the pen absolutely without a hover aid; the native app comes before the feel work | Accepted |
| [0010](0010-transport-websocket-then-udp-then-usb.md) | Transport: WebSocket for the Safari page, then UDP over Wi-Fi, then USB | Accepted |
| [0011](0011-security-model-noise-pairing-and-limits.md) | Security model: Noise with a QR secret, a key per device, and pen input only (0013 adds undo and redo; 0015 adds remote control, agreed to each time) | Accepted |
| [0012](0012-when-and-where-the-agent-listens.md) | The agent listens only when needed, on one address of a private network, behind its own firewall rule | Accepted |
| [0013](0013-undo-and-redo-by-finger-taps.md) | Two- and three-finger taps undo and redo; the agent, never the iPad, chooses the keys | Accepted |
| [0014](0014-tools-on-the-ipad.md) | Three setups; tools send ids, never keys, and depend on the program in front: eraser, undo and redo first, brush size next, held keys last; one finger or two move Umbrapen's own view over the whole monitor | Accepted |
| [0015](0015-remote-control.md) | Remote control is off until the user agrees on the PC, each time, for 30 minutes at most; never in a released Safari page | Accepted |
| [0016](0016-live-mirroring.md) | Live mirroring of the monitor the pen draws on: agreed to on the PC each time, paused after 10 minutes without a touch, on a connection of its own, JPEG first; never in a released Safari page | Accepted |
| [0017](0017-adjustable-pressure-curve.md) | An adjustable pressure curve of three numbers; a touch too light to draw hovers; Pen feel moved to the iPad | Proposed |
| [0018](0018-waiting-for-a-paired-ipad.md) | At the start and on "Connect iPad" the port opens for 10 minutes, for iPads that are already paired; when Umbrapen quits, the iPad's page keeps its key for up to 10 minutes | Accepted |
| [0019](0019-native-app-through-testflight.md) | The native app reaches the iPad through TestFlight; WebSocket first | Proposed (decided: TestFlight, WebSocket first, GitHub signs, the signing rules) |
| [0020](0020-what-a-release-listens-for.md) | A release listens for the pen and the picture of the screen, and nothing else; the port opens only after a click; Kestrel stays and .NET comes along; mirroring is in the first release, after the pen and with its own review | Accepted |
| [0021](0021-the-website-is-built-with-astro.md) | The website is built with Astro, and GitHub Actions publishes it after the maintainer's approval | Accepted |
| [0022](0022-windows-drawn-without-the-graphics-card.md) | Umbrapen's windows are drawn in software, not by the graphics card, because handles added up | Accepted |
| [0023](0023-pictures-in-tiles.md) | The PC sends its screen in tiles: only the squares that changed, joined to small JPEGs, into a lasting picture on the iPad; packets rounded up to a few sizes | Proposed (decided: tiles are the main goal for the picture) |

Decided elsewhere, without their own record: the input path (synthetic pointer now, HID dongle later) in the brief and
`spec-v0.md` §6. The iPad app's build toolchain was decided in [`security-summary.md`](../security-summary.md) (part 2) and
is now in 0019.
