# Plan for the native iPad app

The steps to the first drawing in Krita, one pull request each. The decisions behind them, and what the first version
holds, are in [ADR 0019](adr/0019-native-app-through-testflight.md) (Proposed). The conditions for accounts and keys are in
[`security-summary.md`](security-summary.md).

**Public** is this repository, **private** is `umbrapen-app`. Every step follows `AGENTS.md`: test first, and
"security review" means the `security-reviewer` agent before the commit.

## Overview

| # | Step | Where | Needs | Security review | Maintainer |
|---|---|---|---|---|---|
| 1 | Swift package and messages | Public | — | **Yes** | — |
| 2 | Handshake and envelope | Public | 1 | **Yes** | — |
| 3 | Session and pairing | Public | 2 | **Yes** | — |
| 4 | The core against the PC's code | Public | 3 | No | — |
| 5 | Pen frames | Public | 1 | No | — |
| 6 | Empty app that builds | Private | — | **Yes** | Turns Actions settings on, if they are off |
| 7 | Signing | Xcode Cloud, or a third repository | 6, and part 1 of the security summary accepted | **Yes** | **Chooses who signs. Account, access, keys if any** |
| 8 | First TestFlight build: the empty app | Private | 7 | No | **Starts the build, installs it** |
| 9 | Keychain, connection, camera | Private | 3, 6 | **Yes** | — |
| 10 | Drawing view and bar | Private | 5, 6 | No | — |
| 11 | The whole app in TestFlight | Private | 4, 8, 9, 10 | No | **Starts the build** |
| 12 | First drawing in Krita | The PC and the iPad | 11 | No | **Does it** |
| 13 | A listener in the PC's release | Public | — | **Yes** | — |

**At the same time:** steps 1 to 5 (the core) and 6 to 8 (the way to the iPad) don't touch each other. After step 1, step 5
can go beside 2 to 4. Steps 9 and 10 can go together. Step 13 can go at any time and isn't needed for step 12, which uses a
development build. At most 2 agents build at once.

**The empty app goes first to TestFlight** (decided by the maintainer on 2026-12-23), so that a problem with the account, the certificate or Apple's rules shows
before the real app waits for it.

**Every workflow,** in either repository and from step 1 on, states `permissions: contents: read` and pins its actions.

## The core (public)

### 1. Swift package and messages

- **Builds:** `Package.swift` at the root with its targets in `swift/` (ADR 0006); the message types and `Codec` of
  `spec-v0.md` §2, §3 and §7. No dependency. Swift 6.3, as in Xcode 26.6
  ([source](raw-sources/xcode-on-the-macos-26-runner.md)), in the official Docker image pinned by digest.
- **Also:** a stage `swift` in `scripts/check.sh`, which uses Docker on the PC; a CI job on Ubuntu; `swift/AGENTS.md`; the
  image and the toolchain in `DEPENDENCIES.md`.
- **Proven by:** every entry of `vectors/valid.json` and `vectors/invalid.json`, both ways where the entry says so; random
  and cut-off bytes never crash it; decoding what was encoded gives the same message. `pictures.json` waits for mirroring.

### 2. Handshake and envelope

- **Builds:** suite 1 as the client, the four packet kinds, sealing, the replay window (`spec-v0.md` §5). One file imports
  the crypto library, and a check refuses the import anywhere else (ADR 0007).
- **Library:** CryptoKit on the iPad and Apple's swift-crypto on Linux, which has the same API and hands over to CryptoKit on
  Apple's systems ([source](raw-sources/swift-crypto-and-swift-images.md)). Pinned, and in `DEPENDENCIES.md`.
- **Proven by:** `noise/cacophony-nnpsk0.json` on both sides; `noise/session.json`, including what must be rejected; a
  forged reply doesn't end the handshake; a forged huge counter changes nothing; no key shows in an error or a text form.
- The same tests run once on the macOS runner in step 6, against CryptoKit itself.

