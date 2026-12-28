# Grilling backlog for Phase 1 (2026-12-21)

Questions not yet raised, with a recommended answer and the trade-off. They go to the maintainer in rounds; each
answer becomes an ADR or an issue. Facts marked `[NEEDS VERIFICATION]` must be cited before the decision.

**Round 1, 2026-12-21:** items 1 to 9, 12, 14 and 18 are decided
([ADR 0008](adr/0008-name-umbrapen-owner-sour-dev-home.md) for the name,
[ADR 0009](adr/0009-v1-scope-and-native-app-before-feel-work.md) for the rest).

**Rounds 2 and 3, 2026-12-21:** the transport ([ADR 0010](adr/0010-transport-websocket-then-udp-then-usb.md)) and the
security model ([ADR 0011](adr/0011-security-model-noise-pairing-and-limits.md)) are decided, and so are:
- **11:** no kernel drivers, ever.
- **13:** decided; the numbers are in the private repository.
- **16:** if development stops, the iPad app's source is published too.
- **17:** the README says the code is built with AI help.

Only 10 (the dongle's USB IDs) stays open, until milestone 7.

**Round 4, 2026-12-22:** items 19 to 23, 26 and 27 are decided: tools on the iPad
([ADR 0014](adr/0014-tools-on-the-ipad.md)) and remote control ([ADR 0015](adr/0015-remote-control.md)).
- **26:** the tray icon still shows a connection in quiet mode.
- **27:** the iPad may pick one of the three setups; only the PC changes what they hold.

**Round 5, 2026-12-22:** item 25, live mirroring of the monitor, is decided ([ADR 0016](adr/0016-live-mirroring.md)):
1. agree on the PC every time, for 30 minutes at most, 2 minutes without touch (changed after item 29; it was 2 hours
   and 10 minutes);
2. a lost connection ends it, as in ADR 0015;
3. never together with remote control in the Safari page; in the native app both, each with its own agreement;
4. the sign shows in quiet mode too, and isn't hidden from screen sharing (the second part reversed on 2026-12-25,
   ADR 0016);
5. Desktop Duplication, and JPEG on the processor first;
6. the new rule 7a for the security reviewer.

**Item 29, 2026-12-22:** the pen can type on Windows' touch keyboard, so a stolen iPad could type with the pen alone while
it sees the screen (threat 31). The maintainer chose 30 minutes and 2 minutes without touch (ADR 0016, "The pen can type").
**Still open:** answer 3, both together in the native app, is to be confirmed again before that is built.

**2026-12-23, mirroring's limits again:** answers 1 and 2 of round 5 and the times of item 29 are replaced. No fixed end; a
pause after 10 minutes without a touch, which a touch ends within the next hour; a lost connection may come back within a
minute (ADR 0016, "States"). **Decided by the maintainer the same day:** a hidden page (a short lock, another app
in front) no longer ends mirroring. It counts as away, so it may come back within that minute. A longer lock ends it, and so
does the iPad's own Auto-Lock, which is often shorter than 10 minutes.

**First session with the pen settings and the delay table, 2026-12-22** (iPad Air 3, Safari, home Wi-Fi, Krita):
- **Pencil to line in Krita: about 50 ms,** from 40 to 56. Read by eye from six strokes of a phone film (120 pictures a second,
  so 8.3 ms steps): when the Pencil's tip was at a point, and when the line on the monitor reached it. Not exact. The iPad's own line trails the Pencil by about 75 to 100 ms.
- The table, 4,693 samples: Pencil to Windows 12 ms (median) and 25 ms (p95), off by up to 18.7 ms; Pencil to page 8 and
  20 ms; the PC's program under 0.1 ms. The page's figures are rounded up to the edge of a bucket.
- Normal feels best and stays the default. "Half size" kept the pen inside its area.
- **Not tried:** a real lock, sleep, administrator prompt or change of user (threat 30).

To build before the tools, each with its own security review:
- **24:** The pen could press "Add iPad" and "Allow" in Umbrapen's own window (threat 28). **Built.**
- **28:** Nothing detected that the PC is locked, so the pen didn't stop then (threat 30). **Built.** Left to do by
  hand: the checks in threat 30's row, and how fast `WTS_SESSION_LOCK` arrives.
