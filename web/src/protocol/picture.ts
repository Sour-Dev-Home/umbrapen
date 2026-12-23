// What the agent's mirroring packets hold (spec-v0 §5, "Mirroring"): a picture or a keep-alive. These aren't §3
// messages, whose length field is too small for a picture.
import type { DecodeError } from "./message";
import { Reader } from "./reader";

/** The header this version knows. A newer one may be longer. */
export const PICTURE_HEADER_BYTES = 23;
/** What is left of a packet of 1,000,000 bytes after its header and tag. */
export const MAX_PICTURE_BYTES = 999_971;
/** The longer side of a picture, in pixels (ADR 0016). */
export const MAX_SIDE_PIXELS = 1920;

const ContentType = { Picture: 1, KeepAlive: 2, Paused: 3 } as const;

export interface Picture {
  /** The number of the view it was made for. */
  view: number;
  width: number;
  height: number;
  /** The edges of the part of the monitor it shows, in fractions of the monitor. */
  left: number;
  top: number;
  right: number;
  bottom: number;
  /** Points into the decoded bytes. The JPEG itself isn't looked at. */
  jpeg: Uint8Array;
}

/**
 * An accepted result without a picture means nothing to draw: a keep-alive, or an unknown type. With `paused`, the last
 * picture must go too.
 */
export type PictureResult =
  | { ok: true; picture: Picture | undefined; paused?: true }
  | { ok: false; error: DecodeError };

const fail = (error: DecodeError): PictureResult => ({ ok: false, error });

/** Never throws, and copies nothing. */
export function decodePicture(bytes: Uint8Array): PictureResult {
  if (bytes.length === 0) return fail("TooShort");
  if (bytes.length > MAX_PICTURE_BYTES) return fail("OutOfRange");
  if (bytes[0] === ContentType.KeepAlive)
    return bytes.length === 1 ? { ok: true, picture: undefined } : fail("LengthMismatch");
  if (bytes[0] === ContentType.Paused)
    return bytes.length === 1 ? { ok: true, picture: undefined, paused: true } : fail("LengthMismatch");
  // A type of a newer minor version: it counts as handled, and nothing is done with it.
  if (bytes[0] !== ContentType.Picture) return { ok: true, picture: undefined };
  if (bytes.length <= PICTURE_HEADER_BYTES) return fail("Truncated");
  // Where the JPEG starts. A newer minor version may send a longer header, whose extra bytes are ignored.
  const start = bytes[1]!;
  if (start < PICTURE_HEADER_BYTES || start > bytes.length) return fail("LengthMismatch");
  if (start === bytes.length) return fail("Truncated");

  const r = new Reader(bytes.subarray(2, PICTURE_HEADER_BYTES));
  const picture: Picture = {
    view: r.u8(),
    width: r.u16(),
    height: r.u16(),
    left: r.f32(),
    top: r.f32(),
    right: r.f32(),
    bottom: r.f32(),
    jpeg: bytes.subarray(start),
  };
  const error = check(picture);
  return error === undefined ? { ok: true, picture } : fail(error);
}

function check(p: Picture): DecodeError | undefined {
  const side = (pixels: number) => pixels > 0 && pixels <= MAX_SIDE_PIXELS;
  if (!side(p.width) || !side(p.height)) return "OutOfRange";
  if ([p.left, p.top, p.right, p.bottom].some(Number.isNaN)) return "NotANumber";
  const inside = p.left >= 0 && p.left < p.right && p.right <= 1 && p.top >= 0 && p.top < p.bottom && p.bottom <= 1;
  return inside ? undefined : "OutOfRange";
}