### 3. Session and pairing

- **Builds:** the client of `spec-v0.md` §5 above a `FrameTransport`, with the clock, the random numbers and the key storage
  passed in: reading the code, pairing, `Hello`, answers to `Ping`, the limits in time, waiting between tries, and every
  `Bye`. The page's `web/src/session/client.ts` is the model.
- **Changes `spec-v0.md`:** what a native client does after each `Bye` (ADR 0019, "When the key goes"), and the form of a
  release's pairing code, with vectors. The app reads that form and the development builds' web address.
- **Proven by:** both forms of the code, and refusing anything else; the cases of `web/tests/client.test.ts` on a fake network and a fake clock; the key is stored before
  `PairingKeyAck` is sent; when storing fails no acknowledgement is sent; a lost, repeated or late packet at each point.

### 4. The core against the PC's code

- **Builds:** a small test program in Swift that reads and writes datagrams on its standard input and output, and a C# test
  that starts it and carries the datagrams to the real listener on the loopback address. The session server, the listener
  and the pen's logic run on Linux as well (`agent/Directory.Build.props`: `net10.0`), so one CI job can do both.
- **Proven by:** pair, draw a stroke, lose the connection, come back without a code, be removed: the recording pen holds
  exactly the stroke, and ends lifted each time.
- **Doesn't prove:** the Windows parts (window, network choice, firewall, injection) and Apple's WebSocket. Steps 9 and 12 do.

### 5. Pen frames

- **Builds:** samples to `PenFrame`s: the still pen's repeated sample, the three ends 8 ms apart, the eraser fixed for a
  stroke, the limit of 32 samples, finger taps, and the bar's rules. No UIKit.
- **Proven by:** the cases of `frameBuilder.test.ts`, `taps.test.ts` and `bar.test.ts`.

## The way to the iPad (private)

### 6. Empty app that builds

- **Builds:** the Xcode project, a screen that shows its version, a workflow that builds it and runs its tests in the
  simulator without any secret, the guards from this repository, and `AGENTS.md`.
- **To settle in this step:** how the project file is made without a Mac: by hand and kept small, or by a generator pinned by
  version and checksum `[NEEDS VERIFICATION: which works]`. Either way the finished file is committed, with a shared scheme:
  Xcode Cloud needs both ([source](raw-sources/apple-xcode-cloud.md)), and a reviewer can read it.
- **Proven by:** a green run. It runs by hand and on pull requests that change the app, because the minutes cost money.

### 7. Signing

- **Doesn't begin** before the maintainer has accepted part 1 of the security summary and chosen who signs (ADR 0019).
- **With Xcode Cloud:** an agent writes the instructions for the one session on a Mac and for the settings on the web.
- **With GitHub:** an agent writes the workflow and the fixed list as a proposal; the maintainer pushes them to the third
  repository, in the order of condition 9. The build number is the run's number.
