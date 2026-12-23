import { describe, expect, it } from "vitest";
import cases from "../../docs/protocol/vectors/views.json";
import { fingersMoved, isAtStart, isSame, partOf, partToEdges, placed, startOf, viewBox } from "../src/page/viewPlace";
import type { Edges } from "../src/protocol/message";
import { placeCases, type PlaceStep, type Three, type Two } from "./inputVectors";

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

const toPart = ([left, top, size]: Three) => ({ left, top, size });
const toFingers = ([x, y, apart]: Three) => ({ x, y, apart });

/** Compares numbers in their order, to 9 digits, or all of them where the case is `exact`. */
function same(got: object, expected: readonly number[], keys: readonly string[], exact = false) {
  const numbers = keys.map((key) => (got as Record<string, number>)[key]!);
  expect(numbers).toHaveLength(expected.length);
  numbers.forEach((number, i) => (exact ? expect(number).toBe(expected[i]) : expect(number).toBeCloseTo(expected[i]!, 9)));
}
const PART = ["left", "top", "size"];
const EDGES = ["left", "top", "right", "bottom"];
const BOX = ["left", "top", "width", "height"];

function check([monitorWidth, monitorHeight]: Two, step: PlaceStep) {
  const area = { left: 0, top: 0, right: monitorWidth, bottom: monitorHeight };
  const surface = { width: step.surface[0], height: step.surface[1] };
  switch (step.do) {
    case "start": {
      const start = startOf(area, surface);
      same(start, step.part, PART);
      return same(viewBox(partToEdges(start, area, surface), surface), step.box, BOX);
    }
    case "atStart":
      return expect(isAtStart(edges(step.view), area, surface), String(step.view)).toBe(step.is);
    case "back":
      return same(partOf(partToEdges(toPart(step.part), area, surface), area, surface), step.part, PART);
    case "edges": {
      const view = partToEdges(toPart(step.part), area, surface);
      same(view, step.view, EDGES, step.exact);
      return same(viewBox(view, surface), step.box, BOX, step.exact);
    }
    case "fingers": {
      const { part, from, to, becomes } = step;
      const moved = fingersMoved(toPart(part), area, surface, toFingers(from), toFingers(to));
      return same(moved, becomes, PART, step.exact);
    }
    case "under": {
      const view = partToEdges(toPart(step.part), area, surface);
      const box = viewBox(view, surface);
      const x = view.left + ((step.at[0] - box.left) / box.width) * (view.right - view.left);
      const y = view.top + ((step.at[1] - box.top) / box.height) * (view.bottom - view.top);
      return same({ x, y }, step.pixel, ["x", "y"]);
    }
    default:
      throw new Error(`unknown step ${JSON.stringify(step satisfies never)}`);
  }
}

describe("the view's geometry, as in the app", () => {
  it.each(placeCases)("$name", ({ monitor, steps }) => {
    expect.hasAssertions();
    for (const step of steps) check(monitor, step);
  });
});
