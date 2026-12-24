// Where the bar sits (ADR 0014, "The bar"). Pure: all in CSS px, inside the area the bar may use, which styles.css
// keeps clear of the screen's edges.
export type Edge = "left" | "right" | "top" | "bottom";

/** `along` is where the bar's middle lies on its edge, 0..1, so that a turned screen keeps it in proportion. */
export interface Place {
  edge: Edge;
  along: number;
}
export interface Size {
  width: number;
  height: number;
}
export interface Point {
  left: number;
  top: number;
}
/** A getter, because reaching `localStorage` can itself throw. */
export type BarStore = () => Pick<Storage, "getItem" | "setItem">;

export const DEFAULT_BAR: Place = { edge: "left", along: 0.5 };
const KEY = "umbrapen.bar";
const EDGES: readonly string[] = ["left", "right", "top", "bottom"] satisfies Edge[];

/** `value` within 0..max, and 0 when the bar is larger than the area. */
const within = (value: number, max: number): number => Math.max(0, Math.min(value, max));

export const inside = (left: number, top: number, area: Size, bar: Size): Point => ({
  left: within(left, area.width - bar.width),
  top: within(top, area.height - bar.height),
});

export function position({ edge, along }: Place, area: Size, bar: Size): Point {
  const left = edge === "left" ? 0 : edge === "right" ? area.width : along * area.width - bar.width / 2;
  const top = edge === "top" ? 0 : edge === "bottom" ? area.height : along * area.height - bar.height / 2;
  return inside(left, top, area, bar);
}

/** Whether two boxes share some of the screen, not only an edge. */
export const overlaps = (a: Point & Size, b: Point & Size): boolean =>
  a.left < b.left + b.width && b.left < a.left + a.width && a.top < b.top + b.height && b.top < a.top + a.height;

/** The place at the edge nearest to the middle of a bar dropped at `left`, `top`. */
export function snap(left: number, top: number, area: Size, bar: Size): Place {
  const x = left + bar.width / 2;
  const y = top + bar.height / 2;
  const distances: [Edge, number][] = [
    ["left", x],
    ["right", area.width - x],
    ["top", y],
    ["bottom", area.height - y],
  ];
  const [edge] = distances.reduce((best, next) => (next[1] < best[1] ? next : best));
  const isUpright = edge === "left" || edge === "right";
  return { edge, along: within(isUpright ? y / area.height : x / area.width, 1) };
}

export function loadBar(store: BarStore): Place {
  try {
    const saved = JSON.parse(store().getItem(KEY) ?? "null") as Partial<Place> | null;
    const { edge, along } = saved ?? {};
    if (typeof along === "number" && along >= 0 && along <= 1 && EDGES.includes(edge as string))
      return { edge: edge as Edge, along };
  } catch {
    // Storage that is switched off, or a value that isn't ours.
  }
  return DEFAULT_BAR;
}

export function saveBar(store: BarStore, { edge, along }: Place): void {
  try {
    store().setItem(KEY, JSON.stringify({ edge, along }));
  } catch {
    // It then lasts as long as the page.
  }
}
