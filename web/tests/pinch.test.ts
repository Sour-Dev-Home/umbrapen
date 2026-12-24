import { describe, expect, it } from "vitest";
import { PinchRecognizer, type Fingers } from "../src/input/pinch";
import { TapRecognizer } from "../src/input/taps";
import { ButtonKind } from "../src/protocol/message";
import { phaseOf, pinchCases, TICK_MS, us, type PinchCase } from "./inputVectors";

/** Wide enough for a finger, for steps that don't say. */
const FINGER_PX = 40;
/** After the last step, so that a tap that is held back comes out. */
const AFTER_MS = 1000;

/** What becomes of the touches. Both recognisers hear the same ones, as in main.ts, with the timer running. */
function play({ allowed, steps }: PinchCase) {
  const gesture: object[] = [];
  const reported: number[] = [];
  let now = steps[0]!.at;
  const note = (is: string, fingers?: Fingers) => void gesture.push({ is, at: now, ...fingers });
  const pinch = new PinchRecognizer({
    start: (from) => note("start", from),
    move: (to) => note("move", to),
    end: (speed) => void gesture.push({ is: "end", at: now, ...(speed && { speed: [speed.x, speed.y] }) }),
    abort: () => note("abort"),
  });
  pinch.allow(allowed);
  const taps = new TapRecognizer();
  const both = [pinch, taps];
  const pass = (to: number) => {
    for (let at = now + TICK_MS; at <= to; at += TICK_MS) {
      const tap = taps.poll(us(at));
      if (tap !== undefined) reported.push(tap.kind === ButtonKind.TwoFingerTap ? 2 : 3);
    }
    now = to;
  };
  for (const step of steps) {
    pass(step.at);
    const at = us(step.at);
    switch (step.do) {
      case "down":
      case "move":
        for (const to of both) to[step.do](step.id, step.x, step.y, at, step.wide ?? FINGER_PX);
        break;
      case "up":
        for (const to of both) to.up(step.id, step.x, step.y, at);
        break;
      case "cancel":
        for (const to of both) to.cancel(step.id);
        break;
      case "pen":
        for (const to of both) to.pen(phaseOf(step.phase), at);
        break;
      case "quiet":
      case "interrupted":
        for (const to of both) to[step.do](at);
        break;
      case "allow":
        pinch.allow(step.fingers);
        break;
      case "drop":
        pinch.drop();
        break;
      default:
        throw new Error(`unknown step ${JSON.stringify(step satisfies never)}`);
    }
  }
  pass(now + AFTER_MS);
  return { gesture, taps: reported };
}

describe("a gesture that moves the view, as in the app", () => {
  it.each(pinchCases)("$name", (vector) => {
    expect(play(vector)).toEqual({ gesture: vector.gesture, taps: vector.taps });
  });
});
