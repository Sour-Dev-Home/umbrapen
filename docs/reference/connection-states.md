# The states of the native app's connection

What the shared Swift core (`swift/`) does between the iPad and the PC. The page in Safari isn't meant. The rules behind
it are in [`spec-v0.md`](../protocol/spec-v0.md) §5 and, for mirroring, in
[ADR 0016](../adr/0016-live-mirroring.md), "States".

**This page can't go stale unnoticed:** `ConnectionStatesTests` reads the arrows below and compares them with the ways that a
test took, which plays the app, two PCs and the network in random order. An arrow too many or too few fails
`bash scripts/check.sh swift`. The words after an arrow are written by hand; no test reads them.

## The session

```mermaid
stateDiagram-v2
    [*] --> Stopped
    Stopped --> Connecting: the app opens, or a code is scanned
    Connecting --> Pairing: the PC answers the code
    Connecting --> Connected: the PC answers the stored key and confirms its address
    Connecting --> Waiting: no connection, no answer, no confirmed address, or the PC says goodbye
    Connecting --> Stopped: the user leaves, the code doesn't work, or the app asks whether to pair again
    Pairing --> Connecting: the PC said yes, and the new key is stored
    Pairing --> Waiting: the connection breaks after the key was stored
    Pairing --> Stopped: the PC said no, or the user leaves
    Connected --> Waiting: the connection is lost, or the PC says goodbye
    Connected --> Connecting: a new code, or the PC removed one of two keys
    Connected --> Stopped: the user leaves, or the PC removed the iPad
    Waiting --> Connecting: the wait is over, or the app is in front again
    Waiting --> Stopped: the user leaves
```

| State | What the user sees | What goes on by itself |
|---|---|---|
| Stopped | Why it stopped, such as "removed", and a way on: connect, or scan a code | Nothing, but for deleting a key that must go: tried again every second |
| Connecting | "Connecting", or why the last try failed | 2 s for a connection, then 5 s for the handshake, then 5 s for the PC's address |
| Pairing | "Waiting for approval" | The PC asks its user |
| Connected | The tablet works | Without a word from the PC for 3 s it counts as lost |
| Waiting | Why, such as "lost", "paused" or "busy" | The next try, after 0.5 s at first and 30 s at most |

**The user leaves** also means that the app is hidden or the iPad locked. When the app is back, it connects again.

**A scan by a paired iPad** goes from Connecting to Connected at the new address. When the stored key gets no answer there, it is
Stopped with a question: a yes goes on to Pairing, a no back to the stored address
([`spec-v0.md`](../protocol/spec-v0.md) §5, "The PC's address").

**A search for the PC** ([`find-the-pc-again.md`](../find-the-pc-again.md), way 2; no released app uses it) begins in Connecting or
Waiting, counts as Connecting for 30 s at most, and leads to Connected or Waiting. The walk doesn't search, so no test compares this
paragraph.

## Mirroring

It needs the session: whatever takes that away takes the picture away too.

```mermaid
stateDiagram-v2
    [*] --> NoMirroring
    NoMirroring --> Opening: the PC's user said yes, and the PC makes an offer
    Opening --> Showing: the first picture is drawn
    Opening --> Paused: the PC was already paused
    Opening --> Away: a connection is lost before the first picture
    Opening --> NoMirroring: the user stops it, or the PC says goodbye
    Showing --> Paused: nobody touched the iPad for 10 minutes
    Showing --> Away: a connection is lost, or the app is hidden
    Showing --> NoMirroring: the user stops it, or the PC says goodbye
    Paused --> Showing: a touch, and then a new picture
    Paused --> Away: a connection is lost, or the app is hidden
    Paused --> NoMirroring: the user stops it, or the PC says goodbye
    Away --> Opening: the PC makes a new offer
    Away --> NoMirroring: the user stops it, the PC says goodbye, or 65 s have passed
```

| State | On the iPad | The Stop button |
|---|---|---|
| NoMirroring | A plain tablet | Not there |
| Opening | No picture yet | There if a picture went less than 65 s ago |
| Showing | The picture | There |
| Paused | Dark. A touch goes on, and does nothing else | There |
| Away | No picture. The PC may go on for a minute | There for 65 s after the picture went |

- **When the user stops it on the PC,** the iPad only sees the picture connection close. So it is Away for up to 65 s, unless the
  session ends before.
- **Only the PC that mirrors ends it with its goodbye.** While it is Away, another stored PC can answer. When that one says
  goodbye, the Stop button stays.
- **A stop that the PC can't hear now waits for the next session with the same pairing,** also when the user left during a
  loss. **It never arrives in the cases below. The PC's minute is the limit then,** counted from when it lost the iPad:
  - The pairing was removed, or a new one took its place. Its key is gone, so no session with it can begin, and no picture can
    come either.
  - A stop for another PC became owed after it. Only the newest is kept, so the first PC can show its screen again when
    the iPad is back within the minute.
  - Another PC made an offer first. The iPad follows one mirroring, the newest, so Stop and leaving end only that one. In this case
    and the one before, the first PC comes back only if its key is still there: normally the app deletes it as soon as the other PC's
    session stands, so only after a deletion that failed.
  - A goodbye got lost on its way. It isn't repeated.
  - The app was closed, and has forgotten the stop.
