import { PenPhase, type PenSample } from "../protocol/message";

/** One piece of a drawn line, in the sample's 0..1 units. A dot when both ends are the same point. */
export interface Segment {
  fromX: number;
  fromY: number;
  toX: number;
  toY: number;
  pressure: number;
}

export const strokeWidth = (pressure: number, minPx: number, maxPx: number): number =>
  minPx + (maxPx - minPx) * pressure;

/** Turns samples into the pieces of line to draw: only contact draws, and nothing joins two strokes. */
export class Ink {
  private last: PenSample | undefined;
  private lastStroke = 0;

  /** Forgets the open line, so that nothing joins on to it. */
  reset(): void {
    this.last = undefined;
  }

  /** `stroke` is the number the sample was sent under. */
  segment(sample: PenSample, stroke: number): Segment | undefined {
    if (sample.phase !== PenPhase.Down && sample.phase !== PenPhase.Move) {
      this.last = undefined;
      return undefined;
    }
    // A Move with no line open starts one, as it starts a stroke in FrameBuilder.
    const fresh = sample.phase === PenPhase.Down || stroke !== this.lastStroke;
    const from = fresh ? sample : (this.last ?? sample);
    this.last = sample;
    this.lastStroke = stroke;
    return { fromX: from.x, fromY: from.y, toX: sample.x, toY: sample.y, pressure: sample.pressure };
  }
}
