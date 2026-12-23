# Umbrapen prototype page

The page the iPad's Safari will use to send pen samples to the Windows agent. It draws what the pen does, builds the
protocol's frames and, when opened with the code the PC shows, pairs and sends them over a WebSocket on `/pen`
(spec-v0 §5). Without a code it only draws. The agent's listener doesn't exist in this branch, so the connection has
only been tested against a fake agent. Keys are kept in memory: reloading the page needs a new code.

Needs Node (the versions in `package.json`) and the pnpm version named there. From the repository root, in Git Bash:

```bash
bash scripts/check.sh web
```

To look at the page on this computer, in this folder: `pnpm install --frozen-lockfile`, then `pnpm dev`. It listens on
localhost only, so an iPad can't open it yet. A mouse or a finger draws nothing: only a pen does.

## Connecting again

The open page connects again by itself with the key it holds: after a lost connection with growing waits (0.5 s to
30 s, eight tries), and at once when the page is visible again or the browser says the network is back. After four
tries in vain the status names the likely causes. While the PC says it is paused or busy it doesn't give up. A stroke
under way when a session starts doesn't go to the PC: lift the Pencil and draw again. A reload, or an end that the
status says is one, needs a new code.

When Umbrapen quits on the PC, the page keeps its key for up to 10 minutes and tries every 15 s or so, also at once when
it is visible again (ADR 0018). After that it needs a new code.

The PC closes its port when the iPad has been away for 2 minutes (ADR 0012), however long this page goes on trying.
While the page is still trying, choose **Connect iPad** on the PC: it needs no new code (ADR 0018). Once the page has
given up, choose **Add iPad** and scan the new code. Resume after a pause opens the port again, also for 2 minutes, for the
iPad that was connected at the pause; if it doesn't come back in that time, pausing and resuming once more doesn't
help.

A new code scanned while the page is still open in its tab loads the page again, with the code, so that it is the one
the PC serves now, also after an update of the PC program. This clears the lines on the iPad. A tab that was loaded
before the page could do this has to be closed once by hand.

**Checking it** (by hand, on the iPad, paired):

1. Turn Wi-Fi off for 10 s and on again: it says the connection is lost, then connected.
2. Lock the iPad for a minute and unlock it; go to the home screen and back: it connects without a new code.
3. Pause on the PC and resume: it connects again.
4. Hold the Pencil down while it reconnects: nothing is drawn on the PC until you lift it and touch again.
5. Reload the page: it says how to connect again.
6. Leave the tab open. Change a word on the page (the Eraser button's, say), build it, build and restart the PC
   program, choose **Add iPad** and scan the code so that it opens in that tab: the new word shows, and it connects
   without anything else to do. Then scan one more new code: the same again.

## The bar

A small bar holds a grip, **Eraser**, **Undo**, **Redo**, **Clear lines** and a button that folds it; folded, only
Clear lines goes. A button lights up while it is pressed, and Undo and Redo for a moment longer. Undo and Redo work
while "Tools from the iPad" is on in the PC's window, as it is by default; the maintainer tried both in Krita on
2026-12-22 and found that they work well (hand test:
[`agent/README.md`](../agent/README.md), "Checking the buttons on the iPad"). Both are grey, and do nothing, while the
PC isn't connected. Eraser makes the PC's pen an eraser
from the next stroke on, and takes away the lines on the iPad that it crosses. Clear lines clears only the picture on the iPad. The page stores the bar's place in
`localStorage`, and nothing else.

**One finger** moves the part of the monitor that the iPad covers, and **two** zoom and move it
([ADR 0014](../docs/adr/0014-tools-on-the-ipad.md), "The view: any part of the screen"). It starts as the largest part in
the middle that fills the iPad. While it is anywhere else, the bar has one more button, **Recenter**, which goes back; it
stays when the bar is folded. Hand test: [`agent/README.md`](../agent/README.md), "Checking the view".

**Checking it** (by hand, on the iPad, paired; the tests use a fake browser):

1. In Krita, draw, turn Eraser on and rub over the line: it goes. Turn it off and draw again. Change between strokes
   several times: each stroke uses the tool the button shows.
2. The same in Excalidraw.
3. Drag the bar by its grip to each of the four edges. Fold and unfold it at each.
4. Turn the iPad to portrait and back with the bar at each edge: it stays wholly on screen.
5. While drawing, rest your palm on the bar and tap on it with a finger: nothing changes. Press Eraser with the Pencil:
   it changes. A stroke from the drawing surface goes on under the bar, and one that starts on the bar draws nothing.
6. With Eraser on, pause on the PC and resume: Eraser is off. Turn it on, drop the Wi-Fi for a few seconds: it stays on.
   Once the status line says that the connection is gone, Undo and Redo are grey and don't light up; when it is back,
   they work.

## Known gaps

This page is a development tool that the native app replaces (ADR 0011), so these stay open. Neither should affect an
Apple Pencil 1 on an iPad Air 3, which has no barrel button and no hover:

- **A lost pen-up, then a touch that starts with the barrel button held:** the new touch is ignored until the old
  stroke is cancelled, 10 s after its last event.
- **A late `pointerleave` from an earlier touch while another pen hovers:** the PC sees the pen leave until its next
  movement.

This one can affect them:

- **A Pencil that rests completely still on the bar or on a button of the mirroring while the connection changes, or
  while the page loses focus:** it sends nothing, so it counts as lifted. Fingers do nothing for 1 s after the connection
  changes, and don't tap or move the view for 1 s after the page loses focus. After that they count, until the Pencil
  moves.

Drawing from Safari on an iPad to the C# agent works (first tried on 2026-12-22). The cases above weren't provoked there.
