# Pictures in tiles: what isn't in the protocol yet (proposal)

Status: **Proposed** (2026-12-26), with [ADR 0023](../adr/0023-pictures-in-tiles.md), which has the reasons. The packet format, its checks, its sizes and
its vectors moved into [`spec-v0.md`](spec-v0.md), §5, "Tiles", on 2026-12-27. What is left here moves there with the step that
builds it.

## 1. How many on their way (steps 4 and 5b)

- The PC still has at most 2 packets unanswered, until the measurements ask for more. **The Swift reader still takes 2 too.**
- **A client with the bit takes up to 4.** Up to 2 may have any size, as today. A third or fourth is allowed only if all unanswered ones together, it
  included, have at most 128,000 bytes. **Counted are sealed packets of every kind,** keep-alives too. Both sides use this one rule, so a
  later change needs no new app.
- **The PC may send more than 2 only once it keeps the time and the kind of each** in a queue. Today it knows only the oldest and the
  newest, which is enough for 2 and wrong for 3: an answer could then give the pen back too early.

## 2. The iPad's frames (steps 4 and 7)

A new message in the pen session, client → agent, at most once a second and only while a picture shows:

| Type | Name | Body |
|---|---|---|
| 0x43 | `ScreenFrames` | `frame_us u64` (a moment on the iPad's own clock at which its display changed), `every_us u32` (from one to the next, 4,000 to 50,000) |

The agent brings it to its own clock as it does a pen frame's time. An agent that doesn't know it ignores it (§3 rule 3). **It isn't in
`PictureShown`:** an answer depends on its counter alone, so that the same counter and key can never seal two different answers
(`PictureReader.swift`). A time in there would break that.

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
