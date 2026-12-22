// The page's own delay figures (spec-v0 §3, "Diagnostics"), in storage of a fixed size. Pure: every time is passed in,
// in milliseconds of performance.now(). It holds durations and counts only, nothing about the pen.
import {
  BUCKET_EDGES_US,
  BUCKETS,
  MAX_COUNT,
  MAX_QUEUED_BYTES,
  MAX_TIME_US,
  type Diagnostics,
  type StageCounts,
} from "../protocol/diagnostics";

/** A gap between two ticks from which the page's timer counts as late: longer than a frame of a 60 Hz screen. */
const LATE_TICK_MS = 20;
/** The most frames whose wait is timed at once: about a quarter of a second of drawing. */
const MAX_OPEN_WAITS = 64;

const enum Stage {
  Event,
  Build,
  Encrypt,
  Wait,
}

export class PageDelay {
  private readonly counts = new Uint16Array(4 * BUCKETS);
  private readonly maxUs = new Float64Array(4);
  /** A ring of the frames that wait: where each ends among all bytes sent, and when it was handed over. */
  private readonly marks = new Float64Array(MAX_OPEN_WAITS);
  private readonly since = new Float64Array(MAX_OPEN_WAITS);
  private first = 0;
  private open = 0;
  private waitedFrames = 0;
  private maxQueuedBytes = 0;
  private untimedWaits = 0;
  private belowZero = 0;
  private lateTimers = 0;
  private maxLateUs = 0;
  private lastTickMs = NaN;
  private hasSomething = false;

  /** One frame that a pen event made: the event's time, its handler's start, the frame built, and handed over. */
  frame(eventMs: number, handlerMs: number, builtMs: number, handedMs: number): void {
    if (handlerMs < eventMs) this.belowZero = Math.min(this.belowZero + 1, MAX_COUNT);
    this.add(Stage.Event, handlerMs - eventMs);
    this.add(Stage.Build, builtMs - handlerMs);
    this.add(Stage.Encrypt, handedMs - builtMs);
  }

  /**
   * The same frame's way into the socket: `before` bytes were held back when it was handed over, and `mark` bytes had
   * been sent in all once it was.
   */
  queued(before: number, mark: number, nowMs: number): void {
    if (before <= 0) return this.add(Stage.Wait, 0);
    this.waitedFrames = Math.min(this.waitedFrames + 1, MAX_COUNT);
    this.maxQueuedBytes = Math.min(Math.max(this.maxQueuedBytes, before), MAX_QUEUED_BYTES);
    if (this.open === MAX_OPEN_WAITS) return this.untimed();
    const at = (this.first + this.open++) % MAX_OPEN_WAITS;
    this.marks[at] = mark;
    this.since[at] = nowMs;
  }

  /** Times the waits that are over: the socket has let go of everything up to their last byte. */
  drain(sentBytes: number, buffered: number, nowMs: number): void {
    for (; this.open > 0; this.open--, this.first = (this.first + 1) % MAX_OPEN_WAITS) {
      const mark = this.marks[this.first]!;
      // Fewer bytes sent in all than it ends at: this is another socket, and the frame's end will never be seen.
      if (sentBytes < mark) this.untimed();
      else if (sentBytes - buffered >= mark) this.add(Stage.Wait, nowMs - this.since[this.first]!);
      else return;
    }
  }

  /** Called by the page's timer. Safari has no `longtask` observer [NEEDS VERIFICATION], so gaps are what shows. */
  tick(nowMs: number, hidden: boolean): void {
    const gapMs = nowMs - this.lastTickMs;
    // A hidden page's timers are slowed down on purpose.
    this.lastTickMs = hidden ? NaN : nowMs;
    if (hidden || !(gapMs >= LATE_TICK_MS)) return;
    this.lateTimers = Math.min(this.lateTimers + 1, MAX_COUNT);
    this.maxLateUs = Math.min(Math.max(this.maxLateUs, Math.round(gapMs * 1000)), MAX_TIME_US);
    this.hasSomething = true;
  }

  /** The page was hidden or lost focus: the next gap says nothing. */
  interrupted(): void {
    this.lastTickMs = NaN;
  }

  /** What was measured since the last take, or undefined when that is nothing. */
  take(): Diagnostics | undefined {
    if (!this.hasSomething) return undefined;
    const stage = (at: Stage): StageCounts => ({
      maxUs: this.maxUs[at]!,
      counts: Array.from(this.counts.subarray(at * BUCKETS, (at + 1) * BUCKETS)),
    });
    const report: Diagnostics = {
      waitedFrames: this.waitedFrames,
      maxQueuedBytes: this.maxQueuedBytes,
      untimedWaits: this.untimedWaits,
      belowZero: this.belowZero,
      lateTimers: this.lateTimers,
      maxLateUs: this.maxLateUs,
      event: stage(Stage.Event),
      build: stage(Stage.Build),
      encrypt: stage(Stage.Encrypt),
      wait: stage(Stage.Wait),
    };
    this.counts.fill(0);
    this.maxUs.fill(0);
    this.waitedFrames = this.maxQueuedBytes = this.untimedWaits = 0;
    this.belowZero = this.lateTimers = this.maxLateUs = 0;
    this.hasSomething = false;
    return report;
  }

  private untimed(): void {
    this.untimedWaits = Math.min(this.untimedWaits + 1, MAX_COUNT);
    this.hasSomething = true;
  }

  private add(stage: Stage, ms: number): void {
    const us = ms > 0 ? Math.min(Math.round(ms * 1000), MAX_TIME_US) : 0;
    let bucket = 0;
    while (bucket < BUCKET_EDGES_US.length && us > BUCKET_EDGES_US[bucket]!) bucket++;
    const at = stage * BUCKETS + bucket;
    if (this.counts[at]! < MAX_COUNT) this.counts[at]!++;
    if (us > this.maxUs[stage]!) this.maxUs[stage] = us;
    this.hasSomething = true;
  }
}
