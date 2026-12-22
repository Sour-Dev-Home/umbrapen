import { describe, expect, it } from "vitest";
import { sampleFrom, type PointerFields } from "../src/input/capture";
import { listenForPen } from "../src/input/listen";
import { MAX_ALTITUDE_RAD, PenPhase, type PenSample } from "../src/protocol/message";

const surface = { left: 10, top: 20, width: 200, height: 400 };
const event = (changes: Partial<PointerFields> = {}): PointerFields => ({
  type: "pointermove",
  pointerType: "pen",
  clientX: 60,
  clientY: 120,
  buttons: 1,
  pressure: 0.5,
  timeStamp: 1234.5678,
  altitudeAngle: 1,
  azimuthAngle: 2,
  ...changes,
});
const NOW_US = 9_000_000n;
const sample = (changes: Partial<PointerFields> = {}) => sampleFrom(event(changes), surface, NOW_US)!;

describe("sampleFrom", () => {
  it("maps position, pressure, angles and time", () => {
    expect(sample()).toEqual({
      timeUs: 1_234_568n,
      x: 0.25,
      y: 0.25,
      pressure: 0.5,
      altitudeRad: 1,
      azimuthRad: 2,
      hoverZ: NaN,
      phase: PenPhase.Move,
      flags: 0,
      updateIndex: 0,
    });
  });

  it.each(["touch", "mouse", ""])("ignores a %j pointer", (pointerType) => {
    expect(sampleFrom(event({ pointerType }), surface, NOW_US)).toBeUndefined();
  });

  it("limits the position to the surface", () => {
    expect(sample({ clientX: -50, clientY: 9999 })).toMatchObject({ x: 0, y: 1 });
    expect(sample({ clientX: 9999, clientY: -50 })).toMatchObject({ x: 1, y: 0 });
  });

  it.each([
    ["pointerdown", 1],
    ["pointermove", 1],
    ["pointermove", 0],
  ])("gives nothing for %s with buttons %i on a surface with no size", (type, buttons) => {
    expect(sampleFrom(event({ type, buttons }), { ...surface, width: 0 }, NOW_US)).toBeUndefined();
  });

  it.each(["pointerup", "pointercancel", "lostpointercapture", "pointerleave"])(
    "still passes on %s from a surface with no size",
    (type) => {
      const end = sampleFrom(event({ type, buttons: 0 }), { ...surface, width: 0, height: 0 }, NOW_US);
      expect(end).toBeDefined();
      expect([end!.x, end!.y].every(Number.isFinite)).toBe(true);
    },
  );

  it.each([
    ["pointerdown", 1, PenPhase.Down],
    ["pointermove", 1, PenPhase.Move],
    ["pointermove", 0, PenPhase.Hover],
    ["pointerup", 0, PenPhase.Up],
    ["pointercancel", 0, PenPhase.Cancel],
    ["lostpointercapture", 0, PenPhase.Cancel],
    ["pointerleave", 0, PenPhase.Leave],
  ])("gives %s with buttons %i its phase", (type, buttons, phase) => {
    expect(sample({ type, buttons }).phase).toBe(phase);
  });

  // The barrel button can go down first: pointerdown then means only that some button is down.
  it("takes a pointerdown without the tip as a hover", () => {
    expect(sample({ type: "pointerdown", buttons: 2 })).toMatchObject({ phase: PenPhase.Hover, pressure: 0 });
  });

  it.each([NaN, Infinity, -Infinity])("uses the current time for a timeStamp of %d", (timeStamp) => {
    expect(sample({ timeStamp }).timeUs).toBe(NOW_US);
  });

  it("ignores other event types", () => {
    expect(sampleFrom(event({ type: "pointerenter" }), surface, NOW_US)).toBeUndefined();
  });

  it("has no pressure out of contact, whatever the browser says", () => {
    for (const [type, buttons] of [["pointerup", 0], ["pointercancel", 0], ["pointermove", 0]] as const)
      expect(sample({ type, buttons, pressure: 0.5 }).pressure).toBe(0);
  });

  it("limits pressure to 0..1 and makes a missing one 0", () => {
    expect(sample({ pressure: 1.5 }).pressure).toBe(1);
    expect(sample({ pressure: -1 }).pressure).toBe(0);
    expect(sample({ pressure: NaN }).pressure).toBe(0);
  });

  it("derives the angles from tilt when the browser has none", () => {
    const tilted = sample({ altitudeAngle: undefined, azimuthAngle: undefined, tiltX: 45, tiltY: 0 });
    expect(tilted.altitudeRad).toBeCloseTo(Math.PI / 4, 6);
    expect(tilted.azimuthRad).toBeCloseTo(0, 6);
    const left = sample({ altitudeAngle: undefined, azimuthAngle: undefined, tiltX: 0, tiltY: -30 });
    expect(left.altitudeRad).toBeCloseTo(Math.PI / 3, 6);
    expect(left.azimuthRad).toBeCloseTo((3 * Math.PI) / 2, 6);
  });

  it.each([
    ["no tilt at all", undefined, undefined],
    ["a tilt of 0, 0, which is also the default without support", 0, 0],
  ])("leaves the angles unknown with %s", (_name, tiltX, tiltY) => {
    const unknown = sample({ altitudeAngle: undefined, azimuthAngle: undefined, tiltX, tiltY });
    expect(unknown.altitudeRad).toBeNaN();
    expect(unknown.azimuthRad).toBeNaN();
  });

  it("limits the angles to their ranges", () => {
    expect(sample({ altitudeAngle: 3 }).altitudeRad).toBeLessThanOrEqual(MAX_ALTITUDE_RAD);
    expect(sample({ altitudeAngle: -1 }).altitudeRad).toBe(0);
  });
});

