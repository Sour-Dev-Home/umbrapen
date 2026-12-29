# 0013. Undo and redo by finger taps

- Status: **Accepted** (2026-12-22, by the maintainer): the four decisions. The rules below them are the
  implementation's, from the security review of the same day
- Deciders: the maintainer
- Changes: [0009](0009-v1-scope-and-native-app-before-feel-work.md), "Finger touches: ignored", and
  [0011](0011-security-model-noise-pairing-and-limits.md), "Pen input only. No keyboard". Everything else in both stands
- Changed by: [0014](0014-tools-on-the-ipad.md): buttons may undo and redo too, and what the SendInput page settles. Since
  2026-12-28 the switch is on the iPad, no longer on the PC ("The switches leave the PC" there)

## Context

A first-generation Apple Pencil has no button, so undoing means putting the pen down and reaching for the keyboard.
ADR 0011 asked for a new decision before the iPad may cause anything but pen input.

## Decisions

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| What the iPad may cause | **Two commands: undo and redo** | Any shortcut the user sets up | Express keys | Users ask: a new ADR |
| Who chooses the keys | **The agent.** The iPad reports "two-finger tap" or "three-finger tap"; the agent turns them into Ctrl+Z and Ctrl+Shift+Z | The iPad sends keys | Changing them on the iPad | — |
| Where it works | **In the program that is in front** | Only a list of drawing programs | An undo can land in another program | It happens to users |
| Default | **On, with a switch in the Umbrapen window** (since 2026-12-28 in the iPad app instead). Off in the first builds, see "As built" | Off until switched on | — | Accidental undos turn out to be common |

## As built

**Since 2026-12-28 the switch is in the iPad app** ("Fingers"), decided by the maintainer. The PC has none: it acts on every
tap that the rules below let through, and a saved "off" from an earlier version counts no more
([0014](0014-tools-on-the-ipad.md), "The switches leave the PC"). The Safari page has no switch for its taps.

Before that the switch was on the PC only, in "Pen settings", and on until the user turned it off. The first builds had it
off. The maintainer turned it on on 2026-12-22, after using it with real keys in Krita and resting a palm on the iPad without
seeing a false undo; the false taps were not counted. While it was off, a development build counted the taps beside the
delay table. That count is gone too. Nothing about taps goes to a file on the PC.

## When the agent ignores a tap

- The agent is paused. (Until 2026-12-28 also: its switch on the PC is off.)
- The session isn't an authenticated pen session. A pairing session can't undo.
- A stroke is open, even when the watchdog has raised the pen meanwhile. For taps only, a stroke is open from its first
  `Down` or `Move` that the agent follows until `Up`, `Cancel`, `Hover`, `Leave` or 250 ms without a frame, and always
  while the agent's pen is in contact or a raise is owed. An interrupted stroke, which draws no more, still counts as
  open. So does a `Down` or `Move` that arrives before the surface's size is known. When a stroke can go on
  (`spec-v0.md` §4) doesn't change.
  **Accepted:** the agent doesn't note a contact whose frames it drops before its pen sees them (while pairing, while
  input is withheld after a lock or a sleep, or too old to draw). A tap right after such a time, before the next frame of
  a contact still under way, can count. The iPad's own check (below) is the other guard.
- It is more than 250 ms old, or can't be dated, like all input (`spec-v0.md` §5).
- Its `seq` isn't newer than that of the last tap, so that an undo and a redo can't swap places.
- It comes less than 100 ms after the newest tap received, counted or not, or after 40 that counted within 10 s. These two limits belong to the agent, not the session: reconnecting, another device or a pause doesn't reset them. The last tap's `seq`
  is forgotten with its session. A tap that is dropped because the agent is pairing, paused or locked doesn't count for
  either limit.
- The user holds Ctrl, Shift, Alt or a Windows key on the PC's keyboard: the keys would add up to another shortcut.
  Windows is asked for the key state (`GetAsyncKeyState`); there is no keyboard hook. It also answers "not held" when it
  can't say, as when a program of higher integrity is in front (`raw-sources/ms-keyboard-state-and-keys.md`).
- The PC is locked or shows a secure desktop, such as an administrator prompt. The session server knows (`spec-v0.md` §6,
  "Lock"), and drops all input then. Because the message of this can be late, the agent asks Windows again right before
  it acts on a tap. A tiny race remains: a lock or prompt that begins between that question and the keys. It does not see a prompt that stays on the user's desktop, with dimming turned off;
  only threat 9's block remains there `[NEEDS VERIFICATION]`.
- A key from an earlier tap is still waiting to be released.

An ignored tap is dropped, never kept for later.

## How the agent sends the keys

