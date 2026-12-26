# Would UDP help the pen on bad Wi-Fi?

Measured on 2026-12-26 between two Linux containers, **not on an iPad**. The question comes from
[ADR 0010](../adr/0010-transport-websocket-then-udp-then-usb.md), which also lists what UDP would cost.

## Conclusion

**Don't build UDP yet. First find out whether the real Wi-Fi loses packets or only delays them.**

- **When Wi-Fi only delays, UDP gains nothing.** On a good link, with varying delay, with a stop of 30 to 50 ms every second,
  and with pictures going the other way, TCP and UDP came out alike.
- **When packets are really lost, UDP helps the slowest 1 %, not the usual frame.** At 1 % loss the p99 was 22 ms with TCP and
  3 ms with UDP. The p95 was 3 ms in both, so a p95 alone doesn't show the problem.
- **Heavy loss breaks lines over TCP.** At 3 % loss, and with short holes in which everything is lost, the pen was without news for
  over 100 ms about 7 and 12 times per minute of drawing. The PC then lifts the pen (`spec-v0.md` §4, rule 4). With UDP it
  was 0 and 1.
- **Repeating the last 2 frames keeps the line's shape, not its speed.** It brought back everything at 1 % and 3 % loss. But a
  repeated frame comes with the next one, 17 ms later, and by then that one has moved the pen already.

How sure: high for the first two points, because they follow from how TCP works. Low for the size of the numbers under heavy
loss: they depend on Linux's TCP.

## Results

Each cell is **TCP / UDP / UDP with the last 2 frames again**, times in ms. The full table, with p50, p99.5 and each run's
notes, is [`results-2026-12-26.txt`](../../scripts/dev/bad-wifi/results-2026-12-26.txt).

| Link | p95 | p99 | Worst | Lost for good, % | Over 250 ms, % | Longest gap in a stroke | Gaps over 100 ms, per minute |
|---|---|---|---|---|---|---|---|
| Nothing changed (control) | 0.1 / 0.0 / 0.0 | 0.1 / 0.1 / 0.1 | 20 / 19 / 19 | 0 | 0 | 49 / 49 / 49 | 0 |
| Good: 2 ms, give or take 1 | 3.0 / 3.0 / 3.0 | 3.0 / 3.0 / 3.0 | 21 / 22 / 22 | 0 | 0 | 49 / 47 / 45 | 0 |
| Busy: delay varies, up to 32 ms | 18 / 18 / 18 | 32 / 32 / 32 | 43 / 43 / 43 | 0 | 0 | 53 / 53 / 52 | 0 |
| Stops for 30-50 ms each second | 2.4 / 2.3 / 2.4 | 34 / 35 / 34 | 52 / 52 / 52 | 0 / 0.03 / 0 | 0 | 72 / 71 / 73 | 0 |
| 0.5 % lost | 3.0 / 3.0 / 3.0 | 5.7 / 3.0 / 3.1 | 39 / 35 / 38 | 0 / 0.47 / 0 | 0 | 55 / 51 / 51 | 0 |
| **1 % lost** | 3.0 / 2.9 / 3.0 | **22 / 3.0 / 13** | 653 / 36 / 36 | 0 / 0.99 / 0 | 0.07 / 0 / 0 | 672 / 50 / 50 | 0.8 / 0 / 0 |
| **3 % lost** | 21 / 2.9 / 3.0 | **158 / 3.0 / 19** | 643 / 25 / 36 | 0 / 2.88 / 0 | 0.22 / 0 / 0 | 663 / 52 / 52 | 6.7 / 0 / 0 |
| **All lost for 20-80 ms every 3 s** | 8.9 / 2.1 / 2.1 | **200 / 2.2 / 19** | 254 / 35 / 38 | 0 / 1.75 / 0.69 | 0.03 / 0 / 0 | 268 / 100 / 100 | 11.9 / 1.1 / 1.4 |
| Pictures the other way | 3.0 / 3.0 / 3.0 | 3.1 / 3.1 / 3.1 | 15 / 14 / 14 | 0 | 0 | 30 / 30 / 29 | 0 |
| Pictures, and 1 % lost | 3.0 / 3.0 / 3.0 | 23 / 3.0 / 11 | 234 / 13 / 36 | 0 / 1.00 / 0 | 0 | 247 / 51 / 50 | 0.7 / 0 / 0 |

- **Each figure rests on 37,479 frames, about 10 minutes of drawing:** 4 pens at once, in 5 runs of 45 s. With stops and with holes
  all pens and ways share the same bad moments, so there are far fewer than 10 minutes suggest: 75 holes, 71 of them
  during a stroke of at least one pen.
- **A frame that UDP lost has no delay,** so it is missing from the times; look at the gaps too. Without trouble a gap is 17 ms.
- **How far apart the runs were (p99, TCP):** 21 to 24 at 1 %, 90 to 214 at 3 %, 184 to 215 with holes, 9 to 23 with pictures
  and loss. The worst values are single events.
