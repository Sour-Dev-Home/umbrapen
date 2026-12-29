# 0017. An adjustable pressure curve

- Status: **Proposed** (2026-12-22). The maintainer approved the design: a curve to drag, Soft, Normal and Firm as
  starting points, a slider for each end, a live dot, one curve for all programs. After trying the first version, whose
  line only bent as a whole, the maintainer asked for more points to control (2026-12-22). The choices below are the
  implementation's
- Deciders: the maintainer

## Decisions

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| The curve | **A bend and up to 6 points on it.** Up to `start` it gives 0, from `end` on 1, between them (the way from `start` to `end`) to the `power`. The user's points then change that output: a smooth line (monotone cubic) goes through all of them, never falls and never goes beyond a neighbour | Only the bend, as in the first version: no S-shapes. A cubic over the pressure itself: Soft starts too steeply for it, and the best 4 points we found were still off by 0.03 of full pressure, which shows as a jump | The bend a curve began with stays below its points: from Firm, the line between two points is a little firmer than from Normal | Six points are too few or too many for someone who draws |
| Starting to edit | **No ready-made points.** The line of any feel or older curve stays where it is, and gets a point where it is pressed. The first points move no part of it by more than 0.00001 of full pressure. Where the line is almost level with a neighbour, the point goes to the nearest place on it that has room | Points put on Soft and Firm beforehand: they would use up some of the 6, and follow the line less closely | The page has to say that the line can be dragged | — |
| Places of the points | **Between `start` and `end`,** as parts of that way, so a slider takes them along and they stay valid. Neighbours, and the ends, stay 0.04 of the way apart sideways and 0.001 of full pressure in height | Places in absolute pressure: a slider would run into the points | With the ends close together the points are too, and the mouse can hardly tell them apart. The arrow keys still can | — |
| Soft, Normal and Firm | **The same curve with fixed numbers:** 0 to 1 with the powers 0.55, 1 and 1.8. Their output is exactly what it was | Matching them with a new kind of curve | — | They are tuned by drawing |
| Limits | `start` 0 to 0.25, `end` 0.35 to 1, `power` 0.25 to 4. The ends can't meet, so neither slider pushes the other | Wider ranges | — | First guesses: nobody has drawn with them |
| Too light to draw | **The pen hovers.** The stroke stays open, and touches when it is pressed harder | Ignoring such samples: the pen would freeze, and the watchdog would take it away. Touching with the least pressure: that draws | One stroke can touch more than once, and a press that wavers around `start` breaks the line | Broken lines are seen. A second, lower limit for letting go would mend them, but draws below `start` |
| Custom | **Remembered while another feel is chosen,** so a click on Soft loses no work. "Reset pen settings" forgets it, and dragging the line or a slider while another feel is chosen starts a new one from that feel, in place of the old | Only the curve in use | — | — |
| An older version of the program | It finds `"penFeel":"normal"` and skips `customCurve`, which it doesn't know: Normal, with everything else as chosen. It drops the curve when it saves. The first version with a curve reads `start`, `end` and `power` and skips `points`: the custom curve is then the bend without its points, and the switches stay as chosen. It drops the points when it saves | `"penFeel":"custom"`: it would set the whole file aside and switch the taps and the buttons off. Leaving `power` out of a curve with points would do the same | Points are lost by going back to an older version | — |

## Consequences

- **A light touch is still a touch** for everything but drawing: finger taps are ignored, the watchdog runs, an
  interrupted stroke doesn't go on, and the first sample decides between tip and eraser. It also counts as a touch for
  mirroring's pause (ADR 0016), although Windows sees the pen hover.
- With `start` at 0, as in all three feels, every touch draws, even one that reports no pressure. That is as before.
- **The line through the points is worked out once,** when a curve is made, and never changes afterwards. The pen's path
  only looks up its piece and works out one cubic for each sample: no lock and no allocation.
- **A point added to a line that already has some** moves the rest of it a little: up to 0.03 of full pressure in 2,000
  random tries on Normal with two well-spaced points, usually far less. With points close together or near an end it can
  be visible: in the review's own calculation at most 0.08 on Normal, 0.13 on Firm and 0.16 at a power of 4.
- The line glides (0.2 s) when a button changes it, and the new points fade in with it. Dragging, the keys and the
  sliders move it at once.
- **The dot reads one number** that the pen's path leaves in memory: the Pencil's own pressure, or nothing. No lock, no
  queue. The window reads it about 30 times a second while the page is shown. It isn't written to a file or a log.
- The iPad's web page still sends raw pressure. **Since 2026-12-25 the native app can
  change the pressure before it sends it,** when its user switches "Light touch" or "Steady hand" on
  (0014, "In the native app"). Both are off at first. The PC's curve then works on what arrives, so the two add up; the PC
  can't tell. **That ends for an app that says it applies its own pen feel** (below).

## Pen feel moves to the iPad (decided by the maintainer on 2026-12-25)

**Pen feel leaves the PC entirely.** It belongs beside Light touch and Steady hand, which change the pressure too: one place
decides it, and nothing adds up. It goes in two steps, because the app that is out now still needs the PC's curve.

1. **Now: an app can say that it applies its own pen feel** (`spec-v0.md` §3, `caps` bit 7).
   - The PC then puts no curve on top. A pressure of 0 means "too light to draw", and the pen hovers as it does below `start`.
     Any other pressure touches.
   - The PC tells such an app the curve in use, with its points. **The app doesn't use it** (below). A curve that arrives
     damaged is none, and never costs the session.
   - Without the bit nothing changes, and that includes the Safari page.
2. **Done on 2026-12-28, after the app that has Pen feel was out: the PC's page and its curve go,** and with them what tells the
   app of it. A client without the bit, the Safari page, draws with the raw pressure. The decisions above about the curve,
   its points and the PC's page are history.

**Settled while doing step 2** (by the implementation; the maintainer has not decided these):

- The PC sends no curve. The bytes after `range_timeout_ms` in `HelloAck` are reserved (`spec-v0.md` §3), because apps and
  older PCs still know them. The Swift core still reads them.
- Without the bit the pressure goes through as "Normal" did: every touch draws, also with a pressure of 0.
- "Reset pen settings" is gone with the page.

**The other switches follow the same day** (decided by the maintainer on 2026-12-28): the PC has no drawing settings any more,
and it neither reads nor writes its settings file. An old one stays as it is, with its curve
([0014](0014-tools-on-the-ipad.md), "The switches leave the PC").

**The iPad begins with Normal** (decided on 2026-12-27). Before, the plan was that it takes the PC's curve over, once. No released
build had that. In a try with a real drawing, the PC's own curve made 41 % out of 6 % of the force, and no thin line was possible.
Whoever wants another feel chooses or draws it on the iPad.

| Rejected | Why |
|---|---|
| Taking the PC's curve over | Such a curve would come along, and somebody new to the app would have to find out that a setting on another device made their pen thick |
| Both curves, one after the other | They add up, and nobody can tell which one to change |
| Sending the app's curve to the PC | The PC would have to take a setting from the iPad, and Light touch and Steady hand work on the iPad anyway |

What we gave up:

- The PC keeps no copy of what is chosen on the iPad.
- A curve that somebody made on the PC has to be drawn again on the iPad.
- With an older PC, the new app's feel and the PC's curve still add up. The app does nothing special then, because
  both are released together.
