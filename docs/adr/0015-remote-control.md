# 0015. Remote control: mouse and typing from the iPad, agreed to every time

- Status: **Accepted** (2026-12-22, by the maintainer): the decisions in the first table. The rules below them are the
  implementation's, from the security review of the same day. Nothing here is built
- Deciders: the maintainer
- Changes: [0011](0011-security-model-noise-pairing-and-limits.md), "Pen input only. No keyboard", while an agreed
  period lasts. It builds on [0013](0013-undo-and-redo-by-finger-taps.md) and [0014](0014-tools-on-the-ipad.md)
- Facts: [`ms-sendinput-and-desktops.md`](../raw-sources/ms-sendinput-and-desktops.md), called "the SendInput page" below
- Changed by: [0016](0016-live-mirroring.md), live mirroring of the monitor: the question also says when that is on

**Whoever can type on the PC has the user's whole account:** files, mail, and any program they can start. The pen comes
close already, because it can click and drag. Typing makes it fast and certain.

## Decided by the maintainer

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Default | **Off. A warning and an agreement, every time** | Remembering the answer | Comfort | — |
| Where the person agrees | **On the PC only.** A stolen iPad or an altered page could agree by itself on the iPad | On the iPad; on both, which adds a step and no protection | Starting from the sofa | An iPad check that the PC can verify exists |
| How long | **30 minutes at most, 2 minutes idle, or until any disconnect** | Until switched off | Long work needs a new agreement | Use shows other numbers |
| The Safari page | **Only in Debug builds, behind a start option, for the maintainer's own tests, 10 minutes at most** | Safari for everyone; native only | A path to remove later | See "The Safari page" |

**Recommended with it:** it can move, click, drag and scroll, type text, and press a short list of named keys. Windows
are moved by dragging them. More keys need a new record.

## The question on the PC

- **While it is open, the agent injects nothing but the lift and owed releases.** Input that arrives is dropped, not
  kept.
- Only the Umbrapen window opens it, never the iPad. It doesn't open within 2 s of the last injected input.
- **One question at a time:** not while "Allow" is open, and "Add iPad" is off while this one or remote control is on.
- "Cancel" has the focus, so Enter means no. **"Turn on" can be reached with the keyboard on purpose,** for people who
  don't use a mouse. It works after 2 s, and the 2 s start again when the window comes back to the front.
- Closing the window, or waiting 60 s, means no. So does **anything that would end remote control.**
- It names the device, and holds only for the session that was open when it appeared.
- **It can't start** while the pause shortcut isn't registered (`PauseHotkey.IsRegistered`): the user would lose the
  quickest way out.

**What this doesn't stop:** a program that the pen started earlier and that now clicks "Turn on". It already runs as the
user, and can type without us.

## The warning

> **Let "iPad" control this PC?**
> Whoever holds that iPad can then use the mouse and type as you: open, change, delete or send anything you can. Agree
> only if you have it in your hands. It ends after 30 minutes, or when you press Ctrl+Alt+P. **What was done or installed
> by then stays.** Umbrapen comes without warranty.
>
> [Cancel] [Turn on remote control]

The last sentence points to [`LICENSE`](../../LICENSE), sections 7 and 8. **It replaces no protection.** What it is worth
legally is `[NEEDS VERIFICATION: counsel]`.

## When it ends

By itself, at once, and never to come back without a new agreement:
- the session ends for any reason, including a short loss of Wi-Fi; any other session or pairing begins;
- the pause shortcut, "Stop" on the PC, or "Stop" on the iPad;
- the PC locks, sleeps, changes user, or shows another desktop. The session server detects these (threat 30, built) and
  must end remote control in the same place. `[NEEDS VERIFICATION: how fast the agent learns of each]` Two exceptions
  (threat 30). A sleep that no message announced is found only afterwards, by more than 1 s without a tick: input is
  dropped from the wake on, so remote control must end on that gap too. An administrator prompt is found only on the
  secure desktop; with dimming turned off it stays on the user's desktop, where only threat 9's block remains
  `[NEEDS VERIFICATION]`;
- 30 minutes in all, by the agent's clock. **The iPad can't extend this;**
- 2 minutes without remote input. **Any use of the iPad resets this,** so it protects only an iPad that nobody uses.

