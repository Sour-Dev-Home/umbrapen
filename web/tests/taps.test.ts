import { describe, expect, it } from "vitest";
import { TapRecognizer } from "../src/input/taps";
import { ButtonKind } from "../src/protocol/message";
import { phaseOf, tapCases, TICK_MS, us, type TapStep } from "./inputVectors";

/** Every tap that is reported, with the time of the poll that did. */
function play(steps: TapStep[]) {
  const taps = new TapRecognizer();
  const reported: { fingers: number; liftUs: bigint; atUs: bigint }[] = [];
  const poll = (at: number) => {
    const tap = taps.poll(us(at));
    if (tap === undefined) return;
    reported.push({ fingers: tap.kind === ButtonKind.TwoFingerTap ? 2 : 3, liftUs: tap.timeUs, atUs: us(at) });
  };
  for (const step of steps) {
    switch (step.do) {
      case "down":
      case "move":
      case "up":
        taps[step.do](step.id, step.x, step.y, us(step.at));
        break;
      case "cancel":
        taps.cancel(step.id);
        break;
      case "touch":
        for (const id of step.ids) taps.down(id, id * 50, 100, us(step.at));
        for (const id of step.ids) taps.up(id, id * 50, 100, us(step.to));
        break;
      case "pen":
        taps.pen(phaseOf(step.phase), us(step.at));
        break;
      case "quiet":
      case "interrupted":
        taps[step.do](us(step.at));
        break;
      case "poll":
        poll(step.at);
        break;
      case "run":
        for (let at = step.at; at <= step.to; at += TICK_MS) poll(at);
        break;
      default:
        throw new Error(`unknown step ${JSON.stringify(step satisfies never)}`);
    }
  }
  return reported;
}

describe("a finger tap, as in the app", () => {
  it.each(tapCases)("$name", ({ steps, taps }) => {
    expect(play(steps)).toEqual(taps.map(({ fingers, lift, at }) => ({ fingers, liftUs: us(lift), atUs: us(at) })));
  });
});
