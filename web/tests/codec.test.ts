import { describe, expect, it } from "vitest";
import invalidFile from "../../docs/protocol/vectors/invalid.json";
import validFile from "../../docs/protocol/vectors/valid.json";
import { decode } from "../src/protocol/decode";
import type { StageCounts } from "../src/protocol/diagnostics";
import { encode } from "../src/protocol/encode";
import {
  HEADER_BYTES,
  MAX_ALTITUDE_RAD,
  MAX_AZIMUTH_RAD,
  MAX_SAMPLES,
  PenPhase,
  type Edges,
  type Message,
  type PenSample,
} from "../src/protocol/message";

interface ValidVector {
  name: string;
  hex: string;
  message: unknown;
  reencodes?: boolean;
}

// The page has no pen feel of its own, so it skips the curve that an older PC appends for the app, as any appended bytes.
const valid = (validFile as ValidVector[]).map((vector) => {
  const { curve, ...message } = vector.message as { curve?: unknown };
  return curve === undefined ? vector : { ...vector, message, reencodes: false };
});
const invalid = invalidFile as { name: string; hex: string; error: string }[];

const fromHex = (hex: string) => Uint8Array.from(hex.match(/../g) ?? [], (pair) => parseInt(pair, 16));
const toHex = (bytes: Uint8Array) => Array.from(bytes, (b) => b.toString(16).padStart(2, "0")).join("");
const number = (value: number) => (Number.isNaN(value) ? null : value);
const edges = ({ left, top, right, bottom }: Edges) => [left, top, right, bottom];

/** A decoded message, written the way the vector files write it (spec-v0 §9). */
function toVector(m: Message): unknown {
  const head = { seq: m.seq, type: m.type };
  switch (m.type) {
    case "Hello":
      return {
        ...head,
        min_ver: m.minVersion,
        max_ver: m.maxVersion,
        client_kind: m.clientKind,
        caps: m.capabilities,
        surface_w_pt: number(m.surfaceWidthPt),
        surface_h_pt: number(m.surfaceHeightPt),
      };
    case "HelloAck":
      return {
        ...head,
        version: m.version,
        max_rate_hz: m.maxRateHz,
        contact_timeout_ms: m.contactTimeoutMs,
        range_timeout_ms: m.rangeTimeoutMs,
      };
    case "PairingKey":
      return { ...head, key_id: toHex(m.keyId), key: toHex(m.key) };
    case "PairingKeyAck":
      return { ...head, key_id: toHex(m.keyId) };
    case "DeviceName":
      return { ...head, name: m.name };
    case "PenFrame": {
      const sample = (s: PenSample) => ({
        dt_us: Number(s.timeUs - m.sentUs),
        x: number(s.x),
        y: number(s.y),
        pressure: number(s.pressure),
        altitude: number(s.altitudeRad),
        azimuth: number(s.azimuthRad),
        hover_z: number(s.hoverZ),
        phase: s.phase,
        flags: s.flags,
        update_index: s.updateIndex,
      });
      return {
        ...head,
        stroke: m.stroke,
        sent_us: String(m.sentUs),
        real: m.real.map(sample),
        predicted: m.predicted.map(sample),
        ...(m.view ? { view: m.view } : {}),
      };
    }
    case "EstimateUpdate":
      return {
        ...head,
        update_index: m.updateIndex,
        pressure: number(m.pressure),
        altitude: number(m.altitudeRad),
        azimuth: number(m.azimuthRad),
      };
    case "ButtonEvent":
      return { ...head, t_us: String(m.timeUs), kind: m.kind, phase: m.phase };
    case "ToolEvent":
      return { ...head, t_us: String(m.timeUs), tool: m.tool, phase: m.phase };
    case "WantedView":
      return { ...head, t_us: String(m.timeUs), left: number(m.left), top: number(m.top), size: number(m.size) };
    case "ShownView":
      return {
        ...head,
        number: m.number,
        answers: m.answers,
        monitor_w: m.monitorWidth,
        monitor_h: m.monitorHeight,
        area: edges(m.area),
        view: edges(m.view),
        fingers: m.fingers,
      };
    case "OwnAddress":
      return { ...head, address: toHex(m.address) };
    case "Diagnostics": {
      const stage = (s: StageCounts) => ({ max_us: s.maxUs, counts: s.counts });
      return {
        ...head,
        waited_frames: m.waitedFrames,
        max_queued_bytes: m.maxQueuedBytes,
        untimed_waits: m.untimedWaits,
        below_zero: m.belowZero,
        late_timers: m.lateTimers,
        max_late_us: m.maxLateUs,
        event: stage(m.event),
        build: stage(m.build),
        encrypt: stage(m.encrypt),
        wait: stage(m.wait),
      };
    }
    case "Ping":
      return { ...head, t_send_us: String(m.sentUs) };
    case "Pong":
      return { ...head, t_ping_us: String(m.pingUs), t_recv_us: String(m.receivedUs), t_send_us: String(m.sentUs) };
    case "Bye":
      return { ...head, reason: m.reason };
    case "MirrorOffer":
      return { ...head, mirroring: m.mirroring, agent_key: toHex(m.agentKey), client_key: toHex(m.clientKey) };
    case "PictureShown":
      return { ...head, shown: String(m.shown) };
    case "MirrorSignal":
      return { ...head, t_us: String(m.timeUs), kind: m.kind };
    case "ScreenFrames":
      return { ...head, frame_us: String(m.frameUs), every_us: m.everyUs };
  }
}

