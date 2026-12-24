// One finger or two that move the view (ADR 0014, "The view: any part of the screen"). Pure: fed the same touches and
// Pencil contacts as taps.ts, whose limits decide where a tap ends and this begins: a finger that moved this far has
// spoiled the tap.
import { PenPhase, ViewFingers } from "../protocol/message";
import { AFTER_PEN_US, FINGER_LOST_US, QUIET_AFTER_INTERRUPTION_US, TAP_MAX_MOVE_PX } from "./taps";

// First guesses, to be tuned on the iPad: both keep a palm out, which lands bit by bit, rests, and slides later.
/** Two fingers that belong together land this close to each other. */
const TOGETHER_US = 300_000n;
/** From the last finger's landing to the first real move. */
const BEGINS_WITHIN_US = 1_000_000n;
/**
 * One contact alone that is this wide moves nothing: it may be the hand's side. With two the width says nothing, because a
 * thumb is as wide: fingers that pinched came out up to 146 wide in Safari on an iPad Air 3 (2026-12-23). How wide a palm
 * is there is [NEEDS VERIFICATION]. Where nobody says, a contact counts as narrow.
 */
const PALM_PX = 80;

/** In CSS px: where the finger is and 0, or the point between two and how far apart they are. */
export interface Fingers {
  x: number;
  y: number;
  apart: number;
}

export interface PinchEvents {
  /** Again without an end when a second finger joins the first. */
  start(from: Fingers): void;
  move(to: Fingers): void;
  /** What the fingers did counts. */
  end(): void;
  /** It doesn't: the Pencil touched, or a touch was no finger's. */
  abort(): void;
}

interface Finger {
  downX: number;
  downY: number;
  x: number;
  y: number;
  lastUs: bigint;
  /** It has been too wide for a finger. */
  isPalm: boolean;
}

export class PinchRecognizer {
  /** Bits of ViewFingers. */
  private allowed = 0;
  private readonly fingers = new Map<number, Finger>();
  /** Of the touches under way, from the first finger down until none is left. */
  private startUs = 0n;
  private landedUs = 0n;
  private isSpoiled = false;
  private isMoving = false;
  private isPenTouching = false;
  private penEndUs: bigint | undefined;
  private quietUntilUs: bigint | undefined;

  constructor(private readonly on: PinchEvents) {}

  /** Which fingers may move the view, as the PC says. A gesture under way ends when that changes. */
  allow(fingers: number): void {
    if (fingers === this.allowed) return;
    this.allowed = fingers;
    this.finish("abort");
  }

  /** `contactPx` is the contact's longer side, 0 when nobody says. */
  down(id: number, x: number, y: number, timeUs: bigint, contactPx = 0): void {
    for (const [other, finger] of this.fingers)
      if (timeUs - finger.lastUs > FINGER_LOST_US) this.fingers.delete(other);
    if (this.fingers.size === 0) {
      this.finish("abort");
      this.startUs = timeUs;
      const isNearPen = this.penEndUs !== undefined && timeUs - this.penEndUs < AFTER_PEN_US;
      const isQuiet = this.quietUntilUs !== undefined && timeUs < this.quietUntilUs;
      this.isSpoiled = this.isPenTouching || isNearPen || isQuiet;
    }
    this.fingers.set(id, { downX: x, downY: y, x, y, lastUs: timeUs, isPalm: contactPx >= PALM_PX });
    this.landedUs = timeUs;
    if (this.isMoving && this.fingers.size === 2 && this.mayBegin()) {
      // The second finger may come at any time: the first has shown that it is no resting hand.
      this.on.start(this.now());
      return;
    }
    if (this.isMoving || this.fingers.size > 2 || timeUs - this.startUs > TOGETHER_US) this.finish("end");
  }

  move(id: number, x: number, y: number, timeUs: bigint, contactPx = 0): void {
    const finger = this.fingers.get(id);
    if (finger === undefined) {
      // One that was forgotten is still there, and nobody knows since when.
      this.down(id, x, y, timeUs);
      this.finish("abort");
      return;
    }
    Object.assign(finger, { x, y, lastUs: timeUs, isPalm: finger.isPalm || contactPx >= PALM_PX });
    if (this.isSpoiled) return;
    if (finger.isPalm && this.fingers.size === 1) {
      // It moves the view no more, but may still be the first of two.
      if (this.isMoving) this.on.abort();
      this.isMoving = false;
      return;
    }
    if (this.isMoving) return this.on.move(this.now());
    if (!this.mayBegin() || Math.hypot(x - finger.downX, y - finger.downY) <= TAP_MAX_MOVE_PX) return;
    if (timeUs - this.landedUs > BEGINS_WITHIN_US) return this.finish("abort");
    this.isMoving = true;
    // From here and not from where they landed, so that the view doesn't jump.
    this.on.start(this.now());
  }

  up(id: number, _x: number, _y: number, _timeUs: bigint): void {
    this.finish(this.fingers.delete(id) ? "end" : "abort");
  }

  /** The system took the touch away. */
  cancel(id: number): void {
    this.fingers.delete(id);
    this.finish("abort");
  }

  /** Every sample of the Pencil. A hover breaks nothing off. */
  pen(phase: PenPhase, timeUs: bigint): void {
    const isTouching = phase === PenPhase.Down || phase === PenPhase.Move;
    const isEnd = phase === PenPhase.Up || phase === PenPhase.Cancel;
    if (isTouching || isEnd) this.finish("abort");
    if (isEnd || (this.isPenTouching && !isTouching)) this.penEndUs = timeUs;
    this.isPenTouching = isTouching;
  }

  /** The page has another size: a gesture begun before that doesn't go on. */
  drop(): void {
    this.finish("abort");
  }

  /** The connection changed: the same, and none begins right after it. */
  quiet(nowUs: bigint): void {
    this.drop();
    this.quietUntilUs = nowUs + QUIET_AFTER_INTERRUPTION_US;
  }

  /** Events may have stopped arriving: a hand may lie there, forgotten. */
  interrupted(nowUs: bigint): void {
    this.finish("abort");
    this.fingers.clear();
    if (this.isPenTouching) this.penEndUs = nowUs;
    this.isPenTouching = false;
    this.quietUntilUs = nowUs + QUIET_AFTER_INTERRUPTION_US;
  }

  /** Nothing more comes of these touches, until all of them are gone. */
  private finish(how: "end" | "abort"): void {
    this.isSpoiled = true;
    if (!this.isMoving) return;
    this.isMoving = false;
    this.on[how]();
  }

  /** Whether as many fingers as are down now may move the view. */
  private mayBegin(): boolean {
    const needed = this.fingers.size === 1 ? ViewFingers.One : ViewFingers.Two;
    return (this.allowed & needed) !== 0;
  }

  private now(): Fingers {
    const [a, b] = [...this.fingers.values()] as [Finger, Finger?];
    if (b === undefined) return { x: a.x, y: a.y, apart: 0 };
    return { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2, apart: Math.hypot(a.x - b.x, a.y - b.y) };
  }
}
