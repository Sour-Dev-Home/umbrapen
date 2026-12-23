import { describe, expect, it } from "vitest";
import cases from "../../docs/protocol/vectors/views.json";
import { fingersMoved, isAtStart, isSame, partOf, partToEdges, placed, startOf, viewBox } from "../src/page/viewPlace";
import type { Edges } from "../src/protocol/message";

const edges = ([left, top, right, bottom]: number[]) => ({ left, top, right, bottom }) as Edges;

describe.each(cases)("the shared placing: $name", (vector) => {
  const [monitorWidth, monitorHeight] = vector.monitor as [number, number];
  const [width, height] = vector.surface as [number, number];
  const monitor = { left: 0, top: 0, right: monitorWidth, bottom: monitorHeight };
  const view = edges(vector.view);
  const start = edges(vector.start);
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
    const preview = partToEdges({ left, top, size }, monitor, surface);
    for (const side of ["left", "top", "right", "bottom"] as const)
      expect(Math.abs(preview[side] - view[side])).toBeLessThanOrEqual(1);
  });

  it("starts where the PC does, and knows it", () => {
    const preview = partToEdges(startOf(monitor, surface), monitor, surface);
    for (const side of ["left", "top", "right", "bottom"] as const)
      expect(Math.abs(preview[side] - start[side])).toBeLessThanOrEqual(1);
    expect(isAtStart(start, monitor, surface)).toBe(true);
    expect(isAtStart(view, monitor, surface)).toBe(isSame(view, start));
  });
});

describe("the view's geometry", () => {
  const area = { left: 0, top: 0, right: 1000, bottom: 500 };
  // The monitor is twice as wide as high. At the start the iPad covers all of its height, 166 px from either side.
  const surface = { width: 800, height: 600 };
  const start = { left: 1 / 6, top: 0, size: 2 / 3 };
  const whole = { left: 0, top: 0, size: 1 };
  const closeTo = (part: { left: number; top: number; size: number }, to: typeof part) => {
    for (const key of ["left", "top", "size"] as const) expect(part[key]).toBeCloseTo(to[key], 9);
  };

  it("starts with the largest part of the iPad's shape, in the middle, so that no strip stays empty", () => {
    closeTo(startOf(area, surface), start);
    const box = viewBox(partToEdges(startOf(area, surface), area, surface), surface);
    expect(box.width).toBeCloseTo(800);
    expect(box.height).toBeCloseTo(600);
    closeTo(startOf(area, { width: 600, height: 800 }), { left: 0.3125, top: 0, size: 0.375 });
  });

  it("knows the start from what lies more than a pixel beside it", () => {
    expect(isAtStart({ left: 167, top: 0, right: 833, bottom: 500 }, area, surface)).toBe(true);
    expect(isAtStart({ left: 169, top: 0, right: 835, bottom: 500 }, area, surface)).toBe(false);
    expect(isAtStart({ left: 172, top: 4, right: 828, bottom: 496 }, area, surface)).toBe(false);
    expect(isAtStart(area, area, surface)).toBe(false);
  });

  it("gives back the part that the edges came from", () => {
    for (const part of [start, whole, { left: 0.1, top: 0.2, size: 0.3 }, { left: 0.1, top: 0, size: 0.8 }])
      closeTo(partOf(partToEdges(part, area, surface), area, surface), part);
  });

  it("reaches the whole monitor, with strips", () => {
    expect(partToEdges(whole, area, surface)).toEqual(area);
    expect(viewBox(area, surface)).toEqual({ left: 0, top: 100, width: 800, height: 400 });
  });

  it("zooms in around the point between the fingers", () => {
    const from = { x: 400, y: 300, apart: 100 };
    closeTo(fingersMoved(start, area, surface, from, { ...from, apart: 200 }), { left: 1 / 3, top: 0.25, size: 1 / 3 });
    const corner = { x: 0, y: 100, apart: 100 };
    closeTo(fingersMoved(whole, area, surface, corner, { ...corner, apart: 400 }), { left: 0, top: 0, size: 0.25 });
  });

  it("moves with one finger or two to every edge, also at the start's size", () => {
    const from = { x: 400, y: 300, apart: 0 };
    // A tenth of the view, which is two thirds of the monitor.
    closeTo(fingersMoved(start, area, surface, from, { x: 320, y: 340, apart: 0 }), { ...start, left: 1 / 6 + 1 / 15 });
    closeTo(fingersMoved(start, area, surface, from, { x: -9000, y: 300, apart: 0 }), { ...start, left: 1 / 3 });
    closeTo(fingersMoved(start, area, surface, from, { x: 9000, y: 300, apart: 0 }), { ...start, left: 0 });
    const half = { left: 0.25, top: 0.25, size: 0.5 };
    const two = { ...from, apart: 100 };
    closeTo(fingersMoved(half, area, surface, two, { x: -9000, y: 9000, apart: 100 }), { left: 0.5, top: 0, size: 0.5 });
  });

  it("keeps the height under the fingers too while the strips above and below go", () => {
    const from = { x: 400, y: 350, apart: 100 };
    // 312.5 px down the monitor before and after: 250 of the 400 px that it fills, then 350 of all 600.
    closeTo(fingersMoved(whole, area, surface, from, { ...from, apart: 200 }), { left: 0.25, top: 0.1875, size: 0.5 });
  });

  it("keeps what is under the fingers there while the strips go", () => {
    const at = { x: 200, y: 300, apart: 100 };
    const part = fingersMoved(whole, area, surface, at, { ...at, apart: 125 });
    const under = (p: typeof part) => {
      const view = partToEdges(p, area, surface);
      const box = viewBox(view, surface);
      return view.left + ((200 - box.left) / box.width) * (view.right - view.left);
    };
    expect(part.size).toBeCloseTo(0.8);
    expect(under(part)).toBeCloseTo(under(whole));
  });

  it("stops at a tenth and at the whole, and takes fingers that meet for close ones", () => {
    const from = { x: 400, y: 300, apart: 100 };
    expect(fingersMoved(whole, area, surface, from, { ...from, apart: 5000 }).size).toBe(0.1);
    expect(fingersMoved({ left: 0.5, top: 0, size: 0.5 }, area, surface, from, { ...from, apart: 1 })).toEqual(whole);
    const close = fingersMoved(whole, area, surface, { ...from, apart: 0 }, { ...from, apart: 80 });
    expect(close.size).toBe(0.5);
  });
});
