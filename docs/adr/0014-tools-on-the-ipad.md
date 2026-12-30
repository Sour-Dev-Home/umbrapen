# 0014. Tools on the iPad: setups, eraser, undo, redo, brush size, and moving the view

- Status: **Accepted** (2026-12-22, by the maintainer): the decisions in the first table. The rules below them are the
  implementation's, from the security review of the same day. Nothing here is built, except where it says so ("Eraser",
  "Undo, redo and brush size", "The view: any part of the screen")
- Amended on 2026-12-23, decided by the maintainer: the drawing area is gone, and the view moves over the whole screen
  with one finger or two, see "The view: any part of the screen"
- Amended on 2026-12-24 and 25, decided by the maintainer: the native app's bar and its help for hands, see "In the native
  app" and "Zoom and Move by buttons"
- Amended on 2026-12-28, decided by the maintainer: the native app has switches of its own for fingers, see "The iPad's
  own switches". The PC's four switches are gone, see "The switches leave the PC"
- Amended on 2026-12-28, Proposed: some strokes hover 16 ms before they touch, see "The hover before a touch"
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
| What a setup holds | **It is set on the PC only.** The iPad may pick one of the three (decided by the maintainer) | A setup can hide tools. It can never add a key |
| Quiet mode | **The tray icon still shows a connection,** and pairing still asks | ADR 0011 requires the icon (threat 12). Decided by the maintainer |

## The bar

This section is about the web page's bar. What differs in the native app is under "In the native app".

- It can be dragged to any edge, folds to one button, and is slightly transparent. Eraser, undo and redo are always
  shown; the rest unfolds.
- A touch that starts on the bar is never drawing and never part of a finger tap. A stroke that starts on the drawing
  surface goes on under the bar.
- Buttons ignore fingers while the Pencil touches and shortly after, because a palm rests there. The Pencil can press
  them too.
- A Pencil on the bar counts as the Pencil touching: fingers and finger taps are ignored as they are for one on the
  surface. A finger that is already down on a button or the grip when the Pencil touches does nothing more.
- "Settings" on the iPad holds only the bar's place and its transparency. The page may store these; it still never
  stores a key.
- **A setting for the hand that draws was built on 2026-12-23 and dropped the same day,** by the maintainer's decision:
  the bar can be dragged to any edge. It starts on the left.
- **A second tap is ignored for 400 ms,** a first guess `[NEEDS VERIFICATION: by hand, steps in web/README.md]`.
  "More", "Less" and "Recenter" change the bar, and each ignores another press for that long. After "Less" the label
  changes at once, but the bar folds only when the time is over, and "Recenter" stays as long: otherwise the second tap
  of the Pencil draws a dot on the PC. "More" opens the bar at once, and Clear lines and any button that lies where it
  was are ignored too. The drawing surface's rules don't change.
- The mirroring's two buttons make way for a bar at the top edge.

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
  folding. In order: grip, Eraser, Undo, Redo, Clear lines, and the button that folds. Folded, all but Clear lines
  stay. The bar's place is all that the page stores. "Settings" as a place of its own, with the transparency, isn't
  built.
- **Built: on the iPad, the eraser takes the lines away.** It first left a wide trace close to the paper's colour. In
  the maintainer's test on 2026-12-22 that looked like another kind of line. Its width there is the page's own: the
  page can't know how wide the PC's program erases.
- **Found in the same test: Krita 5.3.5 didn't erase.** Windows drops the eraser of a pen that touches without having
  hovered inverted, and this iPad has no hover. **Built:** `SyntheticPointerSink` sends one such hover right before an
  eraser touches ([`target-apps.md`](../reference/target-apps.md)). With that, Krita
  erased in the maintainer's next test, but it took a while to draw again after the change back to the pen. The
  likely cause: in `PenTest`, Windows delivered the tip as an eraser for at least 400 ms after an eraser stroke.
  **Built:** each change of tool gets a new pen device, which hovers once before it touches. Krita needs this
  hover for the tip too from a new pen, and by the first few lines tried in a new drawing, so since 2026-12-23 every
  stroke hovers once before it touches ([`target-apps.md`](../reference/target-apps.md)), and since 2026-12-28 some hover
  a little longer ("The hover before a touch", below). `StrokeFollower` charges each change as 20 samples, so that an iPad can
  force at most about 48 a second for long. Tried in Krita by the maintainer on 2026-12-22: the pen draws right
  after erasing.
