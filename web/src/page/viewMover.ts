// Which part of the monitor the iPad shows (ADR 0014, "The view: any part of the screen"). The PC decides; while
// fingers move, the page shows what they ask for at once, and tells the PC at a rate that never holds up the pen. Pure:
// all times in µs on the page's clock.
import type { Fingers, Speed } from "../input/pinch";
import { ViewFingers, type Edges, type ShownView } from "../protocol/message";
import type { Size } from "./barPlace";
import { fingersMoved, isAtStart, isSame, partOf, partToEdges, startOf, type Part } from "./viewPlace";

/** A gesture is told only after this long: a Pencil that touches meanwhile shows that the hand was resting. */
const HOLD_US = 100_000n;
/** 30 a second. The PC takes 40. */
const SEND_EVERY_US = 33_000n;
/** The next wish waits for the answer to the last, but no longer than this. */
const ANSWER_WAIT_US = 250_000n;
/** After the fingers are gone and nothing glides: the PC didn't take the wish, so its own view shows again. */
const GIVE_UP_US = 1_000_000n;

// The glide after a fast swipe. First guesses, to be tuned on the iPad; the speeds are in CSS px a second.
// The maintainer tried a decay of 120 and 138 ms and asked for more both times.
/** A slower finger puts the view down where it wants it. */
const GLIDE_ABOVE = 500;
const GLIDE_MAX = 2500;
/** After this long the speed is 1/e of what it was. So a glide goes on for at most 450 px. */
const GLIDE_DECAY_S = 0.18;
/** Slower than this it is over. */
const GLIDE_OVER_BELOW = 20;

interface Glide {
  from: Part;
  /** What shows now. The wish is where it will come to rest. */
  at: Part;
  /** Where it goes, of length 1. */
  direction: { x: number; y: number };
  speed: number;
  sinceUs: bigint;
}

const isSamePlace = (a: Part, b: Part): boolean => a.left === b.left && a.top === b.top;

export interface MoverDeps {
  /** Tells the PC. Gives the number of the message, or undefined when it couldn't go now. */
  send(part: Part): number | undefined;
  /** What the iPad draws on, in CSS px. A gesture is broken off when it changes. */
  surface(): Size;
  /** Whether the user wants less motion: then nothing glides. */
  isMotionReduced(): boolean;
  /** What shows may be another part now. */
  onChange(): void;
}

export class ViewMover {
  private pc: ShownView | undefined;
  /** What the fingers or the button ask for, until the PC has answered. */
  private wish: Part | undefined;
  private isUnsent = false;
  private gesture: { from: Fingers; part: Part } | undefined;
  private glide: Glide | undefined;
  private notBeforeUs = 0n;
  /** When the fingers left, the glide after them ended, or the button was pressed. */
  private doneUs = 0n;
  private lastSentUs: bigint | undefined;
  private awaited: number | undefined;

  constructor(private readonly deps: MoverDeps) {}

  /** The part of the monitor to show, in its pixels. Undefined without a session. */
  get shown(): Edges | undefined {
    if (this.pc === undefined) return undefined;
    const part = this.glide?.at ?? this.wish;
    return part === undefined ? this.pc.view : partToEdges(part, this.pc.area, this.deps.surface());
  }

  /** For the pen's frames: always the PC's own view. 0 without a session. */
  get number(): number {
    return this.pc?.number ?? 0;
  }

  /** Whether the PC's view is where a session begins. */
  get isAtStart(): boolean {
    return this.pc === undefined || isAtStart(this.pc.view, this.pc.area, this.deps.surface());
  }

  /** Whether something shows that the PC hasn't confirmed. */
  get isPreview(): boolean {
    return this.wish !== undefined;
  }

  get monitor(): Size | undefined {
    return this.pc && { width: this.pc.monitorWidth, height: this.pc.monitorHeight };
  }

  /** The PC's word on the view, or undefined when the session is over. */
  told(view: ShownView | undefined): void {
    const isOtherArea = view === undefined || this.pc === undefined || !isSame(view.area, this.pc.area);
    this.pc = view;
    const isSwitchedOff = this.glide !== undefined && view !== undefined && (view.fingers & ViewFingers.One) === 0;
    if (isOtherArea || isSwitchedOff) this.forget();
    else if (view.answers === this.awaited) {
      this.awaited = undefined;
      this.settle();
    }
    this.deps.onChange();
  }

  /** Also when a second finger joins the first: it goes on from what shows, with the fingers as they are now. */
  start(from: Fingers, nowUs: bigint): void {
    const surface = this.deps.surface();
    if (this.pc === undefined || surface.width <= 0 || surface.height <= 0) return;
    this.stop(nowUs);
    if (this.gesture === undefined) this.notBeforeUs = nowUs + HOLD_US;
    this.gesture = { from, part: this.wish ?? partOf(this.pc.view, this.pc.area, surface) };
  }

  move(to: Fingers): void {
    if (this.pc === undefined || this.gesture === undefined) return;
    const { from, part } = this.gesture;
    this.ask(fingersMoved(part, this.pc.area, this.deps.surface(), from, to));
  }

