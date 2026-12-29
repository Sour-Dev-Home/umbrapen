# Plan for the native iPad app

The steps to the first drawing in Krita and what follows it, one pull request each. The decisions behind them, and what the first version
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
| 5b | Moving the view with fingers | Public | 3, 5 | No | — |
| 6 | Empty app that builds | Private | The PC's token in use (condition 2 of the security summary) | **Yes** | **The PC's token and access.** Turns Actions settings on, if they are off |
| 7 | Signing | A third private repository | 6 | **Yes** | **Account, workflow, tries, keys** |
| 8 | First TestFlight build: the empty app | Private | 7 | No | **Starts the build, installs it** |
| 9 | Keychain, connection, camera | Private | 3, 6 | **Yes** | — |
| 10 | Drawing view and bar | Private | 5, 5b, 6 | No | — |
| 11 | The whole app in TestFlight | Private | 4, 8, 9, 10 | No | **Starts the build** |
| 12 | First drawing in Krita | The PC and the iPad | 11 | No | **Does it** |
| 13 | A listener in the PC's release | Public | — | **Yes** | — |
| 14 | Mirroring in the app | Both | 12 | **Yes** | **Tries it, films the delay** |
| 15 | Instant ink, and a sharp picture when the screen rests | Both | 14 | **Yes** | **Tries it, films the delay** |
| 16 | Problems that explain themselves | Both | 14 | **Yes** | — |
| 17 | Made-up setups and rough handling | Both | 14 | No | — |
| 18 | Testers in small groups | — | 13, 16, 17, and a change of ADR 0019 | No | **Decides on each group** |

**After step 12 comes step 14** (decided by the maintainer on 2026-12-24), before anything else that the first version leaves
out. Steps 14 and 15 get their details when step 12 is done. **Step 14 uses a development build of the PC program: a release
had no `/mirror` then** (ADR 0019; it has one since 2026-12-29). Before it begins, the maintainer decides on the connection for the pictures and on the
agreement on the PC (ADR 0016). **Mirroring in a release is decided (2026-12-25): it belongs in the first one,** after the pen's part and with its own
security review ([ADR 0020](adr/0020-what-a-release-listens-for.md)).

**Fewer signed builds, each with more in it** (decided by the maintainer on 2026-12-24). The first one of the real app holds steps
9, 10 and 14, so steps 11 and 12 come with it. The second one holds steps 15 and 16, among others.

**At the same time:** steps 1 to 5 (the core) and 6 to 8 (the way to the iPad) don't touch each other. After step 1, step 5
can go beside 2 to 4. Steps 9 and 10 can go together. Step 13 can go at any time and isn't needed for step 12, which uses a
development build. At most 2 agents build at once.

**The empty app goes first to TestFlight** (decided by the maintainer on 2026-12-23), so that a problem with the account, the certificate or Apple's rules shows
before the real app waits for it.

**Every workflow,** in either repository and from step 1 on, states `permissions: contents: read` and pins its actions. It
changes like code: by pull request, with a security review before the commit. Agents may do that since 2026-12-24
([security summary](security-summary.md), "The PC's token"). The signing workflow is the exception: only the maintainer changes
and starts it, from another device.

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

- **Builds:** a small test program in Swift that reads and writes datagrams on its standard input and output
  (`swift/Tests/CoreClient`), and a C# test that starts it and carries the datagrams to the real listener on the loopback
  address (`agent/tests/Network.Tests/SwiftCore`). `check.sh swift` runs them. The session server, the listener and the
  pen's logic run on Linux as well (`agent/Directory.Build.props`: `net10.0`), so one CI job can do both.
- **Proven by:** pair, draw a stroke, lose the connection, come back without a code, be removed: the recording pen holds
  exactly the stroke, and ends lifted each time.
- **Doesn't prove:** the Windows parts (window, network choice, firewall, injection) and Apple's WebSocket. Steps 9 and 12 do.
  Nor real time: both sides follow one simulated clock.

### 5. Pen frames

- **Builds:** samples to `PenFrame`s: the still pen's repeated sample, the three ends 8 ms apart, the eraser fixed for a
  stroke, the limit of 32 samples, finger taps, and the bar's rules. No UIKit.
- **Proven by:** the cases of `frameBuilder.test.ts`, `taps.test.ts` and `bar.test.ts`, which the page and the app share as
  `docs/protocol/vectors/input/`; `views.json` for where the monitor lies on the iPad.
- **As built:** `DrawingInput` in `swift/Sources/Umbrapen/Input`. The bar's place on the screen, its grip and what the app
  stores of it belong to step 10. Better values that come later for an estimated force or angle aren't sent, because the PC injects
  every sample at once and has nothing left to change.

### 5b. Moving the view with fingers

