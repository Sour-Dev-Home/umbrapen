import { describe, expect, it } from "vitest";
import { checked, phaseOf, type PhaseName } from "./inputVectors";

/** A case that says something wrong must fail, or it would pass without checking anything. */
describe("the shared cases", () => {
  const add = { do: "add", at: 1, samples: [{ phase: "down" }] };
  const frame = { at: 1, stroke: 1, phases: ["down"] };
  const frames = (step: object = add, expected: object = frame) => [{ name: "a", steps: [step], frames: [expected] }];
  const pinch = (event: object) => [{ name: "a", allowed: 3, steps: [{ do: "drop", at: 1 }], gesture: [event], taps: [] }];
  const mover = (step: object) => [{ name: "a", surface: [1, 1], steps: [step] }];
  const place = (step: object) => [{ name: "a", monitor: [1, 1], steps: [step] }];

  it("are taken when they are right", () => {
    expect(checked("frames", frames())).toHaveLength(1);
    expect(checked("taps", [{ name: "a", steps: [{ do: "poll", at: 1 }], taps: [] }])).toHaveLength(1);
    expect(checked("pinch", pinch({ is: "end", at: 1 }))).toHaveLength(1);
    expect(checked("mover", mover({ do: "expect", count: 0 }))).toHaveLength(1);
    expect(checked("place", place({ do: "back", surface: [1, 1], part: [0, 0, 1] }))).toHaveLength(1);
  });

  it.each([
    ["a list without a case", "frames", []],
    ["a case without a step", "frames", [{ name: "a", steps: [], frames: [] }]],
    ["an unknown step", "frames", frames({ do: "ad", at: 1 })],
    ["a step of another file", "taps", [{ name: "a", steps: [add], taps: [] }]],
    ["an unknown field of a step", "frames", frames({ ...add, takn: true })],
    ["a step without a field that it needs", "frames", frames({ do: "tick" })],
    ["an unknown field of a sample", "frames", frames({ ...add, samples: [{ phase: "down", presure: 1 }] })],
    ["an unknown field of a frame", "frames", frames(add, { ...frame, erasr: true })],
    ["an unknown field of a tap", "taps", [{ name: "a", steps: [{ do: "poll", at: 1 }], taps: [{ finger: 2, lift: 1, at: 1 }] }]],
    ["an unknown field of a case", "frames", [{ ...frames()[0], frame: [] }]],
    ["a case without what it expects", "frames", [{ name: "a", steps: [add] }]],
    ["a case of the bar that asks nothing", "bar", [{ name: "a", steps: [{ do: "quiet", at: 1 }] }]],
    ["a press by nobody known", "bar", [{ name: "a", steps: [{ do: "press", by: "fingr", at: 1, counts: true }] }]],
    ["a misspelt event of a gesture", "pinch", pinch({ is: "start", at: 1, appart: 1 })],
    ["a gesture that doesn't say who may move", "pinch", [{ name: "a", steps: [{ do: "drop", at: 1 }], gesture: [], taps: [] }]],
    ["a case of the mover that asks nothing", "mover", mover({ do: "end" })],
    ["a mover's expectation of nothing", "mover", mover({ do: "expect" })],
    ["a mover's tolerance for nothing", "mover", mover({ do: "expect", within: 1 })],
    ["a misspelt expectation of the mover", "mover", mover({ do: "expect", isAtstart: true })],
    ["a place without what it becomes", "place", place({ do: "start", surface: [1, 1], part: [0, 0, 1] })],
  ] as const)("are refused with %s", (_name, kind, cases) => {
    expect(() => checked(kind, cases)).toThrow();
  });

  it("know no other phase", () => {
    expect(() => phaseOf("dwn" as PhaseName)).toThrow();
  });
});
