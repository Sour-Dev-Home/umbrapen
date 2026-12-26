# 0010. Transport: WebSocket for the Safari page, then UDP over Wi-Fi, then USB

- Status: **Accepted** (2026-12-21, by the maintainer, grilling rounds 2 and 3)
- Deciders: the maintainer
- Settles: [0003](0003-contracts-first.md) Q3
- Changed by: [0019](0019-native-app-through-testflight.md), as the maintainer decided on 2026-12-23: the native app
  starts on the existing WebSocket, and UDP follows if the measurements ask for it. When the PC's address changes, its
  first version asks for a new pairing

## Context

The Safari page serves milestones 1 and 2; the native app arrives before milestone 3
([0009](0009-v1-scope-and-native-app-before-feel-work.md)). Pen samples go stale in milliseconds, so waiting for a lost
packet is worse than skipping it. `spec-v0.md` §4 already assumes a channel that loses and reorders messages.

## Decision

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Safari page (milestones 1 and 2) | **WebSocket**, served by the agent | WebRTC data channel: a signalling design for a page that is thrown away | Lost packets delay the ones behind them, so the page's latency isn't the product's | — |
| Native app, first | **UDP over Wi-Fi** | TCP: a lost packet stalls newer ones. USB first: needs Apple's device software on the PC | Wi-Fi jitter | Milestone 3's jitter figures |
| Native app, second | **USB** through usbmux, TCP with length-prefixed messages, compared with Wi-Fi on the same recordings | Wi-Fi only | A second transport to maintain | The comparison shows no gain |
| Encryption | **The same envelope on every transport**, USB included | Trusting USB because it's a cable | A little CPU | — |

`FrameTransport` (`spec-v0.md` §7) is the seam: nothing above it knows which transport is in use.

## Open

- **Finding the PC again when its address changes.** The QR code carries the address. Bonjour is the likely answer, and
  it would announce the PC on the network. Decide with the native app.
- **Apple's device service on Windows:** what must be installed, and under which terms `[NEEDS VERIFICATION]`, before
  the USB work.

## What UDP would cost (note of 2026-12-26)

Collected with the measurement in [`tcp-and-udp-for-the-pen.md`](../reference/tcp-and-udp-for-the-pen.md), which advises not to
build UDP before real loss on Wi-Fi is measured. It decides nothing.

- **Strangers reach our code sooner.** TCP's own handshake shows that a sender's address is real; with UDP it can be forged. The
  own-network check ([0012](0012-when-and-where-the-agent-listens.md)) would run on each packet and could believe a forged address.
- **Answers bigger than questions.** A `HandshakeInit` has 66 bytes and its reply 69 (`spec-v0.md` §5). Someone who recorded one
  could have replies sent to a forged address. QUIC allows three times the bytes received
  ([source](../raw-sources/rfc-9000-amplification-limit.md)), so this is small, but it needs a limit and a test.
- **A second firewall rule,** for UDP, in the scripts and the Store package, with the same open question about outside senders.
- **Pictures stay on TCP,** so there are two kinds of connection to open, lose and find again.
- **The Safari page stays on WebSocket:** two ways to maintain and test.
- **Repeated frames** need a rule in the protocol for several frames in one packet.
- **Tests and review:** loss, reordering and copies through the whole agent, a fuzz target for the new entrance, and a security
  review under [0011](0011-security-model-noise-pairing-and-limits.md).

## Consequences

- Latency numbers from the Safari page are reported as the prototype's, never the product's.
- Each transport runs the shared contract tests, including loss, reordering and duplication.
