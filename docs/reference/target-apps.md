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

**Krita 5.3.5 in Ink mode, 2026-12-21** (same PC, judged by eye by the maintainer): `PenTest draw krita` drew a line
that went thin, thick, thin with the pressure, and an even one while the tilt changed. The third line, at an even 20%
pressure, wasn't visible with that brush, but was with Basic-1, which drew all three equally thick. So light touches
arrive, and the brush decides how much they show. Whether Krita reads the tilt wasn't tested.

**Not verified yet:** that the other apps above treat an injected pen exactly like a real one. The next check is a test
page in Edge (pointerType, pressure, tilt).

**What users must do:**
- In apps with a Wintab/Ink choice (Krita, Clip Studio, Photoshop, Blender, Affinity), choose **Windows Ink /
  TabletPC / Pointer Input**. The setup guide and a first-run tip say so.
- Use Chrome or Edge for web whiteboards.
- Everything else still works as a mouse, without pressure.
