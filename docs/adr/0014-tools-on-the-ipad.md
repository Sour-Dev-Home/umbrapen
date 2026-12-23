# 0014. Tools on the iPad: setups, eraser, undo, redo, brush size, and moving the view

- Status: **Accepted** (2026-12-22, by the maintainer): the decisions in the first table. The rules below them are the
  implementation's, from the security review of the same day. Nothing here is built, except where it says so ("Eraser",
  "Undo, redo and brush size", "The view: any part of the screen")
- Amended on 2026-12-23, decided by the maintainer: the drawing area is gone, and the view moves over the whole screen
  with one finger or two, see "The view: any part of the screen"
- Deciders: the maintainer
- Changes: [0009](0009-v1-scope-and-native-app-before-feel-work.md), "Finger touches" and "Screen mapping", and
  [0013](0013-undo-and-redo-by-finger-taps.md), "Two commands: undo and redo"
- Changed by: [0016](0016-live-mirroring.md): quiet mode also shows the mirroring sign
- Facts: [`ms-sendinput-and-desktops.md`](../raw-sources/ms-sendinput-and-desktops.md), called "the SendInput page" below

## Decided by the maintainer

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| What Umbrapen is | **The pen, not another drawing app** | Our own canvas and brushes | — | — |
| Setups | **Three: Write, Draw, Plain tablet.** Each sets the view, the pen's feel and the bar. Until 2026-12-23 also a drawing area, which no longer exists | One setup for all | — | Use shows a fourth |
| First programs | **Krita and Excalidraw** | Many at once | Other programs get the basics only | Both work well |
| Buttons | **They depend on the program in front.** When it is unknown, only the buttons made for one program are hidden: **undo, redo and the eraser stay visible** | The same buttons everywhere; a profile picked by hand; hiding all | The agent must look at the front window. An undo can land in another program, as ADR 0013 accepts | The list is often wrong |
| Interviews | **A quiet mode:** nothing shows on the PC except problems and remote control | — | Hints on the PC | — |
| Order | **Eraser, undo and redo first; brush size second; held keys (Straight, pan) last** | All at once | Straight and pan come later | — |
| Two fingers | **They move Umbrapen's own view,** not the program's canvas | Injecting touch into the program | The program's canvas doesn't move | Mirroring is decided |
| The part of the screen (2026-12-23) | **One view that starts as the largest part in the middle with the iPad's shape and moves anywhere on the monitor,** with one finger or two; pinch resizes it, out to the whole screen; "Recenter" goes back | The drawing area and its settings ("Whole screen", "Half size", "Quarter size", "Fill the iPad", a frame to drag); a switch "stay inside" | The user can no longer keep the pen inside a part of the screen, and mirroring always covers all of it | A user needs a part that the pen can't leave |

## Recommended with it

| Question | Rule | Why |
|---|---|---|
| What the iPad sends | **A tool id, never a key.** The agent maps it to a fixed list in its own code | As in ADR 0013 |
| Eraser | **The pen's own eraser flag,** not a key | A key differs per program, and the PC can't tell which tool is on |
| Undo and redo buttons | **The same commands and limits as the taps** | A misused iPad gains nothing |
| What a setup holds | **It is set on the PC only.** The iPad may pick one of the three (decided by the maintainer) | A setup can hide tools. It can never add a key, or turn on a switch that is off on the PC |
| Quiet mode | **The tray icon still shows a connection,** and pairing still asks | ADR 0011 requires the icon (threat 12). Decided by the maintainer |

## The bar

- It can be dragged to any edge, folds to one button, and is slightly transparent. Eraser, undo and redo are always
  shown; the rest unfolds.
- A touch that starts on the bar is never drawing and never part of a finger tap. A stroke that starts on the drawing
  surface goes on under the bar.
- Buttons ignore fingers while the Pencil touches and shortly after, because a palm rests there. The Pencil can press
  them too.
- A Pencil on the bar counts as the Pencil touching: fingers and finger taps are ignored as they are for one on the
  surface. A finger that is already down on a button or the grip when the Pencil touches does nothing more.
- "Settings" on the iPad holds only the bar's place, its transparency and the hand. The page may store these; it still
  never stores a key.