- **Builds:** `web/src/input/pinch.ts`, `web/src/page/viewPlace.ts` and `viewMover.ts` in the core: one finger or two move
  and resize the view, the button "Recenter", at most 30 wishes a second and one unanswered at a time (`spec-v0.md` §5, "The
  view"). `DrawingInput` hears the fingers already.
- **Proven by:** the cases of `pinch.test.ts`, `viewPlace.test.ts` and `viewMover.test.ts`, shared with the page where that can
  be done; the `start` and `wanted` of `views.json`; no finger both taps and moves the view.
- **As built:** `FingerView` behind `DrawingInput`, which hears of the view and of a turned iPad from the session, so the app has
  nothing to pass on. The cases are `pinch.json`, `mover.json` and `place.json` in `docs/protocol/vectors/input/`.

## The way to the iPad (private)

### 6. Empty app that builds

- **Doesn't begin** before the PC uses its limited token (the maintainer's item 3 below; condition 2 of the security summary,
  accepted on 2026-12-23). The steps for it are in [`pc-token-steps.md`](pc-token-steps.md).
- **Builds:** the Xcode project, a screen that shows its version, a workflow that builds it and runs its tests in the
  simulator without any secret, the guards from this repository, `AGENTS.md`, and before the first upload the build setting
  that answers Apple's encryption question with "no", for this empty app only (backlog, item 41).
- **To settle in this step:** how the project file is made without a Mac: by hand and kept small, or by a generator pinned by
  version and checksum `[NEEDS VERIFICATION: which works]`. Either way the finished file is committed, with a shared scheme,
  so that a reviewer can read what is built.
- **The workflow file** comes with the pull request, like the rest: the PC's token may change workflows (2026-12-24).
- **Proven by:** a green run. It runs by hand and on pull requests that change the app, because the free minutes are few and paid
  ones stay off (the maintainer's decision; item 3 below checks it). An agent may start it by hand too.

### 7. Signing

- **Decided:** part 1 of the security summary is accepted, GitHub signs (ADR 0019), and the signing repository is in the same
  organisation as the others (backlog, item 44).
- **Before any real secret:** one try with the PC's token must answer "Not Found" for the signing repository:
  `gh api repos/Sour-Dev-Home/NAME --jq .full_name`, with NAME compared letter by letter with the address on the other device.
  Right after it, the same line with `umbrapen-app` must work (backlog, item 48).
- **Builds:** an agent writes the workflow, with the fixed list inside it (condition 5), as a proposal, and the instructions for
  the tries. The maintainer pushes that file to the third repository from another device, in the order of condition 9. The build number is the run's
  number.
- **Proven by:** each condition of the security summary, tried and written down. The tries from an agent's shell (condition
  2), which the maintainer runs or watches, come before any secret is entered; if one try succeeds, none is. Then step 8.

### 8. First TestFlight build

- **The maintainer** reads the commit and the changed packages (condition 3) and starts the build with its full SHA, both from another device than the PC, makes an internal group without automatic
  distribution, checks the build (condition 4 of the security summary) and adds it, turns automatic updates off in the
  TestFlight app, and installs the empty app.
- **Proven by:** it opens on the iPad and shows the right version. A second build, installed over it, answers whether data
  stays (ADR 0019, "Not verified").

## The app (private)

### 9. Keychain, connection, camera

- **First:** take out the build setting that answers Apple's encryption question with "no". No build with this step goes to
  TestFlight before the maintainer has given the new answer (backlog, item 41).
- **Builds:** the key storage; the WebSocket on Apple's Network framework as a `FrameTransport`; the camera view that reads
  the code; the texts for the camera and the local network; the messages for each state.
- **Asks first:** when a pairing is stored, a new code pairs only after the app has asked whether the code was just scanned from
  the Umbrapen window on the person's own PC, without showing addresses (decided by the maintainer on 2026-12-24), and
  the user has agreed to replace the pairing. The question also offers to remove the PC first, for when someone may have
  stolen the earlier key (`spec-v0.md` §5, "Two stored pairings").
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
- **Test the wiring** of `DrawingInput`, whose first lines say what each forgotten call costs: that `statusChanged` hears
  every status from before the first `connect` or `pair`, `interrupted` comes on leaving the front and on coming back, and `tick`
  runs. Also that `pencil` gets the coalesced touches of one event in one call, each once, because the core turns every "began"
  after the first of a call into a move; that `finger` gets how wide the touch is; and that a view drawn anew after each `tick`,
  touch and `onView` shows `shownPart`.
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
7. The delay table beside the page's figures of 2026-12-22 (`grilling-backlog.md`). It decides whether UDP comes after mirroring.

## The PC's release (public)

### 13. A listener in the PC's release

The plan in detail: [`release-listener-plan.md`](release-listener-plan.md).