- The state is in each sample, so nothing can stay on in the PC. The iPad turns the eraser off after a pause or a
  reload, and keeps it when the connection comes back by itself. It also turns it off when the session ends so that only
  the user can connect again.
- Tried on the iPad on 2026-12-22: moving the bar and "Clear lines" work. The rest of the hand test is open: [`web/README.md`](../../web/README.md).

## The hover before a touch

Every stroke hovers once right before it touches (above). **Since 2026-12-28 some hover 16 ms earlier,** because Krita
loses the first stroke on its canvas after a pen tap on a docked panel when both come in one instant
([measured](../reference/target-apps.md)). Status: **Proposed**, the implementation's choice; not yet tried in Krita with
the program itself.

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| When | **A touch waits when it can come from a panel:** 200 ms or more after the pen last lifted, and either further than a twentieth of the longer side that the iPad covers (about 1 cm on the glass) from where the last stroke began and ended, or 1 s or more after it | Every stroke: all handwriting would be later. Only far ones: a panel can lie right beside the drawing. Knowing the program's panels: it can't | A stroke within 1 cm and 1 s of a tap on a panel can still get lost, and so can one less than 200 ms after it. The time counts from the lift's arrival: when the Wi-Fi delays the lift of the tap on the panel, the gap looks shorter than it was, and a stroke that should have waited goes out at once | A stroke is lost again |
| How long | **16 ms** from the return of the hover to the touch. It worked once | 8 ms: worked, also once. A still hover of 66 ms and one that moved for 33 ms worked once each too, and cost more | 16 ms at such a start | A run of `PenTest panel` shows that less is always enough |
| What waits | **Only the beginning.** What arrives meanwhile is kept in order with its pressure and follows the touch at once, except a lift that comes too soon (next row). A new stroke sends the one before early | Moving the whole stroke later | — | — |
| A tap shorter than the wait | **Its touch lasts as long as it did on the glass, but at most 16 ms is waited for:** the lift stays back until then. Decided on 2026-12-28, because nobody knows whether programs take a touch that lifts in the same instant. A new stroke, a new size of the page and everything that takes the pen away lift at once | Touch and lift in one instant | The lift of such a tap comes up to 16 ms later than it would. With a new stroke during the wait, the tap before it still touches and lifts in one instant | `PenTest panel` shows what Krita does with a tap of 16 ms |
| Who sends it | **The next frame, or the pen's own timer,** which is asked for one extra turn at that time. Its usual turns every 10 ms are the reserve. Nobody sleeps, and no lock is held meanwhile | Sleeping in the thread that receives: everything behind it would be late too, and Windows can wake a sleeper up to 15 ms late | — | — |
| A pen that already hovers | **No wait** when it has been within 40 pixels for 16 ms, else only the rest. That is for an iPad with hover, and for a touch that began too light to draw | — | — | A tester has a hover iPad |
| The first touch after the start of the program | **No wait:** this pen has touched no panel yet | — | — | — |

What it costs, by calculation, not measured. Handwriting isn't free of it: how often it waits depends on the hand.

| What | Added delay at the start | Later in the stroke |
|---|---|---|
| Any touch less than 200 ms after the last lift, however far away: quick taps, most of a word | none | none |
| 200 ms to 1 s after it, within 1 cm of either end of the last stroke: letters side by side, dots, a double tap, hatching | none | none |
| 200 ms to 1 s after it, further from both ends: a new line, a wide gap between words, the dot on an i that is far back | 16 ms | none |
| Slower taps far apart | 16 ms each | the lift of a tap shorter than 32 ms: up to 16 ms |
| A stroke elsewhere on the canvas, or after a second's rest | 16 ms | none: what waited arrives at once |