function decoded(bytes: Uint8Array): Message {
  const result = decode(bytes);
  if (!result.ok) throw new Error(`Rejected: ${result.error}`);
  return result.message;
}

const setLength = (bytes: Uint8Array, length: number) => new DataView(bytes.buffer).setUint16(2, length, true);

it("has vectors in both files", () => {
  expect(valid.length).toBeGreaterThan(0);
  expect(invalid.length).toBeGreaterThan(0);
});

describe.each(valid)("valid: $name", (vector) => {
  it("decodes to the documented fields", () => {
    expect(toVector(decoded(fromHex(vector.hex)))).toEqual(vector.message);
  });

  it("encodes to the documented bytes", () => {
    const encoded = encode(decoded(fromHex(vector.hex)));
    // With "reencodes": false it is written differently, but must still mean the same.
    if (vector.reencodes === false) expect(toVector(decoded(encoded))).toEqual(vector.message);
    else expect(toHex(encoded)).toBe(vector.hex);
  });

  it.runIf(vector.reencodes !== false)("is never accepted with its body cut anywhere", () => {
    const whole = fromHex(vector.hex);
    // A frame's view number is its last byte and may be left out, so without it the frame is still whole.
    const needed = whole.length - ((vector.message as { view?: number }).view === undefined ? 0 : 1);
    for (let length = HEADER_BYTES; length < needed; length++) {
      const cut = whole.slice(0, length);
      setLength(cut, length);
      expect(decode(cut)).toEqual({ ok: false, error: "Truncated" });
    }
  });
});

it.each(invalid)("invalid: $name is rejected as $error", (vector) => {
  expect(decode(fromHex(vector.hex))).toEqual({ ok: false, error: vector.error });
});

describe("decode", () => {
  it("reads a message that sits inside a larger buffer", () => {
    const whole = fromHex(valid[0]!.hex);
    const padded = new Uint8Array(whole.length + 6);
    padded.set(whole, 3);
    expect(decode(padded.subarray(3, 3 + whole.length))).toEqual(decode(whole));
  });

  it("never throws on damaged bytes, and what it accepts survives a round trip", () => {
    const random = seeded(20261221);
    const sources = [...valid, ...invalid].map((v) => fromHex(v.hex));
    let accepted = 0;
    for (let i = 0; i < 100_000; i++) {
      const bytes = damage(sources[random(sources.length)]!, random);
      const result = decode(bytes);
      if (!result.ok) continue;
      accepted++;
      assertInRange(result.message);
      const encoded = encode(result.message);
      expect(toHex(encoded)).toBe(toHex(asAnEncoderWritesIt(bytes, result.message, encoded.length)));
    }
    expect(accepted).toBeGreaterThan(1_000);
  }, 60_000);
});

