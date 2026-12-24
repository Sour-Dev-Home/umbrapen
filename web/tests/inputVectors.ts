// The cases that the iPad app runs too: docs/protocol/vectors/input. Their form is in spec-v0 §9. The app's reader is
// swift/Tests/UmbrapenTests/InputVectors.swift.
import barFile from "../../docs/protocol/vectors/input/bar.json";
import framesFile from "../../docs/protocol/vectors/input/frames.json";
import moverFile from "../../docs/protocol/vectors/input/mover.json";
import pinchFile from "../../docs/protocol/vectors/input/pinch.json";
import placeFile from "../../docs/protocol/vectors/input/place.json";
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

export type PinchStep =
  | ({ do: "down" | "move"; wide?: number } & Place)
  | ({ do: "up" } & Place)
  | { do: "cancel"; id: number; at: number }
  | { do: "pen"; phase: PhaseName; at: number }
  | { do: "allow"; fingers: number; at: number }
  | { do: "quiet" | "interrupted" | "drop"; at: number };
export interface PinchCase {
  name: string;
  allowed: number;
  steps: PinchStep[];
  gesture: { is: string; at: number; x?: number; y?: number; apart?: number; speed?: Two }[];
  taps: number[];
}

/** [left, top, right, bottom] in pixels, [left, top, size] in fractions, [width, height] and [x, y, apart]. */
export type Four = [number, number, number, number];
export type Three = [number, number, number];
export type Two = [number, number];

export interface MoverExpected {
  /** Empty for no view. */
  shown?: Four | [];
  /** How many pixels `shown` may be off. Without it, none. */
  within?: number;
  number?: number;
  isAtStart?: boolean;
  isPreview?: boolean;
  sent?: Three[];
  count?: number;
  last?: Three;
}
type Spot = { x: number; y: number };
export type MoverStep =
  | { do: "told"; view: Four; number: number; answers: number; monitor?: Two; fingers?: number }
  | ({ do: "start" | "move"; apart: number } & Spot)
  | ({ do: "spread"; from: number; to: number; view: Four; number: number } & Spot)
  | { do: "end"; speed?: Two }
  | { do: "abort" | "recenter" | "over" | "stop" }
  | { do: "idle" | "ready" | "reduced"; on: boolean }
  | { do: "turn"; surface: Two }
  | { do: "run"; to: number }
  | ({ do: "expect" } & MoverExpected);
export interface MoverCase {
  name: string;
  surface: Two;
  steps: MoverStep[];
}

export type PlaceStep = { surface: Two; exact?: boolean } & (
  | { do: "start"; part: Three; box: Four }
  | { do: "atStart"; view: Four; is: boolean }
  | { do: "back"; part: Three }
  | { do: "edges"; part: Three; view: Four; box: Four }
  | { do: "fingers"; part: Three; from: Three; to: Three; becomes: Three }
  | { do: "under"; part: Three; at: Two; pixel: Two }
);
export interface PlaceCase {
  name: string;
  monitor: Two;
  steps: PlaceStep[];
}