- **30:** The pen settings were saved on the window's thread, so a disk that hung also held up Pause and Ctrl+Alt+P.
  **Built:** another thread saves, one write at a time, and the latest choice wins. Closing waits 2 s at most. A save
  that fails or takes long is said, and so is one still missing at closing. Left to do by hand: that the box at closing
  stays after the program has ended (`raw-sources/windows-wtssendmessage.md`). Left, rare: after an unexpected error with
  a disk that hangs, the old copy's late write can undo a choice made in a new copy (drop the waiting write and check
  again before the file is replaced).
- **31:** From the lock's second review. **Built:** a refused registration at the start has its own message and hides
  no later problem; the window says why the pen is off after a cancelled sleep and while ticks stall; a test sends
  `Diagnostics` while the pen is withheld. The window's status no longer waits for the server's lock, so a tick or a
  pen that hangs inside it is shown as a stall. **Left:** Pause itself still waits for that lock before it lifts the
  pen, and the window with it; only mirroring's end is marked before. The shortcut, lock and sleep messages no longer
  wait with the window: they have their own thread (ADR 0016, step 3). Ticks that come only every 1 to 2 s take the pen
  away without a reason in the window.
- **32:** The lines on the iPad can't be cleared, so the maintainer reloaded the page, which forgets the connection. Add a
  button that clears them. Surviving a reload means keeping a key in Safari: a security decision, not made.
- **33:** The delay table's "dropped" also counts the two spare copies of each stroke's end (`spec-v0.md` §4, rule 3),
  so it says nothing about lost drawing. Count those apart (still open: the PC makes this count, in `DelayNotes.cs`; the
  page has none). "Waiting to send" is only looked at by a 4 ms timer, so it
  reads too high; how much of it is real isn't known.
- **34:** Without a pointer to see, the pen left Krita by accident. A smaller area helps; check after the tool bar whether
  that is enough until mirroring exists.