  /** `speed` is that of one finger when it lifted. Above a limit the view glides on. */
  end(nowUs: bigint, speed: Speed = { x: 0, y: 0 }): void {
    const { gesture } = this;
    this.gesture = undefined;
    this.glide = undefined;
    this.doneUs = nowUs;
    if (gesture !== undefined) this.beginGlide(this.wish ?? gesture.part, speed, nowUs);
    this.settle();
    this.deps.onChange();
  }

  /**
   * A finger landed anywhere, or events may have stopped arriving: a glide ends where it is. The PC hears of that as late
   * as of a gesture, because what landed may be the hand, with the Pencil right behind it.
   */
  stop(nowUs: bigint): void {
    if (this.glide === undefined) return;
    const { at } = this.glide;
    this.glide = undefined;
    this.doneUs = nowUs;
    this.notBeforeUs = nowUs + HOLD_US;
    this.ask(at);
  }

  /** The Pencil touches, or the fingers were none: the PC's view shows. A wish that is on its way may still come true. */
  abort(): void {
    const hadWish = this.wish !== undefined;
    this.forget();
    if (hadWish) this.deps.onChange();
  }

  /** Back to where the session began. */
  recenter(nowUs: bigint): void {
    if (this.pc === undefined) return;
    this.end(nowUs);
    this.notBeforeUs = nowUs;
    this.ask(startOf(this.pc.area, this.deps.surface()));
  }

  /** Called every few milliseconds. `isIdle` says that nothing waits in the socket, where the pen goes first. */
  tick(nowUs: bigint, isIdle: boolean): void {
    this.glideOn(nowUs);
    if (this.wish === undefined) return;
    const isDone = this.gesture === undefined && this.glide === undefined;
    if (isDone && nowUs - this.doneUs >= GIVE_UP_US) return this.abort();
    if (!this.isUnsent || !isIdle || nowUs < this.notBeforeUs) return;
    const sinceUs = this.lastSentUs === undefined ? ANSWER_WAIT_US : nowUs - this.lastSentUs;
    if (sinceUs < (this.awaited === undefined ? SEND_EVERY_US : ANSWER_WAIT_US)) return;
    const seq = this.deps.send(this.wish);
    if (seq === undefined) return;
    this.awaited = seq;
    this.lastSentUs = nowUs;
    this.isUnsent = false;
  }

  /**
   * The PC is told at once where the glide will come to rest, and nothing more: were it told on the way, its view would
   * have moved on while the Pencil lands, and it drops frames that name another view than its own.
   */
  private beginGlide(from: Part, speed: Speed, nowUs: bigint): void {
    const total = Math.hypot(speed.x, speed.y);
    if (total <= GLIDE_ABOVE || this.deps.isMotionReduced()) return;
    const direction = { x: speed.x / total, y: speed.y / total };
    const glide = { from, at: from, direction, speed: Math.min(total, GLIDE_MAX), sinceUs: nowUs };
    const rest = this.placeAt(glide, GLIDE_OVER_BELOW);
    if (isSamePlace(rest, from)) return;
    this.glide = glide;
    this.wish = rest;
    this.isUnsent = true;
  }

  /** As if the finger went on, slower and slower. */
  private glideOn(nowUs: bigint): void {
    const { glide, wish } = this;
    if (glide === undefined || wish === undefined) return;
    const speedNow = glide.speed * Math.exp(-Number(nowUs - glide.sinceUs) / 1_000_000 / GLIDE_DECAY_S);
    glide.at = this.placeAt(glide, Math.max(speedNow, GLIDE_OVER_BELOW));
    // Also sooner than by its speed, at the monitor's edge.
    if (isSamePlace(glide.at, wish)) {
      this.glide = undefined;
      this.doneUs = nowUs;
      this.settle();
    }
    this.deps.onChange();
  }

  /** Where the glide is once it has slowed down to `speed`, limited by the monitor's edges. */
  private placeAt({ from, direction, speed: atFirst }: Glide, speed: number): Part {
    if (this.pc === undefined) return from;
    const gone = (atFirst - speed) * GLIDE_DECAY_S;
    const to = { x: direction.x * gone, y: direction.y * gone, apart: 0 };
    return fingersMoved(from, this.pc.area, this.deps.surface(), { x: 0, y: 0, apart: 0 }, to);
  }

  /** The PC has answered the last wish, and nothing moves any more: its own view shows. */
  private settle(): void {
    const isBusy = this.gesture !== undefined || this.glide !== undefined;
    if (!isBusy && !this.isUnsent && this.awaited === undefined) this.wish = undefined;
  }

  private ask(part: Part): void {
    this.wish = part;
    this.isUnsent = true;
    this.deps.onChange();
  }

  private forget(): void {
    this.gesture = undefined;
    this.glide = undefined;
    this.wish = undefined;
    this.isUnsent = false;
    this.awaited = undefined;
  }
}
