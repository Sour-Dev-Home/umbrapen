# 0013. Undo and redo by finger taps

- Status: **Accepted** (2026-12-22, by the maintainer): the four decisions. The rules below them are the
  implementation's, from the security review of the same day
- Deciders: the maintainer
- Changes: [0009](0009-v1-scope-and-native-app-before-feel-work.md), "Finger touches: ignored", and
  [0011](0011-security-model-noise-pairing-and-limits.md), "Pen input only. No keyboard". Everything else in both stands
- Changed by: [0014](0014-tools-on-the-ipad.md): buttons may undo and redo too, and what the SendInput page settles

## Context

A first-generation Apple Pencil has no button, so undoing means putting the pen down and reaching for the keyboard.
ADR 0011 asked for a new decision before the iPad may cause anything but pen input.

## Decisions

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| What the iPad may cause | **Two commands: undo and redo** | Any shortcut the user sets up | Express keys | Users ask: a new ADR |
| Who chooses the keys | **The agent.** The iPad reports "two-finger tap" or "three-finger tap"; the agent turns them into Ctrl+Z and Ctrl+Shift+Z | The iPad sends keys | Changing them on the iPad | — |
| Where it works | **In the program that is in front** | Only a list of drawing programs | An undo can land in another program | It happens to users |
| Default | **On, with a switch in the Umbrapen window** | Off until switched on | — | Accidental undos turn out to be common |

## When the agent ignores a tap

- The switch is off, or the agent is paused.
- The session isn't an authenticated pen session. A pairing session can't undo.
- A stroke is open, even when the watchdog has raised the pen meanwhile. For taps only, a stroke is open from its first
  `Down` or `Move` until `Up`, `Cancel`, `Hover`, `Leave` or 250 ms without a frame. When a stroke can go on
  (`spec-v0.md` §4) doesn't change.
- It is more than 250 ms old, or can't be dated, like all input (`spec-v0.md` §5).
- Its `seq` isn't newer than that of the last tap, so that an undo and a redo can't swap places.
- It comes less than 100 ms after the last one that counted, or after 20 that counted within 10 s. These two limits
  belong to the agent, not the session: reconnecting, another device or a pause doesn't reset them. The last tap's `seq`
  is forgotten with its session.
- The user holds Ctrl, Shift, Alt or a Windows key on the PC's keyboard: the keys would add up to another shortcut.
- The PC is locked or shows a secure desktop, such as an administrator prompt. The session server knows (`spec-v0.md` §6,
  "Lock"), and drops all input then. It does not see a prompt that stays on the user's desktop, with dimming turned off;
  only threat 9's block remains there `[NEEDS VERIFICATION]`.
- A key from an earlier tap is still waiting to be released.

An ignored tap is dropped, never kept for later.

## How the agent sends the keys

Everything here about Windows is `[NEEDS VERIFICATION]` against Microsoft's page on `SendInput`, which must be saved and
cited before this is built. If it contradicts a rule, the rule changes here first.

- **The key is "Z" by its virtual key code, never by its place on the keyboard.** The place of a US keyboard's Z gives Y
  on a German layout and W on a French one, and Ctrl+W often closes a document. An automated test asserts the code that
  is sent; the two layouts are a manual check.
- **All presses and releases go in one call,** right after the check for held keys. A key the user presses in between is
  an accepted risk: the check can't remove it.
- **A release is owed for each press that Windows took, until a call reports that it took the release.** The key's
  current state is never used to decide: the user may be holding the real key.
- **Owed releases are tried again at most every 100 ms,** also while paused and after the session ended, and once more at
  exit. After a pause or a session's end no *press* begins; releases go on. They are tried even when lifting the pen
  fails.
- **Sending can't delay lifting the pen.** It never happens under the pen's lock or on the thread of the pen's watchdog.
  The server sends a tap in its own turn, after the pen has let go of its lock, and tries owed releases from its own
  timer. So a pause can wait for a send that has begun, while the watchdog still raises the pen.
- A process killed in the middle can leave Ctrl down until it is pressed again; accepted.

## When the iPad counts a tap

Two or three fingers that touch and lift within a short time, hardly move, and never number more than that. No tap counts
while the Pencil touches, or shortly before or after, because a palm rests on the glass then. The exact limits are
constants in one place, set by trying them on the iPad.

## Consequences

- **Taps add two key combinations, no more, to what a stolen or misused iPad can do.** It could already click, drag and
  open things with the pen, until it is removed on the PC.
- **It can destroy work.** Many undos followed by one stroke usually leave nothing to redo. The limit of 20 in 10 s slows
  that down, and doesn't prevent it. Accepted.
- **The same keys mean other things elsewhere** `[NEEDS VERIFICATION, each]`: undoing a copy or a new folder in the file
  manager can delete it; Ctrl+Z suspends a program in a Unix-style terminal; a program can have claimed either as a
  global shortcut. Some programs use Ctrl+Y for redo, so three fingers do nothing there, or something else.
- **Programs that run as administrator are out of reach.** The agent never runs elevated `[NEEDS VERIFICATION: that
  Windows blocks sent keys there]`. The call may not report such a block `[NEEDS VERIFICATION]`: a tap then does nothing,
  and the agent can't say so.
- iPadOS has its own three-finger gestures for undo, copy and paste. `[NEEDS VERIFICATION, on the iPad: whether Safari
  shows them on this page, and whether the page can prevent it]`
- The iPad isn't told that the switch is off. In the prototype, the user sees it in the Umbrapen window. The native app
  should show it.
- The first test that sends real keys needs the maintainer's OK. Automated tests use a recording stand-in.