**A touch that waits is never sent after its reason has gone.** A lock, a pause, a sleep, a question on the PC, the end of the
session and a crash drop it, and the stroke doesn't go on. So does a new size of the iPad's page, after which the stroke
can begin again. Right before it goes out the desktop is asked once more whether it is open, because the message of a lock can
come late. One that nobody sent for 100 ms, as after a sleep, is dropped too. A dropped touch counts as a lost stroke
in the event log. The delay figures have the wait in them: in the total, not in a part of its own.

## Undo, redo and brush size

`ToolEvent`, a new message, carries `t_us`, a tool id, a phase and, where it matters, a program id. An unknown id is
`OutOfRange`.

**Every rule in ADR 0013, "When the agent ignores a tap" and "How the agent sends the keys", applies to a button,** its
rule on owed releases included, with these differences:
- **The two rate limits are shared** by taps and buttons, whatever the tool.
- "Newer than the last tap" becomes "newer than the last tap or tool". A button that is held doesn't repeat.

**Built: undo and redo** (`spec-v0.md` §3 and §4). `TapKeys.cs` holds the rules for taps and buttons, so the limits
and the order are one. The button sends when it is lifted, and a key held on it doesn't click again.
The program id isn't on the wire yet: `spec-v0.md` §3 says how it will be added.

