// The size a JPEG gives itself, read before the browser is asked to decode it: the decoder takes its memory by this
// size, not by the picture's header. The marker layout is that of ITU-T T.81, annex B.

const Marker = { Fill: 0xff, Start: 0xd8, End: 0xd9, Scan: 0xda, Hierarchical: 0xde } as const;
/** 0xC0 to 0xCF are frame headers, but for the Huffman tables, a reserved one and the arithmetic conditioning. */
const NOT_A_FRAME = [0xc4, 0xc8, 0xcc];
/** Length, precision, height and width. */
const FRAME_SIZE_BYTES = 7;

/**
 * Markers without a length: 0x00 is none at all, 0x01 is TEM, 0xD0 to 0xD7 are restarts. The reserved ones from 0x02 to
 * 0xBF define none either. Read as a segment, one could hide the frame header that the decoder finds.
 */
const hasNoLength = (marker: number) => marker < 0xc0 || (marker >= 0xd0 && marker <= 0xd7);

/** The size in the only frame header before the first scan, or undefined when that can't be told. Never throws. */
export function jpegSize(bytes: Uint8Array): { width: number; height: number } | undefined {
  if (bytes[0] !== Marker.Fill || bytes[1] !== Marker.Start) return undefined;
  const u16 = (at: number) => (bytes[at]! << 8) | bytes[at + 1]!;
  let size: { width: number; height: number } | undefined;
  let at = 2;
  // Every round moves on by at least two bytes, or returns.
  while (bytes[at] === Marker.Fill) {
    while (bytes[at] === Marker.Fill) at++;
    const marker = bytes[at++];
    if (marker === Marker.Scan || marker === Marker.End) return size;
    if (marker === undefined || at + 2 > bytes.length || hasNoLength(marker)) return undefined;
    if (marker === Marker.Start || marker === Marker.Hierarchical) return undefined;
    const length = u16(at);
    if (length < 2 || at + length > bytes.length) return undefined;
    if (marker <= 0xcf && !NOT_A_FRAME.includes(marker)) {
      if (size !== undefined || length < FRAME_SIZE_BYTES) return undefined;
      size = { width: u16(at + 5), height: u16(at + 3) };
    }
    at += length;
  }
  return at === bytes.length ? size : undefined;
}
