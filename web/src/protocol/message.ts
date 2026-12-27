// The messages of spec-v0 §3 and their wire numbers. NaN means unknown (§2).
import type { Diagnostics } from "./diagnostics";

export const PROTOCOL_VERSION = 0;
export const HEADER_BYTES = 8;
export const KEY_ID_BYTES = 16;
export const KEY_BYTES = 32;
export const MAX_NAME_BYTES = 64;
export const IPV4_BYTES = 4;
/** The most samples in one pen frame, so that a sealed frame fits in one datagram. */
export const MAX_SAMPLES = 32;
/** A sample's `flags`, bit 4 (spec-v0 §2). */
export const ERASER_FLAG = 1 << 4;
export const PEN_FRAME_FIXED_BYTES = 12;
export const SAMPLE_BYTES = 34;
/** The f32 values nearest to the angle limits, which are themselves allowed (§3). */
export const MAX_ALTITUDE_RAD = Math.fround(Math.PI / 2);
export const MAX_AZIMUTH_RAD = Math.fround(Math.PI * 2);

export const MessageType = {
  Hello: 0x01,
  HelloAck: 0x02,
  PairingKey: 0x03,
  PairingKeyAck: 0x04,
  DeviceName: 0x05,
  PenFrame: 0x10,
  EstimateUpdate: 0x11,
  ButtonEvent: 0x12,
  Diagnostics: 0x13,
  ToolEvent: 0x14,
  WantedView: 0x15,
  ShownView: 0x16,
  OwnAddress: 0x17,
  Ping: 0x20,
  Pong: 0x21,
  Bye: 0x30,
  MirrorOffer: 0x40,
  PictureShown: 0x41,
  MirrorSignal: 0x42,
  ScreenFrames: 0x43,
} as const;

export const PenPhase = { Hover: 0, Down: 1, Move: 2, Up: 3, Cancel: 4, Leave: 5 } as const;
export type PenPhase = (typeof PenPhase)[keyof typeof PenPhase];

export const ClientKind = { Web: 1, Native: 2 } as const;
export const ButtonKind = { DoubleTap: 1, Squeeze: 2, TwoFingerTap: 3, ThreeFingerTap: 4 } as const;
export const ButtonPhase = { Began: 1, Ended: 2 } as const;
/** A button on the page's bar (spec-v0 §3, `ToolEvent`): a tool's id, never a key. */
export const ToolId = { Undo: 1, Redo: 2 } as const;
export type ToolId = (typeof ToolId)[keyof typeof ToolId];
/** What the page tells the PC about a mirroring (spec-v0 §3, `MirrorSignal`). */
export const MirrorSignalKind = { Touch: 1, Stop: 2 } as const;
export type MirrorSignalKind = (typeof MirrorSignalKind)[keyof typeof MirrorSignalKind];

export interface PenSample {
  /** The sender's monotonic clock, in microseconds. */
  timeUs: bigint;
  /** 0..1 of the capture surface, from the left. */
  x: number;
  /** 0..1 of the capture surface, from the top. */
  y: number;
  /** 0..1; 0 when not in contact. */
  pressure: number;
  /** 0 (flat) to π/2 (upright), or NaN. */
  altitudeRad: number;
  /** 0 to 2π, clockwise from +x, or NaN. */
  azimuthRad: number;
  /** 0..1, 1 = farthest; NaN in contact or when unsupported. */
  hoverZ: number;
  phase: PenPhase;
  /** Bits from §2: predicted, coalesced, pressure estimated, angles estimated, eraser, barrel. */
  flags: number;
  /** Matches a later EstimateUpdate; 0 = none. */
  updateIndex: number;
}

/** A part of the monitor by its edges, in the monitor's pixels. Right and bottom are outside it. */
export interface Edges {
  left: number;
  top: number;
  right: number;
  bottom: number;
}

/** Bits of `ShownView.fingers`: which fingers may move the view. The user chooses on the PC. */
export const ViewFingers = { One: 1, Two: 2 } as const;

/** The view that the PC has now (spec-v0 §5, "The view"). */
export interface ShownView {
  /** 1 to 255. A pen frame names it, and one that names another is dropped. */
  number: number;
  /** The `seq` of the newest `WantedView` that this answers, 0 for none. */
  answers: number;
  monitorWidth: number;
  monitorHeight: number;
  /** What the view may move over: the whole monitor. */
  area: Edges;
  /** The part of the area that the iPad covers. */
  view: Edges;
  /** Bits of ViewFingers. Others may come later. */
  fingers: number;
}

export type Message = { seq: number } & (
  | {
      type: "Hello";
      minVersion: number;
      maxVersion: number;
      clientKind: number;
      capabilities: number;
      surfaceWidthPt: number;
      surfaceHeightPt: number;
    }
  | { type: "HelloAck"; version: number; maxRateHz: number; contactTimeoutMs: number; rangeTimeoutMs: number }
  | { type: "PairingKey"; keyId: Uint8Array; key: Uint8Array }
  | { type: "PairingKeyAck"; keyId: Uint8Array }
  | { type: "DeviceName"; name: string }
  // `view` is the number of the view the pen was drawn on; left out means 0, none, which the PC drops.
  | { type: "PenFrame"; stroke: number; sentUs: bigint; real: PenSample[]; predicted: PenSample[]; view?: number }
  | { type: "EstimateUpdate"; updateIndex: number; pressure: number; altitudeRad: number; azimuthRad: number }
  | { type: "ButtonEvent"; timeUs: bigint; kind: number; phase: number }
  | { type: "ToolEvent"; timeUs: bigint; tool: number; phase: number }
  // In fractions of the monitor; what `size` means is in page/viewPlace.ts. The PC moves it inside.
  | { type: "WantedView"; timeUs: bigint; left: number; top: number; size: number }
  | ({ type: "ShownView" } & ShownView)
  // The IPv4 address that the PC listens on. Only the app is told, so the page does nothing with it.
  | { type: "OwnAddress"; address: Uint8Array }
  | ({ type: "Diagnostics" } & Diagnostics)
  | { type: "Ping"; sentUs: bigint }
  | { type: "Pong"; pingUs: bigint; receivedUs: bigint; sentUs: bigint }
  | { type: "Bye"; reason: number }
  // The keys of one mirroring (spec-v0 §5, "Mirroring"). They are secrets: never log or store them.
  | { type: "MirrorOffer"; mirroring: number; agentKey: Uint8Array; clientKey: Uint8Array }
  | { type: "PictureShown"; shown: bigint }
  | { type: "MirrorSignal"; timeUs: bigint; kind: number }
  // When the client's display changes. Only the app sends it.
  | { type: "ScreenFrames"; frameUs: bigint; everyUs: number }
);

export type DecodeError =
  | "TooShort"
  | "BadVersion"
  | "LengthMismatch"
  | "UnknownType"
  | "Truncated"
  | "NotANumber"
  | "OutOfRange"
  | "InvalidText";

export type DecodeResult = { ok: true; message: Message } | { ok: false; error: DecodeError };
