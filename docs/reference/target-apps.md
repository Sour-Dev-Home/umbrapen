# Target apps: what our pen reaches (API card)

Last verified: 2026-12-21. Our input path is the Windows synthetic pointer API with `PT_PEN` (Windows Ink /
`WM_POINTER`). **We implement no Wintab.** "Primary" means vendor docs or source code at a SHA; "secondary" means
forum posts or search snippets. Secondary rows must be re-checked on a real build before we claim support.

| App | Platform | Reads | Pressure | Tilt | Evidence | Grade |
|---|---|---|---|---|---|---|
| **Excalidraw** (also **CoderPad's Drawing Mode**, which is Excalidraw-based) | Browser | PointerEvent | **yes** | no | `App.tsx:8384,9463` @9743fa54 (`excalidraw-pressure-source.md`); `interview-whiteboards.md` | primary |
| **tldraw** | Browser | PointerEvent | **yes** | no | [`getPointerInfo.ts:14`](https://github.com/tldraw/tldraw/blob/4ef85f2787670b6eaaf5e4f94786dac1bac9bd93/packages/editor/src/lib/utils/getPointerInfo.ts#L14) `z: e.pressure` @4ef85f27 | primary |
| **Krita** | Desktop | Ink **or** Wintab (user setting) | yes | yes | [Krita manual, tablet settings](https://docs.krita.org/en/reference_manual/preferences/tablet_settings.html) | primary |
| **Clip Studio Paint** | Desktop | "TabletPC" or Wintab | yes | yes | Clip Studio preferences (`clip-studio-tablet-pref.md`) | primary (TabletPC = Ink is secondary) |
| Photoshop | Desktop | Ink by default, Wintab optional | yes | yes | `secondary-app-input-reports.md` | secondary |
| Blender | Desktop | auto / Ink / Wintab | yes | ? | `secondary-app-input-reports.md` | secondary |
| Affinity Photo | Desktop | Ink or Wintab setting | yes | ? | `secondary-app-input-reports.md` | secondary |
| Microsoft Whiteboard | Desktop | Ink | ? | ? | `secondary-app-input-reports.md` | secondary |
| Miro | Browser | **pen treated as a mouse** | no | no | `secondary-app-input-reports.md` | secondary |
| HackerRank whiteboard | Browser | browser canvas | ? | ? | `interview-whiteboards.md` | primary (no pen info) |
| OneNote, Teams/Zoom whiteboards, FigJam, Sketchbook | — | NOT FOUND | | | | — |

**Browsers:**
- **Chromium/Edge:** reads the Windows pen struct directly. Pressure is the 0–1024 value ÷ 1024, tilt is passed
  through, the pointer type is pen, and the eraser flag is supported (`ui/views/win/pen_event_processor.cc:51,54,68,72`,
  `chromium-win-pen-event-processor.md`).
  - **Exception:** with its direct-manipulation flag off it "send[s] mouse events for all pen inputs" (`:82`). When
    that flag is off: `[NEEDS VERIFICATION]`.
- **Firefox:** an open bug reports pen pressure stuck at 0 or 0.5 on Windows (`firefox-pen-pointer-bug.md`).
- **Recommendation for users: Chrome or Edge.**

**Verified on 2026-12-21** (Windows 11 build 26300, one monitor, normal user): a plain window receives an injected pen
as it was sent. `PenTest self` sent 384 samples and received 384: "363 touching; pressure 1 to 1024 (61 levels), tilt
-56 to 56 degrees". Each touching sample had the position (to 1 pixel), pressure and tilt that were sent. Buttons and
the eraser weren't tested.

**The eraser, 2026-12-22** (same PC, a throwaway version of `PenTest`): Windows delivers an injected pen as an eraser
only when it hovered with INVERTED (2) before it touched. The flags that `GetPointerPenInfo` gave a plain window:

| Sent while hovering | Sent in contact | Arrived in contact |
|---|---|---|
| never hovered | 4, 6 or 2 | 0: the tip |
| 0 | 4 | 0: the tip |
| 4 or 6 | the same | 0: the tip |
| 2 | 4, 6, 2 or 0 | 6: ERASER and INVERTED |

One hover right before the touch, with no pause, was enough (3 of 3). Injecting gave no error in any case. Before the
fix, Krita's tablet tester showed only "Pen tip" for the iPad's eraser, which never hovers.

**From the eraser back to the tip, 2026-12-22** (same PC and throwaway `PenTest`, each case once): after an eraser
stroke that ended out of range, a tip stroke (0) on the same device arrived as an eraser (6) after pauses of 0, 100 and
400 ms, with or without a hover (0) first. After 1500 ms it arrived as the tip. A new device, opened after the old one
was removed, gave the tip after 0, 100 and 400 ms, without a hover. Removing the old one and opening the new one took
0.1 to 1.6 ms together (6 times). A second eraser stroke on the same device arrived as an eraser after every pause.

**Krita 5.3.5 in Ink mode, 2026-12-21** (same PC, judged by eye by the maintainer): `PenTest draw krita` drew a line
that went thin, thick, thin with the pressure, and an even one while the tilt changed. The third line, at an even 20%
pressure, wasn't visible with that brush, but was with Basic-1, which drew all three equally thick. So light touches
arrive, and the brush decides how much they show. Krita reads the tilt too, with a
brush that uses it (tried by hand by the maintainer, December 2026).

**A new pen's first touch in Krita 5.3.5, 2026-12-22** (same PC, a throwaway version of `PenTest`): 21 straight strokes
of about 0.3 s, each by a pen device of its own, in Basic-5 Size Opacity.

| The new device | What Krita drew |
|---|---|
| waited 1.5 s, then touched without hovering | a dot at the start, 7 of 7 |
| waited 1.5 s, hovered once, then touched | the whole line, 7 of 7 |
| touched at once, without hovering | nothing of the part on the page, 7 of 7 (they began beside the page) |

In use, that lost the first stroke after Umbrapen started, though not every time: the maintainer saw it work in two
earlier tests the same day, and nobody knows why. From then on a new device hovered once before its first touch.

**The first stroke in a new drawing, 2026-12-23** (iPad Air 3 in Safari, a throwaway build that logged what it sent):
for each line the maintainer made a new drawing, tapped "Create" with the pen, and drew about 2 s later. The device had been in use before.

| The line | What was sent | What Krita drew |
|---|---|---|
| 1, without a hover | 92 points, 405 px | nothing |
| 2, hovered once first | 73 points, 526 px | the line |
| 3, without a hover | 61 points, 332 px | nothing |

Windows refused no input. The agent can't know when a drawing is new, so **every stroke now hovers once, where it
begins, right before it touches.** Three lines are few. Whether Windows or Krita drops the stroke wasn't looked into.

**The first stroke after a pen tap on a docked panel, 2026-12-28** (Krita 5.3.5, Windows 11, `PenTest panel krita`): the
maintainer found that the first stroke after picking a colour with the pen isn't drawn, and the second is. With the mouse
for the colour all is well. The run stopped at row 8 of 29, because a window of Krita's lay over the pen's next place. It was
probably the colour picker that opens under a hovering pen.

| The line began with | After a tap on the panel | What Krita drew |
|---|---|---|
| one hover and the touch in one instant | yes | nothing, 2 of 2 |
| the same | no | the line, 1 of 1 |
| a hover 8 ms before the touch | yes | the line, 1 of 1 |
| a hover 16 ms before | yes | the line, 1 of 1 |
| a hover 66 ms before | yes | the line, 1 of 1 |
| a hover that moved for 33 ms from 40 px beside | yes | the line, 1 of 1 |

So a hover before the touch helps, and **some touches now wait 16 ms after it**
([ADR 0014](../adr/0014-tools-on-the-ipad.md), "The hover before a touch").
Each way with a wait was tried only once. Not known: the shortest wait that always works, whether the distance or the time
from the panel matters (each tap came 400 ms before the line), what a still hover of 33 ms or two hovers without a wait do,
whether Windows or Krita drops the stroke, whether other programs do the same, and whether programs take a very short tap
(the agent makes one of up to 16 ms out of a tap shorter than its wait; `PenTest panel` now has a way for it). The program itself hasn't been tried
in Krita with the wait.

**Not verified yet:** that the other apps above treat an injected pen exactly like a real one. The next check is a test
page in Edge (pointerType, pressure, tilt).

**What users must do:**
- In apps with a Wintab/Ink choice (Krita, Clip Studio, Photoshop, Blender, Affinity), choose **Windows Ink /
  TabletPC / Pointer Input**. The setup guide and a first-run tip say so.
- Use Chrome or Edge for web whiteboards.
- Everything else still works as a mouse, without pressure.
