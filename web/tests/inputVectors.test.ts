import { describe, expect, it } from "vitest";
import { checked, phaseOf, type PhaseName } from "./inputVectors";

/** A case that says something wrong must fail, or it would pass without checking anything. */
describe("the shared cases", () => {
  const add = { do: "add", at: 1, samples: [{ phase: "down" }] };
  const frame = { at: 1, stroke: 1, phases: ["down"] };
  const frames = (step: object = add, expected: object = frame) => [{ name: "a", steps: [step], frames: [expected] }];

  it("are taken when they are right", () => {
    expect(checked("frames", frames())).toHaveLength(1);
    expect(checked("taps", [{ name: "a", steps: [{ do: "poll", at: 1 }], taps: [] }])).toHaveLength(1);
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
  ] as const)("are refused with %s", (_name, kind, cases) => {
    expect(() => checked(kind, cases)).toThrow();
  });

  it("know no other phase", () => {
    expect(() => phaseOf("dwn" as PhaseName)).toThrow();
  });
});
