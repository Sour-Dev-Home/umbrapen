// The cases that the iPad app runs too: docs/protocol/vectors/input. Their form is in spec-v0 §9. The app's reader is
// swift/Tests/UmbrapenTests/InputVectors.swift.
import barFile from "../../docs/protocol/vectors/input/bar.json";
import framesFile from "../../docs/protocol/vectors/input/frames.json";
import tapsFile from "../../docs/protocol/vectors/input/taps.json";
import { PenPhase } from "../src/protocol/message";

export type PhaseName = "hover" | "down" | "move" | "up" | "cancel" | "leave";

const PHASES: Record<PhaseName, PenPhase> = {
  hover: PenPhase.Hover,
  down: PenPhase.Down,
  move: PenPhase.Move,
  up: PenPhase.Up,
  cancel: PenPhase.Cancel,
  leave: PenPhase.Leave,
};

export function phaseOf(name: PhaseName): PenPhase {
  const phase = PHASES[name] as PenPhase | undefined;
  if (phase === undefined) throw new Error(`no phase ${name}`);
  return phase;
}

/** The files hold milliseconds, some with a part of one. */
export const us = (ms: number): bigint => BigInt(Math.round(ms * 1000));

/** The page's timer: each of its times from one to the other, in ms. */
export const TICK_MS = 4;

type Place = { id: number; x: number; y: number; at: number };
export type TapStep =
  | ({ do: "down" | "move" | "up" } & Place)
  | { do: "cancel"; id: number; at: number }
  | { do: "touch"; ids: number[]; at: number; to: number }
  | { do: "pen"; phase: PhaseName; at: number }
  | { do: "quiet" | "interrupted" | "poll"; at: number }
  | { do: "run"; at: number; to: number };
export interface TapCase {
  name: string;
  steps: TapStep[];
  taps: { fingers: number; lift: number; at: number }[];
}

export type BarStep =
  | { do: "pen"; phase: PhaseName; at: number }
  | { do: "quiet" | "interrupted"; at: number }
  | { do: "press"; by: "finger" | "pencil"; at: number; counts: boolean };
export interface BarCase {
  name: string;
  steps: BarStep[];
}

export interface FrameSample {
  phase: PhaseName;
  x?: number;
  y?: number;
  pressure?: number;
  time?: number;
}
export type FrameStep =
  | { do: "add"; at: number; id?: number; samples: FrameSample[]; taken?: boolean }
  | { do: "run"; to: number }
  | { do: "tick" | "cancel"; at: number }
  | { do: "eraser"; on: boolean }
  | { do: "abandon" };
export interface FrameCase {
  name: string;
  steps: FrameStep[];
  frames: {
    at: number;
    count?: number;
    every?: number;
    stroke: number;
    phases: PhaseName[];
    x?: number;
    y?: number;
    pressure?: number;
    time?: number;
    isTimedNow?: boolean;
    eraser?: boolean;
  }[];
}

type Fields = { needs: string[]; may?: string[] };
const PLACE = { needs: ["id", "x", "y", "at"] };
const AT = { needs: ["at"] };
const PEN = { needs: ["phase", "at"] };
const STEPS: Record<"frames" | "taps" | "bar", Record<string, Fields>> = {
  frames: {
    add: { needs: ["at", "samples"], may: ["id", "taken"] },
    run: { needs: ["to"] },
    tick: AT,
    cancel: AT,
    eraser: { needs: ["on"] },
    abandon: { needs: [] },
  },
  taps: {
    down: PLACE,
    move: PLACE,
    up: PLACE,
    cancel: { needs: ["id", "at"] },
    touch: { needs: ["ids", "at", "to"] },
    pen: PEN,
    quiet: AT,
    interrupted: AT,
    poll: AT,
    run: { needs: ["at", "to"] },
  },
  bar: { pen: PEN, quiet: AT, interrupted: AT, press: { needs: ["by", "at", "counts"] } },
};
const SAMPLE = { needs: ["phase"], may: ["x", "y", "pressure", "time"] };
const FRAME = {
  needs: ["at", "stroke", "phases"],
  may: ["count", "every", "x", "y", "pressure", "time", "isTimedNow", "eraser"],
};
const TAP = { needs: ["fingers", "lift", "at"] };

type Entry = Record<string, unknown>;

function checkFields(entry: Entry, { needs, may = [] }: Fields, where: string): void {
  for (const name of needs) if (!(name in entry)) throw new Error(`${where}: no ${name}`);
  for (const name of Object.keys(entry))
    if (!needs.includes(name) && !may.includes(name)) throw new Error(`${where}: unknown field ${name}`);
}

/** The cases of a file, or an error for what no test would read: a case could then pass without being checked. */
export function checked(kind: "frames" | "taps" | "bar", cases: unknown): unknown[] {
  if (!Array.isArray(cases) || cases.length === 0) throw new Error(`${kind}: no cases`);
  for (const entry of cases as Entry[]) {
    const where = `${kind}: ${String(entry["name"])}`;
    checkFields(entry, { needs: kind === "bar" ? ["name", "steps"] : ["name", "steps", kind] }, where);
    const steps = entry["steps"] as Entry[];
    if (steps.length === 0) throw new Error(`${where}: no steps`);
    for (const { do: name, ...step } of steps) {
      const fields = STEPS[kind][String(name)];
      if (fields === undefined) throw new Error(`${where}: unknown step ${String(name)}`);
      checkFields(step, fields, where);
      for (const sample of (step["samples"] ?? []) as Entry[]) checkFields(sample, SAMPLE, where);
      if (name === "press" && step["by"] !== "finger" && step["by"] !== "pencil")
        throw new Error(`${where}: a press by ${String(step["by"])}`);
    }
    if (kind === "bar" && !steps.some((step) => step["do"] === "press")) throw new Error(`${where}: asks nothing`);
    if (kind !== "bar")
      for (const expected of entry[kind] as Entry[]) checkFields(expected, kind === "frames" ? FRAME : TAP, where);
  }
  return cases;
}

// TypeScript reads a JSON file's texts as any text, not as one of these.
export const tapCases = checked("taps", tapsFile) as TapCase[];
export const barCases = checked("bar", barFile) as BarCase[];
export const frameCases = checked("frames", framesFile) as FrameCase[];
