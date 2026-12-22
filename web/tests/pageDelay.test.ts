import { describe, expect, it } from "vitest";
import { BUCKET_EDGES_US, MAX_COUNT, MAX_TIME_US } from "../src/protocol/diagnostics";
import { decode } from "../src/protocol/decode";
import { encode } from "../src/protocol/encode";
import { PageDelay } from "../src/session/pageDelay";

/** The bucket a duration in µs belongs to. */
const bucket = (us: number) => {
  const at = BUCKET_EDGES_US.findIndex((edge) => us <= edge);
  return at < 0 ? BUCKET_EDGES_US.length : at;
};
const filled = (counts: number[]) => counts.flatMap((count, i) => (count > 0 ? [[i, count]] : []));

describe("the page's delay figures", () => {
  it("has nothing to say before anything was measured, and after it was taken", () => {
    const delay = new PageDelay();
    expect(delay.take()).toBeUndefined();
    delay.frame(10, 12, 13, 15);
    expect(delay.take()).toBeDefined();
    expect(delay.take()).toBeUndefined();
  });

  it("splits a frame into the event's wait, building and encrypting", () => {
    const delay = new PageDelay();
    delay.frame(100, 108, 109, 109.05);
    delay.frame(200, 201, 201, 203);
    const report = delay.take()!;
    expect(filled(report.event.counts)).toEqual([
      [bucket(1_000), 1],
      [bucket(8_000), 1],
    ]);
    expect([report.event.maxUs, report.build.maxUs, report.encrypt.maxUs]).toEqual([8_000, 1_000, 2_000]);
    expect(filled(report.build.counts)).toEqual([
      [bucket(0), 1],
      [bucket(1_000), 1],
    ]);
  });

  it("counts an event whose time lies after its handler's, as no time at all", () => {
    const delay = new PageDelay();
    delay.frame(50, 40, 40, 40);
    const report = delay.take()!;
    expect([report.belowZero, report.event.maxUs, report.event.counts[0]]).toEqual([1, 0, 1]);
  });

  it("times a frame that had to wait until the socket has let its last byte go", () => {
    const delay = new PageDelay();
    // Nothing ahead: it didn't wait.
    delay.queued(0, 100, 1_000);
    // 500 bytes ahead, and it ends at byte 700 of all that was sent.
    delay.queued(500, 700, 1_004);
    delay.drain(700, 100, 1_008); // 600 gone: not yet.
    delay.drain(800, 100, 1_012); // 700 gone.
    delay.drain(800, 0, 1_016);
    const report = delay.take()!;
    expect([report.waitedFrames, report.maxQueuedBytes, report.untimedWaits]).toEqual([1, 500, 0]);
    expect(report.wait.maxUs).toBe(8_000);
    expect(filled(report.wait.counts)).toEqual([
      [0, 1],
      [bucket(8_000), 1],
    ]);
  });

  it("gives up timing a wait when it holds too many, or when the socket was changed", () => {
    const delay = new PageDelay();
    for (let i = 0; i < 70; i++) delay.queued(1, 1_000 + i, i);
    expect(delay.take()!.untimedWaits).toBe(6);
    delay.drain(10, 0, 100); // A new socket has sent less than the frames that are still open.
    const report = delay.take()!;
    expect([report.untimedWaits, report.wait.maxUs]).toEqual([64, 0]);
  });

  it("counts gaps of its timer of 20 ms or more, but none while the page is hidden or interrupted", () => {
    const delay = new PageDelay();
    for (const ms of [0, 4, 23, 43, 100]) delay.tick(ms, false);
    delay.interrupted();
    delay.tick(5_000, false);
    delay.tick(6_000, true);
    delay.tick(7_000, false);
    delay.tick(7_004, false);
    const report = delay.take()!;
    expect([report.lateTimers, report.maxLateUs]).toEqual([2, 57_000]);
  });

  it("never says more than the protocol allows, however long it went unsent", () => {
    const delay = new PageDelay();
    for (let i = 0; i <= MAX_COUNT; i++) {
      delay.frame(0, 100_000, 100_000, 100_000);
      delay.queued(20_000_000, 1, 0);
    }
    delay.drain(1, 0, 100_000);
    const report = delay.take()!;
    expect([report.event.maxUs, report.event.counts[bucket(100_000_000)]]).toEqual([MAX_TIME_US, MAX_COUNT]);
    expect(decode(encode({ type: "Diagnostics", seq: 0, ...report })).ok).toBe(true);
  });
});
