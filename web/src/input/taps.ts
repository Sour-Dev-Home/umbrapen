// Two- and three-finger taps (ADR 0013, "When the iPad counts a tap"). Pure: fed touches in CSS px and the Pencil's
// contact, all times in µs on the page's clock.
import { ButtonKind, PenPhase } from "../protocol/message";

// Most limits below are first guesses, to be tuned on the iPad. Measured so far: ADR 0013, "When the iPad counts a tap".
/** From the first finger down to the last one up. */
const TAP_MAX_US = 250_000n;
/** How far a finger may get from where it landed. A real tap was lost at 12, having moved 15; the rest is margin. */
export const TAP_MAX_MOVE_PX = 24;
/** A tap may not start sooner than this after the Pencil's contact ended. */
export const AFTER_PEN_US = 300_000n;
/**
 * No tap starts this soon after an interruption: the Pencil or a palm may be on the glass, and forgotten. One that
 * stays completely still sends no event, so after this long it goes unnoticed: that stays open.
 */
export const QUIET_AFTER_INTERRUPTION_US = 1_000_000n;
/**
 * A tap is held back this long, and dropped if the Pencil touches meanwhile. Much shorter than AFTER_PEN_US because
 * the agent drops a tap more than 250 ms old (spec-v0 §5).
 */
const HOLD_US = 100_000n;
/** A tap the timer gets to later than this is dropped: it would reach the agent at or over its age limit. */
const REPORT_MAX_US = 200_000n;
/**
 * A lift further ahead of the page's clock than this is dropped. Waiting for the clock to reach it would send the tap
 * late, with a time that looks fresh to the agent.
 */
const MAX_AHEAD_US = 50_000n;
/**
 * A finger without an event for this long counts as gone: its end was lost. A palm that is really still there, sends
 * nothing and doesn't lift goes unnoticed: that stays open.
 */
export const FINGER_LOST_US = 5_000_000n;

export interface Tap {
  kind: typeof ButtonKind.TwoFingerTap | typeof ButtonKind.ThreeFingerTap;
  /** When the last finger lifted. */
  timeUs: bigint;
}

interface Finger {
  x: number;
  y: number;
  lastUs: bigint;
}

export class TapRecognizer {
  private readonly fingers = new Map<number, Finger>();
  /** Of the gesture under way: it lasts from the first finger down until none is left. */
  private startUs = 0n;
  private touched = 0;
  private mostAtOnce = 0;
  private spoiled = false;
  private penTouching = false;
  private penEndUs: bigint | undefined;
  private held: Tap | undefined;
  private quietUntilUs: bigint | undefined;

  down(id: number, x: number, y: number, timeUs: bigint): void {
    for (const [other, finger] of this.fingers)
      if (timeUs - finger.lastUs > FINGER_LOST_US) this.fingers.delete(other);
    // Too soon after the last lift to be the next tap: a palm that bounces, or a third finger that came late. By the
    // events' own times, so that a late timer doesn't cost the first of two quick taps.
    if (this.held !== undefined && timeUs - this.held.timeUs < HOLD_US) this.held = undefined;
    if (this.fingers.size === 0) {
      this.startUs = timeUs;
      this.touched = 0;
      this.mostAtOnce = 0;
      const nearPen = this.penEndUs !== undefined && timeUs - this.penEndUs < AFTER_PEN_US;
      const quiet = this.quietUntilUs !== undefined && timeUs < this.quietUntilUs;
      this.spoiled = this.penTouching || nearPen || quiet;
    }
    this.fingers.set(id, { x, y, lastUs: timeUs });
    this.touched++;
    this.mostAtOnce = Math.max(this.mostAtOnce, this.fingers.size);
  }

  move(id: number, x: number, y: number, timeUs: bigint): void {
    const finger = this.fingers.get(id);
    if (finger === undefined) {
      // A finger that was forgotten is still there: it counts again, and what is under way is no tap.
      this.down(id, x, y, timeUs);
      this.spoiled = true;
      return;
    }
    finger.lastUs = timeUs;
    if (Math.hypot(x - finger.x, y - finger.y) > TAP_MAX_MOVE_PX) this.spoiled = true;
  }

  up(id: number, x: number, y: number, timeUs: bigint): void {
    if (!this.fingers.has(id)) return this.forgottenEnded();
    this.move(id, x, y, timeUs);
    this.fingers.delete(id);
    if (this.fingers.size > 0 || this.spoiled || timeUs - this.startUs > TAP_MAX_US) return;
    // Fingers that took turns are no tap: all of them must have been down together.
    if (this.touched !== this.mostAtOnce || this.touched < 2 || this.touched > 3) return;
    this.held = { kind: this.touched === 2 ? ButtonKind.TwoFingerTap : ButtonKind.ThreeFingerTap, timeUs };
  }

  /** The system took the touch away. */
  cancel(id: number): void {
    if (this.fingers.delete(id)) this.spoiled = true;
    else this.forgottenEnded();
  }

  /** A finger that was forgotten has been on the glass all along, so what looked like a tap beside it was none. */
  private forgottenEnded(): void {
    this.spoiled = true;
    this.held = undefined;
  }

  /** Every sample of the Pencil. */
  pen(phase: PenPhase, timeUs: bigint): void {
    const touching = phase === PenPhase.Down || phase === PenPhase.Move;
    // An end says that the Pencil was on the glass, also when the contact was forgotten. A hover says nothing.
    const ended = phase === PenPhase.Up || phase === PenPhase.Cancel;
    if (touching || ended) {
      this.spoiled = true;
      this.held = undefined;
    }
    if (ended || (this.penTouching && !touching)) this.penEndUs = timeUs;
    this.penTouching = touching;
  }

  /** The connection changed: no tap made or begun before that is sent, nor one that begins right after it. */
  quiet(nowUs: bigint): void {
    this.held = undefined;
    this.spoiled = true;
    this.quietUntilUs = nowUs + QUIET_AFTER_INTERRUPTION_US;
  }

  /** Events may have stopped arriving: whatever was under way is forgotten. */
  interrupted(nowUs: bigint): void {
    this.fingers.clear();
    this.held = undefined;
    if (this.penTouching) this.penEndUs = nowUs;
    this.penTouching = false;
    this.quietUntilUs = nowUs + QUIET_AFTER_INTERRUPTION_US;
  }

  /** The tap that is due, once. Called every few milliseconds. */
  poll(nowUs: bigint): Tap | undefined {
    const tap = this.held;
    if (tap === undefined) return undefined;
    const ageUs = nowUs - tap.timeUs;
    if (-ageUs > MAX_AHEAD_US) {
      this.held = undefined;
      return undefined;
    }
    if (ageUs < HOLD_US) return undefined;
    this.held = undefined;
    return ageUs <= REPORT_MAX_US ? tap : undefined;
  }
}
