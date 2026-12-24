// One finger or two that move the view (ADR 0014, "The view: any part of the screen"). Pure: fed the same touches and
// Pencil contacts as taps.ts, whose limits decide where a tap ends and this begins: a finger that moved this far has
// spoiled the tap.
import { PenPhase, ViewFingers } from "../protocol/message";
import { FINGER_LOST_US, QUIET_AFTER_INTERRUPTION_US, TAP_MAX_MOVE_PX } from "./taps";

// First guesses, to be tuned on the iPad: both keep a palm out, which lands bit by bit, rests, and slides later.
/** Two fingers that belong together land this close to each other. */
const TOGETHER_US = 300_000n;
/**
 * From the last finger's landing to the first real move. From the landing also when a finger had to wait after the
 * Pencil: the limit tells a hand that rests from a finger, and the wait makes no hand rest less.
 */
const BEGINS_WITHIN_US = 1_000_000n;
/**
 * No gesture begins this shortly after the Pencil. Less than the 300 ms of a tap, because a swipe is over in 200 to 300:
 * with 300 the maintainer often needed two, with 80 the view moved in 156 of 163 touches that went further than a tap may,
 * and not under a palm that rested while writing (Safari, iPad Air 3, 2026-12-23; PALM_PX was still 80).
 */
const AFTER_PEN_US = 80_000n;
/** A finger's speed when it lifts is that of its moves in this time before. One that rested longer has none. */
const SPEED_OVER_US = 80_000n;
/**
 * One contact alone that is this wide moves nothing: it may be the hand's side. In Safari on an iPad Air 3 (2026-12-23)
 * swipes of one finger came out up to about 104 wide, and resting hands mostly at about 160 to 225, though one began at
 * 104. With two the width says nothing, because thumbs that pinched were up to 146. Where nobody says, a contact counts as
 * narrow. 130 itself is [NEEDS VERIFICATION: writing with a resting palm].
 */
const PALM_PX = 130;
/**
 * A wide contact that rested is a hand from this long after its landing, and a forgotten one from this long after it was
 * noticed again: a finger that lands sooner moves nothing. Over TOGETHER_US, which leaves room for a pinch. A first guess.
 */
const HAND_AFTER_US = 500_000n;
/**
 * A hand that has shifted further than this since a finger landed keeps it from beginning: a hand and its little finger
 * shift together. Less than TAP_MAX_MOVE_PX, so that the hand shows it before the finger may begin. A first guess
 * [NEEDS VERIFICATION: by hand].
 */
const HAND_SHIFT_PX = 10;

/** In CSS px: where the finger is and 0, or the point between two and how far apart they are. */
export interface Fingers {
  x: number;
  y: number;
  apart: number;
}

/** In CSS px a second. */
export interface Speed {
  x: number;
  y: number;
}

export interface PinchEvents {
  /** Again without an end when a second finger joins the first. */
  start(from: Fingers): void;
  move(to: Fingers): void;
  /** What the fingers did counts. With a speed when one finger alone lifted while it moved. */
  end(speed?: Speed): void;
  /** It doesn't: the Pencil touched, or a touch was no finger's. */
  abort(): void;
}

interface Place {
  x: number;
  y: number;
  timeUs: bigint;
}

interface Finger {
  /** Where it landed. */
  from: Place;
  x: number;
  y: number;
  lastUs: bigint;
  /** Its latest places, for its speed. Also those of the wait after the Pencil: it did move that fast. */
  trail: Place[];
  /** It has been too wide for a finger. */
  isPalm: boolean;
  /** It has been further from its landing than a tap may get. */
  hasMoved: boolean;
  /** At its latest move it was that far. */
  isFar: boolean;
  /** It was wide or rested long before it moved: a finger that lands from then on finds a hand here. */
  handFromUs?: bigint;
}

/** A resting hand: beside it, fingers move the view as if it weren't there. It is one until it lifts. */
interface Hand {
  x: number;
  y: number;
  /** Where it was when the first of the fingers now down landed. */
  atLanding: { x: number; y: number };
  /** No finger that lands sooner counts. */
  countsFromUs: bigint;
}