describe("encode", () => {
  const sample: PenSample = {
    timeUs: 1_000n,
    x: 0.5,
    y: 0.5,
    pressure: 0.5,
    altitudeRad: NaN,
    azimuthRad: NaN,
    hoverZ: NaN,
    phase: PenPhase.Move,
    flags: 0,
    updateIndex: 0,
  };
  const frame = (real: PenSample[], predicted: PenSample[] = [], sentUs = 1_000n): Message => ({
    type: "PenFrame",
    seq: 1,
    stroke: 1,
    sentUs,
    real,
    predicted,
  });
  const many = (n: number) => Array<PenSample>(n).fill(sample);

  it.each([
    [0, 0],
    [0, 1],
    [32, 1],
  ])("refuses a frame of %i real and %i predicted samples", (real, predicted) => {
    expect(() => encode(frame(many(real), many(predicted)))).toThrow(RangeError);
  });

  it.each([
    [1n + 2n ** 31n - 1n, 0n],
    [0n, 2n ** 31n + 1n],
    [2n ** 64n - 1n, 0n],
  ])("refuses a sample at %s in a frame sent at %s", (timeUs, sentUs) => {
    expect(() => encode(frame([{ ...sample, timeUs }], [], sentUs))).toThrow(RangeError);
  });

  it.each(["", "n".repeat(65)])("refuses a device name of a forbidden length (%j)", (name) => {
    expect(() => encode({ type: "DeviceName", seq: 1, name })).toThrow(RangeError);
  });

  it("refuses a key of the wrong size", () => {
    const keyId = new Uint8Array(16);
    expect(() => encode({ type: "PairingKey", seq: 1, keyId, key: new Uint8Array(31) })).toThrow(RangeError);
    expect(() => encode({ type: "PairingKeyAck", seq: 1, keyId: new Uint8Array(17) })).toThrow(RangeError);
  });

  it.each([3, 5])("refuses an own address of %i bytes", (bytes) => {
    expect(() => encode({ type: "OwnAddress", seq: 1, address: new Uint8Array(bytes) })).toThrow("An IPv4 address is 4 bytes.");
  });
});

/** A small seeded generator (mulberry32), so a failure can be repeated. Returns 0..bound-1. */
function seeded(seed: number): (bound: number) => number {
  let state = seed;
  return (bound) => {
    state = (state + 0x6d2b79f5) | 0;
    let t = Math.imul(state ^ (state >>> 15), 1 | state);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return Math.floor((((t ^ (t >>> 14)) >>> 0) / 2 ** 32) * bound);
  };
}

/** Changes a few bytes, sometimes the size, and usually repairs the length so that the body is read. */
function damage(source: Uint8Array, random: (bound: number) => number): Uint8Array {
  let bytes = new Uint8Array(source);
  if (random(4) === 0) {
    const resized = new Uint8Array(random(bytes.length + 20));
    resized.set(bytes.subarray(0, resized.length));
    bytes = resized;
  }
  for (let changes = random(4); changes > 0 && bytes.length > 0; changes--) bytes[random(bytes.length)] = random(256);
  if (bytes.length >= HEADER_BYTES && random(8) !== 0) setLength(bytes, bytes.length);
  return bytes;
}

function assertInRange(m: Message): void {
  const upTo = (max: number, value: number, optional = false) => {
    if (!(optional && Number.isNaN(value)) && !(value >= 0 && value <= max))
      throw new Error(`${value} is not in 0..${max}`);
  };
  if (m.type === "EstimateUpdate") {
    upTo(1, m.pressure, true);
    upTo(MAX_ALTITUDE_RAD, m.altitudeRad, true);
    upTo(MAX_AZIMUTH_RAD, m.azimuthRad, true);
  }
  if (m.type !== "PenFrame") return;
  expect(m.real.length).toBeGreaterThan(0);
  expect(m.real.length + m.predicted.length).toBeLessThanOrEqual(MAX_SAMPLES);
  for (const s of [...m.real, ...m.predicted]) {
    upTo(1, s.x);
    upTo(1, s.y);
    upTo(1, s.pressure);
    upTo(MAX_ALTITUDE_RAD, s.altitudeRad, true);
    upTo(MAX_AZIMUTH_RAD, s.azimuthRad, true);
    upTo(1, s.hoverZ, true);
    upTo(PenPhase.Leave, s.phase);
  }
}

/** The accepted bytes without what an encoder writes differently: appended bytes and other NaNs. */
function asAnEncoderWritesIt(accepted: Uint8Array, message: Message, length: number): Uint8Array {
  const bytes = accepted.slice(0, length);
  setLength(bytes, length);
  const view = new DataView(bytes.buffer);
  // Offsets from spec-v0 §3: a sample's six floats follow its dt_us.
  const floats =
    message.type === "PenFrame"
      ? Array.from({ length: message.real.length + message.predicted.length }, (_, sample) =>
          Array.from({ length: 6 }, (_, field) => 20 + sample * 34 + 4 + field * 4),
        ).flat()
      : message.type === "EstimateUpdate"
        ? [12, 16, 20]
        : [];
  for (const offset of floats) {
    if (Number.isNaN(view.getFloat32(offset, true))) view.setUint32(offset, 0x7fc00000, true);
  }
  return bytes;
}
