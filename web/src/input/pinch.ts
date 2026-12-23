// Two fingers that move the view (ADR 0014, "Two fingers: the view"). Pure: fed the same touches and Pencil contacts as
// taps.ts, whose limits decide where a tap ends and this begins: a finger that moved this far has spoiled the tap.
import { PenPhase } from "../protocol/message";
import { AFTER_PEN_US, FINGER_LOST_US, QUIET_AFTER_INTERRUPTION_US, TAP_MAX_MOVE_PX } from "./taps";

// First guesses, to be tuned on the iPad: both keep a palm out, which lands bit by bit, rests, and slides later.
/** Two fingers that belong together land this close to each other. */
const TOGETHER_US = 300_000n;
/** From the second finger's landing to the first real move. */
const BEGINS_WITHIN_US = 1_000_000n;

/** Two fingers, in CSS px: the point between them, and how far apart they are. */
export interface Fingers {
  x: number;
  y: number;
  apart: number;
}

export interface PinchEvents {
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
}

export class PinchRecognizer {
  private readonly fingers = new Map<number, Finger>();
  /** Of the touches under way, from the first finger down until none is left. */
  private startUs = 0n;
  private pairUs = 0n;
  private isSpoiled = false;
  private isMoving = false;
  private isPenTouching = false;
  private penEndUs: bigint | undefined;
  private quietUntilUs: bigint | undefined;

  constructor(private readonly on: PinchEvents) {}

  down(id: number, x: number, y: number, timeUs: bigint): void {
    for (const [other, finger] of this.fingers)
      if (timeUs - finger.lastUs > FINGER_LOST_US) this.fingers.delete(other);
    if (this.fingers.size === 0) {
      this.finish("abort");
      this.startUs = timeUs;
      const isNearPen = this.penEndUs !== undefined && timeUs - this.penEndUs < AFTER_PEN_US;
      const isQuiet = this.quietUntilUs !== undefined && timeUs < this.quietUntilUs;
      this.isSpoiled = this.isPenTouching || isNearPen || isQuiet;
    }
    this.fingers.set(id, { downX: x, downY: y, x, y, lastUs: timeUs });
    this.pairUs = timeUs;
    if (this.fingers.size > 2 || timeUs - this.startUs > TOGETHER_US) this.finish("end");
  }

  move(id: number, x: number, y: number, timeUs: bigint): void {
    const finger = this.fingers.get(id);
    if (finger === undefined) {
      // One that was forgotten is still there, and nobody knows since when.
      this.down(id, x, y, timeUs);
      this.finish("abort");
      return;
    }
    Object.assign(finger, { x, y, lastUs: timeUs });
    if (this.isSpoiled || this.fingers.size !== 2) return;
    if (this.isMoving) return this.on.move(this.now());
    if (Math.hypot(x - finger.downX, y - finger.downY) <= TAP_MAX_MOVE_PX) return;
    if (timeUs - this.pairUs > BEGINS_WITHIN_US) return this.finish("abort");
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

  private now(): Fingers {
    const [a, b] = [...this.fingers.values()] as [Finger, Finger];
    return { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2, apart: Math.hypot(a.x - b.x, a.y - b.y) };
  }
}