export class PinchRecognizer {
  /** Bits of ViewFingers. */
  private allowed = 0;
  /** The contacts that aren't known to be a hand. */
  private readonly fingers = new Map<number, Finger>();
  /**
   * Without a bound: a hand whose lift got lost leaves a few numbers here until the next interruption, and only makes a
   * finger begin one event later.
   */
  private readonly hands = new Map<number, Hand>();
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
    // A gesture under way has shown that its contacts are fingers, however still or wide one of them is.
    if (!this.isMoving) this.findHands(timeUs);
    for (const [other, finger] of this.fingers)
      if (timeUs - finger.lastUs > FINGER_LOST_US) this.fingers.delete(other);
    // An older contact had this id, and its end was lost.
    this.hands.delete(id);
    if (this.fingers.size === 0) {
      this.finish("abort");
      this.startUs = timeUs;
      const isQuiet = this.quietUntilUs !== undefined && timeUs < this.quietUntilUs;
      this.isSpoiled = isQuiet || [...this.hands.values()].some((hand) => timeUs < hand.countsFromUs);
      for (const hand of this.hands.values()) hand.atLanding = { x: hand.x, y: hand.y };
    }
    // By the events' own times: the Pencil's lift may be told before a contact that landed beside it.
    if (this.isPenTouching || (this.penEndUs !== undefined && timeUs < this.penEndUs)) {
      this.fingers.delete(id);
      this.addHand(id, x, y, timeUs);
      return;
    }
    const from = { x, y, timeUs };
    const isPalm = contactPx >= PALM_PX;
    const finger: Finger = { from, x, y, lastUs: timeUs, trail: [from], isPalm, hasMoved: false, isFar: false };
    if (isPalm) finger.handFromUs = timeUs + HAND_AFTER_US;
    this.fingers.set(id, finger);
    this.landedUs = timeUs;
    if (this.isMoving && this.fingers.size === 2 && this.mayBegin()) {
      // The second finger may come at any time: the first has shown that it is no resting hand.
      this.on.start(this.now());
      return;
    }
    if (this.isMoving || this.fingers.size > 2 || timeUs - this.startUs > TOGETHER_US) this.finish("end");
  }

  move(id: number, x: number, y: number, timeUs: bigint, contactPx = 0): void {
    const hand = this.hands.get(id);
    if (hand !== undefined) {
      Object.assign(hand, { x, y });
      const { atLanding } = hand;
      // A writing hand that shifts may bring its little finger along.
      if (!this.isMoving && Math.hypot(x - atLanding.x, y - atLanding.y) > HAND_SHIFT_PX) this.finish("abort");
      return;
    }
    const finger = this.fingers.get(id);
    if (finger === undefined) {
      // One that was forgotten is still there. Nobody knows since when, nor how far it has moved.
      this.addHand(id, x, y, timeUs + HAND_AFTER_US);
      if (!this.isMoving) this.finish("abort");
      return;
    }
    if (hasRested(finger, timeUs)) finger.handFromUs = timeUs;
    const wasFar = finger.isFar;
    finger.isFar = Math.hypot(x - finger.from.x, y - finger.from.y) > TAP_MAX_MOVE_PX;
    finger.hasMoved ||= finger.isFar;
    Object.assign(finger, { x, y, lastUs: timeUs, isPalm: finger.isPalm || contactPx >= PALM_PX });
    if (finger.isPalm && !finger.hasMoved) finger.handFromUs ??= finger.from.timeUs + HAND_AFTER_US;
    if (this.isSpoiled) return;
    finger.trail = [...finger.trail.filter((old) => timeUs - old.timeUs <= SPEED_OVER_US), { x, y, timeUs }];
    // Only a wait: how far it gets meanwhile counts.
    if (!this.isMoving && this.isSoonAfterPen(timeUs)) return;
    if (finger.isPalm && this.fingers.size === 1) {
      // It moves the view no more, but may still be the first of two.
      if (this.isMoving) this.on.abort();
      this.isMoving = false;
      return;
    }
    if (this.isMoving) return this.on.move(this.now());
    if (!this.mayBegin() || !finger.isFar) return;
    // Its next move is soon enough: the hand's own move of the same moment may be told after this one.
    if (this.hands.size > 0 && !wasFar) return;
    if (timeUs - this.landedUs > BEGINS_WITHIN_US) return this.finish("abort");
    this.isMoving = true;
    // From here and not from where they landed, so that the view doesn't jump.
    this.on.start(this.now());
  }

  up(id: number, _x: number, _y: number, timeUs: bigint): void {
    this.hands.delete(id);
    const finger = this.fingers.get(id);
    // A hand, or a contact that was forgotten: it was no part of what the fingers do.
    if (finger === undefined) return;
    const speed = this.fingers.size === 1 ? speedAt(finger.trail, timeUs) : undefined;
    this.fingers.delete(id);
    this.finish("end", speed);
  }

  /**
   * The system took the touch away. iPadOS does that to real swipes too (seen on an iPad Air 3 on 2026-12-23: 63 px wide,
   * 122 px in 180 ms), so what a finger alone has moved stays. One that grew wide has broken its move off before.
   */
  cancel(id: number): void {
    this.hands.delete(id);
    const isAlone = this.fingers.size === 1;
    if (this.fingers.delete(id)) this.finish(isAlone ? "end" : "abort");
  }

  /** Every sample of the Pencil. A hover breaks nothing off. */
  pen(phase: PenPhase, timeUs: bigint): void {
    const isTouching = phase === PenPhase.Down || phase === PenPhase.Move;
    const isEnd = phase === PenPhase.Up || phase === PenPhase.Cancel;
    if (isTouching || isEnd) {
      this.finish("abort");
      // What is down beside the Pencil is the hand that holds it, whatever it did before.
      for (const [id, { x, y }] of this.fingers) this.addHand(id, x, y, timeUs);
      this.fingers.clear();
    }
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
    this.hands.clear();
    if (this.isPenTouching) this.penEndUs = nowUs;
    this.isPenTouching = false;
    this.quietUntilUs = nowUs + QUIET_AFTER_INTERRUPTION_US;
  }

  /** Only when a finger lands, so that two that land together stay a pinch, however wide they are. */
  private findHands(timeUs: bigint): void {
    for (const [id, finger] of this.fingers) {
      const isHand = finger.handFromUs !== undefined && finger.handFromUs <= timeUs;
      if (!isHand && !hasRested(finger, timeUs)) continue;
      this.fingers.delete(id);
      this.addHand(id, finger.x, finger.y, timeUs);
    }
  }

  private addHand(id: number, x: number, y: number, countsFromUs: bigint): void {
    this.hands.set(id, { x, y, atLanding: { x, y }, countsFromUs });
  }

  /** Nothing more comes of these touches, until all fingers are gone. A hand may stay. */
  private finish(how: "end" | "abort", speed?: Speed): void {
    this.isSpoiled = true;
    if (!this.isMoving) return;
    this.isMoving = false;
    if (how === "end") this.on.end(speed);
    else this.on.abort();
  }

  /** Whether the Pencil lifted so shortly before that a finger may still be the hand that held it. */
  private isSoonAfterPen(timeUs: bigint): boolean {
    return this.penEndUs !== undefined && timeUs - this.penEndUs < AFTER_PEN_US;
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

/** So long and so still that it is a hand, however narrow. */
const hasRested = (finger: Finger, timeUs: bigint): boolean =>
  !finger.hasMoved && timeUs - finger.from.timeUs > BEGINS_WITHIN_US;

/** Up to the lift and not to the last move, so that a finger that slows to a stop comes out slow. */
function speedAt(trail: readonly Place[], liftUs: bigint): Speed | undefined {
  const latest = trail.filter((place) => liftUs - place.timeUs <= SPEED_OVER_US);
  const [first, last] = [latest[0], latest.at(-1)];
  if (first === undefined || last === undefined || first === last) return undefined;
  const tookUs = Number(liftUs - first.timeUs);
  if (tookUs <= 0) return undefined;
  return { x: ((last.x - first.x) * 1_000_000) / tookUs, y: ((last.y - first.y) * 1_000_000) / tookUs };
}