describe("listenForPen", () => {
  function fakeSurface() {
    const element = new EventTarget() as EventTarget & Record<string, unknown>;
    const captured: number[] = [];
    element.getBoundingClientRect = () => surface;
    element.setPointerCapture = (id: number) => captured.push(id);
    const samples: PenSample[] = [];
    listenForPen(element as unknown as HTMLElement, () => NOW_US, (s) => samples.push(s));
    const fire = (changes: Partial<PointerFields>) => {
      const { type, timeStamp, ...fields } = event(changes);
      const e = Object.assign(new Event(type, { cancelable: true }), { pointerId: 7, ...fields });
      // Event has its own read-only timeStamp; the test needs a known one.
      Object.defineProperty(e, "timeStamp", { value: timeStamp });
      element.dispatchEvent(e);
      return e;
    };
    return { fire, samples, captured };
  }

  it("captures the pen on contact and passes on every kind of end", () => {
    const { fire, samples, captured } = fakeSurface();
    const down = fire({ type: "pointerdown" });
    for (const type of ["pointermove", "pointerup", "pointercancel", "lostpointercapture", "pointerleave"])
      fire({ type, buttons: type === "pointermove" ? 1 : 0 });
    expect(captured).toEqual([7]);
    expect(down.defaultPrevented).toBe(true);
    expect(samples.map((s) => s.phase)).toEqual([1, 2, 3, 4, 4, 5]);
  });

  it("passes on the Down even when the pointer can't be captured", () => {
    // A plain function as the listener list, so that the throw reaches the test.
    let handle: (e: unknown) => void = () => {};
    const element = {
      addEventListener: (type: string, listener: (e: unknown) => void) => {
        if (type === "pointerdown") handle = listener;
      },
      getBoundingClientRect: () => surface,
      setPointerCapture: () => {
        throw new Error("InvalidStateError");
      },
    };
    const samples: PenSample[] = [];
    listenForPen(element as unknown as HTMLElement, () => NOW_US, (s) => samples.push(s));
    const down = { ...event({ type: "pointerdown" }), pointerId: 7, preventDefault: () => {} };
    expect(() => handle(down)).toThrow("InvalidStateError");
    expect(samples.map((s) => s.phase)).toEqual([PenPhase.Down]);
  });

  it("ignores a finger", () => {
    const { fire, samples, captured } = fakeSurface();
    fire({ type: "pointerdown", pointerType: "touch" });
    expect(samples).toEqual([]);
    expect(captured).toEqual([]);
  });
});
