# 0003. Define the protocol and module contracts before building

- Status: **Accepted** (2026-12-21, by the maintainer). Its open questions are settled: Q1 (option a) and Q2 by
  [0011](0011-security-model-noise-pairing-and-limits.md), Q3 by [0010](0010-transport-websocket-then-udp-then-usb.md)
- Deciders: the maintainer
- Spec: [`docs/protocol/spec-v0.md`](../protocol/spec-v0.md)

## Context

Three codebases (Swift, TypeScript, C#) must agree on every byte, and AI agents need a fixed target. Without written
contracts each agent invents its own shapes, and drift appears only on a device.

## Decision

Adopt `spec-v0.md` as the target:
- **Neutral units on the wire** (0..1 position and pressure, radians, µs). All Windows conversion happens once, in the
  agent.
- **A fixed little-endian binary layout** with a length field for forward compatibility.
- **Self-contained frames** for an unreliable, unordered channel.
- **A watchdog that always lifts the pen.**
- **An encrypted session envelope** that nothing bypasses.
- **Pure seams** (`Codec`, `IPenFilter`, `IAreaMapper`, `IPenSink`, `FrameTransport`, `PenCapture`) with shared
  contract tests.

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Where conversion happens | Agent only | Sender converts to Windows units | A few CPU cycles on the PC | A non-Windows receiver appears |
| Angles on the wire | Altitude/azimuth (radians) | tiltX/tiltY degrees | Safari before iOS 18.2 must derive them from tilt | — |
| Sample size | 34 bytes (f32 fields) | Packed u16 fixed-point (~20 bytes) | About 14 bytes a sample: at 240 Hz that's ~3.4 KB/s, negligible on USB or LAN | Bandwidth ever shows in the latency logs |
| Stuck pen | Watchdog: 100 ms contact, 250 ms range | Trusting the sender to send Up | A stroke paused for over 100 ms with no movement could lift `[NEEDS VERIFICATION: does the iPad send frames while the pen is held still?]` | Replay tests show false lifts |
| Local control API | None (one process) | Local HTTP/IPC for the UI | No scripting or automation hooks | A real automation need appears |

## Open questions (the next grilling round; recommended answers first)

- **Q1. The Safari page and secure contexts.** `http://<LAN IP>` is not a secure context. That rules out
  `crypto.subtle` and `getCoalescedEvents()`, and an https page can't open `ws://` to the LAN (mixed content) (all in
  `docs/raw-sources/web-pointer-webrtc-crypto.md`). Options:
  - **(a, recommended)** Serve the page over plain http from the agent and encrypt with an **audited pure-JS library**,
    with **no coalesced events** in milestone 1. Native (milestone 5) recovers 240 Hz. Cost: milestone 3's feel work
    uses less data on the web.
  - **(b)** Serve over https with a self-signed certificate the user installs on the iPad. That's a trust-store change
    on the user's device, which is bad practice to teach users.
  - **(c)** Host the page on a public https origin and use WebRTC (DTLS) with QR-code signalling. That gives a secure
    context and coalesced events, but a hard signalling design and a dependency on that origin.
  - Whether Safari makes an exception for local IPs: `[NEEDS VERIFICATION on a device]`.
- **Q2. The cipher suite.** This is decided in the security-model ADR with the `security-reviewer` agent. The candidate
  is Noise `NNpsk0` (X25519, ChaCha20-Poly1305), with the PSK from the QR code. Library availability in .NET, in Swift
  on Linux and in JS: `[NEEDS VERIFICATION]`.
- **Q3. Transport per milestone.** WebSocket for milestone 1; a WebRTC data channel (`ordered: false,
  maxRetransmits: 0`, Safari 11+) or UDP for milestone 3; usbmux TCP for milestone 5. Belongs to the transport ADR.

## Consequences

Implementation agents start from the spec and vectors. A change to the spec is a reviewable diff that names every
implementation it touches.
