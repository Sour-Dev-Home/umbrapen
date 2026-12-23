// Where the view and its pictures lie on the iPad (spec-v0 §5, "The view"). Pure. The PC has the last word on all of
// this, in agent/src/Core/Pen/PenView.cs and AreaMapper.cs; docs/protocol/vectors/views.json keeps the two together.
import type { Fingers } from "../input/pinch";
import type { Edges } from "../protocol/message";
import type { Size } from "./barPlace";

/**
 * A part of the monitor. `left` and `top` are in fractions of it. A part of size 1 is the smallest one in the surface's
 * shape that holds the whole monitor; what of a part would lie beside the monitor leaves a strip of the surface empty.
 */
export interface Part {
  left: number;
  top: number;
  size: number;
}

/** In CSS px of the surface. */
export interface Box {
  left: number;
  top: number;
  width: number;
  height: number;
}

const MIN_SIZE = 0.1;
/** The PC rounds to whole pixels. A hair more, for what the numbers here lose. */
const ROUNDING_PX = 1.001;
/** Closer fingers count as this far apart: the space between two finger tips is no zoom any more. */
const MIN_APART_PX = 40;

const clamp = (value: number, min: number, max: number) => Math.max(min, Math.min(value, max));
const widthOf = ({ left, right }: Edges) => right - left;
const heightOf = ({ top, bottom }: Edges) => bottom - top;

export const isSame = (a: Edges, b: Edges): boolean =>
  a.left === b.left && a.top === b.top && a.right === b.right && a.bottom === b.bottom;

/** How many times wider than the area's shape the surface's shape is. */
const shapeOf = (area: Edges, surface: Size) => surface.width / surface.height / (widthOf(area) / heightOf(area));

/** What a part of this size covers, in fractions of the area. */
const sidesOf = (shape: number, size: number) => ({
  width: Math.min(1, size * Math.max(1, shape)),
  height: Math.min(1, size * Math.max(1, 1 / shape)),
});

/** Where a session begins: the largest part in the middle that fills the surface. */
export function startOf(area: Edges, surface: Size): Part {
  const shape = shapeOf(area, surface);
  const size = clamp(Math.min(shape, 1 / shape), MIN_SIZE, 1);
  const { width, height } = sidesOf(shape, size);
  return { left: (1 - width) / 2, top: (1 - height) / 2, size };
}

export function isAtStart(view: Edges, area: Edges, surface: Size): boolean {
  const start = partToEdges(startOf(area, surface), area, surface);
  const isNear = (a: number, b: number) => Math.abs(a - b) <= ROUNDING_PX;
  return isNear(view.left, start.left) && isNear(view.top, start.top)
    && isNear(widthOf(view), widthOf(start)) && isNear(heightOf(view), heightOf(start));
}

export const partOf = (view: Edges, area: Edges, surface: Size): Part => ({
  left: (view.left - area.left) / widthOf(area),
  top: (view.top - area.top) / heightOf(area),
  size:
    Math.max(widthOf(view) / surface.width, heightOf(view) / surface.height) /
    Math.max(widthOf(area) / surface.width, heightOf(area) / surface.height),
});

/** The nearest part that lies inside the area and isn't too small. */
function inside({ left, top, size }: Part, area: Edges, surface: Size): Part {
  const within = clamp(size, MIN_SIZE, 1);
  const { width, height } = sidesOf(shapeOf(area, surface), within);
  return { left: clamp(left, 0, 1 - width), top: clamp(top, 0, 1 - height), size: within };
}

/** What the PC will make of the part, but for its rounding to whole pixels. */
export function partToEdges(part: Part, area: Edges, surface: Size): Edges {
  const { left, top, size } = inside(part, area, surface);
  const { width, height } = sidesOf(shapeOf(area, surface), size);
  const from = { left: area.left + left * widthOf(area), top: area.top + top * heightOf(area) };
  return { ...from, right: from.left + width * widthOf(area), bottom: from.top + height * heightOf(area) };
}

/** Where the view lies on the surface: as large as it fits, in the middle, as the PC maps the pen. */
export function viewBox(view: Edges, { width, height }: Size): Box {
  const scale = Math.min(width / widthOf(view), height / heightOf(view));
  const box = { width: widthOf(view) * scale, height: heightOf(view) * scale };
  return { ...box, left: (width - box.width) / 2, top: (height - box.height) / 2 };
}

/** Where a picture lies while this view shows. `picture` is in fractions of the monitor, as its header has them. */
export function placed(picture: Edges, monitor: Size, view: Edges, surface: Size): Box {
  const box = viewBox(view, surface);
  const scale = box.width / widthOf(view);
  return {
    left: box.left + (picture.left * monitor.width - view.left) * scale,
    top: box.top + (picture.top * monitor.height - view.top) * scale,
    width: widthOf(picture) * monitor.width * scale,
    height: heightOf(picture) * monitor.height * scale,
  };
}

/** The part after a gesture that began at `part`: what was under the finger, or between the two, stays there. */
export function fingersMoved(part: Part, area: Edges, surface: Size, from: Fingers, to: Fingers): Part {
  const zoom = Math.max(to.apart, MIN_APART_PX) / Math.max(from.apart, MIN_APART_PX);
  const size = clamp(part.size / zoom, MIN_SIZE, 1);
  /** How far into a view of this size the place lies, in fractions of the area. */
  const into = (of: number, { x, y }: Fingers) => {
    const sides = sidesOf(shapeOf(area, surface), of);
    const box = viewBox(partToEdges({ left: 0, top: 0, size: of }, area, surface), surface);
    return { x: ((x - box.left) / box.width) * sides.width, y: ((y - box.top) / box.height) * sides.height };
  };
  const before = into(part.size, from);
  const after = into(size, to);
  return inside({ left: part.left + before.x - after.x, top: part.top + before.y - after.y, size }, area, surface);
}
