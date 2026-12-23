// Which part of the monitor the iPad shows (ADR 0014, "The view: any part of the screen"). The PC decides; while
// fingers move, the page shows what they ask for at once, and tells the PC at a rate that never holds up the pen. Pure:
// all times in µs on the page's clock.
import type { Fingers } from "../input/pinch";
import type { Edges, ShownView } from "../protocol/message";
import type { Size } from "./barPlace";
import { fingersMoved, isAtStart, isSame, partOf, partToEdges, startOf, type Part } from "./viewPlace";

/** A gesture is told only after this long: a Pencil that touches meanwhile shows that the hand was resting. */
const HOLD_US = 100_000n;
/** 30 a second. The PC takes 40. */
const SEND_EVERY_US = 33_000n;
/** The next wish waits for the answer to the last, but no longer than this. */
const ANSWER_WAIT_US = 250_000n;
/** After the fingers are gone: the PC didn't take the wish, so its own view shows again. */
const GIVE_UP_US = 1_000_000n;

export interface MoverDeps {
  /** Tells the PC. Gives the number of the message, or undefined when it couldn't go now. */
  send(part: Part): number | undefined;
  /** What the iPad draws on, in CSS px. A gesture is broken off when it changes. */
  surface(): Size;
  /** What shows may be another part now. */
  onChange(): void;
}

export class ViewMover {
  private pc: ShownView | undefined;
  /** What the fingers or the button ask for, until the PC has answered. */
  private wish: Part | undefined;
  private isUnsent = false;
  private gesture: { from: Fingers; part: Part } | undefined;
  private notBeforeUs = 0n;
  /** When the fingers left, or the button was pressed. */
  private doneUs = 0n;
  private lastSentUs: bigint | undefined;
  private awaited: number | undefined;

  constructor(private readonly deps: MoverDeps) {}

  /** The part of the monitor to show, in its pixels. Undefined without a session. */
  get shown(): Edges | undefined {
    if (this.pc === undefined) return undefined;
    return this.wish === undefined ? this.pc.view : partToEdges(this.wish, this.pc.area, this.deps.surface());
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
    if (isOtherArea) this.forget();
    else if (view.answers === this.awaited) {
      this.awaited = undefined;
      if (this.gesture === undefined && !this.isUnsent) this.wish = undefined;
    }
    this.deps.onChange();
  }

  /** Also when a second finger joins the first: it goes on from what shows, with the fingers as they are now. */
  start(from: Fingers, nowUs: bigint): void {
    const surface = this.deps.surface();
    if (this.pc === undefined || surface.width <= 0 || surface.height <= 0) return;
    if (this.gesture === undefined) this.notBeforeUs = nowUs + HOLD_US;
    this.gesture = { from, part: this.wish ?? partOf(this.pc.view, this.pc.area, surface) };
  }

  move(to: Fingers): void {
    if (this.pc === undefined || this.gesture === undefined) return;
    const { from, part } = this.gesture;
    this.ask(fingersMoved(part, this.pc.area, this.deps.surface(), from, to));
  }

  end(nowUs: bigint): void {
    this.gesture = undefined;
    this.doneUs = nowUs;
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
    if (this.wish === undefined) return;
    if (this.gesture === undefined && nowUs - this.doneUs >= GIVE_UP_US) return this.abort();
    if (!this.isUnsent || !isIdle || nowUs < this.notBeforeUs) return;
    const sinceUs = this.lastSentUs === undefined ? ANSWER_WAIT_US : nowUs - this.lastSentUs;
    if (sinceUs < (this.awaited === undefined ? SEND_EVERY_US : ANSWER_WAIT_US)) return;
    const seq = this.deps.send(this.wish);
    if (seq === undefined) return;
    this.awaited = seq;
    this.lastSentUs = nowUs;
    this.isUnsent = false;
  }

  private ask(part: Part): void {
    this.wish = part;
    this.isUnsent = true;
    this.deps.onChange();
  }

  private forget(): void {
    this.gesture = undefined;
    this.wish = undefined;
    this.isUnsent = false;
    this.awaited = undefined;
  }
}