- **Builds:** items 1 to 3 of "What a release of the PC program must gain" in ADR 0019, and after them mirroring. The threat model changes with it
  (rows 10, 14, 20 and 31 to 38).
- **Proven by:** the listener's tests, run against a listener without a page: every path but `/pen` answers 404, and `/mirror` too unless an offer waits, the request comes from the address of the pen session's last valid packet, and the port was looked at in the last 5 s. The guard in
  CI finds the page's marks in the development build and none in the release. A release's pairing code is in the form from
  step 3 and holds no web address. **Before any release shows a code,** the maintainer scans a made-up one with the Camera
  app, once, and what it offers is noted `[NEEDS VERIFICATION: what it does with plain text]`. The code stays plain text either way (decided on 2026-12-25).

## Edge cases before others use it

Decided by the maintainer on 2026-12-24. There is one iPad, one PC and one network to try things on, and the maintainer can't
check others. So made-up setups come first, and real ones only from testers.

### 16. Problems that explain themselves

- **Builds:** a short event log on each side, kept on the device, with a size limit: connected, connection lost, a stroke that lost
  its start, mirroring ended and why; in the report also monitors and scaling as numbers. **Never** a stroke, a position, anything
  on the screen, a name, an address or a key. "Report a problem" shows the whole text first, and only the person sends it. No
  automatic reports. This is what ADR 0009 calls "Export diagnostics"; what it holds is in the threat model (row 13).
- **Built on the PC** (approved by the maintainer on 2026-12-24): the log is always on, keeps 7 days and at most 256 KB, and
  "Delete log" stands beside the report. "Copy" is all that the program does with a report.
- **Crashes:** after one, a person sees only plain words and what to do, never an error's text; the log gets one of a few fixed
  kinds. Built on the PC. The app can't show anything while it crashes, so it says it at its next start.
- **Built in the app** (2026-12-25): the iPad's log and its "Report a problem". The person sends the report with iPadOS's
  share menu; the app sends nothing by itself. Not tried on a real iPad yet.
- **Proven by:** a test that fails for a field that isn't on the list of allowed ones; a whole session with known keys, names and
  addresses, searched for in the file and the report. Still to do: a log from a made-up fault, replayed by the core's test that
  walks through random sequences of events.

### 17. Made-up setups and rough handling

- **Builds:** tests over a table of made-up monitors (one to three, left of and above the main one, upright, 100 to 300 % scaling)
  for the pen's place, the outline and the picture; a slow, lossy and stuttering connection between the core and the agent;
  random and damaged messages against every reader, for a long run; hours of simulated drawing with memory and delay watched;
  many threads against the agent's session at once; the app's screens in several iPad sizes in the simulator.
- **What this can't show:** real drivers, routers and firewalls, a newer Pencil with hover, other iPads. The app and its
  description say plainly what was tried.

### 18. Testers in small groups

- **Not allowed yet:** ADR 0019 says "Internal only: the maintainer", until the first version works. It changes first, and Apple may
  review a build for testers outside.
- **Nobody is picked by hand** (decided by the maintainer on 2026-12-24; it replaces a first group chosen by setup). Proposed, not
  decided: a public TestFlight link ([source](raw-sources/apple-testflight.md)) with a cap of 10 people, then about 50, then open
  `[NEEDS VERIFICATION: that the link can have a cap]`. Each step waits for the maintainer's OK, and nobody is invited or written to before that.
- Proposed: because nobody knows who joins, the text for testers asks for the iPad, the Pencil and the PC's setup. Most wanted is what we lack:
  an iPad with hover, two monitors, Windows 10, left-handed use, a different router.
- **A public support address of its own** (decided on the same day): umbrapen.support@gmail.com, since 2026-12-26.
- Feedback, as proposed: three questions after the first week, one private list, and a short answer to everyone. In this order: safety
  and a stuck pen, then lost strokes, then connecting, then wishes. No tracking, and nothing pops up in the app.
- Each report becomes a test before its fix.

### Before the first public release

- **The first try after build 1:** whether a program installed from a Store package may inject pen input `[NEEDS VERIFICATION]`. The
  Microsoft Store is the chosen way to PCs (ADR 0004), so everything about installing depends on it.
- **ADR 0004 changes first:** it asks for an organisation before any paid release. The maintainer decided on 2026-12-24 that releasing as
  an individual is fine. What the EU shows about a trader is still open, and nothing paid is released there before it's decided.
- A website of Umbrapen's own, with a product page, a privacy page and a support page, kept apart from the maintainer's portfolio
  (decided on 2026-12-26). It is built from `site/`; [`website.md`](website.md) says how to change it and put it online. **Online since 2026-12-26.**
- Store texts, pictures of the app and an icon.
- Limits for mirroring in a release: it is in the first one (decided on 2026-12-25). It ends 10 minutes after the pause, for everybody (decided the same day;
  [`release-listener-plan.md`](release-listener-plan.md), step 15).
