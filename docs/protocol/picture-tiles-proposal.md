# Pictures in tiles: what isn't in the protocol yet (proposal)

Status: **Proposed** (2026-12-26), with [ADR 0023](../adr/0023-pictures-in-tiles.md), which has the reasons. The packet format, its checks, its sizes and
its vectors moved into [`spec-v0.md`](spec-v0.md), §5, "Tiles", on 2026-12-27. What is left here moves there with the step that
builds it.

## 1. How many on their way (steps 4 and 5b)

The rule moved into [`spec-v0.md`](spec-v0.md), §5, "Tiles", with step 4: the Swift reader takes up to 4. The PC still sends at most 2,
until the measurements ask for more (step 5b).

## 2. The iPad's frames (step 7)

The message `ScreenFrames` (0x43) moved into [`spec-v0.md`](spec-v0.md), §3, so that the one app build sends it. Left for step 7: the
agent brings its time to its own clock, as it does a pen frame's, and grabs so that the tiles arrive shortly before the display changes.

## 3. Over UDP

**Stays:** the grid, the entries, the pieces, the canvas's number and every check. A piece needs nothing before it, and a tile
of a canvas that isn't there is recognised.

**Would change, all of it around the pieces:**

| What | Why |
|---|---|
| The envelope | "Exactly the next counter" becomes a window, as for the pen. The counter then also says which of two pieces for the same tile is newer |
| Large packets | A datagram of 1,200 bytes leaves about 1,155 for a piece. A tile of 64 pixels is about 1.3 KB with its tables [derived, ADR 0023]. So pieces have to be cut up, or a `kind` 2 leaves the tables out, as RTP does ([source](../raw-sources/jpeg-blocks-tables-and-upsampling.md)) |
| The answer | It has to say which packets came. The PC then sends lost tiles **as they look by then,** never the old packet again |
| The start | A whole picture is hundreds of datagrams. With 1 % loss, over 90 % of such pictures lose at least one [derived]. So whole pictures stay on TCP, or a canvas begins empty and is filled tile by tile |
| Together on the screen | Not promised any more. A stroke could show a gap for one round |

Whole pictures over TCP and tiles over UDP can work side by side with this format: tiles that come before their canvas are dropped,
and the missing answer brings them again.
