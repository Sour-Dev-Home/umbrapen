// Writes messages (spec-v0 §3). Unlike decoding, a message that breaks a size limit here is a bug in our own code,
// so it throws. Field values aren't checked: the receiver rejects those.
import {
  HEADER_BYTES,
  IPV4_BYTES,
  KEY_BYTES,
  KEY_ID_BYTES,
  MAX_NAME_BYTES,
  MAX_SAMPLES,
  MessageType,
  PEN_FRAME_FIXED_BYTES,
  PROTOCOL_VERSION,
  SAMPLE_BYTES,
  type Message,
  type PenSample,
} from "./message";
import { DIAGNOSTICS_BYTES, writeDiagnostics } from "./diagnostics";
import { Writer } from "./writer";

export function encode(message: Message): Uint8Array {
  const length = HEADER_BYTES + bodyBytes(message);
  const writer = new Writer(length);
  writer.u8(PROTOCOL_VERSION);
  writer.u8(MessageType[message.type]);
  writer.u16(length);
  writer.u32(message.seq);
  writeBody(message, writer);
  return writer.result;
}

/** The body's size, after checking the parts whose size can vary. */
function bodyBytes(m: Message): number {
  switch (m.type) {
    case "Hello":
      return 13;
    case "HelloAck":
      return 7;
    case "PairingKey":
      demand(m.keyId.length === KEY_ID_BYTES && m.key.length === KEY_BYTES, "Wrong key size.");
      return KEY_ID_BYTES + KEY_BYTES;
    case "PairingKeyAck":
      demand(m.keyId.length === KEY_ID_BYTES, "Wrong key id size.");
      return KEY_ID_BYTES;
    case "DeviceName": {
      const bytes = new TextEncoder().encode(m.name).length;
      demand(bytes > 0 && bytes <= MAX_NAME_BYTES, "A device name is 1 to 64 bytes.");
      return 1 + bytes;
    }
    case "PenFrame": {
      const samples = m.real.length + m.predicted.length;
      demand(m.real.length > 0 && samples <= MAX_SAMPLES, "A frame has 1 to 32 samples, one of them real.");
      return PEN_FRAME_FIXED_BYTES + samples * SAMPLE_BYTES + (m.view ? 1 : 0);
    }
    case "EstimateUpdate":
      return 16;
    case "ButtonEvent":
    case "ToolEvent":
      return 10;
    case "WantedView":
      return 20;
    case "ShownView":
      return 26;
    case "OwnAddress":
      demand(m.address.length === IPV4_BYTES, "An IPv4 address is 4 bytes.");
      return IPV4_BYTES;
    case "Diagnostics":
      return DIAGNOSTICS_BYTES;
    case "Ping":
      return 8;
    case "Pong":
      return 24;
    case "Bye":
      return 1;
    case "MirrorOffer":
      demand(m.agentKey.length === KEY_BYTES && m.clientKey.length === KEY_BYTES, "Wrong key size.");
      return 4 + 2 * KEY_BYTES;
    case "PictureShown":
      return 8;
    case "MirrorSignal":
      return 9;
    case "ScreenFrames":
      return 12;
  }
}

function writeBody(m: Message, w: Writer): void {
  switch (m.type) {
    case "Hello":
      w.u8(m.minVersion);
      w.u8(m.maxVersion);
      w.u8(m.clientKind);
      w.u16(m.capabilities);
      w.f32(m.surfaceWidthPt);
      w.f32(m.surfaceHeightPt);
      break;
    case "HelloAck":
      w.u8(m.version);
      w.u16(m.maxRateHz);
      w.u16(m.contactTimeoutMs);
      w.u16(m.rangeTimeoutMs);
      break;
    case "PairingKey":
      w.bytes(m.keyId);
      w.bytes(m.key);
      break;
    case "PairingKeyAck":
      w.bytes(m.keyId);
      break;
    case "DeviceName": {
      const name = new TextEncoder().encode(m.name);
      w.u8(name.length);
      w.bytes(name);
      break;
    }
    case "PenFrame":
      w.u16(m.stroke);
      w.u64(m.sentUs);
      w.u8(m.real.length);
      w.u8(m.predicted.length);
      for (const sample of m.real) writeSample(sample, m.sentUs, w);
      for (const sample of m.predicted) writeSample(sample, m.sentUs, w);
      if (m.view) w.u8(m.view);
      break;
    case "EstimateUpdate":
      w.u32(m.updateIndex);
      w.f32(m.pressure);
      w.f32(m.altitudeRad);
      w.f32(m.azimuthRad);
      break;
    case "ButtonEvent":
      w.u64(m.timeUs);
      w.u8(m.kind);
      w.u8(m.phase);
      break;
    case "ToolEvent":
      w.u64(m.timeUs);
      w.u8(m.tool);
      w.u8(m.phase);
      break;
    case "WantedView":
      w.u64(m.timeUs);
      w.f32(m.left);
      w.f32(m.top);
      w.f32(m.size);
      break;
    case "ShownView":
      w.u8(m.number);
      w.u32(m.answers);
      w.u16(m.monitorWidth);
      w.u16(m.monitorHeight);
      for (const { left, top, right, bottom } of [m.area, m.view]) for (const at of [left, top, right, bottom]) w.u16(at);
      w.u8(m.fingers);
      break;
    case "OwnAddress":
      w.bytes(m.address);
      break;
    case "Diagnostics":
      writeDiagnostics(m, w);
      break;
    case "Ping":
      w.u64(m.sentUs);
      break;
    case "Pong":
      w.u64(m.pingUs);
      w.u64(m.receivedUs);
      w.u64(m.sentUs);
      break;
    case "Bye":
      w.u8(m.reason);
      break;
    case "MirrorOffer":
      w.u32(m.mirroring);
      w.bytes(m.agentKey);
      w.bytes(m.clientKey);
      break;
    case "PictureShown":
      w.u64(m.shown);
      break;
    case "MirrorSignal":
      w.u64(m.timeUs);
      w.u8(m.kind);
      break;
    case "ScreenFrames":
      w.u64(m.frameUs);
      w.u32(m.everyUs);
      break;
  }
}

function writeSample(s: PenSample, sentUs: bigint, w: Writer): void {
  const offsetUs = s.timeUs - sentUs;
  demand(offsetUs >= -(2n ** 31n) && offsetUs < 2n ** 31n, "A sample is too far in time from its frame.");
  w.i32(Number(offsetUs));
  w.f32(s.x);
  w.f32(s.y);
  w.f32(s.pressure);
  w.f32(s.altitudeRad);
  w.f32(s.azimuthRad);
  w.f32(s.hoverZ);
  w.u8(s.phase);
  w.u8(s.flags);
  w.u32(s.updateIndex);
}

function demand(valid: boolean, problem: string): void {
  if (!valid) throw new RangeError(problem);
}