- **The hand, built on 2026-12-23. Proposed: the maintainer hasn't decided these details.** That the iPad holds the hand
  is the line above, so it needs no message to the PC.
  - A button "Hand: Right" or "Hand: Left" on the open bar names the hand that draws, and a press changes it. It is on
    the bar because one setting doesn't need a page of its own yet.
  - The bar goes to the side of the other hand. **So it now starts on the left,** for the default, a right hand; it
    started on the right before. A bar that was dragged earlier stays where it is.
  - A dragged bar keeps its place until the hand changes. Then it goes to the new hand's side, at the same height, or to
    the middle from the top or bottom edge.
  - **A second tap is ignored for 400 ms,** a first guess `[NEEDS VERIFICATION: by hand, steps in web/README.md]`. Hand,
    "More", "Less" and "Recenter" change the bar, and each ignores another press for that long. After Hand and "Less"
    the label changes at once, but the bar moves or folds only when the time is over, and "Recenter" stays as long:
    otherwise the second tap of the Pencil draws a dot on the PC. "More" opens the bar at once, and Clear lines, Hand
    and any button that lies where it was are ignored too. The drawing surface's rules don't change.
  - The order of the buttons isn't mirrored: Undo stays before Redo, and VoiceOver reads what the eye sees. Folding
    isn't either: the bar folds towards its own middle, which is the same at each side.

## The program in front

**How the agent recognises it:** from a fixed list in its own code, by the program's file. For a browser on that list,
the window's title counts too. It looks only during a pen session. `[NEEDS VERIFICATION: the Windows calls, the file
names, and what Excalidraw's title says]` CoderPad's drawing mode is based on Excalidraw (`interview-whiteboards.md`),
so its title may not say so `[NEEDS VERIFICATION]`: it then counts as unknown.

**A title is a hint, never proof: any web page can choose its own.** So:
- **A browser profile holds only keys whose effect on any other page is listed and accepted in this record.** None is
  listed now, so it holds none beyond undo and redo.
- It never holds Enter, Delete, Tab, or a combination with Ctrl, Alt or Windows other than undo and redo. Nor a held
  key, until that is decided separately.

**What leaves the agent: one id from the list, or "unknown".** The iPad, and an altered page, so learn which listed
program is in front, and no more. The path, the title and the address are never sent, logged, stored or shown in an
error, in Debug builds either. The page's address and content are never read.

**Hiding a button is display only. The check is in the agent:**
- A message for a tool that depends on the program names the program id its button was shown for.
- The agent reads the front window again right before it sends, and drops the press if the id differs or is unknown. The
  moment between the two is an accepted risk.
- Undo, redo and the eraser don't depend on the program, so they follow ADR 0013 and the next section.

## Eraser

- **Built below the button:** `spec-v0.md` §2 has bit 4 of `flags`. `StrokeFollower.cs` turns it into
  `PenButtons.Eraser`, and `PenSequence.cs` into Windows' ERASER flag in contact and INVERTED while hovering. Chromium
  reads ERASER (`chromium-win-pen-event-processor.md`).
