// Made-up JPEG beginnings for the tests: the markers and the frame header, without a picture behind them.

export const segment = (marker: number, content: number[]) => [
  0xff,
  marker,
  (content.length + 2) >> 8,
  (content.length + 2) & 0xff,
  ...content,
];

export const sof = (width: number, height: number, marker = 0xc0) =>
  segment(marker, [8, height >> 8, height & 0xff, width >> 8, width & 0xff, 1, 1, 0x11, 0]);

export const jpeg = (width: number, height: number) =>
  Uint8Array.from([0xff, 0xd8, ...segment(0xe0, [0x4a, 0x46, 0x49, 0x46, 0]), ...sof(width, height), 0xff, 0xd9]);
