// Where the view and its pictures lie on the iPad (spec-v0 §5, "The view"). Pure. The PC has the last word on all of
// this, in agent/src/Core/Pen/PenView.cs and AreaMapper.cs; docs/protocol/vectors/views.json keeps the two together.
import type { Fingers } from "../input/pinch";
import type { Edges } from "../protocol/message";
import type { Size } from "./barPlace";

/** A part of the drawing area, in fractions of it. It has the area's shape, so one size is enough. */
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

export const WHOLE: Part = { left: 0, top: 0, size: 1 };
const MIN_SIZE = 0.1;
/** Closer fingers count as this far apart: the space between two finger tips is no zoom any more. */
const MIN_APART_PX = 40;

const clamp = (value: number, min: number, max: number) => Math.max(min, Math.min(value, max));
const widthOf = ({ left, right }: Edges) => right - left;
const heightOf = ({ top, bottom }: Edges) => bottom - top;

export const isWhole = (view: Edges, area: Edges): boolean =>
  view.left === area.left && view.top === area.top && view.right === area.right && view.bottom === area.bottom;

export const partOf = (view: Edges, area: Edges): Part => ({
  left: (view.left - area.left) / widthOf(area),
  top: (view.top - area.top) / heightOf(area),
  size: widthOf(view) / widthOf(area),
});

/** The nearest part that lies inside the area and isn't too small. */
function inside({ left, top, size }: Part): Part {
  const within = clamp(size, MIN_SIZE, 1);
  return { left: clamp(left, 0, 1 - within), top: clamp(top, 0, 1 - within), size: within };
}

/** What the PC will make of the part, but for its rounding to whole pixels. */
export function partToEdges(part: Part, area: Edges): Edges {
  const { left, top, size } = inside(part);
  const from = { left: area.left + left * widthOf(area), top: area.top + top * heightOf(area) };
  return { ...from, right: from.left + size * widthOf(area), bottom: from.top + size * heightOf(area) };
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

/** The part after a gesture that began at `part`: what was between the fingers stays between them. */
export function fingersMoved(part: Part, area: Edges, surface: Size, from: Fingers, to: Fingers): Part {
  // Every part has the area's shape, so all of them fill the same box.
  const box = viewBox(area, surface);
  const zoom = Math.max(to.apart, MIN_APART_PX) / Math.max(from.apart, MIN_APART_PX);
  const size = clamp(part.size / zoom, MIN_SIZE, 1);
  const along = (start: number, fromAt: number, toAt: number) => start + fromAt * part.size - toAt * size;
  return inside({
    left: along(part.left, (from.x - box.left) / box.width, (to.x - box.left) / box.width),
    top: along(part.top, (from.y - box.top) / box.height, (to.y - box.top) / box.height),
    size,
  });
}
