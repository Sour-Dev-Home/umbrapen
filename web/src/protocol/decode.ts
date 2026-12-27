// The decoding rules of spec-v0 §3, in their order. The input is untrusted.
import {
  HEADER_BYTES,
  IPV4_BYTES,
  KEY_BYTES,
  KEY_ID_BYTES,
  MAX_ALTITUDE_RAD,
  MAX_AZIMUTH_RAD,
  MAX_NAME_BYTES,
  MAX_SAMPLES,
  MessageType,
  MirrorSignalKind,
  PROTOCOL_VERSION,
  PenPhase,
  SAMPLE_BYTES,
  ButtonKind,
  ButtonPhase,
  ToolId,
  ClientKind,
  type DecodeError,
  type DecodeResult,
  type Edges,
  type Message,
  type PenSample,
} from "./message";
import { isInRange, readDiagnostics } from "./diagnostics";
import { Reader } from "./reader";

const MAX_U64 = 2n ** 64n - 1n;

const fail = (error: DecodeError): DecodeResult => ({ ok: false, error });

export function decode(bytes: Uint8Array): DecodeResult {
  if (bytes.length < HEADER_BYTES) return fail("TooShort");
  const reader = new Reader(bytes);
  const version = reader.u8();
  const type = reader.u8();
  const length = reader.u16();
  const seq = reader.u32();
  if (version !== PROTOCOL_VERSION) return fail("BadVersion");
  if (length !== bytes.length) return fail("LengthMismatch");
  if (type === MessageType.PenFrame) return penFrame(seq, reader);
  if (type === MessageType.DeviceName) return deviceName(seq, reader);

  const message = fixedBody(type, seq, reader);
  if (message === undefined) return fail("UnknownType");
  if (reader.truncated) return fail("Truncated");
  const error = check(message);
  return error === undefined ? { ok: true, message } : fail(error);
}

/** The types whose body has one size. Object fields are read in the order written here, which is the wire order. */
function fixedBody(type: number, seq: number, r: Reader): Message | undefined {
  switch (type) {
    case MessageType.Hello:
      return {
        type: "Hello",
        seq,
        minVersion: r.u8(),
        maxVersion: r.u8(),
        clientKind: r.u8(),
        capabilities: r.u16(),
        surfaceWidthPt: r.f32(),
        surfaceHeightPt: r.f32(),
      };
    case MessageType.HelloAck:
      return {
        type: "HelloAck",
        seq,
        version: r.u8(),
        maxRateHz: r.u16(),
        contactTimeoutMs: r.u16(),
        rangeTimeoutMs: r.u16(),
      };
    case MessageType.PairingKey:
      return { type: "PairingKey", seq, keyId: r.bytes(KEY_ID_BYTES), key: r.bytes(KEY_BYTES) };
    case MessageType.PairingKeyAck:
      return { type: "PairingKeyAck", seq, keyId: r.bytes(KEY_ID_BYTES) };
    case MessageType.EstimateUpdate:
      return {
        type: "EstimateUpdate",
        seq,
        updateIndex: r.u32(),
        pressure: r.f32(),
        altitudeRad: r.f32(),
        azimuthRad: r.f32(),
      };
    case MessageType.ButtonEvent:
      return { type: "ButtonEvent", seq, timeUs: r.u64(), kind: r.u8(), phase: r.u8() };
    case MessageType.ToolEvent:
      return { type: "ToolEvent", seq, timeUs: r.u64(), tool: r.u8(), phase: r.u8() };
    case MessageType.WantedView:
      return { type: "WantedView", seq, timeUs: r.u64(), left: r.f32(), top: r.f32(), size: r.f32() };
    case MessageType.ShownView:
      return {
        type: "ShownView",
        seq,
        number: r.u8(),
        answers: r.u32(),
        monitorWidth: r.u16(),
        monitorHeight: r.u16(),
        area: edges(r),
        view: edges(r),
        fingers: r.u8(),
      };
    case MessageType.OwnAddress:
      return { type: "OwnAddress", seq, address: r.bytes(IPV4_BYTES) };
    case MessageType.Diagnostics:
      return { type: "Diagnostics", seq, ...readDiagnostics(r) };
    case MessageType.Ping:
      return { type: "Ping", seq, sentUs: r.u64() };
    case MessageType.Pong:
      return { type: "Pong", seq, pingUs: r.u64(), receivedUs: r.u64(), sentUs: r.u64() };
    case MessageType.Bye:
      return { type: "Bye", seq, reason: r.u8() };
    case MessageType.MirrorOffer:
      // The keys can be read but aren't enumerable, so that neither a log nor JSON shows them.
      return Object.defineProperties(
        { type: "MirrorOffer", seq, mirroring: r.u32() },
        { agentKey: { value: r.bytes(KEY_BYTES) }, clientKey: { value: r.bytes(KEY_BYTES) } },
      ) as Message;
    case MessageType.PictureShown:
      return { type: "PictureShown", seq, shown: r.u64() };
    case MessageType.MirrorSignal:
      return { type: "MirrorSignal", seq, timeUs: r.u64(), kind: r.u8() };
    case MessageType.ScreenFrames:
      return { type: "ScreenFrames", seq, frameUs: r.u64(), everyUs: r.u32() };
    default:
      return undefined;
  }
}

const edges = (r: Reader): Edges => ({ left: r.u16(), top: r.u16(), right: r.u16(), bottom: r.u16() });

