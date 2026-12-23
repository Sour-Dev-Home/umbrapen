import { describe, expect, it } from "vitest";
import { FrameBuilder } from "../src/frame/frameBuilder";
import { decode } from "../src/protocol/decode";
import { PenPhase, type Message, type PenSample } from "../src/protocol/message";

type PenFrame = Extract<Message, { type: "PenFrame" }>;

const MS = 1000n;

const sample = (phase: PenPhase, changes: Partial<PenSample> = {}): PenSample => ({
  timeUs: 1_000_000n,
  x: 0.25,
  y: 0.5,
  pressure: phase === PenPhase.Down || phase === PenPhase.Move ? 0.5 : 0,
  altitudeRad: 1,
  azimuthRad: 2,
  hoverZ: NaN,
  phase,
  flags: 0,
  updateIndex: 0,
  ...changes,
});
const { Hover, Down, Move, Up, Cancel, Leave } = PenPhase;

function harness(startUs = 1_000_000n) {
  const frames: PenFrame[] = [];
  let failing = false;
  const builder = new FrameBuilder((bytes) => {
    if (failing) {
      failing = false;
      throw new Error("send failed");
    }
    const result = decode(bytes);
    if (!result.ok || result.message.type !== "PenFrame") throw new Error("Not a valid pen frame");
    frames.push(result.message);
  });
  let nowUs = startUs;
  const add = (...samples: PenSample[]) => builder.add(samples, nowUs, 1, true);
  const addFrom = (pointerId: number, ...samples: PenSample[]) => builder.add(samples, nowUs, pointerId, false);
  const addPrimary = (pointerId: number, ...samples: PenSample[]) => builder.add(samples, nowUs, pointerId, true);
  /** Lets time pass without a tick, as when the browser stops the page's timers. */
  const wait = (ms: number) => void (nowUs += BigInt(ms) * MS);
  const tick = () => builder.tick(nowUs);
  /** Lets time pass, ticking every 4 ms as the page does. Returns when each new frame was sent, in ms from now. */
  const run = (ms: number) => {
    const start = nowUs;
    const sentAt: number[] = [];
    for (let elapsed = 4n; elapsed <= BigInt(ms); elapsed += 4n) {
      nowUs = start + elapsed * MS;
      const before = frames.length;
      builder.tick(nowUs);
      for (let i = before; i < frames.length; i++) sentAt.push(Number(elapsed));
    }
    return sentAt;
  };
  const cancel = () => builder.cancel(nowUs);
  const phases = () => frames.map((f) => f.real.map((s) => s.phase));
  const failNextSend = () => void (failing = true);
  return { builder, frames, add, addFrom, addPrimary, wait, tick, run, cancel, phases, failNextSend, now: () => nowUs };
}

describe("FrameBuilder and the eraser", () => {
  const flags = (frames: PenFrame[]) => frames.flatMap((f) => f.real.map((s) => s.flags));

  it("keeps the tool a stroke began with, in its repeats and ends too", () => {
    const { builder, frames, add, run } = harness();
    builder.eraser = true;
    add(sample(Down));
    builder.eraser = false;
    add(sample(Move));
    run(100);
    add(sample(Up));
    run(100);
    expect(frames.length).toBeGreaterThan(5);
    expect(new Set(flags(frames))).toEqual(new Set([16]));
    expect(builder.strokeErases).toBe(true);
  });

  it("takes the change up with the next stroke, and shows a hover what is chosen", () => {
    const { builder, frames, add } = harness();
    add(sample(Down));
    builder.eraser = true;
    add(sample(Move));
    add(sample(Cancel));
    add(sample(Hover));
    add(sample(Down));
    expect(frames.map((f) => [f.real[0]!.phase, f.real[0]!.flags])).toEqual([
      [Down, 0],
      [Move, 0],
      [Cancel, 0],
      [Hover, 16],
      [Down, 16],
    ]);
  });
});

