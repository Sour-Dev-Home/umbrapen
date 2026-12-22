import { describe, expect, it } from "vitest";
import { jpegSize } from "../src/protocol/jpeg";
import { jpeg, segment, sof } from "./jpegBytes";

const SOI = [0xff, 0xd8];
const bytes = (...parts: number[][]) => Uint8Array.from(parts.flat());

describe("the size a JPEG says it has", () => {
  it("is read from a baseline and from a progressive frame header", () => {
    expect(jpegSize(jpeg(1920, 1080))).toEqual({ width: 1920, height: 1080 });
    expect(jpegSize(bytes(SOI, sof(3, 2, 0xc2)))).toEqual({ width: 3, height: 2 });
  });

  it("is found behind other segments and fill bytes", () => {
    // A thumbnail's own frame header inside a segment doesn't count.
    const thumbnail = segment(0xe1, sof(8, 8));
    const tables = [0xc4, 0xc8, 0xcc, 0xdb].flatMap((marker) => segment(marker, [0, 0, 1, 0, 1]));

    expect(jpegSize(bytes(SOI, thumbnail, tables, [0xff, 0xff], sof(640, 480)))).toEqual({ width: 640, height: 480 });
  });

  it("reports a huge one as it stands", () => {
    expect(jpegSize(jpeg(65535, 65535))).toEqual({ width: 65535, height: 65535 });
  });

  it("is unknown for every truncation that cuts the frame header", () => {
    const whole = jpeg(64, 48);
    const needed = whole.length - 2; // Without the end marker.
    for (let length = 0; length < needed; length++) expect(jpegSize(whole.subarray(0, length))).toBeUndefined();
  });

  it("stays inside the view it was given", () => {
    const whole = jpeg(64, 48);

    expect(jpegSize(whole.subarray(0, 8))).toBeUndefined();
  });

  it.each([
    ["no start marker", bytes([0, 0], sof(1, 1))],
    ["bytes between segments", bytes(SOI, [0, 0], sof(1, 1))],
    ["a segment length under 2", bytes(SOI, [0xff, 0xe0, 0, 0], sof(1, 1))],
    ["a segment length past the end", bytes(SOI, [0xff, 0xe0, 0xff, 0xff], sof(1, 1))],
    ["a frame header too short for its sizes", bytes(SOI, segment(0xc0, [8, 0, 1]), [0, 1])],
    ["a scan before any frame header", bytes(SOI, segment(0xda, []), sof(1, 1))],
    ["the end before any frame header", bytes(SOI, [0xff, 0xd9], sof(1, 1))],
    ["a second start marker", bytes(SOI, SOI, sof(1, 1))],
    ["a hierarchical JPEG", bytes(SOI, segment(0xde, [8, 0, 1, 0, 1]), sof(1, 1))],
    ["nothing but fill bytes", new Uint8Array(100_000).fill(0xff).fill(0xd8, 1, 2)],
    ["a second frame header", bytes(SOI, sof(8, 8), segment(0xc4, [0, 0]), sof(640, 480, 0xc2))],
    ["bytes that hide what follows the frame header", bytes(SOI, sof(8, 8), [0, 0], sof(640, 480))],
  ])("is unknown for %s", (_name, input) => {
    expect(jpegSize(input)).toBeUndefined();
  });

  it.each([0x00, 0x01, 0x02, 0xbf, 0xd0, 0xd1, 0xd2, 0xd3, 0xd4, 0xd5, 0xd6, 0xd7])(
    "is unknown when marker %i, which has no length, could hide the real frame header",
    (marker) => {
      // Read as a segment, the marker would swallow the real header and leave the decoy.
      const real = sof(60_000, 60_000);
      const decoy = bytes(SOI, [0xff, marker, 0, real.length + 2], real, sof(8, 8));

      expect(jpegSize(decoy)).toBeUndefined();
    },
  );

  it("is read when a scan follows the frame header", () => {
    expect(jpegSize(bytes(SOI, sof(8, 8), segment(0xda, [1, 1, 0]), [1, 2, 0xff, 0, 3]))).toEqual({
      width: 8,
      height: 8,
    });
  });

  it("ends for any bytes", () => {
    let seed = 1;
    for (let run = 0; run < 2_000; run++) {
      const garbage = new Uint8Array(run % 64);
      for (let i = 0; i < garbage.length; i++) garbage[i] = (seed = (seed * 48271) % 2147483647) % 256;
      if (garbage.length > 1) garbage.set(SOI);
      expect(() => jpegSize(garbage)).not.toThrow();
    }
  });
});
