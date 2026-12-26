// The two drawings that the demo can make by itself.

/** x, y and width, all from 0 to 1 on the iPad. */
export type Point = readonly [x: number, y: number, width: number];
export type Stroke = Point[];
/** A curve's two ends, and between them the two points that pull it. */
type Curve = readonly [number, number, number, number, number, number, number, number];

const points = (count: number, at: (t: number) => Point): Stroke => Array.from({ length: count + 1 }, (_, i) => at(i / count));

/** A curve that is `thin` at both ends and `thick` in the middle. */
const curve = ([x1, y1, x2, y2, x3, y3, x4, y4]: Curve, thin: number, thick: number): Stroke =>
  points(40, (t) => {
    const u = 1 - t;
    const on = (a: number, b: number, c: number, d: number) => u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
    return [on(x1, x2, x3, x4), on(y1, y2, y3, y4), thin + (thick - thin) * Math.sin(t * Math.PI)];
  });

export function twig(): Stroke[] {
  const strokes = [curve([0.5, 0.93, 0.47, 0.7, 0.56, 0.45, 0.52, 0.12], 0.005, 0.014)];
  const x = 0.51;
  for (const [y, w] of [[0.39, 0.19], [0.56, 0.25], [0.74, 0.27]] as const) {
    for (const d of [-1, 1]) {
      const tip = [x + d * w, y - 0.17] as const;
      strokes.push(
        curve([x, y, x + d * w * 0.2, y - 0.2, x + d * w * 0.7, y - 0.24, ...tip], 0.003, 0.02),
        curve([...tip, x + d * w * 0.85, y - 0.02, x + d * w * 0.4, y + 0.03, x, y], 0.003, 0.011),
      );
    }
  }
  strokes.at(-1)!.reverse(); // so that it ends at a leaf's tip, and the pencil stands there
  return strokes;
}

export function sea(): Stroke[] {
  const sun = points(120, (t) => {
    const angle = t * Math.PI * 6;
    const radius = 0.02 + t * 0.13;
    return [0.6 + Math.cos(angle) * radius * 0.75, 0.3 + Math.sin(angle) * radius, 0.005 + 0.016 * t];
  });
  const waves = ([[0.62, 0.12, 0.022], [0.74, 0.2, 0.028], [0.86, 0.1, 0.034]] as const).map(([y, x, width]) =>
    points(100, (t) => [x + t * 0.7, y + Math.sin(t * Math.PI * 6) * 0.032, 0.004 + width * (0.5 - 0.5 * Math.cos(t * Math.PI * 6))]));
  return [sun, ...waves];
}

/** The first `count` points of a drawing. */
export function firstPoints(strokes: Stroke[], count: number): Stroke[] {
  const drawn: Stroke[] = [];
  let left = count;
  for (const stroke of strokes) {
    if (left <= 0) break;
    drawn.push(stroke.slice(0, left));
    left -= stroke.length;
  }
  return drawn;
}
