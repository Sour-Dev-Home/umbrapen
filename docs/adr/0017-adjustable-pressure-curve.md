# 0017. An adjustable pressure curve

- Status: **Proposed** (2026-12-22). The maintainer approved the design: a curve to drag, Soft, Normal and Firm as
  starting points, a slider for each end, a live dot, one curve for all programs. The choices below are the
  implementation's
- Deciders: the maintainer

## Decisions

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| The curve | **Three numbers:** `start`, `end` and a `power` between them. Up to `start` it gives 0, from `end` on 1, between them (the way from `start` to `end`) to the `power` | Two free points or a spline | S-shapes: soft in the middle and firm at both ends | Someone who draws misses one |
| Soft, Normal and Firm | **The same curve with fixed numbers:** 0 to 1 with the powers 0.55, 1 and 1.8. Their output is exactly what it was | Matching them with a new kind of curve | — | They are tuned by drawing |
| Limits | `start` 0 to 0.25, `end` 0.35 to 1, `power` 0.25 to 4. The ends can't meet, so neither slider pushes the other | Wider ranges | — | First guesses: nobody has drawn with them |
| Too light to draw | **The pen hovers.** The stroke stays open, and touches when it is pressed harder | Ignoring such samples: the pen would freeze, and the watchdog would take it away. Touching with the least pressure: that draws | One stroke can touch more than once, and a press that wavers around `start` breaks the line | Broken lines are seen. A second, lower limit for letting go would mend them, but draws below `start` |
| Custom | **Remembered while another feel is chosen,** so a click on Soft loses no work. "Reset pen settings" forgets it, and dragging the line or a slider while another feel is chosen starts a new one from that feel, in place of the old | Only the curve in use | — | — |
| An older version of the program | It finds `"penFeel":"normal"` and skips `customCurve`, which it doesn't know: Normal, with everything else as chosen. It drops the curve when it saves | `"penFeel":"custom"`: it would set the whole file aside and switch the taps and the buttons off | — | — |

## Consequences

- **A light touch is still a touch** for everything but drawing: finger taps are ignored, the watchdog runs, an
  interrupted stroke doesn't go on, and the first sample decides between tip and eraser. It also counts for mirroring's
  2 minutes without touch (ADR 0016), although Windows sees the pen hover.
- With `start` at 0, as in all three feels, every touch draws, even one that reports no pressure. That is as before.
- **The dot reads one number** that the pen's path leaves in memory: the Pencil's own pressure, or nothing. No lock, no
  queue. The window reads it about 30 times a second while the page is shown. It isn't written to a file or a log.
- The iPad still sends raw pressure, and nothing in the protocol changes.