- **35:** From the tool bar's second review: after the page loses focus, a Pencil still resting on the bar is forgotten,
  so a finger tap can count (feed the bar's pen Moves too); and a bar contact whose end is lost without a blur blocks
  fingers and taps until the next Pencil contact (end it on `lostpointercapture` too). **Built.** Not tried on the iPad:
  whether Safari sends those moves and that event. Left, only if Safari loses capture: a Pencil that then slides from the
  bar onto the canvas doesn't count as touching there, and one whose lift is lost too blocks fingers until its next contact.
- **36 (open, for the maintainer):** Should the PC wait longer than 2 minutes for an iPad that sleeps (ADR 0012)? A
  longer wait brings a sleeping iPad back without a new code, but the PC's port then stays open on the network longer
  while nothing uses it. **Answered in part (2026-12-22):** the 2 minutes stay, and "Connect iPad" opens the port again
  for 10 minutes (ADR 0018).

**The native app, 2026-12-23:** the maintainer decided on the paid Apple Developer Program with their normal account and
TestFlight, and wants the app built now ([ADR 0019](adr/0019-native-app-through-testflight.md),
[`native-app-plan.md`](native-app-plan.md)). What it settles here once the app is in use:
- **32:** surviving a reload needs no key in Safari: the app keeps it in the Keychain. The button that clears the lines stays
  open for the page.
- **36:** the 2 minutes stay for the app too. It comes back by "Connect iPad" or a new start (ADR 0018).
  **2026-12-28:** 10 minutes after a lost connection (ADR 0012).
- **8:** staying awake and coming back after sleep are in the app's first version.

**Decided that day:**
- **37:** WebSocket first, UDP only if the measurements ask for it (changes ADR 0010).
- **39:** when the PC's address changes, the first version asks for a new pairing.
- **40:** an empty app goes to TestFlight before the real one.
- **38:** GitHub signs, with a third private repository. Xcode Cloud falls away, because it needs a trusted Mac once (ADR 0019,
  "Who signs").
- **42:** agents get no second GitHub account; the maintainer's own is used. Part 1 of `security-summary.md` is accepted, with a
  limited token on the PC in place of the second account. Condition 2 is due before step 6, the rest before step 7. The token
  may also cover other repositories of the organisation, which the maintainer chooses.
- **43:** the security reviewer checks the signing rules (`.claude/agents/security-reviewer.md`, 10a), approved by the maintainer.

**Decided on 2026-12-24:** the app goes ahead of new features on the page.
- **44:** the signing repository gets no owner of its own. It is in the same organisation as the others. This is
  closed, a second organisation included; the accepted risk is in `security-summary.md`, "The PC's token".
- **42, changed:** old logins leave the PC but may stay valid on GitHub, except one that the PC can still use
  (`security-summary.md`, condition 2). So most of part 6 of `pc-token-steps.md` is optional. An SSH key that opens the
  maintainer's account may be on the PC: "the threat vector just isn't there to warrant it". Given up: whoever controls such
  a key can write to the signing repository, and so use the Apple keys.
- **42, the token:** it also gets Workflows and Actions, read and write, because uploading every build file from another device was
  too much of a restriction. Given up: an agent that goes wrong can change and start the workflows of the listed repositories,
  use the secrets stored there and use up the free Mac minutes. Kept: the signing repository is never on the list, and only the
  maintainer changes and starts its workflow (`security-summary.md`, "The PC's token").
- **48:** with a wrong list, the token could now write and start a signing workflow, and so use the Apple keys. Three things hold
  this: "Only select repositories", never "All repositories"; one try with the token that must answer "Not Found" for the signing
  repository, before the first secret and after every change or renewal of the token; and condition 4, noticing a build or a run
  that the maintainer didn't start, and then revoking both Apple keys. The maintainer accepts what
  remains (`security-summary.md`, "The PC's token").
- **41, for the empty app only:** Apple's encryption question is answered "no", because this app has no encryption and opens no
  connection. The answer stands in the app's build settings. It is asked again before the app connects to the PC (step 9).
- **45:** the signing key is made in a GitHub codespace, opened from the device where the secrets are entered, never on the PC.
- **47:** mirroring in the app comes right after the first drawing. Instant ink and a sharp picture when the screen rests are
  built for the app only (ADR 0016 and 0019).

**Open, for the maintainer:**
- **41:** Which answer does Apple's encryption question get once the app connects to the PC? Only the maintainer can give it,
  perhaps with a lawyer (ADR 0004). Due before the first build with step 9 goes to TestFlight.

**To do:**
- **46:** The CI job of plan step 1 runs on macOS since 2026-12-24 (`swift.yml`). The one on Linux is still to be added.
- **49:** The page doesn't notice a picture connection that has gone silent without closing: only its socket's `onclose`
  (`web/src/page/mirrorHost.ts`), a failed packet or the end of the pen session wipes the picture, so an old one can stay on
  the screen while the pen session goes on. The PC sends something every second (`spec-v0.md` §5, "Mirroring"). The app's core
  ends the connection after 3 s without a packet, not counting the time it draws (`PictureReader.tick`). Recommended: the same
  on the page.

## Blocking (decide before scaffolding)
1. **Product name and repo owner.** It goes into namespaces, the Swift package URL and the bundle ID (ADR 0006).
   Recommended: pick the name after a trademark and App Store search. **Owner decided 2026-12-21: `Sour-Dev-Home`.**
   Name screening, 2026-12-21 (`gh search repos`, then the public iTunes Search API, US store):
   - **Penumbra:** taken on both (control: 100 GitHub hits, 3 App Store apps of that name).
   - **Nibline:** taken on the App Store, by a drawing-related app.
   - **Tabula:** a crowded GitHub name.
   - **Umbrapen, Cerapad, Slatewise:** no exact match on either.
   - Trademark registers and domains: not checked.
2. **Which iPad and Pencil models.**
   - This sets the capability floor: hover needs a supporting model, squeeze needs Pencil Pro
     (`apple-uikit-pencil-input.md`).
   - Some Pencil models may lack pressure `[NEEDS VERIFICATION]`.

   Recommended: `Hello` capabilities handle the variation; test on what the maintainer owns.

## Product scope
3. **Windows Ink only, or Wintab too?** The synthetic pointer API reaches apps that read Windows Ink. Apps that only
   read the older Wintab interface would see nothing `[NEEDS VERIFICATION: which target apps]`. Wintab support means
   implementing a Wintab DLL.
   - Trade-off: market reach vs a large, Windows-specific project.
   - Recommended: Ink only until milestone 3; measure demand with an issue.
   - **Researched 2026-12-21** (`docs/reference/target-apps.md`):
     - Every popular desktop app found that supports Wintab also has a Windows Ink mode (Krita, Clip Studio,
       Photoshop, Blender, Affinity).
     - Browser whiteboards in Chrome/Edge get pressure through Chromium's pen path (Excalidraw, so CoderPad's drawing
       mode, and tldraw); Miro treats a pen as a mouse.
     - **No Wintab-only target found, so Wintab drops to "only on demand".**