- **Loss has the same rate for the three ways, but doesn't hit the same packets.** Only stops and holes come at the same moments.
- **UDP's 1.1 and 1.4 gaps with holes sit exactly on the limit:** 5 frames lost in a row make a gap of 100 ms, so chance decides
  whether it counts. A stroke whose end is lost has no last gap here.
- **UDP's 0.03 % with stops are 12 frames that arrived after a newer one,** when several were let go at once. None was dropped.
  Where they changed places wasn't found; netem itself keeps the order
  ([source](../raw-sources/linux-netem-order-and-loss.md)).
- **The PC itself added up to about 20 ms now and then,** to all three alike. A set of 5 runs just before was thrown away because
  its control had gaps over 100 ms (worst 219 ms): something else had disturbed the PC. The rule below was made only after seeing
  that set, and its figures weren't kept. The rule reads the control alone, where the three ways should be equal.

## How it was measured

`bash scripts/dev/bad-wifi/run.sh` does it again in about 10 minutes, with Docker. **If the control row shows gaps over 100 ms,
the PC was busy and the table doesn't count.**

- Two containers on a network of their own share one clock. Linux's `tc netem` spoils both directions, with fixed seeds.
- Each pen sends 60 frames a second with 4 samples: 186 bytes sealed, 194 with the WebSocket's header. Strokes last 1 to 2 s, with
  pauses of 0.3 to 0.8 s, and each stroke's end goes out three times. The content is made up, and nothing is encrypted.
- "Usable" follows `spec-v0.md` §4: newer than the last frame, and at most 250 ms old, counted from the frame's sending.
- The stops are one developer's report about AirDrop's radio ([source](../raw-sources/apple-forum-airdrop-radio-delay.md)).
- The holes go by time. Netem's own bursts (`gemodel`) count packets, so a TCP that waits never gets out of one (same source as above).
- Pictures: 336 KB, 60 a second, at most 2 unanswered, over 200 Mbit/s ([ADR 0016](../adr/0016-live-mirroring.md)). With 1 % loss
  only 22 to 26 a second came through.

## What this can't show

- **How often home Wi-Fi really loses packets.** Links that send again by themselves, as 802.11 does, reduce loss "at the cost of
  increased delay" ([source](../raw-sources/rfc-3819-loss-or-delay.md)). Then the "busy" and "stops" rows are the likely ones,
  where UDP gains nothing. How much loss remains in a home: `[NEEDS VERIFICATION]`.
- **How iPadOS and Windows behave.** On the links with 1 % loss or more, Linux let only 1 to 4 packets be on their way (`cwnd`,
  mostly 2; 10 without loss) and waited at least 204 ms before its last resort (`rto`). That fits the breaks. Whether
  iPadOS does the same: `[NEEDS VERIFICATION]`. From `ss -ti` in seed 1, one entry per pen; the results file has all:

  ```text
  3 % lost: rto:208 cwnd:3 ssthresh:2 retrans:0/41 | rto:208 cwnd:4 ssthresh:2 retrans:0/47 | rto:208 cwnd:2 ssthresh:2 retrans:0/43 | rto:208 cwnd:2 ssthresh:2 retrans:0/39
  ```

- **Shared air.** Here each direction had its own queue. On real Wi-Fi, pictures and pen should have to take turns
  `[NEEDS VERIFICATION]`, so pictures could delay the pen. That would hit UDP too.
- The app's own rule that skips a frame while over 1,200 bytes wait (`PenSession.swift`) wasn't copied.

## What would decide it

**On the maintainer's own iPad and PC, 10 minutes of drawing in each of two places:** near the router, and where the pen feels bad.

1. **The delay table** of a development build of the PC program has the row "Network": from the frame's `sent_us` to the read from
   the socket, with p50, p95, p99 and the longest (`spec-v0.md` §5, "Delay figures"). It can't tell a lost packet from a slow one.
2. **How much the iPad had to send again,** a small addition to a test build of the app: `retransmittedTransportByteCount`
   beside `sentTransportByteCount` ([source](../raw-sources/apple-network-path-report.md)). TCP can also send again what was
   only late, so this is an upper limit. Not tried.

**Proposed limits: build UDP only if, where the pen feels bad, both are true.** They are a judgement, not a result:

- the iPad sent **more than 0.75 %** of its bytes again, and
- "Network" has a **p99 at least 15 ms above its p50.**

In the table above, the row "1 % lost" passes both (1 %, and 20 ms), and "0.5 % lost" fails both (0.5 %, and 4 ms). The rows that
only delay can pass the second, but not the first. A high p99 with little sent again means that the radio is slow: then a
better channel or a cable may help, not UDP. Whether a hand feels 20 ms in 1 frame of 100 wasn't tested.
