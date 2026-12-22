// The body of a Diagnostics message (spec-v0 §3): counts and durations about the page itself, nothing about the pen.
import type { Reader } from "./reader";
import type { Writer } from "./writer";

export const BUCKETS = 24;
/** The upper edge of each bucket but the last, in µs. A bucket holds what is above the edge before it. */
export const BUCKET_EDGES_US = [
  0, 100, 200, 500, 1_000, 2_000, 3_000, 4_000, 5_000, 6_000, 8_000, 10_000, 12_000, 16_000, 20_000, 25_000, 33_000,
  50_000, 75_000, 100_000, 150_000, 250_000, 500_000,
] as const;
/** The most a count may be: 250 a second for a minute. */
export const MAX_COUNT = 15_000;
export const MAX_TIME_US = 60_000_000;
export const MAX_QUEUED_BYTES = 16_777_216;
export const DIAGNOSTICS_BYTES = 16 + 4 * (4 + BUCKETS * 2);

/** How often each duration occurred, in the buckets above, and the longest. */
export interface StageCounts {
  maxUs: number;
  counts: number[];
}

export interface Diagnostics {
  /** Frames that were handed to the socket while it still held bytes back. */
  waitedFrames: number;
  maxQueuedBytes: number;
  /** Frames that waited, but whose wait couldn't be timed. */
  untimedWaits: number;
  /** Events whose time lay after their handler's: the two clocks don't agree. */
  belowZero: number;
  lateTimers: number;
  maxLateUs: number;
  event: StageCounts;
  build: StageCounts;
  encrypt: StageCounts;
  wait: StageCounts;
}

/** In wire order: the fields of an object are read as they are written here. */
export function readDiagnostics(r: Reader): Diagnostics {
  const stage = (): StageCounts => ({ maxUs: r.u32(), counts: Array.from({ length: BUCKETS }, () => r.u16()) });
  return {
    waitedFrames: r.u16(),
    maxQueuedBytes: r.u32(),
    untimedWaits: r.u16(),
    belowZero: r.u16(),
    lateTimers: r.u16(),
    maxLateUs: r.u32(),
    event: stage(),
    build: stage(),
    encrypt: stage(),
    wait: stage(),
  };
}

export function isInRange(d: Diagnostics): boolean {
  const counts = [d.waitedFrames, d.untimedWaits, d.belowZero, d.lateTimers];
  return (
    counts.every((count) => count <= MAX_COUNT) &&
    d.maxQueuedBytes <= MAX_QUEUED_BYTES &&
    d.maxLateUs <= MAX_TIME_US &&
    [d.event, d.build, d.encrypt, d.wait].every(
      (stage) => stage.maxUs <= MAX_TIME_US && stage.counts.every((count) => count <= MAX_COUNT),
    )
  );
}

export function writeDiagnostics(d: Diagnostics, w: Writer): void {
  w.u16(d.waitedFrames);
  w.u32(d.maxQueuedBytes);
  w.u16(d.untimedWaits);
  w.u16(d.belowZero);
  w.u16(d.lateTimers);
  w.u32(d.maxLateUs);
  for (const stage of [d.event, d.build, d.encrypt, d.wait]) {
    if (stage.counts.length !== BUCKETS) throw new RangeError("A stage has 24 counts.");
    w.u32(stage.maxUs);
    for (const count of stage.counts) w.u16(count);
  }
}
