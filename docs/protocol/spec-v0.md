# Umbrapen protocol and module contracts, v0 (Proposed)

Status: **Proposed, 2026-12-21**, not yet approved by the maintainer. v0.x may break between milestones. It freezes as
1.0 when the native app ships (milestone 5). The decision record is [ADR 0003](../adr/0003-contracts-first.md).

This is the target agents build against. A change to anything here is a protocol change: update this file, the test
vectors and every implementation in the same PR.

## 1. Layers

```
iPad (Swift) or Safari page (TypeScript)              Windows agent (C#)
  PenCapture ──samples──▶ Codec.encode                  Transport ──bytes──▶ Session.open ──▶ Codec.decode
              ──bytes──▶ Session.seal ──▶ Transport      ──messages──▶ Watchdog ──▶ Filter ──▶ PressureCurve
                                                       ──▶ AreaMapper ──▶ PenSink (synthetic pointer | mouse | recording | HID)
```

Each arrow is a seam with a contract test. The codec, filter, curve, mapper and watchdog are **pure** (no I/O, time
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
| 0x01 | `Hello` | client → agent | `min_ver u8, max_ver u8, client_kind u8 (1 web, 2 native)`, `caps u16` (hover, angles, coalesced, predicted, estimates, squeeze, double-tap), `surface_w_pt f32, surface_h_pt f32` |
| 0x02 | `HelloAck` | agent → client | `version u8`, `max_rate_hz u16`, `contact_timeout_ms u16`, `range_timeout_ms u16` |
| 0x10 | `PenFrame` | client → agent | `stroke u16, sent_us u64, n_real u8, n_pred u8`, then `n_real + n_pred` samples (§4), real samples oldest first, then predicted |
| 0x11 | `EstimateUpdate` | client → agent | `update_index u32, pressure f32, altitude f32, azimuth f32` (NaN = unchanged) |
| 0x12 | `ButtonEvent` | client → agent | `t_us u64, kind u8 (1 double-tap, 2 squeeze), phase u8` |
| 0x20 | `Ping` | either | `t_send_us u64` |
| 0x21 | `Pong` | either | `t_ping_us u64, t_recv_us u64, t_send_us u64` (clock offset and RTT, NTP-style) |
| 0x30 | `Bye` | either | `reason u8` |

**Sample** (inside `PenFrame`, 34 bytes): `dt_us i32` (relative to the frame's `sent_us`), `x f32, y f32, pressure f32,
altitude f32, azimuth f32, hover_z f32, phase u8, flags u8, update_index u32`.

Minor versions only **append** fields to the end of a body; `length` lets old receivers skip them. A receiver ignores
unknown `type` values and counts them.

## 4. Channel rules (unreliable, unordered transport)

1. **Frames are self-contained.** Each `PenFrame` carries the current phase, so a lost frame costs a few samples, never
   pen state.
2. **Stale frames are dropped.** The agent applies a frame only if `seq` is newer than the last applied (wrap-aware). A
   late frame's real samples may still feed the filter history, but they are never injected out of order.
3. **Terminal phases are repeated.** `Up`, `Cancel` and `Leave` are sent three times, about 8 ms apart. The receiver
   de-duplicates by `(stroke, phase)`.
4. **The watchdog lifts the pen.** In contact with no frame for `contact_timeout_ms` (default 100), the agent injects
   Up. In range with no frame for `range_timeout_ms` (default 250), it injects Leave. **This holds even if the network
   dies mid-stroke.**
5. **Predicted samples are never injected as real.** They may drive a prediction step only, and are replaced by the
   next frame.
6. **Estimated values are updated in place.** The agent keeps the last 64 samples by `update_index`. An update that
   arrives after its sample was injected adjusts only what hasn't been injected yet.

## 5. Session and security envelope

Normative requirements, whatever the cipher suite (that choice is the security-model ADR):
- **No message reaches the codec before a completed pairing handshake.** Unauthenticated bytes are dropped by the
  session layer and counted. They are never parsed beyond the envelope header.
- **Pairing uses a secret the PC shows** (a QR code with 256 random bits, also the quantum hedge in [ADR 0007](../adr/0007-crypto-agility-fixed-suites-psk-hedge.md); a typed code only via a PAKE). The secret
  never crosses the network.
- **Every message is AEAD-sealed** with a per-direction counter nonce. The receiver keeps a 64-message replay window.
  **Forward secrecy** comes from an ephemeral key exchange per session.
- **The envelope is `session_id u32, counter u64, ciphertext‖tag`.** The inner plaintext is a §3 message.
- **Revoking a paired device deletes its key.** The next handshake from that device fails.

Open question for the security-model ADR: the cipher suite. Native candidates are X25519 + ChaCha20-Poly1305 in a Noise
`NNpsk0` pattern. Safari over `http://<LAN IP>` is **not a secure context**, so `crypto.subtle` is unavailable there
(`web-pointer-webrtc-crypto.md`), and the web client needs either a secure-context origin or an audited pure-JS
implementation. See ADR 0003, Q1.

## 6. Agent-side seams (C#)

```csharp
public enum DecodeError { TooShort, BadVersion, LengthMismatch, OutOfRange, NotANumber, Truncated }

public static class Codec                       // pure; never throws on any input (fuzzed)
{
    public static bool TryDecode(ReadOnlySpan<byte> src, out Message msg, out DecodeError error);
    public static int Encode(in Message msg, Span<byte> dst);   // returns bytes written
}

public interface IClock { long NowMicros { get; } }

public interface IPenFilter  { PenSample Apply(in PenSample s); void Reset(); }   // One Euro, pure
public interface IPressureCurve { float Apply(float pressure01); }               // monotonic, f(0)=0, f(1)=1
public interface IAreaMapper { PenPoint Map(in PenSample s); }                    // 0..1 → virtual-screen px, rotation, aspect

public readonly record struct PenState(
    int X, int Y,                  // virtual-screen pixels, clamped to the mapped region
    uint Pressure,                 // 0..1024 (POINTER_PEN_INFO)
    int TiltX, int TiltY,          // -90..+90 degrees, + = right / toward the user
    uint Rotation,                 // 0..359
    PenContact Contact,            // OutOfRange | Hover | Contact
    PenButtons Buttons);           // None | Barrel | Eraser

public interface IPenSink : IDisposable          // SyntheticPointerSink, MouseSink, RecordingSink, HidSink (later)
{
    void Apply(in PenState state);
    void Lift();                                  // idempotent; always safe to call
}
```

Windows units come from `docs/raw-sources/windows-synthetic-pointer-api.md`: pressure 0..1024, tilt -90..+90, rotation
0..359, one contact per pen device, pixels relative to the virtual screen. The `altitude`/`azimuth` → `TiltX`/`TiltY`
conversion has one implementation, in the core, tested against the W3C Pointer Events conversion
`[NEEDS VERIFICATION: cite the spec section before implementing]`.

**Contract tests every `IPenSink` must pass** (one shared suite run against each implementation):
1. Pressure > 0 only when `Contact` is `PenContact.Contact`.
2. A contact state is always followed by `Lift()` or a non-contact state; disposing an active sink lifts first.
3. Coordinates outside the mapped region never reach the OS.
4. Nothing is injected while paused or before the session is authenticated.

## 7. Client-side seams (Swift; the TypeScript page mirrors them)

```swift
public struct PenSample: Sendable, Equatable { /* §2 fields */ }

public enum Codec {
    public static func encode(_ message: Message, into buffer: inout [UInt8])
    public static func decode(_ bytes: some Collection<UInt8>) -> Result<Message, DecodeError>
}

public protocol PenCapture: Sendable {           // UIKit view; the only file that imports UIKit for input
    var samples: AsyncStream<PenSample> { get }
    var estimateUpdates: AsyncStream<EstimateUpdate> { get }
}

public protocol FrameTransport: Sendable {       // UDP (LAN), usbmux TCP (length-prefixed), WebRTC / WebSocket (web)
    func send(_ bytes: [UInt8]) async throws
    var incoming: AsyncStream<[UInt8]> { get }
}
```

## 8. Local configuration (agent)

- **One process.** The tray UI and the core run in one process, with **no local HTTP or IPC API**, so no new attack
  surface.
- **Settings JSON** (versioned schema, `schema: 1`): target monitor or region, rotation, aspect lock, pressure curve
  points, filter parameters, timeouts, and the pause hotkey.
- **Paired devices:** `id, name, created, last_seen`. Key material is in per-user protected storage, never in the
  settings file `[NEEDS VERIFICATION: DPAPI API]`.

## 9. Test vectors

`docs/protocol/vectors/*.json`: `{ "name", "hex", "message" }` for valid cases and `{ "name", "hex", "error" }` for
invalid ones. Every codec implementation runs all of them. Every bug found by fuzzing becomes a new invalid vector.
