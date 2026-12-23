import { describe, expect, it } from "vitest";
import { FrameBuilder } from "../src/frame/frameBuilder";
import { decode } from "../src/protocol/decode";
import { ERASER_FLAG, PenPhase, type Message, type PenSample } from "../src/protocol/message";
import { frameCases, phaseOf, TICK_MS, us, type FrameCase, type FrameStep } from "./inputVectors";

type PenFrame = Extract<Message, { type: "PenFrame" }>;

const { Hover, Down, Move, Up, Cancel, Leave } = PenPhase;

const sample = (phase: PenPhase, changes: Partial<PenSample> = {}): PenSample => ({
  timeUs: 1_000_000n,
  x: 0.25,
  y: 0.5,
  pressure: phase === Down || phase === Move ? 0.5 : 0,
  altitudeRad: 1,
  azimuthRad: 2,
  hoverZ: NaN,
  phase,
  flags: 0,
  updateIndex: 0,
  ...changes,
});

function harness() {
  const frames: (PenFrame & { endsStroke: boolean })[] = [];
  let failing = false;
  const builder = new FrameBuilder((bytes, endsStroke) => {
    if (failing) {
      failing = false;
      throw new Error("send failed");
    }
    const result = decode(bytes);
    if (!result.ok || result.message.type !== "PenFrame") throw new Error("Not a valid pen frame");
    frames.push({ ...result.message, endsStroke });
  });
  let nowMs = 1000;
  const add = (...samples: PenSample[]) => builder.add(samples, us(nowMs), 1, true);
  /** Lets time pass, with the page's timer. */
  const runTo = (to: number) => {
    while (nowMs + TICK_MS <= to) builder.tick(us((nowMs += TICK_MS)));
    nowMs = to;
  };
  const run = (ms: number) => runTo(nowMs + ms);
  const phases = () => frames.map((f) => f.real.map((s) => s.phase));
  const failNextSend = () => void (failing = true);

  const step = (step: FrameStep) => {
    if ("at" in step) nowMs = step.at;
    switch (step.do) {
      case "add": {
        const samples = step.samples.map(({ phase, time = step.at, ...changes }) =>
          sample(phaseOf(phase), { ...changes, timeUs: us(time) }),
        );
        const isTaken = builder.add(samples, us(step.at), step.id ?? 1, true);
        if (step.taken !== undefined) expect(isTaken).toBe(step.taken);
        break;
      }
      case "run":
        runTo(step.to);
        break;
      case "tick":
        builder.tick(us(step.at));
        break;
      case "cancel":
        builder.cancel(us(step.at));
        break;
      case "eraser":
        builder.eraser = step.on;
        break;
      case "abandon":
        builder.abandon();
        break;
      default:
        throw new Error(`unknown step ${JSON.stringify(step satisfies never)}`);
    }
  };
  return { builder, frames, add, run, phases, failNextSend, step };
}

/** A shared case's frames one by one, with only what it says about each. */
const expected = (frames: FrameCase["frames"]) =>
  frames.flatMap(({ at, count = 1, every = 0, stroke, phases, x, y, pressure, time, isTimedNow, eraser }) =>
    Array.from({ length: count }, (_, i) => {
      const sentUs = us(at + i * every);
      const last = {
        ...(x !== undefined && { x: Math.fround(x) }),
        ...(y !== undefined && { y: Math.fround(y) }),
        ...(pressure !== undefined && { pressure: Math.fround(pressure) }),
        ...(time !== undefined && { timeUs: us(time) }),
        ...(isTimedNow && { timeUs: sentUs }),
        ...(eraser !== undefined && { flags: eraser ? ERASER_FLAG : 0 }),
      };
      const real = phases.map((name, j) => ({ phase: phaseOf(name), ...(j === phases.length - 1 && last) }));
      // The sink must know the end of a stroke, copies included, because it may not drop it.
      const endsStroke = real.some(({ phase }) => phase === Up || phase === Cancel || phase === Leave);
      return { sentUs, stroke, real, predicted: [], endsStroke };
    }),
  );

describe("FrameBuilder, as in the app", () => {
  it.each(frameCases)("$name", ({ steps, frames }) => {
    const h = harness();
    steps.forEach(h.step);
    const wanted = expected(frames);
    expect(h.frames).toHaveLength(wanted.length);
    expect(h.frames).toMatchObject(wanted);
  });
});

describe("FrameBuilder", () => {
  it("says whether the latest stroke is the eraser's", () => {
    const { builder, add } = harness();
    builder.eraser = true;
    add(sample(Down));
    builder.eraser = false;
    add(sample(Move));
    expect(builder.strokeErases).toBe(true);
    add(sample(Down));
    expect(builder.strokeErases).toBe(false);
  });

  it("numbers every frame", () => {
    const { frames, add } = harness();
    add(sample(Down));
    add(sample(Move));
    add(sample(Move));
    const first = frames[0]!.seq;
    expect(frames.map((f) => f.seq)).toEqual([first, first + 1, first + 2]);
  });

  it("gives each copy of an end its own number", () => {
    const { frames, add, run } = harness();
    add(sample(Down));
    add(sample(Up));
    run(200);
    expect(new Set(frames.map((f) => f.seq)).size).toBe(4);
  });

  it("puts at most 32 samples in a frame, in order", () => {
    const { frames, add } = harness();
    add(sample(Down), ...Array.from({ length: 69 }, (_, i) => sample(Move, { x: i / 100 })));
    expect(frames.map((f) => f.real.length)).toEqual([32, 32, 6]);
    expect(frames[2]!.real[5]!.x).toBeCloseTo(0.68);
  });

  it("wraps the stroke counter at 16 bits", () => {
    const { frames, add } = harness();
    for (let i = 0; i < 65_536; i++) add(sample(Down), sample(Up));
    expect(frames.at(-1)!.stroke).toBe(0);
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

  it("ignores another, non-primary pointer while a stroke is open", () => {
    const { builder, add, phases, frames } = harness();
    add(sample(Down));
    for (const phase of [Hover, Down, Move, Up, Cancel, Leave])
      expect(builder.add([sample(phase)], 1_000_000n, 2, false)).toBe(false);
    add(sample(Move));
    expect(phases()).toEqual([[Down], [Move]]);
    expect(frames[1]!.stroke).toBe(1);
  });

  it("takes a non-primary pointer once no stroke is open", () => {
    const { builder, add, run, frames } = harness();
    add(sample(Down));
    run(10_100);
    expect(builder.add([sample(Down)], us(11_100), 2, false)).toBe(true);
    expect(frames.at(-1)!).toMatchObject({ stroke: 2, real: [{ phase: Down }] });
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
});