/** The field rules of the message types that have any. */
function check(m: Message): DecodeError | undefined {
  switch (m.type) {
    case "Hello":
      return (
        holds(m.minVersion <= m.maxVersion) ??
        holds(m.clientKind === ClientKind.Web || m.clientKind === ClientKind.Native) ??
        size(m.surfaceWidthPt) ??
        size(m.surfaceHeightPt)
      );
    case "EstimateUpdate":
      return (
        holds(m.updateIndex !== 0) ??
        optionalInRange(m.pressure, 1) ??
        optionalInRange(m.altitudeRad, MAX_ALTITUDE_RAD) ??
        optionalInRange(m.azimuthRad, MAX_AZIMUTH_RAD)
      );
    case "ButtonEvent":
      return (
        holds(Object.values<number>(ButtonKind).includes(m.kind)) ??
        holds(m.phase === ButtonPhase.Ended || (m.phase === ButtonPhase.Began && m.kind === ButtonKind.Squeeze))
      );
    case "ToolEvent":
      // Undo and redo are pressed once: neither is held, so they have no beginning.
      return holds(Object.values<number>(ToolId).includes(m.tool)) ?? holds(m.phase === ButtonPhase.Ended);
    case "WantedView":
      return finite(m.left) ?? finite(m.top) ?? finite(m.size);
    case "ShownView": {
      const monitor = { left: 0, top: 0, right: m.monitorWidth, bottom: m.monitorHeight };
      return holds(m.number !== 0 && isWithin(m.area, monitor) && isWithin(m.view, m.area));
    }
    case "Diagnostics":
      return holds(isInRange(m));
    case "MirrorOffer":
      // With one key for both directions, the two sides would use the same nonces.
      return holds(m.agentKey.some((byte, i) => byte !== m.clientKey[i]));
    case "MirrorSignal":
      return holds(Object.values<number>(MirrorSignalKind).includes(m.kind));
    case "ScreenFrames":
      return holds(m.everyUs >= 4_000 && m.everyUs <= 50_000);
    default:
      return undefined;
  }
}

function deviceName(seq: number, reader: Reader): DecodeResult {
  const length = reader.u8();
  const text = reader.bytes(length);
  if (reader.truncated) return fail("Truncated");
  if (length === 0 || length > MAX_NAME_BYTES) return fail("OutOfRange");
  try {
    // ignoreBOM keeps a leading byte order mark as part of the text.
    const name = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true }).decode(text);
    return { ok: true, message: { type: "DeviceName", seq, name } };
  } catch {
    // With `fatal`, the only thing decode() throws for is bytes that aren't UTF-8.
    return fail("InvalidText");
  }
}

function penFrame(seq: number, reader: Reader): DecodeResult {
  const stroke = reader.u16();
  const sentUs = reader.u64();
  const realCount = reader.u8();
  const count = realCount + reader.u8();
  if (reader.truncated) return fail("Truncated");
  // Both before the samples, so that a claimed count never decides how much is read.
  if (realCount === 0 || count > MAX_SAMPLES) return fail("OutOfRange");
  if (reader.remaining < count * SAMPLE_BYTES) return fail("Truncated");

  const samples: PenSample[] = [];
  for (let i = 0; i < count; i++) {
    const timeUs = sentUs + BigInt(reader.i32());
    const sample = {
      timeUs,
      x: reader.f32(),
      y: reader.f32(),
      pressure: reader.f32(),
      altitudeRad: reader.f32(),
      azimuthRad: reader.f32(),
      hoverZ: reader.f32(),
      phase: reader.u8() as PenSample["phase"],
      flags: reader.u8(),
      updateIndex: reader.u32(),
    };
    const error = checkSample(sample);
    if (error !== undefined) return fail(error);
    samples.push(sample);
  }
  const real = samples.slice(0, realCount);
  const predicted = samples.slice(realCount);
  const view = reader.remaining > 0 ? reader.u8() : 0;
  const message: Message = { type: "PenFrame", seq, stroke, sentUs, real, predicted };
  if (view !== 0) message.view = view;
  return { ok: true, message };
}

function checkSample(s: PenSample): DecodeError | undefined {
  return (
    holds(s.timeUs >= 0n && s.timeUs <= MAX_U64) ??
    inRange(s.x, 1) ??
    inRange(s.y, 1) ??
    inRange(s.pressure, 1) ??
    optionalInRange(s.altitudeRad, MAX_ALTITUDE_RAD) ??
    optionalInRange(s.azimuthRad, MAX_AZIMUTH_RAD) ??
    optionalInRange(s.hoverZ, 1) ??
    holds(s.phase <= PenPhase.Leave)
  );
}

const holds = (valid: boolean): DecodeError | undefined => (valid ? undefined : "OutOfRange");

const inRange = (value: number, max: number): DecodeError | undefined =>
  Number.isNaN(value) ? "NotANumber" : holds(value >= 0 && value <= max);

const optionalInRange = (value: number, max: number): DecodeError | undefined =>
  Number.isNaN(value) ? undefined : inRange(value, max);

/** Whether it holds at least one pixel and none from outside the other. */
const isWithin = (inner: Edges, outer: Edges): boolean =>
  inner.left >= outer.left &&
  inner.left < inner.right &&
  inner.right <= outer.right &&
  inner.top >= outer.top &&
  inner.top < inner.bottom &&
  inner.bottom <= outer.bottom;

const finite = (value: number): DecodeError | undefined =>
  Number.isNaN(value) ? "NotANumber" : holds(Number.isFinite(value));

const size = (value: number): DecodeError | undefined =>
  Number.isNaN(value) ? "NotANumber" : holds(value > 0 && Number.isFinite(value));