**The buttons had a switch on the PC,** "Tools from the iPad", until 2026-12-28 ("The switches leave the PC"). Whoever wants
no such button takes it off the app's bar. **A button lights up while it is pressed,** and Undo and Redo for a moment
longer: before, a press showed nothing. The light shows that the iPad took the press, not that the PC acted.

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
other. **That monitor is the main one as Windows has it now** (since 2026-12-30; until then the pen kept the rectangle of
Umbrapen's start until a restart). When another becomes the main monitor, or its place, size or rotation changes, also because
a monitor to the left comes or goes, the pen follows within about 150 ms, also without an iPad and without mirroring:

- **The order:** mirroring ends first ([0016](0016-live-mirroring.md)), then the pen leaves where it last was, then the new
  rectangle counts. The stroke under way is over, and only a new touch draws. The view goes back to its start with a new
  number, and the iPad is told in the same moment. When Windows refuses the lift, the pen's device is removed, which ends the
  contact, and the pen follows at once. Only a lift that throws keeps the old rectangle, and the next tick tries again.
- **Until then a stroke under way may still go to the old place.** Nobody can know sooner: Windows changes first.
- **When Windows doesn't say how the monitor is,** or its monitors change during the look, the pen stays as it is. After 5 s in a
  row without an answer the event log says so once (77), until there is one again; only while an iPad is connected and the pen
  isn't off, because the line would otherwise tell when the PC was locked. The pen isn't held for it.
- **The look has a thread of its own** (every 50 ms), and the tick (every 100 ms) takes the newest result: a call that waits for
  Windows during a change never holds up the pen's looks. Whether such a call waits at all: `[NEEDS VERIFICATION]`. When
  Umbrapen closes, it waits a second at most for a look that hangs. **What it costs** (measured on one PC on 2026-12-30, 200 looks,
  50 ms apart, three times): 40 to 46 µs each on average, so 20 a second take less than 0.1 % of one core.
- **Windows gets a new pen device** after each change. Whether it needs one: `[NEEDS VERIFICATION]`. So are the pen's places on a
  real PC with a monitor to the left of the main one.
- **A monitor that comes or goes only to the right of or below the main one** leaves the main one's edges as they are, so the old
  pen device is kept. Whether that one still draws at the right place then: `[NEEDS VERIFICATION]`.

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
- **It breaks the aim that the user has learned,** so the bar shows when the view isn't at the start, and the native
  app has a switch for each gesture (until 2026-12-28 the PC had them).

**Built on 2026-12-23** (`spec-v0.md` §5, "The view"), except quiet mode, which doesn't exist yet. **One finger, the new
start and "Recenter" weren't tried on an iPad.** The numbers are first guesses
`[NEEDS VERIFICATION: by hand, steps in agent/README.md]`.

**Confirmed by the maintainer by hand on 2026-12-23,** with the version before this one: pinch to zoom works; a palm
moved nothing with two fingers; no accidental undo; their own strokes no longer show twice with mirroring; "Fill the
iPad", the shape that the view now starts with, left no strip empty; and Umbrapen's window can't be read on the iPad.

| Part | As built |
|---|---|
| Two fingers | `web/src/input/pinch.ts`, beside the taps, which didn't change. Exactly two fingers that land within 300 ms of each other; it begins when one has moved over 24 px, the limit that spoils a tap, so **one touch is never both.** It ends when a finger lifts or a third lands, and the next needs all fingers off the glass first, but not a resting hand (2026-12-24, below) |
| One finger | It begins with the same 24 px. **A second finger turns it into the gesture of two,** at any time and from where both are then, so nothing jumps. One finger that stays after two doesn't go on. **A single contact 130 px wide or more moves nothing,** because it may be a palm, and one that grows that wide breaks its move off. It was 80 until the maintainer's tests on 2026-12-23 (Safari, iPad Air 3): that refused real swipes of about 84 to 104 px, while resting hands mostly measured about 160 to 225. One hand measured 104 at first, so the width alone doesn't keep every palm out. **With two contacts the width doesn't count** (2026-12-23): the first version refused a pinch with a wide contact in it, and in the maintainer's test that threw away 20 of 22 pinches. The two that worked were 63 px at their widest, the others 84 to 146 (Safari, iPad Air 3). What we accept: a palm that lands within 300 ms of a finger, or at any time beside one that already moves the view, can zoom, and so can one palm that makes two contacts, also with the switch for one finger off. In the version before the width rule the maintainer's palm moved nothing with two contacts. Whether the app measures the same widths is `[NEEDS VERIFICATION: on the iPad]`. The page takes the longer of the pointer event's `width` and `height`; without them a contact counts as narrow, and only the limits in the row on the Pencil and the palm keep a palm out. A touch that began on the bar moves nothing. **Since 2026-12-24 it also works beside a resting hand,** see that row |
| The glide (2026-12-23) | Asked for by the maintainer: after a fast swipe with one finger the view goes on for a moment and slows down. The speed falls to 1/e every 180 ms: it was 120, and the maintainer asked for a longer glide twice on the iPad, first with 120 and then with 138. **180 itself isn't tried yet, and the other values are first guesses** `[NEEDS VERIFICATION: by hand, steps in agent/README.md]`: the speed is that of the finger's last 80 ms; it glides above 500 px a second, and at most as from 2500; below 20 px a second the glide is over. So it goes about 90 to 450 px, in 0.6 to 0.9 s. **The PC is told once, at the lift, where the view will come to rest,** and the iPad glides there: told on the way, the PC would change its view while the Pencil lands, and it drops frames that name another view than its own, so the line would lose its start. "At the lift" means no sooner than 100 ms after the gesture began, as for every gesture: a Pencil that lands before that, after a very short flick, brings back the view from before it. **What remains,** as after any move: until the PC has answered that wish, which waits for the answer to the one before, a Pencil that lands can lose the start of its line. Never after two fingers, nor after a finger that rested before it lifted. It stops where it is when any finger lands, also on the bar, and the PC is told of that place 100 ms later: if the Pencil lands first, the finger was the hand, and the PC's own view shows (in the native app since 2026-12-25 only when it lands to draw: one that lands on the bar stops the glide, and the view stays there); and at the monitor's edge, where it may go on along the edge. "Recenter", the Pencil, a turned iPad, a lost session and the PC's switch for one finger end it, and then their own rules say what shows. There is none where the user asked for less motion |
| The Pencil and the palm | No gesture, with one finger or two, while the Pencil touches, for 80 ms after, or for 1 s after the connection changed. **Changed twice on 2026-12-23,** because in the maintainer's tests the first swipe after drawing often did nothing. First it was 300 ms, and a touch that landed in them was spoiled until it lifted. Then it only waited, but a swipe lasts about 200 to 300 ms, so it often still took two. Now the wait is 80 ms, and how far the finger gets meanwhile counts: it begins at its first event after them, if it is over 24 px from its landing, from where it is then, so nothing jumps. Its speed for the glide counts the wait too, because the finger did move that fast. All that still within one second of its landing, since the wait makes no hand rest less. With 80 ms, 156 of 163 touches that moved over 24 px moved the view, and the maintainer reports that swipes work and that writing with a resting palm doesn't move it (Safari, iPad Air 3). That was while a contact from 80 px on still moved nothing; with 130 px it is `[NEEDS VERIFICATION: by hand]`. **Accepted:** a swipe whose last event comes within the 80 ms moves nothing, since a lift begins no gesture. Taps keep their 300 ms (ADR 0013). One that was down while the Pencil touched moves nothing until it lifts. A touch of the Pencil breaks one off, and the PC's own view shows again. The PC hears of a gesture, and of a glide that a touch stopped, only after 100 ms, so a hand that lands just before the Pencil moves nothing there. Fingers that rest for a second before they move are a palm. Beside a hand that rests, another finger does move the view since 2026-12-24: next row. **Known gap:** a palm that counts as a finger or two and slides for over 100 ms before the Pencil lands does move the view, and it stays moved; "Recenter" goes back. **With one finger that is easier to happen than with two,** since one narrow contact is enough: the switch turns it off. **What a palm can do since 2026-12-23 that it couldn't:** one that lands right after a stroke, stays under 130 px and slides in that second, also during the 80 ms, moves the view; one that slides fast lets it glide; and one that iPadOS takes back while it moves the view alone leaves it moved |
| A resting hand (2026-12-24) | The maintainer couldn't swipe while the palm lay on the glass: the palm was the first contact, so a finger that landed over 300 ms later did nothing until everything had lifted. **Now a resting hand doesn't count as a finger,** and one finger or two beside it can move the view. A contact is a hand until it lifts if it was down at any moment while the Pencil touched, whatever it had done before, or if, before it had moved over 24 px, it was 130 px wide or rested for over a second. A wide one counts as a hand from 500 ms after its landing, a first guess: sooner, the second finger of a slow pinch could begin a swipe. Two contacts that land within 300 ms of each other are still a pinch, however wide. A contact that was forgotten and stirs again is a hand too, and a finger must land 500 ms after that. **If the hand shifts over 10 px after the finger landed, that finger begins nothing,** because a writing hand brings its little finger along. The 10 is a first guess `[NEEDS VERIFICATION: by hand]`. Beside a hand a gesture begins one move of the finger later than without it, so that the hand's own move, which may be told after the finger's, is seen first. That doesn't help when two moves of the finger are told before the hand's. Once a gesture has begun, the hands that were known by then change nothing, also when they lift. Taps didn't change: beside a hand that the taps still know of, there are none. **Accepted, and new:** (1) a little finger that slides along between two strokes, while the hand shifts by 10 px or less, can move the view; so can another part of the hand that lands narrow and slides, or two parts that land within 300 ms of each other. Before, the hand that was down blocked them. (2) Another part of the palm that touches down during a swipe joins it as a second finger, as before, and zooms. (3) The thumb of a pinch that stays down can count as a hand, when it is wide or rests for over a second: the next finger then moves the view and doesn't zoom. The switches turn off what one finger does, or what two do. Neither the swipe nor writing with a resting palm was tried on the iPad: `[NEEDS VERIFICATION: by hand, steps in agent/README.md]` |
| A touch that iPadOS takes back (2026-12-23) | iPadOS cancels real swipes too: one was 63 px wide and had moved 122 px in 180 ms, and the view jumped back. Now that ends a move by one finger as a lift does, but without a glide. A contact that grew wide has broken its move off before, and with two contacts a cancel still breaks the gesture off. The first swipe after drawing failed often because of the 300 ms in the row above; how often a cancel was the reason isn't known |
| Zoom and place | What lies under the finger or between the two stays there. The iPad shows it at once; the PC's answer then counts |
| The PC | `PenView` works out the start and puts a wish on the monitor; `StrokeFollower` holds the view and its number. One within a pixel of the start is the start |
| The outline | A thin line at the view's edge for a second after it moved. It is kept out of captures and lets clicks through `[NEEDS VERIFICATION: by hand, also for the pen]`. **Since 2026-12-23 it eases to each new view,** once per frame while it moves, because the PC hears of a drag 30 times a second and of a glide only where it ends: 1/e of the way is left after 80 ms. That is a first guess `[NEEDS VERIFICATION: by hand]`: the glide's own 180 ms would keep it further behind a finger. It jumps when it wasn't showing, on another monitor, and when Windows' animations are off. **Its window covers the whole monitor while it shows,** and only the line in it moves: a window that changed its size with the outline was a frame ahead of its drawing, and the maintainer saw the right and bottom edges cut off. The price is a transparent picture as large as the monitor, 14.7 MB at 2560 × 1440. If WPF copies all of it for each frame, that is 0.9 GB a second at 60 Hz, only while the outline moves or fades `[NEEDS VERIFICATION: not measured]`. **The risk:** Windows may take a topmost window of the monitor's size for a full-screen program, and then hide the taskbar or hold notifications back `[NEEDS VERIFICATION: by hand]`. So the window is one pixel lower than the monitor, and at the monitor's bottom the line is one pixel thinner. It never reaches past the main monitor as it is now. The jump for another monitor can't happen today, because the agent reads the monitor only when it starts |
| The way back | **"Recenter"** on the bar, there only while the view isn't at the start, also when the bar is folded |
| The switches | **Since 2026-12-28 on the iPad only** ("The switches leave the PC"). `ShownView` still says which fingers may move the view, and this PC always says both. An older PC can forbid one or both, and the client keeps the two apart: the PC can't tell from a wish how many fingers asked |
| The iPad's own lines | They are cleared when the PC's view shows another part: they lie where the pen was on the glass |

**The PC has no settings for drawing** (`spec-v0.md` §8), so no message can change one. The pen can click in Umbrapen's
window too: [0015](0015-remote-control.md), "The pen and our own window".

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

## In the native app (decided by the maintainer on 2026-12-24 and 25)

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Which tools | **The user arranges the bar on the working screen:** tools are dragged on and off, or tapped | A settings page with a list | — | — |
| Direction | **The bar follows its edge:** one column at the sides and one row at the top and bottom, unless the user gave it more, and it turns while it is dragged, not only when it is let go | A bar that floats anywhere; a fixed direction | A bar in the middle of the drawing | — |
| Size and shape | **A curved corner to drag, always visible:** larger buttons, or more columns or rows, for example a square. The menu with three sizes stays for people who can't drag. The rules against a resting hand hold for the corner too | Only the menu | A little room at the bar's corner | The corner is moved by accident |
| Light touch | **Off at first.** The user draws a light, a normal and a firm stroke, and the app bends the pressure so that a firm press that is still comfortable gives nearly the full one | Naming it after an illness | Small changes of pressure count for more | Tried by people who need it |
| Steady hand | **Off (at first), Some or More.** Position and, more lightly, pressure are smoothed on the iPad; the line catches up when the Pencil lifts | On by default | The line follows a little later | Tried by people who need it |
| Quick double taps | **The app sends both,** because people undo several times quickly. Only while the bar's tools are being changed is a second tap within 0.4 s ignored. The PC's limits (`spec-v0.md` §6) stay | Ignoring the second of two quick taps, for shaking hands | — | — |

The new bar (turning while it is dragged, and the corner) isn't merged yet, because it hasn't been built on a Mac; the rest is.

**Tried by the maintainer on their iPad, in test builds of 2026-12-25:** Light touch, Steady hand, and the tool bar with the
tools and the size chosen by the user. **Not tried:** the bar turning while it is dragged, its corner, and quick double taps.
Nobody who needs Light touch or Steady hand has tried them yet.

## Zoom and Move by buttons, in the native app (2026-12-25)

**Decided by the maintainer on 2026-12-25,** on a page to try it out: everything that a gesture does also works with a simple
tap, because not everyone can pinch or swipe. So the bar gets "Zoom in", "Zoom out" and "Move". The rules are in the shared
core (`DrawingInput`), and the values marked so are first guesses `[NEEDS VERIFICATION: by hand, on the iPad]`. **The Safari page doesn't get them,** and the PC and the protocol don't change.

**Zoom in, Zoom out**

- **Each press zooms 1.5 times,** from what is asked for now, so quick presses all count before the PC has answered. The last
  step ends exactly at the limit, a tenth or the whole screen, and that button is then grey.
- **Towards the last line:** the place where the Pencil drew or erased last stays where it is on the glass, if it shows now.
  Otherwise the middle stays. At the monitor's edge the view is moved back inside, as after a pinch. The place outlasts a
  lost connection, as the lines on the iPad do, and is forgotten when the monitor or the PC is another. A PC that is paired
  anew counts as another. When the app has its own pen feel, a touch too light to draw sets no place. Without it
  every touch sets one, because there a pressure of 0 draws too (`spec-v0.md` §4, rule 9).
- **Steps in and out don't add up errors:** the PC rounds each view to whole pixels, and the next step goes on from what was
  asked for, not from the rounded view.
- The PC hears of a press at once, as of "Recenter", with the same rules: it ends a gesture and a glide, a stroke under way
  takes it back, and without an answer the PC's view shows again after a second.
- With an older PC they need its switch "Zoom and move with two fingers".

**Move**

- **It stays on until it is pressed again,** like the eraser, and the two turn each other off. While it is on, the Pencil or
  one finger drags the view, and the PC gets nothing of the Pencil: no contact, no hover, no tap. Turned on during a hover,
  it doesn't tell the PC that the hover is over: the PC takes such a pen away by itself, 250 ms after its last frame.
- **What was under the pointer first stays under it.** The Pencil drags from its first move on. A finger drags once it is
  over 24 px from its landing, because until then it may be a tap, and the view then catches up with it. Nothing
  glides after the Pencil; a fast finger glides as always.
- **A tap brings its place to the middle.** It goes no further than 24 px. The Pencil may take any time. A finger may take a second
  (a first guess, longer than for undo, for slow hands), and is none if it is wide, lands within 300 ms of the
  Pencil or beside a resting hand.
- Two fingers zoom, move and tap as always, and a resting hand moves nothing while the Pencil drags.
- **A touch of the Pencil keeps the tool that it began with.** "Move" turned on in the middle of a stroke, by a screen
  reader, leaves that stroke to its end; turned off in the middle of a drag, it lets no line begin before the next touch.
  So the pen can't stay down on the PC.
- With an older PC it needs one of its two switches, whichever, and one finger then drags even if only the one for two is on: the tool
  was chosen on purpose. It turns itself off when both go off and when the session ends. Then the Pencil draws again, from
  its next touch on.

**Consequences**

- With "Move" forgotten on, the Pencil draws nothing. The app must show clearly that it is on.
- A Pencil that lands on the bar no longer takes back a wish that the PC hasn't answered, or a second press of "Zoom in" with it
  would lose the first. So it also keeps a glide that it stopped there, though the PC hasn't been told of that place yet. A
  finger's gesture that is still under way is broken off as before. The page still takes all of these back.
- A tap that stops a glide while "Move" is on also brings its place to the middle.

## The iPad's own switches (2026-12-28)

**Decided by the maintainer on 2026-12-28:** the native app gets three switches: undo and redo by finger taps, move with one
finger, and zoom and move with two. Both the iPad and the PC must allow a thing. What is off on the iPad, the app doesn't
send; the PC and the protocol don't change, and the PC isn't told. The rest is the implementation's:

- **The switches are in the shared core** (`DrawingInput.fingerSwitches`), which goes on hearing every touch and only doesn't
  act. A first try held touches back in the app before the core heard them. Its review found that a resting hand was then no
  longer known as one, that a false undo could follow after 5 s, and that the view jumped when a finger lifted.
- **The bar's buttons don't depend on them,** and with "Move" on one finger drags also when "one finger" is off on the iPad,
  as with the PC's switch: the tool was chosen on purpose. A second finger ends that drag when "two fingers" is off.
- **A change in the middle of a gesture ends it where it is,** a glide too. The PC is still told of that place. What is down
  counts again once all fingers have lifted. A tap that began before a change of its own switch is dropped; a change of the
  other two doesn't touch it.
- They outlast a lost connection. The app stores them.

## The switches leave the PC (2026-12-28)

**Decided by the maintainer on 2026-12-28:** drawing settings live on the iPad. The app has "Fingers" for the taps, for one
finger and for two, and its bar is arranged there, so the PC's pages "Undo and buttons" and "Part of the screen" go. The first
page of the PC's window lists only "iPads" and "Report a problem", and "Measurements" in development builds.

- **The PC allows all four things, always:** taps, buttons, one finger, two fingers. Every other rule stays: nothing
  counts while Umbrapen is paused, while the PC is locked or while a question is open, during a stroke, too late or too often.
- **A saved "off" counts no more.** Nobody could switch it on again on the PC. The old `settings.json` isn't read, changed or
  deleted, so whatever it holds, a start says nothing about it (`OldSettingsTests`).
- **The app comes first.** Without "Fingers" in it, nobody could turn off taps that a resting palm causes. So this goes to
  others only after the app that has "Fingers", which the maintainer tried on 2026-12-28.
- **The protocol stays:** `ShownView` still carries `fingers`, always with both bits set. An app keeps its words "Turned off
  on your PC." for an older PC.

| What we gave up | |
|---|---|
| The Safari page has no switches | It is in development builds only (ADR 0020). There, taps and moves are always on |
| Whoever switched something off on the PC has it on again after the update | They switch it off on the iPad, once |
| **The PC can no longer refuse taps, buttons or moves alone** | These switches held even against a changed or stolen iPad. Now the PC's own means are "Pause" and removing the iPad, which stop its pen too (threats 21 and 23) |

## The PC window's look (2026-12-25)

The maintainer approved mock-ups on 2026-12-25, so that the PC's window and the iPad app look alike: plum, paper and ink,
one bold headline in Gabarito (`CREDITS.md`) at the lower left, one filled button, and a pencil whose shadow touches its
tip when an iPad is connected.

- **One thing at a time.** The first page says whether the pen draws. "iPads", "Report a problem" and, in
  development builds, "Measurements" are pages of their own. The pen's pages went on 2026-12-28. Before the
  first iPad is paired there is only "Show the code" and "Report a problem".
- **Contrast themes keep Windows' own colours,** in their documented pairs, and have no pencil. Every text has a contrast of
  at least 4.5:1, large text 3:1, and the tests measure it on every page.
- **Text follows Windows' text size** up to 225 %; headlines grow by a fifth at most, because they are large already. In a
  small window the pencil goes first, then the words scroll, and the main buttons stay.
- **Windows' own title bar stays,** in the page's colour from Windows 11 on
  ([source](../raw-sources/windows-caption-colour-and-contrast.md)). One of our own could break snapping, contrast
  themes and access by keyboard.
- **Pages don't fade in** (the maintainer, 2026-12-25). What moves shows the connection: in 0.35 s the pencil goes from where
  it is to its new place. Its shadow comes in when Umbrapen waits, the tip comes down to it when an iPad connects, and a
  pause lifts the pencil and darkens the plum. Words and buttons change at once. What happened behind another page is
  shown when the first page is seen again. Nothing moves when Windows' "Animation effects" are off.

## Consequences

- A stolen iPad that is still paired can undo and redo in the program in front, as with finger taps, until it is
  removed or Umbrapen is paused. It gains brush size in the second step.
- The protocol gets new messages, each with test vectors. Each step is its own pull request and security review.
- The first test that sends real keys needs the maintainer's OK, as in ADR 0013.