- **By February 1, 2027:** find out whether the yearly report to the US about encryption is due
  ([source](raw-sources/apple-export-compliance.md)).

## Early decisions that were never carried out

An audit on 2026-12-24 compared ADRs 0001 to 0012 and the harness checklist with the code. The maintainer agreed to this order on the
same day. **Go through this list before every signed build,** and take a line out only when it is done or dropped here.

**Before build 1**
- The published Noise examples run against CryptoKit (ADR 0011, condition 2): `swift.yml`.
- The README says that hover is untested (ADR 0009).
- One run of a mutation tool over the agent's security parts, to know the score (ADR 0002). It was never set up.

**Right after build 1**
- `main` requires the agent's tests too, and later the ones on macOS (harness checklist, "Required CI"). They ran on every pull request
  without being required.
- The stamp for security reviews (harness checklist): `send-branch.sh` refuses a change in the review scope without one. Until then
  nothing enforces the review but the rule in `AGENTS.md`.
- The page's tests in CI (ADR 0001).
- CodeQL (harness checklist).
- Dependabot for npm and SwiftPM, and in the app's repository (harness checklist, ADR 0005).
- A check of `DEPENDENCIES.md` against the lock files (harness checklist).
- The mutation tool on a schedule, with ADR 0002's score of at least 80 %. If the first run speaks against it, the ADR changes first.
- The agent's encryption behind one module with a check, as in Swift (ADR 0007). The suite in each stored pairing (ADR 0007) comes
  before a second suite exists.

**Before testers outside**
- What to do after a security incident, beyond signing (harness checklist).
- `PRIVACY.md`, with a check of the hosts that the programs reach (harness checklist).
- A troubleshooting page (backlog).
- An hour of the fuzzer for each target, also with `--release` ([`agent/tests/Fuzz`](../agent/tests/Fuzz/README.md)):
  ADR 0011 needs a coverage-guided fuzzer before any public release.
- The agent's words in a file that can be translated (ADR 0009), a changelog, and templates for issues (ADR 0006).

**With build 2, which changes how drawing feels**
- Recorded strokes that are played back and compared (ADR 0002). The strokes are made up or drawn for it; the record of lost strokes
  stays without them.
- The smoothing filter (ADR 0003), tried against those.

**Dropped, or left as they are**
- The target test for aiming (ADR 0009): it was meant for the first day, and mirroring shows the PC's screen under the pen.
- A hook after every edit, the `affected` stage, a hook before uploading: the full check and `send-branch.sh` do their work. The
  texts that still name them get corrected.
- One contract test for all pen sinks (ADR 0002): each has its own tests.
- The injection self-test in `check.sh` (ADR 0002): it moves the real pen, so it stays a command by hand.

## What the maintainer does, in order

Agents do none of this. An agent writes the exact instructions for each step first.

1. **Enrol** as an individual, with the account secured as condition 1 of the security summary says. In the Apple Developer app the whole enrolment must happen on one
   device and asks for a photo ID ([source](raw-sources/apple-enroll-as-an-individual.md)). Accept the agreement.
2. **Done on 2026-12-23: part 1 of the security summary is accepted,** with the PC's token (condition 2). The
   signing repository goes into the same organisation (2026-12-24).
3. **Limit the PC's access, before step 6,** from another device: set the organisation's settings, make the fine-grained token,
   take every broader login out of that Windows account, and remove GitHub Apps and agents' connectors or limit them to chosen
   repositories ([steps](pc-token-steps.md)). Old logins may stay on GitHub, and an SSH key that opens the account may be on the PC
   (2026-12-24). Check on GitHub's billing page that Actions can't cost more than the free minutes
   `[NEEDS VERIFICATION: the setting]`: with a payment method it could be a bill. From then on, never confirm a sign-in that a program or an agent on the PC started.
4. **Register the App ID** (the bundle ID) and create the app's record in App Store Connect. The bundle ID goes into the
   private repositories and into the private pattern list, never here.
5. **Ask for access to the App Store Connect API,** which Apple approves case by case
   ([source](raw-sources/apple-app-store-connect-api-keys.md)), so early.
6. **Set up the signing,** from another device: make the third repository, push the reviewed workflow, try it with a dummy
   secret. Look through GitHub's lists again as in item 3. Then run or watch the tries of condition 2 on the PC, with and without
   `GH_TOKEN` and through every path except SSH, agents' tools and connectors included. They must fail; an agent's report isn't proof.
7. **Only then make the keys,** the signing key in a GitHub codespace as condition 10 says: the certificate, the profile and the
   API key, which can be downloaded once only. Enter them by hand on GitHub's page.
8. **Start the signed build** (step 8), and again for each new build, at the latest before 90 days are over.