4. **Multi-monitor, DPI scaling, rotation.** Windows uses virtual-screen pixels across monitors with different DPI.
   - Recommended: a monitor picker and aspect lock in v1; arbitrary regions later.
   - Trade-off: simple mapping vs pro users' expectations.
5. **Pen-display mode (milestone 4).** Screen capture, hardware video encode, iPad decode, latency both ways: about
   as large as everything else combined.
   - Recommended: decide after milestone 3's latency numbers. It may be a separate paid tier.
   - Decided earlier, on 2026-12-22, after a test with made-up pictures: go. See item 25 and ADR 0016.
6. **Finger touches.** Ignore them (palm rejection by Pencil only), or map them to gestures (two-finger undo,
   pan/zoom)?
   - Recommended: Pencil only in v1; gestures are a feature request.
   - Decided: Pencil only (ADR 0009), then two- and three-finger taps for undo and redo (ADR 0013). Two
     fingers also move Umbrapen's own view (ADR 0014).
7. **Accessibility.** Left-handed layout, VoiceOver for the app's own UI, adjustable smoothing for tremor.
   - Recommended: build the UI accessible from the start (cheap); offer tremor smoothing as a filter preset (the
     portfolio's accessibility thread).
8. **Sleep and reconnection.** Keep the iPad awake while connected; reconnect after PC sleep without re-pairing.
   - Recommended: v1 requirement; it's most of "it just works".
9. **Localisation.** Recommended: externalise strings from day one, ship English only.

## Hardware dongle (milestone 7)
10. **USB vendor and product ID.** A real USB product needs a VID/PID: buy one, or use an open-hardware PID scheme
    `[NEEDS VERIFICATION: options and terms]`. Recommended: decide at milestone 7; never reuse someone else's ID.
11. **No kernel drivers, ever.** A virtual HID or Wintab driver would need Microsoft driver signing `[NEEDS
    VERIFICATION: requirements]`. Recommended: user-mode only; the dongle is the "real hardware" path.

## Business and people
12. **Who it's for and whether they'd pay.** Talk to about 5 artists without a dedicated tablet before milestone 5,
    and do desk research on existing iPad-as-tablet products (features, prices, platform). Nothing bought.
    - Trade-off: a week of non-code work vs building for nobody.
13. **Kill and pivot criteria.** Kept in the private repository.
14. **Support without telemetry.** An "Export diagnostics" button, issue templates and a troubleshooting page.
    Recommended: v1.
15. **Account recovery.** Decided; the plan is kept in the private repository.
16. **Sunset plan.** If development stops, the protocol and agent are already open; commit to publishing the app
    shell's source too, so users aren't stranded. Trade-off: commits a future choice now; it builds trust and
    portfolio value.
17. **AI-assistance disclosure.** Say in the README and case study how the code was built, and keep the human design
    record. Recommended: yes (honesty; ADR 0004's copyright point).
18. **Time budget.** Hours a week, and a date for each milestone review. Recommended: fixed review dates, scope
    flexes, dates don't.
