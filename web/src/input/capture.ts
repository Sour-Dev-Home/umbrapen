// PointerEvent fields to a sample (spec-v0 §2). Pure.
// What Safari gives: docs/raw-sources/web-pointer-webrtc-crypto.md.
import { MAX_ALTITUDE_RAD, MAX_AZIMUTH_RAD, PenPhase, type PenSample } from "../protocol/message";

/** The fields of a PointerEvent that a sample comes from. */
export interface PointerFields {
  type: string;
  pointerType: string;
  clientX: number;
  clientY: number;
  buttons: number;
  pressure: number;
  timeStamp: number;
  tiltX?: number;
  tiltY?: number;
  altitudeAngle?: number;
  azimuthAngle?: number;
}

export interface SurfaceRect {
  left: number;
  top: number;
  width: number;
  height: number;
}

/**
 * The sample an event stands for, or undefined when it isn't the pen's or isn't one we use. `nowUs` stands in for a
 * `timeStamp` that isn't a finite number.
 */
export function sampleFrom(event: PointerFields, surface: SurfaceRect, nowUs: bigint): PenSample | undefined {
  if (event.pointerType !== "pen") return undefined;
  const phase = phaseOf(event.type, event.buttons);
  if (phase === undefined) return undefined;
  const inContact = phase === PenPhase.Down || phase === PenPhase.Move;
  // A position needs a surface with a size. The end of a stroke must get through without one: a lost end would hold
  // the pen down on the PC, and FrameBuilder sends it where the pen last was.
  const hasSize = surface.width > 0 && surface.height > 0;
  if (!hasSize && (inContact || phase === PenPhase.Hover)) return undefined;
  return {
    timeUs: Number.isFinite(event.timeStamp) ? BigInt(Math.max(0, Math.round(event.timeStamp * 1000))) : nowUs,
    x: limit((event.clientX - surface.left) / surface.width, 1),
    y: limit((event.clientY - surface.top) / surface.height, 1),
    pressure: inContact ? limit(event.pressure, 1) : 0,
    ...anglesOf(event),
    hoverZ: NaN,
    phase,
    flags: 0,
    updateIndex: 0,
  };
}

function phaseOf(type: string, buttons: number): PenPhase | undefined {
  // Bit 0 of `buttons` is the tip touching (W3C Pointer Events, buttons) [NEEDS VERIFICATION: in Safari].
  const tip = (buttons & 1) !== 0;
  switch (type) {
    case "pointerdown":
      // The barrel button alone also fires pointerdown.
      return tip ? PenPhase.Down : PenPhase.Hover;
    case "pointermove":
      return tip ? PenPhase.Move : PenPhase.Hover;
    case "pointerup":
      return PenPhase.Up;
    case "pointercancel":
    case "lostpointercapture":
      return PenPhase.Cancel;
    case "pointerleave":
      return PenPhase.Leave;
    default:
      return undefined;
  }
}

function anglesOf(event: PointerFields): { altitudeRad: number; azimuthRad: number } {
  const derived = fromTilt(event.tiltX ?? 0, event.tiltY ?? 0);
  const altitude = event.altitudeAngle ?? derived.altitudeRad;
  const azimuth = event.azimuthAngle ?? derived.azimuthRad;
  return {
    altitudeRad: Number.isFinite(altitude) ? limit(altitude, MAX_ALTITUDE_RAD) : NaN,
    azimuthRad: Number.isFinite(azimuth) ? limit(azimuth, MAX_AZIMUTH_RAD) : NaN,
  };
}

/**
 * The reverse of W3C's spherical2tilt (docs/raw-sources/w3c-pointer-events-tilt-conversion.md):
 * tan(tiltX) = cos(azimuth) / tan(altitude), tan(tiltY) = sin(azimuth) / tan(altitude).
 * A tilt of 0, 0 is also what a browser without tilt reports, so it counts as unknown.
 */
function fromTilt(tiltXDeg: number, tiltYDeg: number): { altitudeRad: number; azimuthRad: number } {
  if (tiltXDeg === 0 && tiltYDeg === 0) return { altitudeRad: NaN, azimuthRad: NaN };
  const tanX = Math.tan((tiltXDeg * Math.PI) / 180);
  const tanY = Math.tan((tiltYDeg * Math.PI) / 180);
  const turn = 2 * Math.PI;
  return {
    altitudeRad: Math.atan(1 / Math.hypot(tanX, tanY)),
    azimuthRad: (Math.atan2(tanY, tanX) + turn) % turn,
  };
}

/** `value` within 0..max; a value that isn't a number becomes 0. */
const limit = (value: number, max: number): number => (value > 0 ? Math.min(value, max) : 0);
