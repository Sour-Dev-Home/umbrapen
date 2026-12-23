# Keys and pens in drawing programs

Research of 2026-12-23, for the buttons that ADR 0014 plans. Nothing here was tried in a real program. Nothing here is
decided: a key is only used once ADR 0014 names it.

Pins: Excalidraw `c2afe49b`, Krita `f463bc80` (its main branch, newer than the 5.3.5 that we tested), Blender `23eeb275`.

## Proposed keys

| Program | Button | Key | If it lands in another program |
|---|---|---|---|
| Krita | Brush smaller, larger | `[` and `]` (`krita/krita.action:883,905`) | Types a bracket in a text field. Changes the brush in programs with the same keys |
| Krita | Straight line, later | Hold V: "press the V key as a stickykey for the straight-line tool" ([manual](https://docs.krita.org/en/reference_manual/tools/freehand_brush.html)). **Not Shift:** with Shift, dragging changes the brush's size | A key that stays down types "vvv" |
| Krita | Pan, later | Hold Space (`krita/data/input/kritadefault.profile`) | Presses a button, scrolls a page |
| Excalidraw | None besides Eraser, Undo, Redo | No key for the brush size was found | — |

**The keyboard's layout matters.** The key code of `[` gives a bracket on a US keyboard only. `VkKeyScanExW` finds the right
key for a layout ([source](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-vkkeyscanexw)). When it
needs Ctrl, Alt or AltGr, the button must stay hidden, because ADR 0014 rules those out. German and French keyboards probably
need AltGr there `[NEEDS VERIFICATION]`. Another way: the user gives Krita's brush size the keys F13 and F14 once, which do
nothing in most programs `[NEEDS VERIFICATION: Krita accepts them]`.

## The eraser end of the pen

| Program | What it does |
|---|---|
| Krita | Changes to a preset that it keeps for each end of the pen (`libs/ui/kis_paintop_box.cc:915-960,1568`) |
| Excalidraw | Erases for that stroke, then goes back (`App.tsx:7845-7900`). Its width is fixed (`eraser/index.ts`) |
| Clip Studio Paint | Has a setting for the tail switch ([manual](https://help.clip-studio.com/en-us/manual_en/720_preferences/Modifier_Key_Settings.htm)) |
| Blender, Grease Pencil | Uses the erase brush (`blender_default.py`, about line 4161) |
| Microsoft Whiteboard | "flip the pen over and use it as an eraser" ([help](https://support.microsoft.com/en-us/whiteboard/use-mouse-keyboard-and-pen-in-whiteboard)) |
| OneNote, Photoshop, Photopea | Not found |

**Krita's eraser size and pressure,** to try by hand:
1. Turn Eraser on, on the iPad, and touch Krita's canvas once.
2. Without touching it with the pen's tip again, choose a preset with the PC's mouse and set its size.
3. For a size that ignores pressure: F5, "Size", and untick "Enable Pen Settings" (`wdgcurveoption.ui`). Save it as a new preset.
4. "Eraser switch size" in the same window belongs to the E key, not to the pen's end (`kis_paintop_box.cc:1141-1163`).

**To test first:** Qt 5.15 tells pens apart by Windows' device handle (`qwindowspointerhandler.cpp:586,667`), and Krita keeps
its presets by that. Umbrapen makes a new pen device when the tool changes (ADR 0014). **So Krita might forget the chosen
eraser, and the tip's brush, at each change** `[NEEDS VERIFICATION]`. Krita ships its own version of Qt.

## Windows Ink must be on

| Program | Setting |
|---|---|
| Krita | Settings > Configure Krita > Tablet Settings > "Windows 8+ Pointer Input (Windows Ink)" ([manual](https://docs.krita.org/en/reference_manual/preferences/tablet_settings.html)) |
| Clip Studio Paint | Preferences > Tablet > "TabletPC" ([help](https://support.clip-studio.com/en-us/faq/articles/20210011)) |
| Blender | Preferences > "Tablet API": "Automatic" or "Windows Ink" (`rna_userdef.cc:6251-6268`) |

## Left-handed use

- Procreate has a switch for its side bar: "Tap Actions → Prefs → Right-hand interface to switch sides"
  ([handbook](https://help.procreate.com/procreate/handbook/interface-gestures/interface)).
- Proposal: a setting "Hand" puts the bar on the side of the hand that doesn't draw. Dragging the bar still wins.

## Which program is in front

- `GetForegroundWindow`, then `GetWindowThreadProcessId`, `OpenProcess` with the limited right, and
  `QueryFullProcessImageNameW`. Only the file's name is kept.
- **It can be wrong:** any program can call itself `krita.exe`, and nothing says whether a text field has the focus.
  `SendInput` can't reach a window with higher rights and doesn't report it
  ([source](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)).
- For Excalidraw only the browser's window title is left ("Excalidraw Whiteboard", `excalidraw-app/index.html`). Any page can
  copy it. Titles hold private text, so they are compared in memory and never logged (ADR 0014).

**Not found or not read:** Photoshop's and Photopea's own lists, since Adobe's pages refused the request; Clip Studio's undo and
redo; whether Krita reacts to a repeated key.