type Kind = "frames" | "taps" | "bar" | "pinch" | "mover" | "place";
type Fields = { needs: string[]; may?: string[] };
const PLACE = { needs: ["id", "x", "y", "at"] };
const AT = { needs: ["at"] };
const PEN = { needs: ["phase", "at"] };
const NONE = { needs: [] };
/** What each case holds. */
const CASES: Record<Kind, string[]> = {
  frames: ["name", "steps", "frames"],
  taps: ["name", "steps", "taps"],
  bar: ["name", "steps"],
  pinch: ["name", "allowed", "steps", "gesture", "taps"],
  mover: ["name", "surface", "steps"],
  place: ["name", "monitor", "steps"],
};
const STEPS: Record<Kind, Record<string, Fields>> = {
  frames: {
    add: { needs: ["at", "samples"], may: ["id", "taken"] },
    run: { needs: ["to"] },
    tick: AT,
    cancel: AT,
    eraser: { needs: ["on"] },
    abandon: NONE,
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
  pinch: {
    down: { ...PLACE, may: ["wide"] },
    move: { ...PLACE, may: ["wide"] },
    up: PLACE,
    cancel: { needs: ["id", "at"] },
    pen: PEN,
    allow: { needs: ["fingers", "at"] },
    quiet: AT,
    interrupted: AT,
    drop: AT,
  },
  mover: {
    told: { needs: ["view", "number", "answers"], may: ["monitor", "fingers"] },
    start: { needs: ["x", "y", "apart"] },
    move: { needs: ["x", "y", "apart"] },
    spread: { needs: ["x", "y", "from", "to", "view", "number"] },
    end: { needs: [], may: ["speed"] },
    abort: NONE,
    recenter: NONE,
    over: NONE,
    stop: NONE,
    reduced: { needs: ["on"] },
    idle: { needs: ["on"] },
    ready: { needs: ["on"] },
    turn: { needs: ["surface"] },
    run: { needs: ["to"] },
    expect: { needs: [], may: ["shown", "within", "number", "isAtStart", "isPreview", "sent", "count", "last"] },
  },
  place: {
    start: { needs: ["surface", "part", "box"] },
    atStart: { needs: ["surface", "view", "is"] },
    back: { needs: ["surface", "part"] },
    edges: { needs: ["surface", "part", "view", "box"], may: ["exact"] },
    fingers: { needs: ["surface", "part", "from", "to", "becomes"], may: ["exact"] },
    under: { needs: ["surface", "part", "at", "pixel"] },
  },
};
const SAMPLE = { needs: ["phase"], may: ["x", "y", "pressure", "time"] };
const FRAME = {
  needs: ["at", "stroke", "phases"],
  may: ["count", "every", "x", "y", "pressure", "time", "isTimedNow", "eraser"],
};
const TAP = { needs: ["fingers", "lift", "at"] };
const GESTURE = { needs: ["is", "at"], may: ["x", "y", "apart", "speed"] };

type Entry = Record<string, unknown>;

function checkFields(entry: Entry, { needs, may = [] }: Fields, where: string): void {
  for (const name of needs) if (!(name in entry)) throw new Error(`${where}: no ${name}`);
  for (const name of Object.keys(entry))
    if (!needs.includes(name) && !may.includes(name)) throw new Error(`${where}: unknown field ${name}`);
}

/** The cases of a file, or an error for what no test would read: a case could then pass without being checked. */
export function checked(kind: Kind, cases: unknown): unknown[] {
  if (!Array.isArray(cases) || cases.length === 0) throw new Error(`${kind}: no cases`);
  for (const entry of cases as Entry[]) {
    const where = `${kind}: ${String(entry["name"])}`;
    checkFields(entry, { needs: CASES[kind] }, where);
    const steps = entry["steps"] as Entry[];
    if (steps.length === 0) throw new Error(`${where}: no steps`);
    for (const { do: name, ...step } of steps) {
      const fields = STEPS[kind][String(name)];
      if (fields === undefined) throw new Error(`${where}: unknown step ${String(name)}`);
      checkFields(step, fields, where);
      for (const sample of (step["samples"] ?? []) as Entry[]) checkFields(sample, SAMPLE, where);
      if (name === "press" && step["by"] !== "finger" && step["by"] !== "pencil")
        throw new Error(`${where}: a press by ${String(step["by"])}`);
      if (name === "expect" && Object.keys(step).length === 0) throw new Error(`${where}: expects nothing`);
      if ("within" in step && !("shown" in step)) throw new Error(`${where}: within what?`);
    }
    // In the files without a list of what comes out, a step has to ask.
    const asks = { bar: "press", mover: "expect" }[kind as string];
    if (asks !== undefined && !steps.some((step) => step["do"] === asks)) throw new Error(`${where}: asks nothing`);
    if (kind === "frames") for (const frame of entry["frames"] as Entry[]) checkFields(frame, FRAME, where);
    if (kind === "taps") for (const tap of entry["taps"] as Entry[]) checkFields(tap, TAP, where);
    if (kind === "pinch") for (const event of entry["gesture"] as Entry[]) checkFields(event, GESTURE, where);
  }
  return cases;
}

// TypeScript reads a JSON file's texts as any text, not as one of these.
export const tapCases = checked("taps", tapsFile) as TapCase[];
export const barCases = checked("bar", barFile) as BarCase[];
export const frameCases = checked("frames", framesFile) as FrameCase[];
export const pinchCases = checked("pinch", pinchFile) as PinchCase[];
export const moverCases = checked("mover", moverFile) as MoverCase[];
export const placeCases = checked("place", placeFile) as PlaceCase[];