- **Proven by:** each condition of the security summary, tried and written down. The tries from an agent's shell (condition
  2) come before any secret is entered **or Xcode Cloud is connected**; if one try succeeds, neither happens. Starting and
  editing the Xcode Cloud workflow are tried right after connecting (the maintainer's item 5). Then step 8.

### 8. First TestFlight build

- **The maintainer** starts the build, answers Apple's question about encryption, makes an internal group without automatic
  distribution, checks the build (condition 4 of the security summary) and adds it, turns automatic updates off in the
  TestFlight app, and installs the empty app.
- **Proven by:** it opens on the iPad and shows the right version. A second build, installed over it, answers whether data
  stays (ADR 0019, "Not verified").

## The app (private)

### 9. Keychain, connection, camera

- **Builds:** the key storage; the WebSocket on Apple's Network framework as a `FrameTransport`; the camera view that reads
  the code; the texts for the camera and the local network; the messages for each state.
- **Proven by, in the simulator:** a key is stored, read, replaced and deleted, with the right protection class and never synchronised; a first launch wipes a key left
  by an earlier installation, and an update doesn't; the socket
  sends `Origin` and one message per datagram to a small test server; the same bytes as from the camera pair with the fake
  agent.
- **Only on the iPad:** the camera, and the local network question, which the simulator doesn't have
  ([source](raw-sources/apple-local-network-and-websocket.md)). The first try can fail while the question is open, so the app
  must go on trying.

### 10. Drawing view and bar

- **Builds:** the UIKit view that takes every point between frames, the ink, the bar, finger taps, "stay awake" only while
  connected, VoiceOver labels, design tokens with ease-in-out transitions.
- **Watch:** `Pong` must use the clock of `UITouch.timestamp`, or the PC drops the strokes as too old
  `[NEEDS VERIFICATION: which clock call has the same zero]`.
- **Proven by:** tests with made-up touches down to the samples; the simulator shows each state. Pressure, tilt and feel need
  the iPad.

### 11. The whole app in TestFlight

The core gets a version tag, the app uses it, and the maintainer starts the build. **Proven by:** it installs over the empty
app.

### 12. First drawing in Krita

With a development build of the PC program. The maintainer's list, results in the learning log:

1. Pair by scanning. Say no to the local network once and see that the app explains it; then allow it.
2. Draw: light and hard, flat and upright, very fast, and hold still for 5 seconds.
3. Eraser, undo, redo, two- and three-finger taps.
4. Lock the iPad and come back. Quit Umbrapen and start it again. Both without a new code.
5. The next day: start both. No new code.
6. Remove the iPad on the PC: the app says so, and must pair again.
7. The delay table beside the page's figures of 2026-12-22 (`grilling-backlog.md`). It decides whether UDP comes next.

## The PC's release (public)

### 13. A listener in the PC's release

- **Builds:** items 1 to 3 of "What a release of the PC program must gain" in ADR 0019. The threat model changes with it
  (rows 10, 14 and 20).
- **Proven by:** the listener's tests, run against a listener without a page: every path but `/pen` answers 404. The guard in
  CI finds the page's marks in the development build and none in the release. A release's pairing code is in the form from
  step 3 and holds no web address; the maintainer scans one with the Camera app, which must offer nothing to open
  `[NEEDS VERIFICATION: what it does with plain text]`.

## What the maintainer does, in order

Agents do none of this. An agent writes the exact instructions for each step first.

1. **Enrol** as an individual, with the account secured as condition 1 of the security summary says. In the Apple Developer app the whole enrolment must happen on one
   device and asks for a photo ID ([source](raw-sources/apple-enroll-as-an-individual.md)). Accept the agreement.
2. **Choose who signs** (ADR 0019) and accept part 1 of the security summary.
3. **Limit the agents' access,** and have the tries of condition 2 made. They must fail.
4. **Register the App ID** (the bundle ID) and create the app's record in App Store Connect. The bundle ID goes into the
   private repositories and into the private pattern list, never here.
5. **With Xcode Cloud:** one session on a trusted Mac to make the first workflow, then sign out there and delete the macOS
   user. Afterwards remove the Mac from the Apple account's devices, end that GitHub session, and check that Apple's GitHub
   app has only `umbrapen-app`. Set the workflow on the web as the security summary says. Then have an agent try to start and
   to edit it, before the first build goes to testers; disconnect it if one try succeeds. Until those tries have failed, no
   agent does anything else and none can push to `umbrapen-app` (condition 2).
6. **With GitHub:** ask for access to the App Store Connect API, which Apple approves case by case
   ([source](raw-sources/apple-app-store-connect-api-keys.md)), so early. Make the third repository, push the reviewed
   workflow, try it with a dummy secret, and have the tries of condition 2 made again. Only then make the certificate, the profile and the API key, which can be
   downloaded once only, and enter them by hand on GitHub's page.
7. **Start the signed build** (step 8), and again for each new build, at the latest before 90 days are over.
