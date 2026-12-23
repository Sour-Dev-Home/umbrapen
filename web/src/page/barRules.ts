// Whom the bar listens to (ADR 0014, "The bar" and "Eraser"). Pure: all times in µs on the page's clock.
import { QUIET_AFTER_INTERRUPTION_US } from "../input/taps";
import { PenPhase } from "../protocol/message";
import type { PageStatus } from "./status";

/** A finger is ignored this long after the Pencil's contact ended: a palm rests there. A first guess. */
const FINGER_REST_US = 500_000n;

export class BarRules {
  private penTouching = false;
  private penEndUs: bigint | undefined;
  private quietUntilUs: bigint | undefined;
  private readonly fromBar = new Set<number>();

  /** Every sample of the Pencil on the drawing surface. */
  pen(phase: PenPhase, timeUs: bigint): void {
    const touching = phase === PenPhase.Down || phase === PenPhase.Move;
    const ended = phase === PenPhase.Up || phase === PenPhase.Cancel;
    if (ended || (this.penTouching && !touching)) this.penEndUs = timeUs;
    this.penTouching = touching;
  }

  /** Events may have stopped arriving: a contact under way counts as ended. */
  interrupted(nowUs: bigint): void {
    if (this.penTouching) this.penEndUs = nowUs;
    this.penTouching = false;
  }

  /** The connection changed: a Pencil that rests on the bar may be forgotten, so no finger counts for a while. */
  quiet(nowUs: bigint): void {
    this.quietUntilUs = nowUs + QUIET_AFTER_INTERRUPTION_US;
  }

  /** Whether a press by this pointer counts. The Pencil's always does. */
  allows(pointerType: string, timeUs: bigint): boolean {
    if (pointerType !== "touch") return true;
    if (this.quietUntilUs !== undefined && timeUs < this.quietUntilUs) return false;
    return !this.penTouching && (this.penEndUs === undefined || timeUs - this.penEndUs >= FINGER_REST_US);
  }

  /** A pointer that went down on the bar: it never draws or taps, wherever it slides. */
  took(pointerId: number): void {
    this.fromBar.add(pointerId);
  }

  released(pointerId: number): void {
    this.fromBar.delete(pointerId);
  }

  isFromBar(pointerId: number): boolean {
    return this.fromBar.has(pointerId);
  }
}

/**
 * Whether this status turns the eraser off: a pause, or an end after which only the user connects again. A lost
 * connection that comes back by itself keeps it, and a reload starts without it.
 */
export const endsEraser = (status: PageStatus): boolean =>
  status === "paused" ||
  status === "ended" ||
  status === "gave-up" ||
  status === "not-back" ||
  status === "removed";