describe("FrameBuilder", () => {
  it("tells the sink which frames end a stroke, copies included", () => {
    const ends: boolean[] = [];
    const builder = new FrameBuilder((_frame, endsStroke) => ends.push(endsStroke));
    const at = (us: bigint, phase: PenPhase) => builder.add([sample(phase, { timeUs: us })], us, 1, true);
    at(1_000_000n, Hover);
    at(1_004_000n, Down);
    at(1_008_000n, Move);
    at(1_012_000n, Up);
    builder.tick(1_020_000n);
    at(1_024_000n, Leave);
    builder.tick(1_028_000n);
    at(1_032_000n, Down);
    at(1_036_000n, Cancel);
    // Hover, Down, Move, the Up and its two copies, then the next Down and its Cancel.
    expect(ends).toEqual([false, false, false, true, true, true, false, true]);
  });

  it("sends a sample at once in a frame stamped with the time it is sent", () => {
    const { frames, add, now } = harness();
    add(sample(Down, { timeUs: now() - 3n * MS }));
    expect(frames).toHaveLength(1);
    expect(frames[0]).toMatchObject({ stroke: 1, sentUs: now(), predicted: [] });
    expect(frames[0]!.real[0]).toMatchObject({ timeUs: now() - 3n * MS, x: 0.25, y: 0.5, phase: Down });
  });

  it("numbers every frame", () => {
    const { frames, add } = harness();
    add(sample(Down));
    add(sample(Move));
    add(sample(Move));
    const first = frames[0]!.seq;
    expect(frames.map((f) => f.seq)).toEqual([first, first + 1, first + 2]);
  });

  it("puts at most 32 samples in a frame, in order", () => {
    const { frames, add } = harness();
    add(sample(Down), ...Array.from({ length: 69 }, (_, i) => sample(Move, { x: i / 100 })));
    expect(frames.map((f) => f.real.length)).toEqual([32, 32, 6]);
    expect(frames[2]!.real[5]!.x).toBeCloseTo(0.68);
  });

  it("counts a stroke at each Down and never mixes two in a frame", () => {
    const { frames, add, run } = harness();
    add(sample(Down), sample(Up), sample(Down), sample(Move));
    expect(frames.map((f) => [f.stroke, f.real.map((s) => s.phase)])).toEqual([
      [1, [Down, Up]],
      [2, [Down, Move]],
    ]);
    expect(run(20)).toEqual([]);
  });

  it("wraps the stroke counter at 16 bits", () => {
    const { frames, add } = harness();
    for (let i = 0; i < 65_536; i++) add(sample(Down), sample(Up));
    expect(frames.at(-1)!.stroke).toBe(0);
  });

  it.each([
    ["Up", [Down], Up],
    ["Cancel", [Down], Cancel],
    ["Leave", [Hover], Leave],
  ])("sends %s three times, 8 ms apart", (_name, before, terminal) => {
    const { frames, add, run } = harness();
    for (const phase of before) add(sample(phase));
    add(sample(terminal));
    expect(run(200)).toEqual([8, 16]);
    const copies = frames.slice(before.length);
    expect(copies.map((f) => f.real.map((s) => s.phase))).toEqual([[terminal], [terminal], [terminal]]);
    expect(new Set(copies.map((f) => f.stroke)).size).toBe(1);
    expect(new Set(copies.map((f) => f.seq)).size).toBe(3);
  });

  it("finishes the copies of Up before it starts those of Leave", () => {
    const { add, run, phases } = harness();
    add(sample(Down));
    add(sample(Up));
    add(sample(Leave));
    expect(run(200)).toEqual([8, 16, 24, 32, 40]);
    expect(phases()).toEqual([[Down], [Up], [Up], [Up], [Leave], [Leave], [Leave]]);
  });

  it("drops the copies still waiting when the next stroke starts", () => {
    const { add, run, phases } = harness();
    add(sample(Down));
    add(sample(Up));
    add(sample(Down));
    run(16);
    expect(phases()).toEqual([[Down], [Up], [Down]]);
  });

  it("repeats a still pen every 25 ms, so that it isn't lifted", () => {
    const { frames, add, run, now } = harness();
    add(sample(Down, { pressure: 0.75 }));
    const sentAt = run(5000);
    const gaps = sentAt.map((at, i) => at - (sentAt[i - 1] ?? 0));
    expect(Math.max(...gaps)).toBeLessThanOrEqual(28);
    expect(Math.min(...gaps)).toBeGreaterThanOrEqual(25);
    const last = frames.at(-1)!;
    expect(last).toMatchObject({ stroke: 1, real: [{ phase: Move, pressure: 0.75, x: 0.25 }] });
    expect(now() - last.real[0]!.timeUs).toBeLessThanOrEqual(25n * MS);
  });

  it("doesn't repeat while the pen is moving", () => {
    const { add, run } = harness();
    add(sample(Down));
    for (let i = 0; i < 10; i++) {
      expect(run(20)).toEqual([]);
      add(sample(Move));
    }
  });

  it("repeats nothing once the pen is up, or while it only hovers", () => {
    const { add, run } = harness();
    add(sample(Hover));
    expect(run(100)).toEqual([]);
    add(sample(Down), sample(Up));
    run(16);
    expect(run(500)).toEqual([]);
  });

  it("ignores moves and ends that belong to no stroke", () => {
    const { frames, add, run } = harness();
    add(sample(Up));
    add(sample(Cancel));
    add(sample(Leave));
    run(100);
    expect(frames).toEqual([]);
  });

  it("ends a stroke once: lost capture after Up adds nothing", () => {
    const { add, run, phases } = harness();
    add(sample(Down));
    add(sample(Up));
    add(sample(Cancel));
    run(100);
    expect(phases()).toEqual([[Down], [Up], [Up], [Up]]);
  });

  it("cancels where the pen last was, whatever position the event carries", () => {
    const { frames, add } = harness();
    add(sample(Down));
    add(sample(Move, { x: 0.75 }));
    add(sample(Cancel, { x: 0, y: 0, timeUs: 1_000_005n }));
    expect(frames.at(-1)!.real[0]).toMatchObject({ phase: Cancel, x: 0.75, y: 0.5, pressure: 0, timeUs: 1_000_005n });
  });

  it.each([Down, Leave])("ends the open stroke first when phase %i arrives without an Up", (phase) => {
    const { frames, add } = harness();
    add(sample(Down));
    add(sample(phase));
    expect(frames[1]).toMatchObject({ stroke: 1, real: [{ phase: Cancel }] });
  });

  it("ends the open stroke when asked to, and does nothing without one", () => {
    const { frames, add, run, cancel, phases, now } = harness();
    cancel();
    expect(frames).toEqual([]);
    add(sample(Down));
    run(8);
    cancel();
    expect(frames.at(-1)!.real[0]!.timeUs).toBe(now());
    run(500);
    expect(phases()).toEqual([[Down], [Cancel], [Cancel], [Cancel]]);
  });

  it.each([
    ["long before", 0n],
    ["long after", 9_000_000_000n],
  ])("stamps a time implausibly %s now with now, and keeps working", (_name, timeUs) => {
    const { frames, add, run, phases, now } = harness(3_000_000_000n);
    add(sample(Down, { timeUs: now() }));
    add(sample(Up, { timeUs }));
    expect(frames.at(-1)!.real[0]).toMatchObject({ phase: Up, timeUs: now() });
    run(16);
    add(sample(Down, { timeUs: now() }));
    expect(phases()).toEqual([[Down], [Up], [Up], [Up], [Down]]);
  });

  it("still ends the stroke, and sends later frames, after a send fails", () => {
    const { add, run, phases, failNextSend } = harness();
    add(sample(Down));
    failNextSend();
    expect(() => add(sample(Up))).toThrow("send failed");
    run(16);
    add(sample(Down));
    expect(phases()).toEqual([[Down], [Up], [Up], [Down]]);
  });

  it("drops the Leave copies, not those of Up, when the pen hovers again", () => {
    const { add, run, phases } = harness();
    add(sample(Down));
    add(sample(Up));
    add(sample(Leave));
    run(4);
    add(sample(Hover));
    run(200);
    expect(phases()).toEqual([[Down], [Up], [Hover], [Up], [Up]]);
  });

  it("stops repeating a Leave that was sent once when the pen hovers again", () => {
    const { add, run, phases } = harness();
    add(sample(Hover));
    add(sample(Leave));
    run(4);
    add(sample(Hover));
    run(200);
    expect(phases()).toEqual([[Hover], [Leave], [Hover]]);
  });

  it("never sends a sample time below the last one sent", () => {
    const { frames, add, run } = harness();
    add(sample(Down));
    run(28);
    const repeatedUs = frames.at(-1)!.real[0]!.timeUs;
    add(sample(Move, { timeUs: repeatedUs - 5n * MS }));
    expect(frames.at(-1)!.real[0]!.timeUs).toBe(repeatedUs);
  });

  it("ends a stroke 10 s after its last real event, then falls silent", () => {
    const { frames, add, cancel, run, phases } = harness();
    add(sample(Down));
    cancel();
    add(sample(Move)); // A new stroke, whose end never comes.
    const before = frames.length;
    run(9_900);
    expect(phases().slice(before).flat()).not.toContain(Cancel);
    run(200);
    expect(phases().slice(-3)).toEqual([[Cancel], [Cancel], [Cancel]]);
    expect(run(60_000)).toEqual([]);
  });

  it("counts the 10 s from the latest real event", () => {
    const { add, run, phases } = harness();
    add(sample(Down));
    run(6_000);
    add(sample(Move));
    run(6_000);
    expect(phases().flat()).not.toContain(Cancel);
  });

  it("cancels instead of repeating when the timer was stopped past the PC's 100 ms", () => {
    const { add, wait, tick, run, phases } = harness();
    add(sample(Down));
    wait(600_000);
    tick();
    run(500);
    expect(phases()).toEqual([[Down], [Cancel], [Cancel], [Cancel]]);
  });

  it("starts a new stroke at a Move that comes after the PC lifted the pen", () => {
    const { frames, add, wait, now } = harness();
    add(sample(Down));
    wait(101);
    add(sample(Move, { timeUs: now() }));
    expect(frames.map((f) => [f.stroke, f.real[0]!.phase])).toEqual([
      [1, Down],
      [1, Cancel],
      [2, Down],
    ]);
  });

  it.each([Up, Leave])("sends phase %i where the pen last was", (terminal) => {
    const { frames, add, run } = harness();
    add(sample(Hover, { x: 0.75 }));
    add(sample(terminal, { x: 0, y: 1 }));
    add(sample(Down, { x: 0.6 }));
    add(sample(terminal, { x: 0, y: 1 }));
    run(100);
    const ends = frames.map((f) => f.real[0]!).filter((s) => s.phase === terminal);
    expect(ends.at(-1)!.x).toBeCloseTo(0.6);
    expect(ends.at(-1)!.y).toBe(0.5);
  });

  it("gives up a stroke whose end got lost at the Down of another primary pointer", () => {
    const { addPrimary, frames } = harness();
    addPrimary(1, sample(Down));
    for (let id = 2; id <= 6; id++) {
      addPrimary(id, sample(Down));
      addPrimary(id, sample(Up));
    }
    const sent = frames.map((f) => [f.stroke, ...f.real.map((s) => s.phase)]);
    expect(sent.slice(0, 4)).toEqual([[1, Down], [1, Cancel], [2, Down], [2, Up]]);
    expect(frames.filter((f) => f.real[0]!.phase === Down)).toHaveLength(6);
  });

  it("doesn't let late events of the old pointer end the new stroke", () => {
    const { addPrimary, phases } = harness();
    addPrimary(1, sample(Down));
    addPrimary(2, sample(Down));
    for (const phase of [Hover, Move, Up, Cancel, Leave]) expect(addPrimary(1, sample(phase))).toBe(false);
    addPrimary(2, sample(Move));
    expect(phases()).toEqual([[Down], [Cancel], [Down], [Move]]);
  });

  it("ends the stroke with Up where the pen last touched, when it starts to hover", () => {
    const { frames, add, run, phases } = harness();
    add(sample(Down, { x: 0.6 }));
    add(sample(Hover, { x: 0.9 }));
    run(100);
    expect(phases()).toEqual([[Down], [Up], [Hover], [Up], [Up]]);
    expect(frames[1]).toMatchObject({ stroke: 1, real: [{ pressure: 0, y: 0.5 }] });
    expect(frames[1]!.real[0]!.x).toBeCloseTo(0.6);
  });

  it("ignores another, non-primary pointer while a stroke is open", () => {
    const { add, addFrom, phases, frames } = harness();
    add(sample(Down));
    for (const phase of [Hover, Down, Move, Up, Cancel, Leave]) expect(addFrom(2, sample(phase))).toBe(false);
    add(sample(Move));
    expect(phases()).toEqual([[Down], [Move]]);
    expect(frames[1]!.stroke).toBe(1);
  });

  it("takes another pointer once a stroke whose own pointer disappeared has ended", () => {
    const { add, addFrom, run, frames } = harness();
    add(sample(Down));
    run(10_100);
    expect(addFrom(2, sample(Down))).toBe(true);
    expect(frames.at(-1)!).toMatchObject({ stroke: 2, real: [{ phase: Down }] });
  });

  it("starts a stroke at a Move in contact when none is open", () => {
    const { frames, add, phases } = harness();
    add(sample(Hover));
    add(sample(Move));
    add(sample(Move));
    expect(phases()).toEqual([[Hover], [Down], [Move]]);
    expect(frames[1]!.stroke).toBe(1);
  });

  it("names the view that the pen draws in, also when it changes in mid-stroke", () => {
    const { builder, frames, add, run } = harness();
    add(sample(Hover));
    builder.view = 4;
    add(sample(Down));
    builder.view = 5;
    add(sample(Up));
    run(100);
    expect(frames.slice(0, 3).map((frame) => frame.view)).toEqual([undefined, 4, 5]);
    // The copies of the end too: the PC drops what names another view.
    expect(frames.slice(3).every((frame) => frame.view === 5)).toBe(true);
  });

  it.each([
    ["open", false],
    ["already cancelled", true],
  ])("abandons a stroke that is %s: nothing more of it, until the pen lifts", (_name, cancelled) => {
    const { builder, frames, add, run } = harness();
    add(sample(Down));
    if (cancelled) builder.cancel(1_000_000n);
    const sent = frames.length;
    builder.abandon();
    expect(add(sample(Move))).toBe(false);
    run(200);
    add(sample(Up));
    run(50);
    expect(frames).toHaveLength(sent);
    add(sample(Move));
    expect(frames.at(-1)!.real[0]!.phase).toBe(Down);
  });
});