**The PC shows it the whole time,** on every monitor, above other windows, in quiet mode too: "iPad controls this PC.
24 min left. Stop (Ctrl+Alt+P)". The banner can't be closed or moved, and **never takes the focus.** `[NEEDS
VERIFICATION: whether full-screen programs cover it]`

**Accepted:**
- A program that hangs can work through text it received before the end.
- Releasing the mouse button at the end can complete a drag.
- What was done or installed stays. **After misuse, removing the iPad isn't enough:** the user must also look for changed
  files, new programs and used accounts. The help text must say so.

## What it can't reach

- **Administrator windows:** SendInput may inject "only into applications that are at an equal or lesser integrity
  level". The agent never runs elevated and never asks for `uiAccess` (`agent/src/App/app.manifest`).
- **The administrator prompt, Ctrl+Alt+Del and the lock screen:** the first two use the Winlogon desktop, which normal
  programs "cannot access". A Windows setting may show the prompt on the normal desktop instead `[NEEDS VERIFICATION]`;
  it then counts as a program of higher integrity. That SendInput reaches none of the three is `[NEEDS VERIFICATION]`.
- **Umbrapen's own windows:** remote clicks are dropped while one is under the pointer, except on "Stop", and keys while
  one is in front. A release never is. After "Turn on" the window hides, so that remote control doesn't start blocked.

**Named keys:** Enter, Backspace, Delete, Tab, Esc, the arrows, Home, End, Page Up, Page Down, and Ctrl with A, C, V, X
or Z. No Windows key, no Alt, no held keys. The list is short to keep it easy to test. **It is no protection:** the same
person can click Start and type a program's name.

## How it is built

- **Its own messages, state and sender,** which exist only while it is on. The pen, taps and tools have no reference to
  the sender. No message asks for remote control or agrees to it.
- **Each agreement gets the next number of its session,** counted from 1. Every remote message carries it, and one with
  another number is dropped. The envelope already ties each message to its session.
- **Every remote event is checked against the agreement and sent inside the server's turn. Ending takes the same turn,**
  so nothing but owed releases is sent after the end.
- **Turning it on releases any held tool, and no tool or tap works until it ends.** The pen does. A stroke and a mouse
  button never go down together: the second is ignored.
- **A named key, text or a mouse press is dropped while the user holds Ctrl, Shift, Alt or Windows on the PC.** A
  release never is.
- **What the client says it is never counts.** `ClientKind` is one byte that the client chooses. In a build that can
  serve the page, every device is treated as the page.
- **Text goes as characters** (`KEYEVENTF_UNICODE`), so the layout doesn't matter. Refused: Unicode categories Cc, Zl
  and Zp, line breaks and tabs included, and unpaired surrogates. So pasted text can't press Enter by accident.
- **Text is never lost or doubled in silence:** messages are numbered, a repeat is dropped, and after a gap typing stops
  until the iPad has shown it. Text that the agent drops, for whatever reason, counts as a gap. Typing stays on the
  WebSocket until UDP has an acknowledgement.
- **Limits:** 32 UTF-16 units a message; 100 units a second, burst 200; 30 named keys and 250 pointer messages a second;
  one movement no longer than the screen's width. Everything older than 250 ms is dropped.
- **What is typed is never logged,** in Debug builds either, nor its length: it can be a password.

### Owed releases for a mouse button

A key's press and release go in one call and keep ADR 0013's rule. A mouse button stays down between two calls, so it is
a lease: released 300 ms after the iPad's last "still held", after 30 s at the latest, and when remote control ends.
Then:

1. **It is owed** until a call reports it taken while the agent saw no program of higher integrity in front or under the
   pointer, and no other desktop in front, before and after the call. How the agent sees either is
   `[NEEDS VERIFICATION]`. While a release is owed, a new mouse press is ignored.
2. **While there is one, or the agent can't tell, it doesn't retry.** It tries once when that changes. Otherwise it
   retries every 100 ms.
3. **After 10 s in all it sends one last release, stops, and tells the user** what may be stuck. If another desktop is in
   front at that moment, the last release waits until it is gone. After it, nothing is owed.

So it can't retry forever, or keep ending the user's own drag. A single try still can: accepted. A held key would follow
the same rule.

**After a crash:** when remote control turns on, the agent writes a small file that says only that. It deletes it once
remote control ended and nothing is owed. If the file is there at the next start, the agent releases both mouse buttons
once and tells the user.

**The release test,** on the maintainer's PC with their OK: hold a mouse button down, bring an administrator window to
the front, release, and go back. Record what the call returned, **what `GetAsyncKeyState` says** and whether the button
is still down. Then the same with the pointer over an administrator window that isn't in front, with a lock, and with
the agent killed.

## The Safari page

It travels over plain http, so someone altering the network's traffic can change it and act as the iPad (ADR 0011).
**Once the user agrees, that person types on the PC.** The maintainer accepts this for their own tests. The question then
says 10 minutes, and adds: "This test page isn't protected against someone tampering with your network." The code that
allows it isn't in a release build, like the page itself.

- **Back to native only** if people or devices the maintainer doesn't trust use that network.
- **More people** only when the iPad can verify where the page comes from, such as https with a certificate it trusts,
  and an outside review accepts it. More encryption inside the page changes nothing.

## The pen and our own window

**The pen could press "Add iPad" and "Allow",** so whoever held a paired iPad could pair a second device, which outlived
the removal of the first. **Fixed before the tools** (threat 28), by two rules that remote control needs too:

- **While the "Allow" question is open, the session server injects nothing but the lift** and owed releases. It
  enforces this itself, under its lock. The pen session stays, and drawing starts again with a new stroke.
- **A button of ours that gives access, removes a device or loosens a setting ignores a click within 2 s of the last
  injected input:** Add iPad, Show a new code, Remove and its Yes, the pen settings (gone since 2026-12-28, ADR 0014), and later Turn on.
- **Pause, Stop, Deny, Cancel and Quit always work.** An iPad that keeps the pen hovering could otherwise block "Remove".
  So an ignored "Remove" tells the user to press Pause and wait two seconds. The others, which don't work while paused,
  say to put the pen down and wait.

## Required before it merges

1. The two rules above cover its own question and buttons too, and a detected lock (threat 30, built) ends it.
2. The threat model's rows 24 to 28 and 30 have passing tests, and the release test has been done.
3. `security-reviewer` finds nothing critical or important, by its new rule 7.
4. Before any public release: the outside review of ADR 0011 covers this too.

## Rule 7 of the security reviewer

The maintainer agreed on 2026-12-22 to replace rule 7 of
[`security-reviewer.md`](../../.claude/agents/security-reviewer.md) by one that allows only undo and redo, the fixed tool
list, and remote control agreed to on the PC. The rule changes in the same commit as this record.

## Consequences

- The PC's safety during those minutes rests on the iPad being in the right hands. Nothing on the PC can check that.
- A lost Wi-Fi connection means going back to the PC. That is the price of "every time".
- Without mirroring, the user must see the monitor to use this. With it, a thief could see the screen too, so the
  mirroring record must look at both together.
