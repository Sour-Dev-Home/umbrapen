import { describe, expect, it } from "vitest";
import { ViewMover } from "../src/page/viewMover";
import type { Part } from "../src/page/viewPlace";
import type { ShownView } from "../src/protocol/message";
import { moverCases, TICK_MS, type Four, type MoverCase, type MoverExpected, type Three, type Two } from "./inputVectors";

const edges = ([left, top, right, bottom]: Four) => ({ left, top, right, bottom });
const partOf = ([left, top, size]: Three): Part => ({ left, top, size });

/** A mover on a clock that starts at 1000 ms, with its timer and what it sends. */
function setup([width, height]: Two) {
  const sent: Part[] = [];
  let size = { width, height };
  let changes = 0;
  let nowMs = 1000;
  let isIdle = true;
  let isReady = true;
  let isReduced = false;
  const mover = new ViewMover({
    isMotionReduced: () => isReduced,
    send: (part) => (isReady ? sent.push(part) : undefined),
    surface: () => size,
    onChange: () => void changes++,
  });
  const nowUs = () => BigInt(nowMs) * 1000n;
  return {
    mover,
    sent,
    nowUs,
    changes: () => changes,
    setIdle: (value: boolean) => void (isIdle = value),
    setReady: (value: boolean) => void (isReady = value),
    setReduced: (value: boolean) => void (isReduced = value),
    turn([toWidth, toHeight]: Two) {
      size = { width: toWidth, height: toHeight };
      // As main.ts does when the page has another size.
      mover.abort();
    },
    told(view: Four, number: number, answers: number, [monitorWidth, monitorHeight]: Two = [1000, 1000], fingers = 3) {
      const area = { left: 0, top: 0, right: monitorWidth, bottom: monitorHeight };
      mover.told({ number, answers, monitorWidth, monitorHeight, area, view: edges(view), fingers } as ShownView);
    },
    run(toMs: number) {
      while (nowMs < toMs) {
        nowMs += TICK_MS;
        mover.tick(nowUs(), isIdle);
      }
    },
    now: () => nowMs,
  };
}

function check({ mover, sent }: ReturnType<typeof setup>, expected: MoverExpected, where: string) {
  const { shown, within, number, isAtStart, isPreview, count, last } = expected;
  if (shown?.length === 4 && within !== undefined)
    for (const key of ["left", "top", "right", "bottom"] as const)
      expect(Math.abs(mover.shown![key] - edges(shown)[key]), `${where}: ${key}`).toBeLessThanOrEqual(within);
  else if (shown !== undefined) expect(mover.shown, where).toEqual(shown.length === 0 ? undefined : edges(shown));
  if (number !== undefined) expect(mover.number, where).toBe(number);
  if (isAtStart !== undefined) expect(mover.isAtStart, where).toBe(isAtStart);
  if (isPreview !== undefined) expect(mover.isPreview, where).toBe(isPreview);
  if (expected.sent !== undefined) expect(sent, where).toEqual(expected.sent.map(partOf));
  if (count !== undefined) expect(sent, where).toHaveLength(count);
  if (last !== undefined)
    for (const key of ["left", "top", "size"] as const) expect(sent.at(-1)![key], where).toBeCloseTo(partOf(last)[key], 9);
}

function play({ surface, steps }: MoverCase) {
  const t = setup(surface);
  steps.forEach((step, i) => {
    switch (step.do) {
      case "told":
        return t.told(step.view, step.number, step.answers, step.monitor, step.fingers);
      case "start":
        return t.mover.start({ x: step.x, y: step.y, apart: step.apart }, t.nowUs());
      case "move":
        return t.mover.move({ x: step.x, y: step.y, apart: step.apart });
      case "spread":
        for (let apart = step.from; apart <= step.to; apart++) {
          t.mover.move({ x: step.x, y: step.y, apart });
          const before = t.sent.length;
          t.run(t.now() + TICK_MS);
          if (t.sent.length > before) t.told(step.view, step.number, t.sent.length);
        }
        return;
      case "end":
        return t.mover.end(t.nowUs(), step.speed && { x: step.speed[0], y: step.speed[1] });
      case "recenter":
      case "stop":
        return t.mover[step.do](t.nowUs());
      case "reduced":
        return t.setReduced(step.on);
      case "abort":
        return t.mover.abort();
      case "over":
        return t.mover.told(undefined);
      case "idle":
        return t.setIdle(step.on);
      case "ready":
        return t.setReady(step.on);
      case "turn":
        return t.turn(step.surface);
      case "run":
        return t.run(step.to);
      case "expect":
        return check(t, step, `step ${i + 1}`);
      default:
        throw new Error(`unknown step ${JSON.stringify(step satisfies never)}`);
    }
  });
}

describe("the view on the iPad, as in the app", () => {
  it.each(moverCases)("$name", (vector) => {
    expect.hasAssertions();
    play(vector);
  });
});

/** The app reads what shows instead of being told. */
it("says when what it shows changes", () => {
  const t = setup([1000, 1000]);
  t.told([0, 0, 1000, 1000], 1, 0);
  const before = t.changes();
  t.mover.start({ x: 500, y: 500, apart: 100 }, t.nowUs());
  t.mover.move({ x: 500, y: 500, apart: 200 });
  expect(t.changes()).toBe(before + 1);
  t.mover.abort();
  expect(t.changes()).toBe(before + 2);
  t.mover.abort();
  expect(t.changes()).toBe(before + 2);
});
