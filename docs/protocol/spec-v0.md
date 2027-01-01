# Umbrapen protocol and module contracts, v0

Status: **Accepted as the build target, 2026-12-21**, by the maintainer. v0.x may break between milestones. It freezes as
1.0 when the native app ships (milestone 5). The decision record is [ADR 0003](../adr/0003-contracts-first.md).

This is the target agents build against. A change to anything here is a protocol change: update this file, the test
vectors and every implementation in the same PR.

## 1. Layers

```
iPad (Swift) or Safari page (TypeScript)              Windows agent (C#)
  PenCapture ──samples──▶ Codec.encode                  Transport ──bytes──▶ Session.open ──▶ Codec.decode
              ──bytes──▶ Session.seal ──▶ Transport      ──messages──▶ Watchdog ──▶ Filter
                                                       ──▶ AreaMapper ──▶ PenSink (synthetic pointer | mouse | recording | HID)
```

Each arrow is a seam with a contract test. The codec, filter, mapper and watchdog are **pure** (no I/O, time
from an injected clock), so they run headless on any OS.

## 2. Canonical units (on the wire and in every in-memory sample)

The sender does no PC-specific mapping; it sends what the pen did, in neutral units. All conversion to Windows units
happens once, in the agent, and is tested there.

| Field | Type | Unit, range | iPad source | Safari source |
|---|---|---|---|---|
| `t_us` | u64 | Sender's monotonic clock, µs | `UITouch.timestamp` × 1e6 (seconds since startup) | `PointerEvent.timeStamp` × 1000 |
| `x`, `y` | f32 | 0..1 of the capture surface, origin top-left | location ÷ view bounds | `offsetX/Y` ÷ element size |
| `pressure` | f32 | 0..1; 0 when not in contact | `force` ÷ `maximumPossibleForce` | `pressure` |
| `altitude` | f32 | radians 0..π/2 (0 = flat, π/2 = upright); NaN if unknown | `altitudeAngle` | `altitudeAngle` (Safari iOS 18.2+), else derived from `tiltX/Y` |
| `azimuth` | f32 | radians 0..2π, clockwise from +x; NaN if unknown | `azimuthAngle(in: view)` | `azimuthAngle` (18.2+), else derived |
| `hover_z` | f32 | 0..1 (1 = farthest); NaN when in contact or unsupported | `UIHoverGestureRecognizer.zOffset` (iPadOS 16.1+) | not available (NaN) |
| `phase` | u8 | 0 Hover, 1 Down, 2 Move, 3 Up, 4 Cancel, 5 Leave | touch phase / hover state | pointer event type |
| `flags` | u8 | bit 0 predicted, 1 coalesced, 2 pressure estimated, 3 angles estimated, 4 eraser, 5 barrel | `predictedTouches`, `coalescedTouches`, `estimatedProperties` | `getPredictedEvents`, `getCoalescedEvents` (18.2+, secure context only) |
| `update_index` | u32 | `estimationUpdateIndex`, 0 = none | `estimationUpdateIndex` | 0 |
| `stroke` | u16 | Increments on each Down; wraps | sender | sender |

Sources: `docs/raw-sources/apple-uikit-pencil-input.md`, `docs/raw-sources/web-pointer-webrtc-crypto.md`.
Unknown values use NaN, never a magic number. The decoder rejects NaN where a value is required (`x`, `y`, `pressure`).

## 3. Wire format

Little-endian. Every message starts with an 8-byte header:

| Offset | Field | Type | Notes |
|---|---|---|---|
| 0 | `version` | u8 | Protocol major version (0 until 1.0) |
| 1 | `type` | u8 | Message type, below |
| 2 | `length` | u16 | Total message length including the header, so a receiver can skip unknown tails |
| 4 | `seq` | u32 | Per direction, +1 per message; detects loss and reordering |

| Type | Name | Direction | Body |
|---|---|---|---|
| 0x01 | `Hello` | client → agent | `min_ver u8, max_ver u8, client_kind u8 (1 web, 2 native)`, `caps u16` (hover, angles, coalesced, predicted, estimates, squeeze, double-tap, own pen feel, takes tiles), `surface_w_pt f32, surface_h_pt f32` |
| 0x02 | `HelloAck` | agent → client | `version u8`, `max_rate_hz u16`, `contact_timeout_ms u16`, `range_timeout_ms u16`; after them, reserved: the pressure curve that an older agent appends (see below) |
| 0x03 | `PairingKey` | agent → client | `key_id 16 bytes, key 32 bytes`: the new device key. Only in a session opened with a QR secret (§5) |
| 0x04 | `PairingKeyAck` | client → agent | `key_id 16 bytes`, sent once the client has stored the key |
| 0x05 | `DeviceName` | client → agent | `len u8` (1 to 64), then that many bytes of UTF-8. Only in a pairing session (§5) |
| 0x10 | `PenFrame` | client → agent | `stroke u16, sent_us u64, n_real u8, n_pred u8`, then `n_real + n_pred` samples (§4), real samples oldest first, then predicted, then optionally `view u8` |
| 0x11 | `EstimateUpdate` | client → agent | `update_index u32, pressure f32, altitude f32, azimuth f32` (NaN = unchanged) |
| 0x12 | `ButtonEvent` | client → agent | `t_us u64, kind u8 (1 double-tap, 2 squeeze, 3 two-finger tap, 4 three-finger tap), phase u8` |
| 0x13 | `Diagnostics` | client → agent | The client's own delay figures, 224 bytes (below). Counts and durations only |
| 0x14 | `ToolEvent` | client → agent | `t_us u64, tool u8 (1 undo, 2 redo), phase u8`: a press of a button on the iPad |
| 0x15 | `WantedView` | client → agent | `t_us u64, left f32, top f32, size f32` (20 bytes): the part of the monitor that the fingers ask for (§5, "The view") |
| 0x16 | `ShownView` | agent → client | `number u8, answers u32, monitor_width u16, monitor_height u16`, then `left u16, top u16, right u16, bottom u16` of the area, the same four of the view, and `fingers u8` (bit 0: one finger may move the view; bit 1: two may zoom and move it) (26 bytes): the view that counts now (§5, "The view") |
| 0x17 | `OwnAddress` | agent → client | `address 4 bytes`: the IPv4 address that the PC listens on, the first number first, without the port (§5, "The PC's address") |
| 0x20 | `Ping` | either | `t_send_us u64` |
| 0x21 | `Pong` | either | `t_ping_us u64, t_recv_us u64, t_send_us u64` (clock offset and RTT, NTP-style) |
| 0x30 | `Bye` | either | `reason u8` |
| 0x40 | `MirrorOffer` | agent → client | `mirroring u32, agent_key 32 bytes, client_key 32 bytes` (68 bytes): the start of one mirroring (§5, "Mirroring") |
| 0x41 | `PictureShown` | client → agent | `shown u64`. Only on the picture connection (§5, "Mirroring") |
| 0x42 | `MirrorSignal` | client → agent | `t_us u64, kind u8 (1 touch, 2 stop)`: in the pen session, while a mirroring runs or is paused (§5, "Mirroring") |
| 0x43 | `ScreenFrames` | client → agent | `frame_us u64, every_us u32` (12 bytes): in the pen session, when the client's display changes (below) |

