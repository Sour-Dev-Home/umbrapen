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

## The bar

A small bar holds a grip, **Eraser**, **Clear lines** and a button that folds it. Eraser makes the PC's pen an eraser
from the next stroke on. Clear lines clears only the picture on the iPad. The page stores the bar's place in
`localStorage`, and nothing else.

**Checking it** (by hand, on the iPad, paired; the tests use a fake browser):

1. In Krita, draw, turn Eraser on and rub over the line: it goes. Turn it off and draw again. Change between strokes
   several times: each stroke uses the tool the button shows.
2. The same in Excalidraw.
3. Drag the bar by its grip to each of the four edges. Fold and unfold it at each.
4. Turn the iPad to portrait and back with the bar at each edge: it stays wholly on screen.
5. While drawing, rest your palm on the bar and tap on it with a finger: nothing changes. Press Eraser with the Pencil:
   it changes. A stroke from the drawing surface goes on under the bar, and one that starts on the bar draws nothing.
6. With Eraser on, pause on the PC and resume: Eraser is off. Turn it on, drop the Wi-Fi for a few seconds: it stays on.

## Known gaps

This page is a development tool that the native app replaces (ADR 0011), so these stay open. Neither should affect an
Apple Pencil 1 on an iPad Air 3, which has no barrel button and no hover:

- **A lost pen-up, then a touch that starts with the barrel button held:** the new touch is ignored until the old
  stroke is cancelled, 10 s after its last event.
- **A late `pointerleave` from an earlier touch while another pen hovers:** the PC sees the pen leave until its next
  movement.

Not tried yet: Safari on an iPad, and the C# agent over a real socket.