Microsoft's pages are saved in `raw-sources/ms-sendinput-and-desktops.md` and
`raw-sources/ms-keyboard-state-and-keys.md`. What they don't say stays `[NEEDS VERIFICATION]`: that the events Windows
took, when not all, are the first ones of the call.

- **The keys are fixed in the agent's code.** The message never carries a key.
- **The key is "Z" by its virtual key code, never by its place on the keyboard.** The place of a US keyboard's Z gives Y
  on a German layout and W on a French one, and Ctrl+W often closes a document. An automated test asserts the code that
  is sent; the two layouts are a manual check.
- **All presses and releases go in one call,** right after the check for held keys. A key the user presses in between is
  an accepted risk: the check can't remove it.
- **A release is owed for each press that Windows took, until a call reports that it took the release.** The key's
  current state is never used to decide: the user may be holding the real key. A release that Windows reports as taken
  may still have been blocked (UIPI): the report proves no more than that.
- **Owed releases are tried again at every turn of the server's 100 ms timer,** also while paused, while the PC is locked
  and after the session ended, and once more at exit. A pause, lock or session end never stops them: no *press* begins
  then, releases go on. They are tried even when lifting the pen or ending the session fails.
- **A tap's keys count for the 2 s rule** of Umbrapen's own window (threat 28), as pen input does.
- **Sending can't delay lifting the pen.** It never happens under the pen's lock or on the thread of the pen's watchdog.
  The server sends a tap in its own turn, after the pen has let go of its lock, and tries owed releases from its own
  timer. So a pause can wait for a send that has begun, while the watchdog still raises the pen.
- A process killed in the middle can leave Ctrl down until it is pressed again; accepted.

## When the iPad counts a tap

Two or three fingers that touch and lift within a short time, hardly move, and never number more than that. No tap counts
while the Pencil touches, or shortly before or after, because a palm rests on the glass then. The exact limits are
constants in one place, set by trying them on the iPad.

**First try with real keys, 2026-12-22** (iPad Air 3, Safari, Krita, with a throwaway page that logged each touch):

- The maintainer found the taps unreliable, and saw many called "moved too far", at a limit of 12 px.
- In a second, logged round of 43 touches with two or three fingers, 42 counted and one was lost: it had moved 15 px. The
  taps that counted took 58 to 132 ms and moved 0 to 10 px. **So the limit for movement is now 24 px,** which
  includes a margin that no measurement backs yet, and the 250 ms stay.
- In an earlier round, all 32 taps that reached the agent were accepted, 105 to 120 ms old.
- The maintainer saw fast redos dropped now and then, and fewer undos. A possible cause is the agent's limit of 20 taps in
  10 s, which undo and redo share: the log has up to about 22 in 10 s, when redos followed a run of undos. It isn't
  proven, since the log has whole seconds and not what the agent did. **The limit is now 40 in 10 s** (the maintainer's
  choice). The gap of at least 100 ms stays.
- With both new limits, undo and redo still drop when the taps come fast enough, and the maintainer finds that good enough
  for now. Not looked into: which limit drops them. Candidates are the 100 ms gap here, and the page, which drops a tap
  when the next finger lands within 100 ms.
- **A resting palm at 24 px:** the maintainer saw no false undo on 2026-12-22. Nobody counted false taps, and the agent
  can't tell how far a finger moved.

## Consequences

- **Taps add two key combinations, no more, to what a stolen or misused iPad can do.** It could already click, drag and
  open things with the pen, until it is removed on the PC.
- **It can destroy work.** Many undos followed by one stroke usually leave nothing to redo. The limit of 40 in 10 s slows
  that down, and doesn't prevent it. Accepted.
- **The same keys mean other things elsewhere** `[NEEDS VERIFICATION, each]`: undoing a copy or a new folder in the file
  manager can delete it; Ctrl+Z suspends a program in a Unix-style terminal; a program can have claimed either as a
  global shortcut. Some programs use Ctrl+Y for redo, so three fingers do nothing there, or something else.
- **Programs that run as administrator are out of reach.** The agent never runs elevated `[NEEDS VERIFICATION: that
  Windows blocks sent keys there]`. The call may not report such a block `[NEEDS VERIFICATION]`: a tap then does nothing,
  and the agent can't say so.
- iPadOS has its own three-finger gestures for undo, copy and paste. `[NEEDS VERIFICATION, on the iPad: whether Safari
  shows them on this page, and whether the page can prevent it]`
- An older PC can still have its switch off, and the iPad isn't told so for taps. With such a PC both must be on, its switch
  and the app's own ([0014](0014-tools-on-the-ipad.md), "The iPad's own switches").
- The first test that sends real keys needs the maintainer's OK. Automated tests use a recording stand-in.