**Sample** (inside `PenFrame`, 34 bytes): `dt_us i32` (relative to the frame's `sent_us`), `x f32, y f32, pressure f32,
altitude f32, azimuth f32, hover_z f32, phase u8, flags u8, update_index u32`.

**Values:**
- `caps` bits, from bit 0: hover, angles, coalesced, predicted, estimates, squeeze, double-tap, own pen feel, takes tiles.
  Only the maintainer's test builds of the app set bit 8 so far (§5, "Tiles").
- **`caps` bit 7, own pen feel:** the client changes the pressure itself before it sends it, and a pressure of 0 is its
  word for "too light to draw" (§4 rule 9, [ADR 0017](../adr/0017-adjustable-pressure-curve.md)). The first `Hello` of a
  session decides it for all of the session. The web page never sets it. No agent puts anything on the pressure any more;
  an older one that knows the bit puts no curve on top either, and one that doesn't know it ignores it and puts its curve on top.
- **The bytes after `range_timeout_ms` in `HelloAck` are reserved.** Until 2026-12-28 the agent told a client with bit 7
  its pressure curve there: `start f32, end f32, power f32, count u8` (0 to 6) and `count` times `along f32, up f32`
  (13 to 61 bytes). An agent sends none now, and nothing else may be appended there under another meaning. An older agent
  still sends it. A client skips it by rule 6, or reads it: the limits were `start` 0 to 0.25, `end` 0.35 to 1, `power`
  0.25 to 4, points from left to right, and neighbours and the corners (0, 0) and (1, 1) at least 0.04 apart in `along`
  and 0.001 in `up` (less 0.00001 for rounding). **A curve that is cut short, holds a NaN, has more than 6 points or
  breaks a limit is no curve,** and the rest of the message counts: this is the one exception to rules 4 and 5 below. The
  Swift core still reads it and tells an app the first `HelloAck`'s of each session; the iPad app doesn't use it.
- `ButtonEvent.phase`: 1 began, 2 ended. Only a squeeze has 1; any other kind with 1 is `OutOfRange`.
- **A `ButtonEvent` names a gesture, never a key or a command.** The agent decides what a gesture does
  ([ADR 0013](../adr/0013-undo-and-redo-by-finger-taps.md)). In a finger tap, `t_us` is when the last finger lifted.
  Finger taps have no `caps` bit, because the agent does nothing with the knowledge.
- **A `ToolEvent` names a tool, never a key** ([ADR 0014](../adr/0014-tools-on-the-ipad.md)). An unknown `tool` or
  `phase` is `OutOfRange`. `phase` is that of `ButtonEvent`: 1 began, 2 ended. Undo and redo are never held, so for them
  only 2 is valid, sent once when the button is lifted, and `t_us` is that moment. Like a tap, it has no `caps` bit.
- **The program id of ADR 0014 isn't in v0,** because undo and redo don't depend on a program. It will be appended as
  `program u8` after `phase` (rule 6 below lets this version ignore it), 0 or absent meaning none. A tool that depends on
  it must get a new `tool` id, so that an agent that doesn't read `program` refuses the whole message.
- **A sample's place in the frame decides whether it is predicted,** not its `flags` bit 0, which a receiver ignores.
- `Bye.reason`: 1 finished, 2 busy, 3 pairing denied, 4 paused, 5 device removed, 6 back soon. A receiver treats any
  other value as 1. **6 is sent only when the agent's program quits,** and only in a pen session
  ([ADR 0018](../adr/0018-waiting-for-a-paired-ipad.md)); in a pairing session it counts as 1. A client that doesn't
  know 6 therefore ends as after 1 and forgets its key.
- **A `PenFrame` holds 1 to 32 samples, at least one of them real.** That keeps a sealed frame under 1,200 bytes, so
  one frame fits in one datagram.
- **`PenFrame.view`** is the number of the view the frame was drawn on, from the last `ShownView`, with or without
  mirroring ([ADR 0016](../adr/0016-live-mirroring.md)). It is one byte after the last sample. A frame that ends at its
  last sample has view 0, which means none; an encoder leaves view 0 out. The agent drops a frame with another number
  than its own view's (§4 rule 10), and so every frame with none.
- **A `WantedView`** has `left` and `top` in fractions of the monitor's width and height. A `size` of 1 is the smallest
  rectangle with the surface's shape that holds the whole monitor, and another `size` is that fraction of it (§5). NaN is `NotANumber`, an infinity `OutOfRange`. Every other value
  is valid, however far outside: the agent takes the nearest view that is allowed.
- **A `ShownView`** counts in pixels of the monitor, from its top left corner; `right` and `bottom` are one past the last
  pixel. `number` isn't 0. The area is what the view may move over. It isn't empty and lies inside the monitor, and the
  view isn't empty and lies inside the area; anything else is `OutOfRange`. **The agent always sends the whole monitor as
  the area:** the user chose a part of it until 2026-12-23. `answers` is the `seq` of the newest `WantedView` of this
  session that the agent looked at, or 0 for none. The other bits of `fingers` are 0, and a reader ignores them.
- **An `OwnAddress`** may hold any 4 bytes: which addresses are acceptable is for the client to say, not for the codec.
- **A `MirrorOffer`'s two keys differ;** equal ones are `OutOfRange`, because both sides would use the same nonces.
- **A `MirrorSignal`** of another `kind` is `OutOfRange`. `t_us` is when the finger or the Pencil went down, or when the
  stop was pressed. It has no `caps` bit, and an agent without mirroring ignores it.
- **A `ScreenFrames`** says when the client's display changes: `frame_us` is one such moment on the client's own clock, up to a few
  changes ahead, and `every_us` the time from one to the next, 4,000 to 50,000. Anything else is `OutOfRange`. The client sends it
  once a second at most, and only while a picture shows and new ones come. It has no `caps` bit. **The agent reads and checks it and
  does nothing with it yet** (step 7 of [ADR 0023](../adr/0023-pictures-in-tiles.md)); it's no touch and no answer. It isn't part of
  `PictureShown`, because an answer depends on its counter alone: the same counter and key must never seal two different ones.

**Diagnostics.** What the client measured about itself since the `Diagnostics` before: never positions, pressure, text
or anything about a single sample. The body is `waited_frames u16, max_queued_bytes u32, untimed_waits u16,
below_zero u16, late_timers u16, max_late_us u32`, then four stages in the order `event`, `build`, `encrypt`, `wait`,
each `max_us u32` and 24 counts of `u16`. Every count, the four `u16` ones included, is at most 15,000;
`max_queued_bytes` at most 16,777,216; every time at most 60,000,000 µs. Anything above is `OutOfRange`.

A stage's counts are a histogram. The upper edges of the first 23 buckets, in µs, are 0, 100, 200, 500, 1,000, 2,000,
3,000, 4,000, 5,000, 6,000, 8,000, 10,000, 12,000, 16,000, 20,000, 25,000, 33,000, 50,000, 75,000, 100,000, 150,000,
250,000 and 500,000; a bucket holds what is above the edge before it, up to its own, and the 24th everything above the
last. A receiver adds the counts of all messages, so a lost one costs only its own figures. See "Delay figures" in §5.

**Decoding rules.** Every decoder applies them in this order and returns the first error. It never throws and never
reads past the input:
1. Fewer than 8 bytes: `TooShort`. A `version` other than 0: `BadVersion`.
2. `length` differs from the number of bytes received: `LengthMismatch`. One datagram or WebSocket message carries one
   message.
3. An unknown `type`: `UnknownType`. The receiver ignores the message and counts it.
4. The body ends before its fields do: `Truncated`. A `PenFrame`'s sample counts are checked before its samples.
5. Then each field in order; the first bad one gives the error. NaN where a value is required: `NotANumber`. Outside
   its range, or infinite: `OutOfRange`.
   That includes unknown values of `client_kind`, `kind` and `phase`, a `min_ver` above `max_ver`, a surface size that
   isn't above 0, an `update_index` of 0 in `EstimateUpdate`, and a sample time (`sent_us + dt_us`) below 0 or above
   the largest u64. Text that isn't valid UTF-8: `InvalidText`. A byte order mark is kept as part of the text.
6. Bytes after the known fields are ignored: minor versions only **append** fields to the end of a body. Unknown bits
   in `caps` and `flags` are kept and ignored.

The upper limits of the angles are the f32 values nearest to π/2 and 2π, and those values are allowed.

An encoder writes NaN as the bytes `00 00 C0 7F`; a decoder accepts every NaN.

## 4. Channel rules (unreliable, unordered transport)

1. **Frames are self-contained.** Each `PenFrame` carries the current phase, so a lost frame costs a few samples, never
   pen state.
2. **Stale frames are dropped.** The agent applies a frame only if `seq` is newer than the last applied (wrap-aware). A
   late frame's real samples may still feed the filter history, but they are never injected out of order.
   A frame dropped by the age limit (§5) feeds nothing.
3. **Terminal phases are repeated.** `Up`, `Cancel` and `Leave` are sent three times, about 8 ms apart. The receiver
   de-duplicates by `(stroke, phase)`. **A different `stroke`, in a frame with a newer `seq`, ends the one before
   it:** the receiver lifts the pen first if it is still down, so a client that starts a new stroke stops repeating the end of the old one. A `Hover` cancels the
   `Leave` copies that are still waiting, and a `Leave` after a later `Hover` counts again, whatever its stroke.
4. **The watchdog lifts the pen.** In contact with no accepted frame for `contact_timeout_ms` (default 100), the
   agent injects Up. In range with no accepted frame for `range_timeout_ms` (default 250), it injects Leave. **This holds even if the network
   dies mid-stroke.** So the client must repeat its last sample while the pen is down and still. Milestone 1 tests
   that a pen held still for 5 seconds isn't lifted. When frames of
   the same stroke arrive again after a gap, the pen touches again: only `Up` or `Cancel` ends a stroke for good. The
   exception is an interruption, when the agent takes the pen away to ask about a pairing: no stroke goes on after it,
   and only a new `Down` touches again.
5. **Predicted samples are never injected as real.** They may drive a prediction step only, and are replaced by the
   next frame.
6. **Estimated values are updated in place.** The agent keeps the last 64 samples by `update_index`. An update that
   arrives after its sample was injected adjusts only what hasn't been injected yet.
7. **A finger tap is sent once, never repeated.** A lost tap costs the user another tap; a repeated one would undo
   twice. The agent acts on it only if its `seq` is newer than that of the last tap (wrap-aware), and only by
   [ADR 0013](../adr/0013-undo-and-redo-by-finger-taps.md): no stroke is open
   (from a `Down` or `Move` the agent follows, interrupted strokes and those before the surface is known too, until `Up`,
   `Cancel`, `Hover`, `Leave` or 250 ms without a frame, and while the pen is in contact or a raise is owed); 100 ms have passed since the newest tap
   received, counted or not, and fewer than 40 counted in 10 s; no modifier key is held; no key release is owed. A tap
   dropped by §5 (age, pause, pairing, lock) is never kept for later, and one dropped while pairing, paused or locked
   doesn't count for the rate limit. The keys are the agent's own: Ctrl+Z and
   Ctrl+Shift+Z.
8. **A `ToolEvent` follows rule 7.** The two rate limits are shared by taps and tools, and the `seq` must be newer than
   that of the last tap or tool ([ADR 0014](../adr/0014-tools-on-the-ipad.md)). The agent has no switch for either: a client
   doesn't send what its user switched off. Agents from before 2026-12-28 had one for each, and never said when it was off.
9. **The pressure reaches Windows as it was sent,** as 1 to 1024
   ([ADR 0017](../adr/0017-adjustable-pressure-curve.md)). Any pressure above 0 is at least 1 of 1024. In a session without
   `caps` bit 7 every `Down` and `Move` touches, also with a pressure of 0, which is 0 of 1024.
   **In a session with bit 7 a touch too light to draw hovers:** a pressure of 0 is what counts as too light. While a
   `Down` or `Move` has it, the pen hovers, and a contact is raised where it last was. The stroke stays open for rules 3, 4
   and 7, and touches as soon as it is pressed harder. So such a client sends more than 0 for every touch that draws (the
   app at least 1/8192), also when it can't measure one.
10. **A frame of another view is dropped.** Its places are other pixels than the user saw there. It moves nothing and
    doesn't count as an accepted frame, so the watchdog (rule 4) lifts a pen that was left touching; for rule 7 its
    touch still counts. A new view lifts the pen, and what the pen does next on the same stroke draws in the new view.
11. **Some touches wait 16 ms.** When a touch may come from another part of a program's window, the agent hovers at its place
    and sends it 16 ms later, with everything that arrived meanwhile right behind it in order. The contact then lasts as
    long as the Pencil's own did, or 16 ms if that was longer: until then its lift waits too. The stroke counts as open
    from the start. What takes the pen away drops such a touch, which never goes out later, and ends such a contact at
    once. When a touch waits, and why: [ADR 0014](../adr/0014-tools-on-the-ipad.md), "The hover before a touch".

## 5. Session and security envelope

Normative requirements. The suite and the reasons are in
[ADR 0011](../adr/0011-security-model-noise-pairing-and-limits.md), the threats in
[`threat-model.md`](../threat-model.md):
- **No message reaches the codec before a completed pairing handshake.** Unauthenticated bytes are dropped by the
  session layer and counted. They are never parsed beyond the envelope header.
- **Pairing uses a secret the PC shows** (a QR code with 256 random bits, also the quantum hedge in [ADR 0007](../adr/0007-crypto-agility-fixed-suites-psk-hedge.md); a typed code only via a PAKE). The QR
  secret never crosses the network. The device key that replaces it does, once, encrypted.
- **Every message is AEAD-sealed** with a per-direction counter nonce. The receiver keeps a 64-message replay window.
  **Forward secrecy** comes from an ephemeral key exchange per session.
- **Revoking a paired device deletes its key and ends its session.** The next handshake from that device fails.

**Suite 1** is `Noise_NNpsk0_25519_ChaChaPoly_SHA256`. The client is the initiator. Every datagram or WebSocket message
starts with a `kind` byte; an unknown kind or a wrong length is dropped and counted.

| Kind | Name | Direction | Layout after `kind` |
|---|---|---|---|
| 0x01 | `HandshakeInit` | client → agent | `suite u8, key_id 16 bytes`, then the first Noise message with an empty payload (48 bytes) |
| 0x02 | `HandshakeReply` | agent → client | `key_id 16 bytes`, then the second Noise message whose payload is `session_id u32` (52 bytes) |
| 0x03 | `Sealed` | either | `session_id u32, counter u64, ciphertext‖tag`; the inner plaintext is a §3 message |
| 0x04 | `Refused` | agent → client | `key_id 16 bytes, reason u8` (1 update required, 2 code already used). Not encrypted; sent only for a `key_id` the agent knows |

- **Sizes:** `HandshakeInit` is exactly 66 bytes, `HandshakeReply` 69 and `Refused` 18. A `Sealed` packet is 37 to
  1,200 bytes, since the message inside has at least its 8-byte header.
- **Prologue:** the ASCII bytes `umbrapen-v0`, then `suite`, then `key_id`, so changing either breaks the handshake.
- **Sealing:** the Noise nonce is `counter`, starting at 0 per direction. The associated data is every byte before the
  ciphertext. A counter is never reused; the session ends before it could wrap. Noise reserves the
  counter 2^64 - 1, so it is never sent or accepted.
- **No fallback:** the client offers its highest suite. If the agent refuses or stays silent, the client tells the user;
  it never retries with a lower one by itself.
  The agent sends `Refused` only to say why; it isn't authenticated, so the client may show it as a hint and does
  nothing else because of it.
- **Replay window:** the receiver first rejects a counter it has already accepted or one more than 63 below the highest
  accepted. **The window moves only after decryption succeeds,** so a forged packet with a huge counter changes
  nothing.

**Handshakes under attack:**
- The agent verifies the first message's tag before it keeps any state for it.
- The client tries each `HandshakeReply` on a copy of its handshake state, so a forged reply doesn't end the handshake.
- A client makes at most one session from a handshake; it drops every later reply to it.
- The client resends the identical `HandshakeInit` every 250 ms for up to 5 s. The agent answers a repeat with the same
  reply and keeps one half-open handshake for it.
- Half-open handshakes last 5 s and are capped at 8 per `key_id`; the oldest goes first. So replays of one device's
  message can't use up another device's places. A real client that is pushed out gets back in by resending, unless an
  attacker cycles through more than 8 captured messages faster than its round trip. That delays a connection; it never
  opens one.

**Session lifetime:**
- **A session becomes active only after its first valid `Sealed` message** from the client (when pairing, only after
  `DeviceName`). Until then it never
  displaces another.
- **One pen session.** A new session from the same `key_id` replaces the old one. A different paired device gets `Bye`
  (busy) until the first disconnects or the user disconnects it. A pairing session is separate: it never takes or
  waits for the pen session, and only one can be open. Showing a new QR code ends an open pairing session and its code.
- **Idle limit:** the agent sends `Ping` every second. Either side ends a session after 3 s without a valid packet,
  even one whose message it can't read. The agent also ends it after 10 s without a usable `Pong` (next rule), so
  someone who holds packets back can't keep it open. A packet that arrives after a limit never revives the session.
- **Age limit:** the agent maps the client's clock to its own from `Ping`/`Pong`. It uses only a `Pong` that arrives
  within 500 ms of its `Ping`, and of those from the last 10 s, the one with the shortest round trip. With none, it has
  no mapping and accepts no input. It drops a `PenFrame` (by `sent_us`), `ButtonEvent` or `ToolEvent` (by `t_us`) more than
  250 ms old. Someone who also delays the `Pong` can shift the mapping by up to 250 ms, so **the real bound is about 500 ms**.
  A dropped frame doesn't feed the watchdog, so late frames can't hold the pen down. Input more than 250 ms in the
  future is dropped too: the client's clock must have jumped.
- **The client sends `Hello` first,** every 250 ms until `HelloAck` arrives, and again when its surface changes size.
  An older `Hello` (by `seq`) doesn't change the size, and a new size raises the pen.
  The agent ignores pen frames until then: the surface's proportions decide the scale. All of the screen region can be
  reached, and the strips of the surface that don't fit count as its edge.
- **Session ids** are chosen by the agent and are unique among its active sessions and half-open handshakes.
- **The agent replies to the address of the last packet that decrypted.** Nothing unauthenticated changes that address.
- **Ending a session waits for a packet that is being handled,** from decryption to injection, and none is handled
  after it. Otherwise a packet opened just before the end could press the pen again after `Lift()`.
- **Every end of a session** (replaced, idle, revoked, paused, `Bye`, or the listener closing) calls `Lift()` first,
  then clears the `seq`, de-duplication, filter and clock state. Keys pressed for a finger tap or a tool are released too, by the
  rules of ADR 0013: a release that Windows didn't take is tried at every tick, and once more at exit.

**Pairing:**
1. The PC shows a QR code holding its address, a random `key_id` and a 256-bit secret. It expires after 2 minutes.
   **In development builds** its text is the address, `#`, and 49 bytes in base64url without padding: the version (1),
   `key_id` and the secret. **In a release** it isn't a web address or any other link, for
   the native app alone (threat 14, ADR 0019); see "The release's pairing code" below.
2. The client runs the handshake with that secret as the PSK. **The first session to become active spends the secret:**
   in one atomic step the agent deletes it and discards every other half-open handshake for that `key_id`. Until the
   2 minutes are over, it answers later attempts with that `key_id` with `Refused` (code already used).
3. The client sends `DeviceName` every 250 ms until the agent answers with `PairingKey` or `Bye`, or the session ends.
   **Only `DeviceName` makes a pairing session active.** The PC then asks **"Allow <name>? Only if your iPad says it is
   waiting for approval."** and waits up to 60 s. The client says it is waiting only once the agent's `Ping` shows the
   session is active; after `Refused` (code already used) it says so and tells the user to choose Deny on the PC. The
   name is untrusted text: it is shown as plain text, with control and direction characters removed.
4. On Allow, the agent sends `PairingKey` with a new random `key_id` and key, every 250 ms for up to 5 s, until
   `PairingKeyAck` arrives. The client stores the key, then answers every copy.
5. The agent saves the device only on the acknowledgement, then ends the session. The client reconnects with the new
   key. If that fails, the user pairs again. Only `Bye` (finished) means that the PC saved the device; closing the
   pairing window before that sends `Bye` (pairing denied).

A second device that had already shaken hands with the same code gets no answer to its `DeviceName`. After 3 s of
silence it starts a new handshake, and the `Refused` it then gets says that the code was used.

**In a pairing session the agent accepts only `DeviceName`, `PairingKeyAck`, `Ping`, `Pong` and `Bye`,** never pen
input. Pairing a device again adds a second entry; the list shows when each was created and last seen, and the user
removes the old one. Revoking discards the device's half-open handshakes too.

**The release's pairing code.** Plain text that only our app understands, not a web address, and the Camera app is tried
before a release shows it (decided by the maintainer, 2026-12-23). The limits on addresses below are proposed. The text is
`UMBRAPEN`, one space, and 55 bytes in base64url without padding (74 characters, 83 in all):

| Offset | Field | Size | Notes |
|---|---|---|---|
| 0 | `version` | u8 | 1 |
| 1 | `key_id` | 16 bytes | |
| 17 | secret | 32 bytes | |
| 49 | address | 4 bytes | IPv4, the first number first: the PC listens on nothing else |
| 53 | `port` | u16 | Little-endian, not 0 |

- **It has no `:`, `/`, `.` or `@`,** so that no part of it, the address included, looks like a link. What the Camera app
  offers for it was tried on 2027-01-01, on a made-up code: it offers to search the web for the whole code
  ([what came out](../release-listener-plan.md#what-step-20-showed)). Such a search would send the secret away, though it
  works once and for 2 minutes only.
- **A reader refuses everything else:** other letters, spaces around it, another version or length, padding, and unused bits
  that aren't 0. Of web addresses it takes only `http://`, an IPv4 address, `:`, the port, `/#` and the 66 characters of a
  development build's code, with each number written the shortest way. In both forms it refuses port 0 and an address that
  starts with 0 or with 224 or more. `vectors/pairing-codes.json` has both forms and what must be refused.
- **Reading isn't connecting:** the app connects to home addresses alone ("The PC's address"). The reader takes the others, so
  that the app can say what is wrong with the code.

**The Safari page** (development only, ADR 0011) takes the QR secret from the URL fragment, which isn't sent to the
server `[NEEDS VERIFICATION: cite RFC 3986 or 9110]`, and clears it from the address bar as soon as its script runs. A new secret in an open page loads the page again first, so that it is the one the agent serves now. It keeps its keys in memory only. `crypto.subtle` is unavailable there
(`web-pointer-webrtc-crypto.md`), so it uses the noble libraries. Built, and tested against a fake agent
(`web/tests/noise.test.ts`, `client.test.ts`) and once by hand with a real iPad (2026-12-22):
- It opens one WebSocket, to its own host on the path `/pen`. Each binary message is one datagram.
- A lost connection is tried again with the device key, after 0.5 s and then ever longer waits, 8 times in all. After
  `Bye` (busy or paused) it doesn't give up: when busy it goes on every 30 s, and when paused it never waits longer than
  2 s between tries, so that it is back soon after the user resumes. After every other `Bye`, except the next one, it
  stops and forgets its keys.
- After `Bye` (back soon) it keeps the device key for at most 10 minutes, and tries again 10 s after each try. The time
  runs from the arrival of that `Bye`, by the page's clock and by the date, whichever moved further, and is checked before
  anything else on waking. Only a session that reached `HelloAck` ends it: until then another `Bye` (back soon) doesn't
  start it again, and `Bye` (busy or paused) doesn't lengthen it. A page that sleeps can wipe its key only when it wakes.
- By the date too, a pen session is over after 3 s without a valid message, so that a `Bye` (back soon) that waited while
  the iPad slept isn't taken for a new one. The page then goes on as after a lost connection.
- It also tries at once when the page becomes visible or the browser fires `online` (that iPadOS fires these events
  here is `[NEEDS VERIFICATION]`). Such a try isn't one of the 8. One that follows another within 1 s is ignored.
- While more than 1,200 bytes wait in the socket it drops pen movement, because late movement is worth nothing. The
  end of a stroke is always sent.
- `HelloAck` doesn't say which `Hello` it answers. That is enough on a WebSocket, which keeps the order; a client on UDP
  could take an old one for the answer to its new size.

**The native app** (`swift/Sources/Umbrapen/Session`, tested against a fake agent, and its main paths
against the real one, `SwiftCoreTests`) stores one pairing: the PC's
address, `key_id` and key. The maintainer decided the points marked **M** on 2026-12-23; the rest is proposed.
- **It remembers one PC (M),** and asks before a new code replaces it. A code of the same PC only gives it a new address ("The
  PC's address").

It does as the page does, except:
- **It stores the key before it sends `PairingKeyAck`.** When storing fails it sends none, and tries again with each copy of
  the key.
- **It never gives up while it is in front (M):** the waits after a lost connection grow from 0.5 s to 30 s and go on.
  After 5 tries without success it says that it can't find the PC. Known cost: someone who watches another network can
  recognise the iPad there by its constant `key_id`.
- **While it can't open any connection with a code,** it goes on for 2 minutes, because the user may still be answering
  iPadOS's question about the local network.
- **Each try has 2 s until a connection opens,** and from then on the handshake's 5 s. A connection that closes and opens again
  doesn't start them over.
- Its time limits use a clock that goes on while the iPad sleeps, so it doesn't look at the date. The times it sends are of
  the clock of the pen's samples.
- A reply that comes after a handshake's 5 s isn't taken. When the user leaves, it sends `Bye` (finished), which also closes
  the question on the PC. **One exception:** an app that is hidden or locked while mirroring drops the connection without a
  `Bye`, because that would end the mirroring ("Going on" below). It keeps the pairing and connects again as usual.
- **After a `Refused` 2 in a pairing, coming to the front or a network that is back starts no new try:** that would lose the
  warning to choose Deny. `Refused` isn't authenticated, so a forged one also makes the app skip that try. The running
  handshake goes on to its 5 s and still takes the PC's real reply.
- It takes a `HelloAck` only with the version it offered.
- **When a key that must go can't be deleted, the app says so** until it is, also after a refused or failed pairing. Only
  the warning to choose Deny, and going on with the other of two keys, come first. The key isn't used meanwhile, but only
  the running app knows that: closed before then, it uses the key again at its next start.
- It takes no new key whose `key_id` is that of the earlier pairing: ids are sent in the clear, so a false PC could name one.
- It sends each `PenFrame` with the number of the last `ShownView` of the same pen session, and 0 before the first.

| `Bye` | In the pen session | The stored key |
|---|---|---|
| 1 finished, 3 pairing denied, and every unknown reason | Says that the PC closed the connection, and tries every 30 s. The agent sends 1 whenever its port closes, except where §6 says that it sends none, and the port can open again at any time | Stays |
| 2 busy | Tries after ever longer waits, up to 30 s | Stays |
| 4 paused | Tries after at most 2 s | Stays |
| 5 device removed | Stops, or goes on with the other one of two stored keys (proposed) | **This session's key is deleted.** If that fails, the app says so, doesn't use it, and tries again every second |
| 6 back soon | Tries 10 s after each try. After 10 minutes without a session that worked, it goes on as after a lost connection | Stays |

In a pairing session, 1, 6 and every unknown reason after the key was stored mean that the PC saved the device: the app
connects with the new key. After 2, 3, 4 or 5, and after any `Bye` without a stored key, the pairing has failed: the new
key is deleted and the app goes back to the earlier pairing (M). When the connection breaks off instead, nobody knows
whether the PC saved the device, so the new key stays and is tried.

**Two stored pairings** (proposed). A new pairing is stored beside the earlier one, in one step, as "unproven": the app can be
killed before the PC has its `PairingKeyAck`. A third pairing takes the place of the unproven one, unless that is the only
one.
- **Which is tried:** the new one first. After each handshake without a valid reply in its 5 s the other one is next, in
  turn, with the usual waits between tries.
- **The new one alone stays** after `Bye` 1, 6 or an unknown reason in its pairing session, or after a `HelloAck` in a pen
  session opened with it.
- **The earlier one alone stays** after `Bye` 2 to 5 in the pairing session, or after a `HelloAck` in a pen session opened
  with it, if the new one has the same address, never had a valid reply, and was silent in two tries. Otherwise both stay.
- **A try is silent** when its handshake was sent for at least 2 s on one open connection, without a valid reply or a
  `Refused`. **It counts only when the next try with the earlier key reaches a `HelloAck`.** When that one gets no valid
  reply either, it is forgotten: the PC answered nobody. So at most one counts for each `HelloAck`.
- **A try at another address than the stored one never counts as silent,** and the one before an address changes is forgotten.
- **When the PC has another address, both keys get it if they had the same one before.** Otherwise only the answered one: the rule
  above needs the same address, so the dead one would stay for ever if it were left behind.
- That the new key once had a valid reply is stored with it at once, and the number of silent tries at that `HelloAck`, so
  that both hold after a restart.
- **`Bye` 5 in a pen session deletes that session's key alone,** because the PC sends it for one `key_id`. The app goes on
  with the other one. When none is in memory it reads the storage once more first, because that may have failed before.
  When it still can't, it looks again once the removed key is deleted, and says "removed" only when none is left. It
  doesn't connect by itself then if the user has left the app, or removed the PC, in between.
  **When the user removes the PC, both go.**
- **Silence, a `Refused` or any other unauthenticated packet alone deletes neither.** But a `HelloAck` with the earlier key
  proves only that its sender is the PC, **or whoever holds the earlier key.** Such a person can hold back the new key's
  packets, answer the earlier one, and so make the app drop the new key and stay with them. **After a suspected theft,
  remove the PC in the app before pairing again.**
- **A paused PC answers nothing,** which looks the same as not knowing the key. One pause, however long, makes one try count
  at most. Two can still cost a new key that the PC saved, when each ends between a try with the new key and the next one
  with the earlier key. The app then goes on with the earlier one, which the PC has just accepted.
- **This fits one stored PC only:** the same address isn't always the same PC. With several, a pairing needs a mark of its PC.
- When storing the outcome of a `HelloAck` or a `Bye` 1 fails, both stay, and the next `HelloAck` settles it. A key that was
  refused or removed is owed to go, as above.

**Delay figures** (development builds only; a release measures and shows nothing). The agent takes `Diagnostics` only
from the open pen session, adds it to its figures where it measures, and otherwise ignores it. It never moves the pen
or feeds the watchdog, and none is taken in a pairing session or while one is open. A client that never sends it works
the same; its stages stay empty. The page sends it about once a second, only when its socket holds nothing back.

| Stage | Measured by | From, to | What it can't see |
|---|---|---|---|
| Pencil to page | page | `PointerEvent.timeStamp` to the handler's start | the time from the touch to that stamp; only as fine as `performance.now()` [NEEDS VERIFICATION: Safari's steps, and that both have the same zero] |
| Page: build frame | page | handler's start to the finished `PenFrame` | the same |
| Page: encrypt and send | page | finished frame to the return of `WebSocket.send` | the same |
| Waiting to send | page | a frame handed over while `bufferedAmount` is above 0, until what was sent up to its end has left that count; looked at every 4 ms | **the operating system's own buffers**, and Wi-Fi's; an estimate, late by up to a timer step or more [NEEDS VERIFICATION: how Safari updates `bufferedAmount`] |
| Network | agent | the frame's `sent_us` to the socket read | it rests on the clock estimate, so it can be wrong by half the difference of the ping's two ways; the agent shows half the round trip as the bound. It holds the two stages above that follow `sent_us` |
| PC: checks | agent | socket read to the pen's code (decrypt, decode, limits, the pen's own lock), less the next | what Windows held before the read |
| PC: waiting | agent | the wait for the session server's lock | |
| Windows | agent | the calls into the injection API for the sample | what Windows and the program drawn in do after the call returns |
| Total | agent | `sample time` to the return of the injection call | as Network; it is measured per sample, so the stages don't add up to it |
| Total, newest points | agent | the same, only for the last real sample of each frame, when Windows took it | as Total. The older samples of a frame waited on the client for the newest, so they make Total longer without the line lying further behind the pen |

Only frames made by a pen event are timed by the page. When frames waited, the agent shows Network less the waiting,
each percentile less the other's: the client doesn't say which frame waited, so this is approximate. Both sides also
count their pauses: the agent the .NET garbage collector's, the page gaps of 20 ms or more in its 4 ms timer (Safari has
no `longtask` observer [NEEDS VERIFICATION]).

**Known limit:** `key_id` is sent in the clear and stays the same, so someone on the network can recognise a device
between sessions.

### The PC's address

A device in between can pass every packet on to the real PC. It can't read or change one, so the PC says inside the session
which address it listens on, and the app can see that it is using another one
([`find-the-pc-again.md`](../find-the-pc-again.md)).

- **The agent sends an `OwnAddress` right before every `HelloAck`** that answers a `Hello` with `client_kind` 2 (native),
  repeated ones too, with nothing between the two. Never to the web page, and never in a pairing session. On a stalled
  connection, a full queue can drop either one, so an answer can come without its statement.
- **A missing statement proves nothing by itself:** a device in between can drop the packet, and an older agent sends none.
  Protection begins when the app refuses an answer without it.
- **It is the address that the listener is bound to,** also with a second adapter or a VPN, and never one that a request
  named. When the agent doesn't know it, or listens on IPv6, it sends none, and everything else goes on as usual.
- **It is in no log, event, problem report or error text.**
- A client that doesn't know the message ignores it (§3, rule 3). The web page does.

**What the native app does with it** (`ClientSession`, proposed):

- **Each `HelloAck` needs an `OwnAddress` of its own before it, with the address that this session runs at.** Otherwise the app
  drops the connection without a `Bye`, as when it breaks. Before the first one that has it, the app sends only `Hello`, `Pong`
  and `Bye`, takes no `MirrorOffer`, doesn't say "connected" and replaces no stored address.
- **The PC has 5 s for it,** from the first `Hello` on.
- **It counts as no answer:** the waits between tries go on growing. So they also do when a session breaks this rule within 30 s
  after it began to work: a connection that is always too slow would otherwise start a session every half second.
- **When the PC stated another address, the next try goes there, once,** after the usual wait and with the same key. What is
  stated there leads no further. After it the app is back at the address before, and a new statement there counts again.
- **An address that met the rule is stored in place of the old one.** When storing fails, the pen works, and the next `HelloAck`
  tries again.
- **Only 10.x, 172.16 to 172.31 and 192.168.x with port 47810** (`AllowedAddresses`), checked before each connection. A code with
  another address starts nothing, and a stated one isn't tried. A stored one keeps its key and asks for a scan.

**A paired iPad scans a code** (`ClientSession.scan`, proposed). It tries its stored key at the code's address. The code's secret
isn't used, and no `DeviceName` goes out.

- **The rule above is met:** the address is stored and the secret dropped.
- **No answer to any stored key on an open connection:** the app stops and asks whether to pair. Two keys are tried right after
  each other. A yes pairs with the same code, unless its 2 minutes, counted from the scan, are over. When a `Refused` said
  "update required", the question comes all the same and the app is told of the hint. It isn't authenticated, so it only adds words.
- **No connection opens:** it goes on for the code's 2 minutes, then goes back to the stored address. The same when a key was
  answered but the address not confirmed. No question in either case.
- **The PC says goodbye,** such as "busy": it goes on trying there, also after the 2 minutes, for as long as every try ends with a
  goodbye. After one that doesn't, it is as with no connection: a device in between may have passed on a single "busy".

### The view

The view is the part of the main monitor that the iPad covers
([ADR 0014](../adr/0014-tools-on-the-ipad.md), "The view: any part of the screen"). It works with and without mirroring.

- **Its size.** Let `shape` be the surface's width / height, divided by the monitor's width / height. A view of size `s`
  is `min(1, s × max(1, shape))` of the monitor's width and `min(1, s × max(1, 1/shape))` of its height. So size 1 is the
  whole monitor, with empty strips on the surface unless the shapes are the same, and up to size `min(shape, 1/shape)`
  the view fills the surface.
- **The start** is the view of size `min(shape, 1/shape)` in the middle of the monitor: the largest that fills the
  surface. Each session begins there.
- **The agent decides.** The view lies on the monitor and its size is from 0.1 to 1. The size is brought into range
  first, then the place, so a view pushed past an edge keeps its size. A wish that comes within a pixel of the start, in
  place and size, is the start.
- **The client asks with a `WantedView`,** always for a whole view and never for a change. The agent takes one only in an
  acknowledged pen session, not paused, locked or asking a question, if its `t_us` is within ±250 ms by the mapped clock,
  its `seq` is newer than the last one looked at, and the rate allows: 40 a second, with a burst of 10, shared by all
  sessions. **Such a wish is always answered with a `ShownView`,** also when nothing changed. One that isn't taken
  isn't answered. With a stroke open (as in §4 rule 7) the view stays as it is.
- **`fingers` says what the PC allows:** whether one finger may move the view and whether two may zoom and move it. **An
  agent since 2026-12-28 always sends both bits,** because its switches are gone (ADR 0014, "The switches leave the PC").
  Older agents have them, so a client still obeys `fingers` and tells its user what is turned off on the PC. It keeps
  the two apart: **a wish doesn't say how many fingers asked, so the agent can't.** With neither bit set, such an agent
  takes no wish, and its view goes back to the start, after an open stroke.
- **The agent also sends a `ShownView`** after each `Hello`, before the `HelloAck`, and when the view changed for
  another reason. Older agents also send one when a switch changed. When the PC's main monitor changes its size or place, the
  view goes back to the start on it, with a new number and the new `monitor_width` and `monitor_height`. When a fresh frame names another view, the agent
  sends the present one again, at most every 100 ms: the message before may be lost, and the pen would stay silent.
- **Each view has a number,** 1 to 255, then 1 again. It changes with the part and the surface, not with `fingers` alone,
  and goes on counting in the next session. On a new surface the start becomes that surface's start, the whole monitor
  stays whole, and any other view keeps its middle and its scale as far as the monitor's edges allow. The view is never
  saved, and a `WantedView` isn't a touch for the pause of mirroring.
- **The client** may show the wished view at once, but its pen frames name the agent's last `ShownView`. It sends at most
  30 wishes a second, one unanswered at a time (for 250 ms at most), and none while its socket holds something back, so
  that the pen goes first. It holds back the wishes of a gesture for its first 100 ms, and drops them if the Pencil touches
  meanwhile. After a fast swipe it may let the view glide on for a moment. It then asks once, at the lift or when those
  100 ms are over, for the place where the glide will come to rest, and for another only when a finger stops it on the way,
  again 100 ms later. Without an answer for a second after the gesture and its glide it shows the agent's view again.
- **Places:** the client maps the view to its surface as the agent does: as large as it fits, in the middle. A picture
  (below) lies where its own part of the monitor lies in the view that shows now, whichever view it was made for;
  nothing shows outside the view. `views.json` holds both sides to under one pixel of the monitor (§9).

### Mirroring

The wire format of [ADR 0016](../adr/0016-live-mirroring.md). **Built so far (step 4): in development builds, behind
a start option of the agent: `--mirror-test` for made-up pictures, `--mirror-screen` for the real screen, run by the
maintainer once on 2026-12-23, who reports that mirroring works** ([the later steps by hand](../release-listener-plan.md#what-step-20-showed)). A release
asks the question without an option, and has the same `/mirror` for the real screen (since 2026-12-29).
A `PictureShown` that arrives in a pen session, and a `MirrorOffer`
that reaches the agent, are dropped, like a message that can't be read. The agreement, the limits in time and every end
of a mirroring are in the ADR.

**What is built of the connection** (`Mirroring`, `MirrorSocket`, the page's worker):
- The agent makes its first offer **only after a yes to its question on the PC,** after its sign was drawn
  there, to the pen session that was open when it asked, after that session's `Hello`, and only while the pen may draw
  and no code or pairing is open. **No message asks for an offer or answers the question.** While the question
  is open, for a minute at most, the pen is lifted and its input dropped. For the offers after a lost connection see
  "Going on" below.
- `/mirror` on the listener's own port, with the checks of `/pen`, answers 404 unless an offer waits for its
  connection, the request comes from the address that the pen session's last valid packet came from, and the last
  finished check of the port (§6) is at most 5 s old. So a client opens it over the same network as the pen's
  connection. The last of the three also holds when the first packet arrives. A connection's first packet is charged to the budgets of the unproven; one that isn't accepted, or none
  within the proof time (§6), closes it. An offer that nobody takes ends after 10 s.
- **At most 2 packets are on their way,** keep-alives included; pictures at most 60 a second; a keep-alive after 1 s
  without a packet. `shown` must be 0 and then exactly one higher each time, never above what was sent; anything else
  ends the mirroring for good. 3 s with a packet unanswered count as a lost connection.
- **The backdrop** is a picture with `view` 0 that shows the whole monitor, less sharp (at most 960 pixels on its longer
  side). The agent sends one after the first picture of a view that is only a part of the monitor, and a newer one when
  the monitor changed, **also outside the view:** at most every 500 ms, and only when the view has nothing new and
  nothing is unanswered, and not while the pen touches or within a second after it. It counts in the limits above. No
  other picture has `view` 0: without a known view the agent sends none. The client keeps the newest one behind the last picture of the
  view, places it by its edges, answers it like any picture and wipes both together. **It isn't "a picture" in the rules
  below:** its answer doesn't end a pause's or a loss's hold on the pen, and the client draws none before a picture of
  the view. Without a view the client doesn't show it.
- **Pause:** after 10 minutes without a touch the agent captures nothing, sends "paused" (below) at once and then every
  second, and neither pictures nor keep-alives. The client wipes the last picture, doesn't only cover it, and only
  then answers. **A touch in the next 10 minutes goes on** on the same connection; after them it ends. A touch is a fresh
  `MirrorSignal` of kind 1, which the client sends for each finger or Pencil that goes down on its surface or bar, or a
  fresh `PenFrame` with a real sample that is `Down`, that the agent followed and that Windows took. Hovering, a contact
  that rests, a `ToolEvent`, pongs and answers aren't. The agent alone counts the time.
- **The touch that ends the pause does nothing else.** From the pause until the client has answered a picture sealed after
  that touch, the agent drops all pen input, taps, `ToolEvent`s and `WantedView`s, and the rest of a stroke that began
  meanwhile. **One exception:** a touch from before the client answered "paused" began while a picture still showed, so
  its stroke counts. The client also keeps contacts that begin while it is dark for itself.
- **Going on:** when the pen session is lost (silent for 3 s, or replaced by a new one of the same `key_id`), or the picture
  connection alone, the agent goes on for a minute. As soon as the same `key_id` has a session that said `Hello`, it
  sends a **new offer,** with a new number and new keys, at most one a second. It first waits until the lost picture
  connection no longer counts among those of its address (§6), for 3 s at most, so that the client's next one isn't
  refused for lack of a place. Only a connection that took an offer is waited for. The minute ends when the client has answered
  a picture or "paused"; a new session or an accepted offer alone doesn't stop it or start it again, and no connection
  counts as a touch. Until that answer, or the end, the agent also drops all pen input, taps, `ToolEvent`s and
  `WantedView`s. A mirroring that never showed a picture doesn't go on. **A page that is hidden** wipes the picture and
  closes the picture connection without a `MirrorSignal` 2, so this minute runs. It opens no picture connection while hidden, and
  may keep the newest offer for when it shows again, for the offer's 10 s at most. **The native app, hidden or
  locked,** drops the pen session too, without a `Bye`, and gets a new offer when it is back. **When a new session replaces one that wasn't
  over,** the agent sends the old one a last `Ping` and offers nothing for a second. A `Pong` to that ping shows a
  second client with the same key, and ends the mirroring for good; so does a third session within that second.
  Nothing else from the old session counts or is used.
- **No picture after a touch:** if the client hasn't answered a picture sealed after the touch that ended a pause within
  3 s of that touch, or of the picture connection's first packet if that came later, that connection counts as lost.
- **It ends for good** with a `Bye` in either direction, with a pause, a removed device, a new pairing code, a withheld
  pen, a session of another device and a closed listener, when the user stops it on either side, and when the agent's
  own tick stops for over a second, also while it is paused or the client is away. The client sends `MirrorSignal` 2 to
  stop, at any age, and again in its next session, because the one before may be lost; for 2 s after sending it, it
  takes no offer. The keys are cleared at the end of each connection.

**The offer.** For each start the agent picks a new mirroring number and two new random keys, one per direction, and
sends them in `MirrorOffer`, only inside the open pen session. The keys are never logged or stored, and no error or
text form of a value shows them. (In the page, a received offer's keys can be read but aren't enumerable, so JSON and a
copy leave them out; a browser's developer tools can still unfold them.) Each side makes one picture channel per offer:
a second would start the counters at 0 again with the same key.

**The packets** of the picture connection, one per binary WebSocket message, in both directions:

| Kind | Name | Layout after `kind` |
|---|---|---|
| 0x05 | `SealedPicture` | `mirroring u32, counter u64, ciphertext‖tag` |

- **Sizes:** from the agent 30 to 1,000,000 bytes (1 to 999,971 bytes inside); from the client 30 to 1,200 bytes (1 to
  1,171 inside). Anything else is refused by its size, before anything is decrypted or reserved for it.
- **Sealing:** ChaCha20-Poly1305 with that direction's key and the nonce of a `Sealed` packet made from `counter`. The
  associated data is every byte before the ciphertext: the kind, the mirroring number and the counter.
- **Counters** start at 0 per direction, and each packet's is **exactly the one after the last.** The counter
  2^64 - 1 is never sent or accepted. There is no replay window.
- **Refusing:** an altered, repeated, skipped or reordered packet, one of another mirroring, kind or size, closes the
  connection, and after a first packet was taken no later one is taken. Before that, a refused packet changes nothing
  and closes only the connection it came on, so a stranger can't spend the offer.
- **Binding (the agent enforces this):** the first accepted packet binds the picture channel to the
  connection it came on. Every later connection is closed without any of its bytes reaching the channel.
- **A dropped connection:** a client whose connection drops before its first packet is answered needs a **new offer**,
  with new keys. It never sends counter 0 twice with different content, which would reuse a nonce. The agent sends a new
  one by itself only as in "Going on" above, for what someone at the PC agreed to.
- **Content that can't be decoded,** in a packet that was taken: the receiver closes the connection and doesn't answer.
- A session's channel drops kind 0x05, and a picture channel takes no other kind.

**Inside the client's packets** is one §3 message, a `PictureShown`. `shown` is how many of the agent's packets the
client has dealt with. Its first, 0, opens the connection; then it sends one for each packet of the agent, picture,
keep-alive or "paused", each one higher.

**Inside the agent's packets** is not a §3 message, whose `length` is too small for a picture, but one of:

| `type` | Content | Layout |
|---|---|---|
| 1 | A picture | `type u8, header_length u8, view u8, width u16, height u16, left f32, top f32, right f32, bottom f32`, then the JPEG (at least 1 byte) |
| 2 | Keep-alive | `type u8`, nothing after it |
| 3 | Paused | `type u8`, nothing after it. The client wipes the last picture, then answers |
| 4 | Tiles | See "Tiles" below. Only for a client with `caps` bit 8 |

- `header_length` counts the header's bytes from `type`: 23 as written here. A newer minor version appends fields and
  sends a larger number; the receiver ignores the extra bytes, as with a message's (§3), and the JPEG starts after them.
- `width` and `height` are the picture's size in pixels, 1 to 1,920 each. `left`, `top`, `right` and `bottom` are the
  edges of the part of the monitor it shows, in fractions of the monitor: `0 <= left < right <= 1` and
  `0 <= top < bottom <= 1`. They are edges, not a width and height, because a rounded `left + width` can pass 1.
  `view` is the number of the view it was made for, or 0 for a backdrop, which is made for none. The edges place it, so a
  client needs the number only to tell the two apart.
- **A `type` not in the table** is one of a newer minor version. The client counts it as handled, so it answers it with
  a `PictureShown` like any other packet, does nothing else with it and keeps the connection.
- A decoder checks, in order: nothing at all is `TooShort`; more than 999,971 bytes `OutOfRange`; another `type` is
  then accepted as above; a keep-alive or "paused" with more bytes is `LengthMismatch`; a picture of 23 bytes or fewer `Truncated`;
  a `header_length` under 23 or over the packet's length `LengthMismatch`; one that leaves no byte of JPEG `Truncated`;
  then `width` and `height` (`OutOfRange`), NaN in the area (`NotANumber`) and the area (`OutOfRange`). The JPEG isn't
  looked at here: whoever decodes it must not trust its own size to match. The page reads the size in the JPEG's frame
  header first, and closes the connection when there is none or it differs from `width` and `height`. The native app does
  too, and takes only a baseline JPEG (frame header 0xC0) that ends with its end marker, `FF D9`: the one kind that the agent
  makes.

### Tiles

**Only the maintainer's test builds of the app take it so far.** The agent sends this to a client that says it takes tiles, by `caps` bit 8
([ADR 0023](../adr/0023-pictures-in-tiles.md), steps 3 and 4), in a development build and, since 2026-12-29, in a release too. Step 4's
checks by hand were fine on 2026-12-29 with a development build, and are repeated with a release before anyone gets one (0023,
"Before any release has tiles"). Until an app with it is in use by others, it may change.

The *canvas* is the lasting picture that the client keeps of a view. A *tile* is a square of its grid. A *piece* is a rectangle of
whole tiles, compressed by itself. A *whole picture* is a type 1 with a `view` that isn't 0.

- **`caps` bit 8, takes tiles.** The first `Hello` of a session decides for all of the session, as with bit 7. **Only a client
  with the bit gets type 4, the longer header below and padding.** Any other would answer a type 4 and show nothing, and the agent would
  take an old picture for the present one. An agent that doesn't know the bit sends whole pictures as above.

**The longer header of type 1:** `header_length` is 30, and after `bottom` come

| Offset | Field | Meaning |
|---|---|---|
| 23 | `canvas u16` | The canvas that this whole picture begins: 1 to 65,535, then 1 again. 0: no tiles follow it |
| 25 | `tile u8` | The side of a tile in units of 16 pixels, 2 to 8. Means nothing when `canvas` is 0 |
| 26 | `jpeg_length u32` | The JPEG's bytes. What follows them is padding. 0: the JPEG goes to the end |

- A `header_length` from 23 to 29 is read as 23, and what is past 30 is ignored. After the checks above: a `canvas` with `view` 0, or
  with a `tile` outside 2 to 8, is `OutOfRange`; then a `jpeg_length` past the packet's end is `Truncated`.
- The canvas has the picture's size, part of the monitor and view. The grid begins at its top left corner, with
  `ceil(width / side)` columns and `ceil(height / side)` rows, 60 each at most. The last column and row may be cut off.
- **Every whole picture replaces the canvas,** also one with `canvas` 0, which leaves none. "Paused" and the end of the connection
  remove it. A backdrop and a keep-alive leave it as it is.

**Type 4, tiles:** `type u8, header_length u8, view u8, canvas u16, count u8, entry_length u8` (7 bytes), then `count` entries of
`kind u8, column u8, row u8, columns u8, rows u8, length u32` (9 bytes), then the pieces' data in the same order, then padding.

- `header_length` and `entry_length` are 7 and 9 as written here. Larger ones are a newer minor version's, and their extra bytes are
  ignored.
- `view` and `canvas` are those of the canvas. `count` is 0 to 32. `kind` is 1, a JPEG. **A new `kind` needs a new `caps` bit,**
  because a client that can't show a piece can't leave it out.
- `column` and `row` are the piece's top left tile, `columns` and `rows` how many tiles it covers, and `length` its bytes. Each JPEG is
  as large as its piece, less what the canvas's edge cuts off.
- **A piece needs nothing from an earlier one,** and pieces never overlap, so their order means nothing.
- **`count` 0** says nothing about the screen. To the agent it is a keep-alive in every way. It needs no canvas, and its `view` and
  `canvas` mean nothing.
- **The answer** covers the whole packet. It goes out once all pieces were painted without an error and shown together; if that fails, the
  client wipes and closes. **For `count` 0 it goes out after as long as pieces in an 8,000-byte packet took lately,** so that its time
  hardly tells that the packet was empty, or at once while there is no canvas. An answer to pieces never waits for that (ADR 0023,
  "Step 4 as written").
- **No answer to a type 4 ends a hold of the pen** after a pause or a loss, whatever its `count`: only that to a whole picture does.

**A decoder checks,** before it reserves memory for the data or decodes anything, in this order. Sums are made in at least 32 bits,
those of lengths in 64: in a byte, 255 + 255 would stop a Swift program or come to 254 in C#.
1. Fewer than 7 bytes: `Truncated`. A `header_length` under 7 or over the packet's length, or an `entry_length` under 9:
   `LengthMismatch`. A `count` over 32: `OutOfRange`.
2. Entries that don't fit in the packet: `Truncated`. A `view` or `canvas` of 0 with a `count` above 0: `OutOfRange`.
3. In each entry another `kind`, a `columns`, `rows` or `length` of 0, or a `column + columns` or `row + rows` over 60: `OutOfRange`.
4. Lengths that together pass the packet's end: `Truncated`.

**Whoever keeps the canvas then checks,** and closes the connection otherwise: there is a canvas with this number and view, each
piece lies in its grid, no tile is covered twice, and each JPEG is baseline, gives itself exactly its piece's size before its first scan and
ends with `FF D9`. What follows the start of the first scan isn't searched, so the size is compared once more after decoding. **If one
piece fails, none is shown.**

**The agent checks before it seals a type 4:** its canvas's header still lies in the agreed area, the canvas belongs to the present view,
and the last look at the monitor and the lock (ADR 0016) comes after the pieces are made. A type 4 names no area itself, so nothing else
would notice. If one fails, it isn't sent, and the next picture is a whole one or none.

**On their way.** The agent still has at most 2 packets unanswered. **A client with the bit takes up to 4:** 2 of any size, and a third or
fourth only if all unanswered ones together, it included, have at most 128,000 bytes. Sealed packets of every kind count, keep-alives too.
More closes the connection. The Swift reader takes as many from any agent, whether or not the app has said the bit. The agent may use this only once it keeps the time and the kind of each packet; today it knows only the oldest
and the newest, and an answer could then give the pen back too early.

**Sizes** (decided on 2026-12-27). Each type 1 and 4 to a client with the bit is padded inside the seal. As sealed, it has
8,000, 16,000, 32,000 or 64,000 bytes, a multiple of 64,000 up to 960,000, or exactly 1,000,000. Keep-alives and "paused" aren't
padded. A packet of the later sharpening always has 64,000. **Padding is zeros,** written anew for each packet. The receiver doesn't
look at it.

## 6. Agent-side seams (C#)

```csharp
public enum DecodeError { None, TooShort, BadVersion, LengthMismatch, UnknownType, Truncated, NotANumber, OutOfRange, InvalidText }

public static class Codec                       // pure; TryDecode never throws on any input (fuzzed)
{
    public static bool TryDecode(ReadOnlySpan<byte> src, out Message? msg, out DecodeError error);
    public static int Encode(Message msg, Span<byte> dst);   // returns bytes written; throws on a wrong size, count or time offset; doesn't check values
}

public interface IClock { long NowMicros { get; } }

public interface IPenFilter  { PenSample Apply(in PenSample s); void Reset(); }   // One Euro, pure
public sealed class AreaMapper { public (int X, int Y) Map(float x, float y); }   // 0..1 → virtual-screen px, same scale both ways

public readonly record struct PenState(
    int X, int Y,                  // virtual-screen pixels, clamped to the mapped region
    uint Pressure,                 // 0..1024 (POINTER_PEN_INFO)
    int TiltXDeg, int TiltYDeg,    // -90..+90 degrees, + = right / toward the user
    PenContact Contact,            // OutOfRange | Hover | Contact
    PenButtons Buttons);           // None | Barrel | Eraser

public interface IPenSink : IDisposable          // SyntheticPointerSink, MouseSink, RecordingSink, HidSink (later)
{
    void Apply(in PenState state);
    void Lift();                                  // idempotent; always safe to call
}
```

Windows units come from `docs/raw-sources/windows-synthetic-pointer-api.md`: pressure 0..1024, tilt -90..+90, one
contact per pen device, pixels relative to the virtual screen. Windows also takes a rotation, but no message carries
one. The `altitude`/`azimuth` → `TiltXDeg`/`TiltYDeg` conversion has one implementation, in the core, tested against
W3C Pointer Events 3, section 4.1.5 (`docs/raw-sources/w3c-pointer-events-tilt-conversion.md`).
`[NEEDS VERIFICATION: positions on a second monitor left of or above the main one]`

**What the parts around the session server must do**. Each needs a test:
- **Listener** (built: `PenListener`; the Safari page's part is `PageAnswers`; started by `Connection`, below). Kestrel without a host or
  logger, plain HTTP/1.1, on one IPv4 address that its caller gives, never a wildcard, IPv6 or the loopback address. The
  caller still has to call `Tick` at least every 100 ms.
  - **Who is answered:** a sender outside the local subnet (`LocalSubnet`), or with an address of the PC itself, is reset
    at the accept, before a byte of it is read ([rules S1 to S9](../own-network-check.md#the-rules)). So is everybody
    while the last finished check of the port ("When the port is open") is over 5 s old, counted from its beginning.
    **Then no session begins on an open connection either** (`IPeer.MayBeginSession`), neither a pen session nor a pairing: its
    first sealed packet gets no answer, also not "busy", and the handshake stays half-open for the rest of its 5 s. A running
    session goes on. Once a check has ended in time, the client's next `Hello` begins the session, or its next try does.
    `Host` must be the listener's own address and port; the WebSocket at `/pen` also needs that `Origin`. A
    `LocalSubnet` is IPv4 only and refuses a prefix shorter than 16 bits
    `[NEEDS VERIFICATION: that no home network uses a shorter one]` or longer than 30.
  - **What is served,** in development builds only: the page's `.html`, `.js` and `.css` files, read once at the start, with headers that forbid
    framing, caching and anything from elsewhere. Request bodies are refused and compression is never agreed on.
  - **What a refused request gets** from a listener without the page, as in every release: always the same empty 404, but
    for its `Date`, and the end of the connection. It doesn't say why: a wrong path, method, `Host` or `Origin`, a body, no
    WebSocket, or no free one. Paths are compared letter by letter as they were sent, so `/PEN`, `/%70en` and `/pen?a` are
    refused too. A development build's page gets 403, 400, 404 or 503. Three cases differ:
    - **A connection too many,** over the 32 or an address's 12, is closed without an answer, as is every sender that the
      accept refuses.
    - **A connection on which nothing is said** is closed after 10 s, also without an answer.
    - **Kestrel itself answers** what it can't read, before our code hears of it, also empty and with the end of the
      connection (`RefusalTests` holds the list): 400 for a request that is none, for a missing, doubled or impossible `Host`, a zero
      byte in the path, or a bad header or length; 405 for `*` with another method than `OPTIONS`, and for a
      name and a port as the target, such as `GET a.example:80`; 408 for headers that take over 5 s;
      414 for a line over 2,048 bytes; 431 for headers over 8,192 bytes or over 32 of them; 505 for another HTTP version. The
      start of HTTP/2 gets HTTP/2's own goodbye.
  - **Messages:** one binary WebSocket message is one datagram. A text message or one above 1,200 bytes closes the
    connection, as does 10 s without a whole message. Each connection's messages are handled one at a time. A
    connection's outgoing queue holds 64 packets and then drops. Every WebSocket frame counts, pings, pongs and
    empty fragments too: more than 500 a second (burst 2,000) closes the connection.
  - **Before and after proof:** a connection is proven once the server has accepted a sealed packet from it
    (`IPeer.Accepted`). A proven one gets 400 messages a second (burst 400), its own budget. An unproven one gets 8 a
    second (burst 8), also charged to its address (40 and 40) and to everyone (1,000 and 1,000); reconnecting resets
    only the first. What is over a budget is dropped unread. A WebSocket still unproven after 10 s is closed.
  - **Senders:** only those that passed the check are counted, from the accept until the connection ends. Each address may
    hold 12 of the 32 connections and 4 of the 8 WebSockets. An open WebSocket no longer counts among the 32, which are Kestrel's, but
    among its address's 12. At most 256 addresses are remembered; the one unused for longest, with nothing open, goes first.
  - **Key exchanges** are limited by the session server, after the repeat and key lookups and the tag check, before
    the exchange: 4 a second (burst 8) per `key_id` and 50 a second (burst 40) overall. So an unknown `key_id`, a
    wrong secret, a repeat (5 s, 8 per `key_id`) and an active session's own packets are never charged.
  - **Cost under the server's lock,** measured on the development PC: an answered handshake 166 µs (p99 277), a
    wrong secret 20 µs (p99 40), an unknown `key_id` 0.4 µs, a sealed ping 1.5 µs. So senders without a key hold the
    lock for about 3% of the time at most: 2% in wrong secrets and 0.8% in answered captured handshakes. A paired
    device can hold it for about 6% (8 connections of wrong secrets at 400 a second).
  - **Errors:** when handling a packet throws, that connection closes and the caller's callback gets the exception
    alone, at most once a second.
  - **Closing** first stops accepting, without waiting for Windows. Then it ends the pen session (which lifts the pen) and
    the pairing code, says `Bye`, and doesn't wait more than about 2 s for a client. It says none when the port closes
    because nothing needs it any more: only a device that came too late can be connected then ("When the port is open").
  - **Removing a device** lifts its pen, says `Bye` 5 in its open pen session, and then closes every pen connection that
    has proven to hold its key or the code that paired it: an older one and one that got "busy" too. Each gets a
    WebSocket close after what was queued, and is cut 1 s after the lift of the pen at the latest. Nothing more is taken
    from it meanwhile, also not with another key.
  - **Still open:** someone who floods new, captured handshakes of one device can keep that device from connecting
    while the flood lasts; it connects at its first resend afterwards. 25 addresses can use up the budget for
    everyone, so that no new connection gets through; 2 can hold all WebSockets and 3 all connections. Proven connections keep their budget throughout.
    **Accepted on 2026-12-29 for the first release, for `/pen`:** somebody with two or more addresses can keep a new iPad, or
    one that lost its connection, out while the attack goes on; an iPad that draws isn't disturbed. Neither a limit on new
    connections nor places kept for paired iPads is built. It is looked at again if it happens to anybody.
    **Accepted on the same day, for the first release only, for `/mirror`:** an attacker in the home network with two or
    more addresses, when the iPad loses its connection during the attack, can keep the pictures away for as long as the
    attack lasts, and the pen for up to one minute. Then mirroring is over, the pen is free, and only a new yes at the PC
    shows the screen again; right after the attack a second yes may be needed. An iPad that loses both connections falls,
    for the pen, under the limit for `/pen` above. They see and control nothing. A place kept free for the iPad's own
    address is a possible later remedy, not decided. Not accepted: a picture that others see, a late pen frame of an iPad
    that is connected, or a lock-out that goes on after the attack.
    **Measured on 2026-12-29: two addresses are enough for both,** because each may have 4 of the 8 WebSockets.
    While the attack goes on it can hold up the pictures after a new yes too, for the same reason; no row measures that.
    An iPad that asks for each offer once needs 10 s for each try that is refused, because the agent makes no new offer
    while the last one still waits. So after the attack it can take up to about 20 s: 10 s until the silent connections
    are closed, and 10 s for an offer that was refused just before.
    One device can claim several addresses, so it can do all of this alone, and it can cut the iPad off below this
    level anyway, by claiming the PC's address. A connection stays proven after its session ends, until its device is
    removed; and whoever delivers a captured sealed packet before the original does is proven too, until then as well.
    One that only proved a pairing code with which no device was saved stays proven until it closes. None of this moves
    the pen.
- **Choice of the network** (built: `HomeNetwork`, `NetworkReader`): one adapter that says it is Ethernet or Wi-Fi, has
  a router, and whose network Windows marks as private. With several of those it doesn't listen, because one can be a
  VPN; the window asks the user to disconnect the others. Nor does it when the address is no home-type one, the subnet
  is shorter than /16 or longer than /30, or another adapter overlaps it or has a route into it (`RouteTable`; N2 to N4
  in [`own-network-check.md`](../own-network-check.md)).
- **When the port is open** (built: `Connection`, checked once a second; ADR 0012): "Add iPad" opens TCP port 47810 when
  there is one private network and Windows Firewall has no other inbound rule for the program than one as narrow as the
  script's (`Firewall`; a package from the Store also takes one for any sender that is as narrow in everything else, and so does the
  attack test's package, never released: F2 and F6 in [`own-network-check.md`](../own-network-check.md)). The network is read again after the port opened and at each check. The port closes when the
  pen is paused, when the network is another one, and when no pairing is open, no device was connected in the last 10
  minutes (2, when a lock, another user, a sleep, a gap in the ticks or an administrator prompt came since) and none was
  newly paired in the last 2. Resuming opens it again for up to 2 minutes, on the same address and after the same
  checks, when an iPad was connected at the pause and is still paired. A resume within the same second leaves the port
  open, because closing it would tell the iPad to forget its key. **Waiting for a paired iPad** (ADR 0018): on "Connect iPad", and
  in development builds at the start too (`WaitsAtStart`; ADR 0020), the port opens after the same checks for 10 minutes, when a device is paired. The pairing code is
  deleted first, also a used one, so only a saved key gets an answer. It ends when a device connects (the 10 minutes after a
  lost connection then apply), and for good with a pause, a lock, a sleep, a gap in the server's ticks, "Add iPad", "Stop waiting" or the
  removal of the last device. A device that connects after a lock, a sleep or such a gap ended it, and before the next
  check, is cut at that check without a `Bye`. So is one that connects when no device's time still ran (above) and no
  pairing code could be used, as after a long sleep with an open port. While the PC is locked it doesn't start. The exceptions, a click while the pen is off and
  news of a sleep or an unlock that was over at the click, are in ADR 0018's rows of 2026-12-26. A move to another private network that gives the PC the same address and mask
  is noticed when Windows gives it another id `[NEEDS VERIFICATION: when Windows does, and how soon]`. Not noticed: such a
  network that Windows takes for the same one, and firewall rules for all programs. The listener's own subnet check holds
  in both cases.
- **Pause** (built: `SessionServer.Pause`): lifts the pen, ends every session and the pairing code, and ignores all
  packets until the user resumes.
- **Lock** (built: `SessionServer`, `Desktop`, `DesktopWatch`; `raw-sources/ms-session-lock-and-suspend.md`): when the PC
  locks, sleeps, changes user or shows another desktop, such as an administrator prompt's, the server lifts the pen, ends
  the pairing and its code, and drops the pen session's input. The session stays, and packets are answered.
  - **What tells it:** at every tick it asks Windows whether the session is connected and unlocked, and whether the
    agent's desktop takes the input. No answer counts as locked. Messages about the session and about sleep stop the pen
    without waiting for the tick. When one is missed or waits for the window's thread, the next tick, at most 100 ms
    after Windows' answers change, finds a lock. Both questions together took 85 µs on the development PC
    (`DesktopTests`, by hand).
  - **A sleep no message announced, or a stalled timer:** more than 1 s since the last tick counts as a lock at the next
    tick, and until then the pen session's input is dropped.
  - **Administrator prompts:** found only on the secure desktop. With dimming turned off in Windows the prompt stays on
    the user's desktop (`raw-sources/ms-uac-secure-desktop.md`; that the dimming level is this setting is
    `[NEEDS VERIFICATION]`). The server then doesn't see it, and only the block of threat 9 remains, itself
    `[NEEDS VERIFICATION]`.
  - **When it ends:** after 10 ticks in a row with an open desktop, about a second, because an answer can be from before
    the lock. After the message that the PC goes to sleep it takes 600, about a minute, or 10 from the message that it
    woke up or from a gap in the ticks. The limit is for a sleep that Windows gives up, which may send neither
    `[NEEDS VERIFICATION]`. Then hovering returns, and drawing needs a new Down.
  - **A query that hangs** holds the server's lock, so Pause, Remove and Quit wait for it. The pen's watchdog, which has its own
    lock, still lifts the pen.
  - The user's pause is separate: it stays, and ending it doesn't end a lock.
- **Clock** (built: `SystemClock`): never goes back, and keeps counting while the PC sleeps. .NET's Stopwatch reads
  Windows' performance counter, which counts sleep (`raw-sources/windows-clock-timer-dpapi.md`).
- **Key storage** (built: `DeviceStore`): answer from memory, never throw, and never call the server while holding a
  lock. The app removes the key first, then ends the session; it tells the user when a removal couldn't be saved,
  because the device would be back after a restart, when only an old unreadable list (§8) couldn't be deleted, and when
  the file was unreadable. Only one copy of the app can have the store open: a second one shows the first one's window,
  or an error when it can't, and stops.
- **Prompt** (built: `PostedPrompt`, `WindowModel`): work on the window's own thread and never make the server wait. Pressing Allow doesn't close the pairing
  window, because that would end the pairing. From before the question until the pairing is over the server keeps the
  pen away and drops the pen session's input, while that session stays connected; then only a new Down draws again.
  The window doesn't minimise itself when the new device connects or when mirroring starts (the maintainer's decision,
  2026-12-23; before, it did both). What we give up: while the window is in front, the first stroke beside it only
  brings the drawing program forward (the maintainer saw that in Krita, 2026-12-22), unless the user clicks that program
  first. A stroke over the window goes to the window. While mirroring, the pictures leave the window out, so the iPad
  shows what is behind it, and the pen can hit its buttons unseen. Those that give access still refuse the pen.
- **Pen** (built: `PenInput`, `StrokeFollower`): retry a lift that failed, and run the watchdog independently of the
  server. Its timer (built: `RepeatingTimer`) ticks every 10 ms, never twice at once, and survives any exception. On
  the development PC, `PenTest timer` measured a median of 10.1 ms and at most 10.8 ms over 20 s; .NET's own timer
  gave 15.5 and 16.6 ms. With its window minimised, `PenTest timer minimised` measured the same as without a window:
  median 10.1 ms, at most 11.0 ms (2026-12-22). `[NEEDS VERIFICATION: the same under load]`. The timer must
  outlive the server until a lift succeeds, and stop before the sink is disposed.

**Contract tests every `IPenSink` must pass** (one shared suite run against each implementation):
1. Pressure > 0 only when `Contact` is `PenContact.Contact`.
2. A contact state is always followed by `Lift()` or a non-contact state; disposing an active sink lifts first.
3. Coordinates outside the mapped region never reach the OS.
4. Nothing is injected while paused, while the PC is locked (except a lift), or before the session is authenticated.

## 7. Client-side seams (Swift; the TypeScript page mirrors them)

```swift
public struct PenSample: Sendable, Equatable { /* §2 fields */ }

public enum Codec {
    // Replaces the buffer's content. Throws for a wrong size or count, a mistake in the calling code, as the others do.
    public static func encode(_ message: Message, into buffer: inout [UInt8]) throws(EncodeError)
    public static func decode(_ bytes: some Collection<UInt8>) -> Result<Message, DecodeError>
}

public struct PCCurve: Sendable, Equatable {     // An older PC's curve, told to an app with Capabilities.ownPenFeel (§3)
    public struct Point: Sendable, Equatable { public var along: Float, up: Float }
    public var start: Float, end: Float, power: Float, points: [Point]
}                                                // ClientSession's `onCurve`, at most once per session, after `.connected`

public protocol PenCapture: Sendable {           // UIKit view; the only file that imports UIKit for input
    var samples: AsyncStream<PenSample> { get }
    var estimateUpdates: AsyncStream<EstimateUpdate> { get }
}

public protocol FrameTransport: AnyObject {      // One connection: WebSocket, UDP (LAN), usbmux TCP (length-prefixed)
    func send(_ datagram: [UInt8])               // No call waits: a queue in front of the pen would hide late frames
    var bufferedBytes: Int { get }
    func close()
}

public protocol TransportOpener {                // Opened, received a datagram, closed: also from inside a call
    func open(_ address: PCAddress, onEvent: @escaping (TransportEvent) -> Void) -> any FrameTransport
}
```

## 8. Local configuration (agent)

- **One process.** The tray UI and the core run in one process, with **no local HTTP or IPC API**, so no new attack
  surface. The one exception is a named Windows event that a second start uses to make the running copy show its
  window; it carries no data.
- **No settings file** since 2026-12-28 (ADR 0014, "The switches leave the PC"): the drawing settings live on the iPad, and
  the agent has none. The `settings.json` of an earlier version, in the local application data folder, is neither read, changed
  nor deleted, and the same goes for a `settings.json.unreadable`. So whatever it holds, also a switch that was off, counts no
  more. An earlier version that is started again still reads it. No message can set a setting.
- **Paired devices:** a file of their own with `schema: 1` and, for each device, its key id, key, name and pairing time.
  All of it is encrypted for this Windows user with DPAPI (`raw-sources/windows-clock-timer-dpapi.md`). It is replaced
  as a whole, and an unreadable file is kept beside the new one, as `devices.dat.unreadable`, until a device is removed:
  the removed key can still be in it, so it is deleted once the new list is saved, and can't be rescued afterwards. It
  all belongs in the local application data folder, which doesn't roam. When a device was last seen isn't stored yet.

## 9. Test vectors

`docs/protocol/vectors/*.json`: `{ "name", "hex", "message" }` for valid cases and `{ "name", "hex", "error" }` for
invalid ones. Every codec implementation runs all of them. Every bug found by fuzzing becomes a new invalid vector.
- `message` uses this document's field names, with `null` for NaN, hex text for bytes, and decimal text for u64 fields,
  because JavaScript's `JSON.parse` rounds large numbers.
- A `HelloAck` has a `curve` with `start`, `end`, `power` and `points` (`along`, `up`) when it tells a valid one, as an
  older agent's does. The Swift tests read it. The page's tests leave it out, because the page skips it, and so do the
  agent's, which only send and read a `HelloAck` without one.
- `"reencodes": false` marks a valid input that an encoder would write differently (extra bytes, another NaN).
- `pictures.json` holds what the agent's mirroring packets carry (§5, "Mirroring"): `{ "name", "hex", "picture" }`
  (null for a keep-alive, "paused" or an unknown type, with `"paused": true` for the second) or `{ "name", "hex", "error" }`, with `"reencodes": false` as above.
- `tiles.json` holds what only a client that takes tiles gets (§5, "Tiles"). The page's tests don't read it. Its `packets` have
  `tiles` with `view`, `canvas` and `pieces`, or a `picture` with `canvas` and `tile`, or an `error`. Its `sequences` have `packets` one
  after another: whether each is `taken` by whoever keeps the canvas, and where its `pieces` then lie (left, top, width, height in
  pixels). `of_jpeg` marks those that are refused for what the JPEG says of itself, which the agent never reads.
- `pairing-codes.json` holds texts of QR codes (§5, "Pairing"): `{ "name", "text", "code" }`, with a `code` of null when
  the text must be refused. The app's reader runs it, and the agent's writer runs the release's valid ones.
- `views.json` holds views and where things lie in them (§5, "The view"): the sizes of the `monitor` and the `surface`,
  the view at the `start`, the part that was `wanted` (left, top, size), the `view` that comes of it, and an older
  `picture`.
  `points` pairs a `pixel` of the monitor with the place `at` on the surface, 0..1: the view's corners (top left, top
  right, bottom left, bottom right), its middle, and the picture's corners. Those may lie outside the surface.
- The files above are written by `docs/protocol/vectors/make_vectors.py`, which packs bytes from this document and shares no
  code with any codec. Change the script, never the files.
- The files in `input/` hold no bytes but behaviour: what becomes of the pen's samples (`frames.json`, §4 rules 3 and 4), of
  finger taps (`taps.json`, [ADR 0013](../adr/0013-undo-and-redo-by-finger-taps.md)), of presses on the bar (`bar.json`,
  [ADR 0014](../adr/0014-tools-on-the-ipad.md)) and of fingers that move the view (`pinch.json`, `mover.json` and
  `place.json`, §5, "The view"). The page's tests and the app's run them, so that the two can't
  drift apart. They are written by hand. Each case has `steps`, done in order, with `at` and every other time in ms.
  - In `frames.json` a sample is `{ "phase" }`, at 0.25, 0.5 with a `pressure` of 0.5 while it touches and its step's
    time, unless it says otherwise. `taken` is whether the samples were used. `run` lets time pass from the step before,
    with a timer every 4 ms; `tick` is a single call of it. `frames` are all that go out, with their time `at`; `x`, `y`,
    `pressure`, `time` and `eraser` are the last sample's, where given. With `count` and `every`, one entry stands for
    several frames, and `isTimedNow` means that each sample has its frame's time.
  - In `taps.json`, `touch` puts the fingers `ids` down `at` once, finger n at x = 50n and y = 100, and lifts them at `to`.
    `poll` asks once for a tap, `run` every 4 ms from `at` to `to`. `quiet` is a change of the connection. `taps` are all
    that are reported: how many `fingers`, their last `lift`, and `at` which poll.
  - In `bar.json`, `press` asks whether a press `by` a finger or the Pencil `counts`.
  - In `pinch.json`, the taps hear the same touches, and are asked every 4 ms until 1 s after the last step. `allowed` and
    the `fingers` of `allow` are those of a `ShownView`. A contact is 40 `wide` unless it says otherwise. `drop` is a
    surface of another size. `gesture` is all that comes out, `at` its step's time: `x` and `y` are the finger, or the
    middle of two that lie `apart`. An "end" has a `speed`, x and y in points a second, only when one finger lifted that had
    one. `taps` are how many fingers each reported tap had.
  - In `mover.json`, time begins at 1000 and passes only in `run`, up to `to` with a timer every 4 ms, and in `spread`: it
    moves the fingers `apart` by 1 at each timer, `from` and `to` included, and the PC answers each wish at once. `told`
    is a `ShownView` for a `monitor` of 1000 x 1000 and `fingers` 3 unless it says otherwise, and `over` the end of the
    session. `end` may have the finger's `speed`, as in `pinch.json`, after which the view may glide on. `stop` is a finger
    that lands anywhere, and `reduced` whether the user wants less motion. `idle`
    says whether the socket is empty, `ready` whether the session takes a wish, `turn` that the surface has another
    size. In `expect`, `shown` is the part that the iPad shows, empty for none, and may be off by as many pixels as
    `within` says; `isPreview` whether the PC hasn't confirmed it;
    `sent` are all wishes so far, `count` their number and `last` the last.
  - In `place.json`, a part is left, top and size as in a `WantedView`, a view its edges in pixels, a `box` left, top,
    width and height on the surface, and fingers x, y and how far apart. `start` is where a session begins, `edges` what
    a part covers, `back` that its edges give the part again, `fingers` what a gesture makes of it, and `under` which
    `pixel` lies `at` a place. Numbers hold to 9 digits, or wholly where a step is `exact`.
- `noise/cacophony-nnpsk0.json` is a published vector for suite 1 (`CREDITS.md`). Its prologue and payloads aren't
  ours. Every implementation of the handshake must match it on both sides.
- `noise/session.json` is a whole session of §5: the prologue, both handshake packets, sealed messages in both
  directions, and packets the agent must reject. `noise/make_session_vectors.py` writes it with its own cryptography,
  proven first on the published vector.
- `noise/mirroring.json` is the picture connection: sealed packets, sequences of packets with which of them are taken,
  and the largest sizes. The same script writes it. Its keys are made up.
