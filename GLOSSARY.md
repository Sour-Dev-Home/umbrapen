# Glossary

Terms and units used in code and documents.

## Connection

| Term | Meaning |
|---|---|
| **Waiting for a paired iPad** (`Connection.StartWaiting`, "Connect iPad") | Up to 10 minutes, at the start or when the user asks, in which the port is open for iPads that are already paired. No new one can be paired (ADR 0018). Not the 2 minutes after a lost connection or a pause (ADR 0012) |
| **Back soon** (`ByeReason.BackSoon`, status `back-soon`) | What Umbrapen says to a connected iPad when it quits. The page then keeps its key for up to 10 minutes and goes on trying (ADR 0018); after that its status is `not-back`. Not "ended" (`Finished`), after which the key is gone at once |

## Pen settings

| Term | Meaning |
|---|---|
| **Feel** (`PenFeel`) | Soft, Normal, Firm or Custom: the pressure curve the user chose |
| **Pressure curve** (`PressureCurve`) | Turns the Pencil's pressure into the pen's, 0..1 in and out. Up to its **start** the pen doesn't draw, from its **end** on it gives full pressure, and its **power** bends the line between them (ADR 0017) |
| **Own pen feel** (`HasOwnPenFeel`) | The iPad app changes the pressure itself, so the PC puts no curve on top and a pressure of 0 hovers (ADR 0017) |
| **Curve point** (`CurvePoint`) | One of up to 6 points that the user puts on the pressure curve, which goes smoothly through them. **Along** is its place on the way from start to end, **up** the pressure the pen gives there, both 0..1 |
| **View** (`PenView`) | The part of the main monitor that the iPad covers now. One finger or two move it, up to every edge; the PC decides (ADR 0014). It has a number, which each pen frame names. Older documents also have a "drawing area" that it stayed inside, dropped on 2026-12-23 |
| **Start** (`PenView.Start`) | The view that each session begins with, and that "Recenter" goes back to: the largest part in the middle with the iPad's shape |
| **Move** (`BarButton.move`) | A tool on the native app's bar that stays on: the Pencil or one finger drags the view, and the PC gets nothing of the Pencil (ADR 0014) |
| **Wanted view, shown view** (`WantedView`, `ShownView`) | The messages for it: what the iPad asks for, and what the PC made of it |

## Mirroring

In development builds of the agent only, with a start option ([ADR 0016](docs/adr/0016-live-mirroring.md)).

| Term | Meaning |
|---|---|
| **Mirroring** (`Mirroring`) | The iPad shows the main monitor, or the view's part of it, live, for as long as someone at the PC agreed to |
| **Agreement** (`MirrorAgreement`) | One yes on the PC to mirroring: for one iPad and one monitor, in memory only. It can outlive a connection; each connection is a `Mirroring` with its own keys |
| **Paused** (`MirrorState.Paused`) | Nobody touched the iPad for 10 minutes: nothing is captured or sent, and the iPad is dark. A touch goes on. Not the user's pause of Umbrapen, which ends mirroring |
| **Away** (`MirrorState.Away`) | The iPad's connection is lost, and the agreement waits for it for a minute |
| **Agreed area** (`MirrorScope`) | What a yes on the PC covers: one monitor as it was then, all of it. Any change to it ends mirroring; a moved view doesn't |
| **Source** (`IPictureSource`) | Where the pictures come from: made up (`MadeUpPictures`, `--mirror-test`) or the real screen (`ScreenPictures`, `--mirror-screen`) |
| **Capture** (`ScreenCapture`) | Taking a picture of the real screen, with Windows' Desktop Duplication |
| **Cut** (`MirrorScope.Cut`) | The agreed area in a picture of the monitor. The graphics card copies only that, so the agent never holds the rest of the monitor. A picture shows the view, which is cut out of that |
| **Backdrop** (`Backdrop`) | A small, less sharp picture of the whole agreed area, which the iPad keeps behind the sharp one of the view, so that a moving view uncovers no empty edge. It never counts as "the iPad shows the picture" |
| **Canvas** (`PictureCanvas`) | The lasting picture that the iPad keeps of the view, which a whole picture begins and tiles then change (ADR 0023, not used yet) |
| **Tile, piece** (`TilePiece`, `PictureTiles.Piece`) | A square of the canvas's grid, and a rectangle of whole tiles that is compressed by itself |
| **Loss** (`PictureLoss`) | The source can't read the screen any more. It always ends mirroring; the reason is "unknown" unless it is certain |

## Events and lost strokes

| Term | Meaning |
|---|---|
| **Event log** (`EventLog`) | What happened in the last 7 days, always on, and only on the PC. "Report a problem" shows it. Not the file of `--log-lost-strokes`, which only development builds write ([how](agent/README.md)) |
| **Event** (`LogEvent`) | One kind of thing that can stand in it, from a closed list |
| **Lost stroke** (`StrokeWatch`) | A stroke that arrived at the agent but wasn't drawn from its start. One that was too light to draw, or cut off later, isn't lost |
| **Reason** (`StrokeLoss`) | The first thing that kept its start from being drawn. Not the loss of a picture (`PictureLoss`) |

## Delay

Measured by development builds of the agent only, per pen sample that Windows took. Held in memory, per session, and
shown in the main window. In microseconds in code, in milliseconds on screen.

Read the figures with these limits:

- **Only samples that arrived in time are measured.** A frame older than 250 ms is dropped (spec-v0 §5), so the
  percentiles cover samples that arrived within 250 ms, and transport can't read higher than that. How many were later
  is the "too old" count.
- **Percentiles round up to 0.1 ms,** so a time of 0 can read 0.1. The maximum is exact.
- **The iPad figure can be shortened.** The page replaces a sample time more than 1 s from now with now, and moves a
  time that is earlier than the one before it forward to that one (`web/src/frame/frameBuilder.ts`).

| Term | Meaning |
|---|---|
| **iPad processing** (`Device`, shown as "iPad") | Touch to send, on the client's clock: minus the sample's `dt_us`. That Safari's event time is the time of the touch is [NEEDS VERIFICATION] |
| **Transport** (shown as "Network") | Send to receive: the frame's age when the server takes it, by the clock offset from `Ping` and `Pong`. The offset takes both ways of a ping to be equally long, so the figure can be wrong by half their difference, and can be below zero. It includes the wait for the server's turn |
| **Agent pipeline** (shown as "PC") | Receive to the return of the injection call. Not the time until Windows or a program draws it [NEEDS VERIFICATION: no source for that here] |
| **Total** | The three together |
| **Sample rate** (Hz) | Samples given to Windows a second, leaving out pauses of 100 ms or more between two samples |
| **Inject jitter** | Standard deviation of (time between two injections minus time between the two touches), pauses left out. Samples that arrive in one frame are injected back to back, so bundling them counts as jitter |
| **Repeats** | Frames the page sends to keep a still pen down: one real sample, a `Move` stamped when sent, that leaves the pen as it was. They are injected, and left out of every part, the rate and the jitter |
| **Too old** | Samples of frames outside the age limit, or from before the client's clock was known |
| **Dropped** | Other real samples that arrived and did not move the pen: out of order, sent again, too fast, before the surface was known, or refused by Windows. Frames dropped while paused, while the PC is locked, or before a session, are not counted |
| **Below zero** | Injected samples with a part or the total below zero: clocks that disagree, or a positive `dt_us` |
