# Learning log

What was tried, what it measured, and what it taught, per milestone. Failures stay in, with their numbers.

## Phase 0: supply-chain audit of xtool and its toolchain (2026-12-21)

**Built:** the Phase 0 audit (kept private; public summary in `docs/security-summary.md`): 10 areas audited read-only, 6 repositories pinned by SHA, 28 saved sources.

| Finding | Number | What it taught |
|---|---|---|
| SwiftPM dependencies pinned by revision | 51 of 51 | Pinning alone isn't provenance: 1 of the 51 (`swift-rcodesign`, `Package.swift:26-29` in xtool's resolved pin) ships a prebuilt Rust signing binary that the toolchain doesn't rebuild `[NEEDS VERIFICATION: public citation]` |
| Known advisories affecting a pinned version | 0 (7 packages had advisories, all fixed below the pins) | Run the zero-hit search with a control that must hit, or "none" means nothing |
| The release AppImage's signature or attestation | none (attestation API: 404) | A fast-moving tool with unsigned releases should be built from source at a SHA |
| Default anisette server | third-party, operator unknown | Read the code for what a server receives: it gets an install ID, provisioning data and the IP, but not the Apple ID or password |
| usbipd-win default exposure | TCP 3240 to the local subnet, no auth on bound devices | The first assumption the audit overturned: usbipd-win is a personal project (dorssel), not a Microsoft product, so its installer defaults needed their own review |
| Xcode.xip verification by the toolchain | 4 bytes of magic, no signature check | Integrity must be checked by the user; the tools assume it |
| Safari secure context on a LAN IP | not a secure context: no `crypto.subtle`, no coalesced events | The Safari-first plan has a real cost, found before any code (ADR 0003, Q1) |

**Process:** two research agents ran in parallel (usbipd-win and Xcode.xip; licensing and alternatives). 4 of their
claims were spot-checked against source and all held.
