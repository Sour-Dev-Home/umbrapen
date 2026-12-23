import { describe, expect, it } from "vitest";
import cases from "../../docs/protocol/vectors/views.json";
import { fingersMoved, isWhole, partOf, partToEdges, placed, viewBox, WHOLE } from "../src/page/viewPlace";
import type { Edges } from "../src/protocol/message";

const edges = ([left, top, right, bottom]: number[]) => ({ left, top, right, bottom }) as Edges;

describe.each(cases)("the shared placing: $name", (vector) => {
  const [monitorWidth, monitorHeight] = vector.monitor as [number, number];
  const [width, height] = vector.surface as [number, number];
  const view = edges(vector.view);
  const surface = { width, height };
  const box = viewBox(view, surface);
  /** One pixel of the monitor in fractions of the surface. */
  const pixel = { x: box.width / (view.right - view.left) / width, y: box.height / (view.bottom - view.top) / height };
  const inPixels = (x: number, y: number, at: number[]) => {
    expect(Math.abs(x / width - at[0]!) / pixel.x).toBeLessThan(1);
    expect(Math.abs(y / height - at[1]!) / pixel.y).toBeLessThan(1);
  };

  it("puts the corners of a picture of the view, and of an older one, where the tip lands", () => {
    for (const [picture, first] of [
      [view, 0],
      [edges(vector.picture), 5],
    ] as const) {
      // As they come in a picture's header: fractions of the monitor in 32 bits.
      const from = {
        left: Math.fround(picture.left / monitorWidth),
        top: Math.fround(picture.top / monitorHeight),
        right: Math.fround(picture.right / monitorWidth),
        bottom: Math.fround(picture.bottom / monitorHeight),
      };
      const at = placed(from, { width: monitorWidth, height: monitorHeight }, view, surface);
      const corners = [
        [at.left, at.top],
        [at.left + at.width, at.top],
        [at.left, at.top + at.height],
        [at.left + at.width, at.top + at.height],
      ];
      corners.forEach(([x, y], i) => inPixels(x!, y!, vector.points[first + i]!.at));
    }
  });

  it("previews within a pixel of what the PC makes of the same wish", () => {
    const [left, top, size] = vector.wanted as [number, number, number];
    const preview = partToEdges({ left, top, size }, edges(vector.area));
    for (const side of ["left", "top", "right", "bottom"] as const)
      expect(Math.abs(preview[side] - view[side])).toBeLessThanOrEqual(1);
  });
});

describe("the view's geometry", () => {
  const area = { left: 100, top: 0, right: 1100, bottom: 500 };
  // The area is twice as wide as high, so it fills the width and leaves 100 px above and below.
  const surface = { width: 800, height: 600 };

  it("knows the whole area from a part of it", () => {
    expect(isWhole(area, area)).toBe(true);
    expect(isWhole({ ...area, right: 1099 }, area)).toBe(false);
    expect(partOf(area, area)).toEqual(WHOLE);
    expect(partOf({ left: 350, top: 125, right: 850, bottom: 375 }, area)).toEqual({ left: 0.25, top: 0.25, size: 0.5 });
  });

  it("zooms in around the point between the fingers", () => {
    const from = { x: 400, y: 300, apart: 100 };
    expect(fingersMoved(WHOLE, area, surface, from, { ...from, apart: 200 })).toEqual({ left: 0.25, top: 0.25, size: 0.5 });
    const corner = { x: 0, y: 100, apart: 100 };
    expect(fingersMoved(WHOLE, area, surface, corner, { ...corner, apart: 400 })).toEqual({ left: 0, top: 0, size: 0.25 });
  });

  it("moves with the fingers, as far as the area goes", () => {
    const part = { left: 0.25, top: 0.25, size: 0.5 };
    const from = { x: 400, y: 300, apart: 100 };
    // 80 px are a tenth of the view, which is half of the area.
    const moved = fingersMoved(part, area, surface, from, { x: 320, y: 340, apart: 100 });
    expect(moved.left).toBeCloseTo(0.3);
    expect(moved.top).toBeCloseTo(0.2);
    expect(fingersMoved(part, area, surface, from, { x: -9000, y: 9000, apart: 100 })).toEqual({ left: 0.5, top: 0, size: 0.5 });
  });

  it("stops at a tenth and at the whole, and takes fingers that meet for close ones", () => {
    const from = { x: 400, y: 300, apart: 100 };
    expect(fingersMoved(WHOLE, area, surface, from, { ...from, apart: 5000 }).size).toBe(0.1);
    expect(fingersMoved({ left: 0.5, top: 0, size: 0.5 }, area, surface, from, { ...from, apart: 1 })).toEqual(WHOLE);
    const close = fingersMoved(WHOLE, area, surface, { ...from, apart: 0 }, { ...from, apart: 80 });
    expect(close.size).toBe(0.5);
  });
});
