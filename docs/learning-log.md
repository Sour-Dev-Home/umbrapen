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

The entries below were written on 2026-12-24, after the fact, from commits, ADRs and the backlog. The figures are also
in [`metrics/latency.csv`](metrics/latency.csv).

## Milestone 1: the pen reaches Windows (2026-12-21 to 2026-12-22)

**Built:** the agent, the Safari page, the encrypted protocol and pairing (#5 to #19).

| Tried, and how it failed | Number | What it taught |
|---|---|---|
| A paired iPad's pen could press "Add iPad" and "Allow" and let in a second device (threat 28, #25) | — | The pen is an input that can reach our own window: it is now lifted and dropped while the PC asks |
| The eraser didn't erase in Krita (#38, `reference/target-apps.md`) | — | Windows delivers an injected eraser only after an inverted hover, and otherwise sends the tip without an error |
| After erasing, the pen took a while to draw again (#40; likely cause) | at least 400 ms | The same injected device keeps arriving as an eraser; a new device doesn't |
| A new pen's first stroke got lost in Krita (#46) | 14 of 14 broke off without a hover, 7 of 7 whole with one | Hover once before a new device's first touch |
| It still happened in a new drawing (#82; three lines are few, and whether Windows or Krita drops the stroke is unknown) | 2 lines without a hover missing, 1 with it drawn | Every stroke now hovers once, though the agent had sent those strokes in full and Windows refused nothing |
| And after a pen tap on a docked panel, on 2026-12-28, with that hover (few lines again) | 2 of 2 lost with the hover in the same instant, 4 of 4 drawn with it 8 to 66 ms before | A hover in the same instant isn't enough there: touches that may come from a panel now wait 16 ms |

## The first session with pen settings and the delay table (2026-12-22)

| Tried, and what it showed | Number | What it taught |
|---|---|---|
| Pencil to line in Krita, on a phone film (backlog, "First session") | about 50 ms, 40 to 56 | Read by eye from six strokes: not exact |
| The delay table (same place) | Pencil to Windows 12 ms median, 25 ms p95; off by up to 18.7 ms | The PC's program took under 0.1 ms; the page's figures are rounded up to a bucket's edge |
| The table's "dropped" and "Waiting to send" (backlog, item 33) | 4 ms timer | A counter can mislead: one counts the spare copies of a stroke's end, the other reads too high |

## Tools on the iPad and moving the view (2026-12-22 to 2026-12-24)

| Tried, and how it failed | Number | What it taught |
|---|---|---|
| Finger taps with a movement limit of 12 px (#42, ADR 0013) | 1 of 43 lost in the next logged round, at 15 px | Now 24 px, with a margin that no measurement backs yet |
| A wide contact counts as a palm, also in a pinch (#81, ADR 0014) | 20 of 22 pinches refused | With two contacts the width no longer counts |
| Waiting 300 ms after the Pencil before a swipe (#83, #85, ADR 0014) | a swipe lasts about 200 to 300 ms | In a trial version with 80 ms, 156 of 163 touches that moved over 24 px moved the view |
| A resting palm was the first contact, so a later finger did nothing (#88, ADR 0014) | 300 ms | A resting hand no longer counts as a finger; not yet tried on the iPad |

## Live mirroring (2026-12-22 to 2026-12-23)

**Built:** made-up pictures first, then the real screen, in development builds (ADR 0016).

| Tried, and how it failed | Number | What it taught |
|---|---|---|
| Made-up pictures to the Safari page, on film | 61 ms median, 81 ms p95; 24.1 ms to the canvas | At least 37 ms lie between "drawn" and the iPad's light |
| WebRTC inside the page | 34 ms before any network | Not pursued |
| The pen on Windows' touch keyboard (ADR 0016) | letters appeared | Seeing the screen, the pen can type. On the older On-Screen Keyboard nothing happened, but nothing may rely on that |
| Limits of 30 minutes, and 2 minutes without touch (ADR 0016, "States") | — | Too restrictive in use; given up, with the risk that brings written down |
| Ending when Windows blacked out protected content (#59) | first use of the real screen | The flag says it is already blacked, so ending protected nothing |
| Shrinking pictures in a build without optimisation (`Umbrapen.Core.csproj`) | 61 ms instead of 7, with one due every 16.7 | That library is now optimised in Debug builds too |
| Still open from the made-up pictures (ADR 0016, "Built so far") | 2 limits unchecked | "Open ms" wasn't read and the pen's delay wasn't compared |

## Towards the native app (2026-12-23 to 2026-12-24)

| Tried or planned, and what stopped it | Number | What it taught |
|---|---|---|
| xtool with a free Apple account (ADR 0019; never tried here) | a new signature every 7 days, among other reasons there | Dropped for the paid program and TestFlight |
| GitHub Environments to hold the signing secrets (harness plan, setup step 10) | — | Not possible on our plan; `security-summary.md`, part 1, says what replaces it |
| A token without Workflows and Actions (#90, backlog, item 42) | — | Too much of a restriction; widened, with what that gives up recorded |

No delay or battery figure of the native app is recorded yet.