- `[NEEDS VERIFICATION]`: that Krita and Excalidraw erase with it (`target-apps.md`: "Buttons and the eraser weren't
  tested"), and whether a program needs the pen to leave its range between tip and eraser.
- **Built: the pen leaves its range before the other tool appears,** because that is unverified and this is the safe
  choice. While such a lift is owed, the other tool doesn't touch.
- **Built: a stroke keeps the tool it began with.** `StrokeFollower` keeps the flag of the first contact sample it
  accepted in a stroke, and the page's `FrameBuilder` latches it when a stroke starts. The barrel flag stays per sample.
- **Built: the button,** on a bar on the Safari page with a grip, "Clear lines" (the iPad's own picture only) and
  folding. In order: grip, Eraser, Undo, Redo, Clear lines, Hand, and the button that folds. Folded, all but Clear lines
  and Hand stay. The bar's place and the hand are all that the page stores. "Settings" as a place of its own, with the
  transparency, isn't built.
- **Built: on the iPad, the eraser takes the lines away.** It first left a wide trace close to the paper's colour. In
  the maintainer's test on 2026-12-22 that looked like another kind of line. Its width there is the page's own: the
  page can't know how wide the PC's program erases.
- **Found in the same test: Krita 5.3.5 didn't erase.** Windows drops the eraser of a pen that touches without having
  hovered inverted, and this iPad has no hover. **Built:** `SyntheticPointerSink` sends one such hover right before an
  eraser touches ([`target-apps.md`](../reference/target-apps.md)). With that, Krita
  erased in the maintainer's next test, but it took a while to draw again after the change back to the pen. The
  likely cause: in `PenTest`, Windows delivered the tip as an eraser for at least 400 ms after an eraser stroke.
  **Built:** each change of tool gets a new pen device, which hovers once before it touches. Krita needs this
  hover for the tip too, also from the first pen after a start ([`target-apps.md`](../reference/target-apps.md)). `StrokeFollower` charges each change as 20 samples, so that an iPad can
  force at most about 48 a second for long. Tried in Krita by the maintainer on 2026-12-22: the pen draws right
  after erasing.
- The state is in each sample, so nothing can stay on in the PC. The iPad turns the eraser off after a pause or a
  reload, and keeps it when the connection comes back by itself. It also turns it off when the session ends so that only
  the user can connect again.
- Tried on the iPad on 2026-12-22: moving the bar and "Clear lines" work. The rest of the hand test is open: [`web/README.md`](../../web/README.md).

## Undo, redo and brush size

`ToolEvent`, a new message, carries `t_us`, a tool id, a phase and, where it matters, a program id. An unknown id is
`OutOfRange`.

**Every rule in ADR 0013, "When the agent ignores a tap" and "How the agent sends the keys", applies to a button,** its
rule on owed releases included, with these differences:
- A second switch on the PC, "Tools from the iPad", covers the buttons. The existing one covers only taps.
- **The two rate limits are shared** by taps and buttons, whatever the tool.
- "Newer than the last tap" becomes "newer than the last tap or tool". A button that is held doesn't repeat.

**Built: undo and redo** (`spec-v0.md` §3 and §4). `TapKeys.cs` holds the rules for taps and buttons, so the limits
and the order are one. The button sends when it is lifted, and a key held on it doesn't click again. "Tools from the
iPad" is in "Pen settings". A press while it is off counts towards the 40, as a tap does, but not in the
development build's count of taps. The program id isn't on the wire yet: `spec-v0.md` §3 says how it will be added.

**The switch is on until the user turns it off** (decided by the maintainer, 2026-12-22). The first build had it off, and
the buttons then did nothing when the maintainer first tried them. A saved choice stays, a settings file without the
field means on, and one that can't be used means off. **A button lights up while it is pressed,** and Undo and Redo for
a moment longer: before, a press showed nothing. The light shows that the iPad took the press, not that the PC acted:
the iPad isn't told whether the switch is off.

The maintainer tried both buttons in Krita on 2026-12-22 and found that they work well. The rest of the hand test is
open: [`agent/README.md`](../../agent/README.md), "Checking the buttons on the iPad".

**Brush size** (second step) is one press and release. **No key is chosen yet:** each is added to this record by name
first, with its source, the date it was tried and its effect on German and French keyboards. Krita comes first.

## The view: any part of the screen

**Decided by the maintainer on 2026-12-23,** after trying the first version on the iPad: "Drop the options in the first
place. A user can just resize to whatever they need. Just default to fill the iPad." That first version kept the view
inside a drawing area chosen on the PC, moved it with two fingers only, and went back with "Whole area".

The view is the part of the main monitor that the iPad covers. A smaller one makes the hand more precise. It works in
every program. **The pen can click anywhere on that monitor,** which the maintainer knows and accepts, and on no
other. **That monitor is the one that was the main one when Umbrapen started:** if another becomes the main monitor, or its
place or size changes, the pen keeps to the old rectangle until a restart. Mirroring ends then
([0016](0016-live-mirroring.md)).

- **It starts as the largest part in the middle with the iPad's shape,** so that no strip of the iPad stays empty: in
  each session, and again when the iPad is turned while the view is still there. A view that was moved keeps its middle
  and its scale when the iPad is turned, and the whole screen stays the whole screen.
- **It moves up to every edge of the monitor,** also at the size it starts with. Pinching out ends at the whole screen,
  then with empty strips; pinching in ends at a tenth.
- The gesture begins when a finger moves further than a tap may. Three fingers only tap.
- The iPad sends the wanted view as fractions of the monitor, never as a change, so a lost message does no harm.
  **Values that aren't finite are refused.** The agent keeps the view on the monitor.
- It does nothing during a stroke. A change raises the pen, as a new surface size does (`StrokeFollower.SetSurface`).
- The PC shows the view's outline while it changes, except in quiet mode. "Recenter" on the bar goes back to the start,
  and so does the end of the session: the view is never saved from a gesture.
- **It breaks the aim that the user has learned,** so the bar shows when the view isn't at the start, and the PC has a
  switch for each gesture.

**Built on 2026-12-23** (`spec-v0.md` §5, "The view"), except quiet mode, which doesn't exist yet. **One finger, the new
start and "Recenter" weren't tried on an iPad.** The numbers are first guesses
`[NEEDS VERIFICATION: by hand, steps in agent/README.md]`.

**Confirmed by the maintainer by hand on 2026-12-23,** with the version before this one: pinch to zoom works; a palm
moved nothing with two fingers; no accidental undo; their own strokes no longer show twice with mirroring; "Fill the
iPad", the shape that the view now starts with, left no strip empty; and Umbrapen's window can't be read on the iPad.

| Part | As built |
|---|---|
| Two fingers | `web/src/input/pinch.ts`, beside the taps, which didn't change. Exactly two fingers that land within 300 ms of each other; it begins when one has moved over 24 px, the limit that spoils a tap, so **one touch is never both.** It ends when a finger lifts or a third lands, and the next needs all fingers off the glass first |
| One finger | It begins with the same 24 px. **A second finger turns it into the gesture of two,** at any time and from where both are then, so nothing jumps. One finger that stays after two doesn't go on. **A contact 80 px wide or more is a palm:** no gesture begins while one is among the contacts, neither of one finger nor of two, and it breaks off a move with one finger. A gesture of two that already runs goes on, because a finger flattens as it slides. That limit, and whether Safari says how wide a touch is at all, is `[NEEDS VERIFICATION: on the iPad]`. The page takes the longer of the pointer event's `width` and `height`; without them a contact counts as narrow, and only the limits in the next row keep a palm out. A touch that began on the bar moves nothing |
| The Pencil and the palm | No gesture, with one finger or two, while the Pencil touches, for 300 ms after, or for 1 s after the connection changed. A touch of the Pencil breaks one off, and the PC's own view shows again. The PC hears of a gesture only after its first 100 ms, so a hand that lands just before the Pencil moves nothing there. Fingers that rest for a second before they move are a palm. **Known gap:** a palm that counts as a finger or two and slides for over 100 ms before the Pencil lands does move the view, and it stays moved; "Recenter" goes back. **With one finger that is easier to happen than with two,** since one narrow contact is enough: the switch turns it off |
| Zoom and place | What lies under the finger or between the two stays there. The iPad shows it at once; the PC's answer then counts |
| The PC | `PenView` works out the start and puts a wish on the monitor; `StrokeFollower` holds the view and its number. One within a pixel of the start is the start |
| The outline | A thin line at the view's edge for a second after it moved. It is kept out of captures and lets clicks through `[NEEDS VERIFICATION: by hand, also for the pen]` |
| The way back | **"Recenter"** on the bar, there only while the view isn't at the start, also when the bar is folded |
| The switches | "Move with one finger" and "Zoom and move with two fingers" on the pen's page, both on by default. **The page is told, and keeps the two apart; the PC can't tell from a wish how many fingers asked.** A changed page gains nothing by that: with either switch it may ask for any view. With both off the PC refuses every wish, and the view is back at the start at once, or after the open stroke. They are off when the settings file can't be read, like the other two |
| Old settings files | The drawing area in them is ignored, whatever it holds, and nothing else is lost. The whole monitor is written in its place, because the version before refuses a file without one. A file from before the switch for one finger gives it the choice made for two: who had switched that off keeps the view still |
| The iPad's own lines | They are cleared when the PC's view shows another part: they lie where the pen was on the glass |

**Settings** live in the file of `spec-v0.md` §8. Only the Umbrapen window writes it, and no message
changes it. The pen can click in that window too: [0015](0015-remote-control.md), "The pen and our own window".

## Later: held keys need their own record

Straight (Shift) and pan (Space) are last, and nothing here allows them. Their record must settle: how a hold ends by
itself when the iPad goes silent; its release when the program id changes, and at every pause, lock and end of a session;
the rule for owed releases and the release test in [0015](0015-remote-control.md), done with Shift; and what each key
does in each program. A straight line without a key, drawn by the agent at the lift, is the fallback.

## What the SendInput page means for ADR 0013

| Open point in 0013 | Settled? |
|---|---|
| All presses and releases in one call; check held keys first | **Yes.** Events of one call "are not interspersed" with others; keys already pressed "might interfere" |
| "Z" by its virtual key code | **Yes:** `wVk`, without `KEYEVENTF_SCANCODE`. Other layouts stay a manual check |
| Programs that run as administrator are out of reach | **For sent keys:** only "an equal or lesser integrity level". It says nothing about the pen (threat 9) |
| Whether the return value shows a block | **No.** It won't "indicate the failure was caused by UIPI blocking", so a full number doesn't prove that a release arrived. A tap's press and release go in one call, so **taps keep 0013's rule** |
| How to detect a lock or an administrator prompt | **Built** (`spec-v0.md` §6, "Lock"), with the session's lock flags and `UOI_IO` instead of `OpenInputDesktop`. How soon after a lock they change is `[NEEDS VERIFICATION]` |

## Consequences

- A stolen iPad that is still paired can undo and redo in the program in front, as with finger taps, since both switches
  are on by default. It gains brush size in the second step.
- The protocol gets new messages, each with test vectors. Each step is its own pull request and security review.
- The first test that sends real keys needs the maintainer's OK, as in ADR 0013.
