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
1. agree on the PC every time, for 2 hours at most, 10 minutes without touch, 30 minutes with the Safari page;
2. a lost connection ends it, as in ADR 0015;
3. never together with remote control in the Safari page; in the native app both, each with its own agreement;
4. the sign shows in quiet mode too, and isn't hidden from screen sharing;
5. Desktop Duplication, and JPEG on the processor first;
6. the new rule 7a for the security reviewer.

**Answers 1 and 3 depend on item 29.**

Open for the maintainer:
- **29:** Try by hand, **before the first real capture** (ADR 0016, step 4): whether the injected pen reaches Windows'
  on-screen keyboard. If it does, a stolen iPad can type with the pen alone while it sees the screen (threat 31). The
  maintainer then decides again, between remote control's limits for mirroring and blocking the pen over that keyboard.

To build before the tools, each with its own security review:
- **24:** The pen could press "Add iPad" and "Allow" in Umbrapen's own window (threat 28). **Built.**
- **28:** Nothing detected that the PC is locked, so the pen didn't stop then (threat 30). **Built.** Left to do by
  hand: the checks in threat 30's row, and how fast `WTS_SESSION_LOCK` arrives.
- **30:** The pen settings are saved on the window's thread, so a disk that hangs also holds up Pause and Ctrl+Alt+P
  while a connected iPad draws on. Save on another thread, where the latest choice wins.
- **31:** From the lock's second review: a refused registration at the start says "The pen had a problem" and hides a
  later real one; the window doesn't say why the pen is off after a cancelled sleep (up to a minute) or while ticks
  stall; no test sends `Diagnostics` while the pen is withheld.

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
