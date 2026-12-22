import { describe, expect, it } from "vitest";
import { onPageInterrupted } from "../src/input/listen";
import { Ink, strokeWidth } from "../src/page/ink";
import { degrees, SampleRate } from "../src/page/readout";
import { PenPhase, type PenSample } from "../src/protocol/message";

const sample = (phase: PenPhase, x: number, pressure = 0.5): PenSample => ({
  timeUs: 0n,
  x,
  y: 0.5,
  pressure,
  altitudeRad: NaN,
  azimuthRad: NaN,
  hoverZ: NaN,
  phase,
  flags: 0,
  updateIndex: 0,
});
const { Hover, Down, Move, Up, Cancel } = PenPhase;

describe("strokeWidth", () => {
  it("grows with pressure between its two ends", () => {
    expect([0, 0.5, 1].map((p) => strokeWidth(p, 1, 11))).toEqual([1, 6, 11]);
  });
});

describe("Ink", () => {
  it("gives a dot on contact and then a line from the last point", () => {
    const ink = new Ink();
    expect(ink.segment(sample(Down, 0.1, 0.2), 1)).toEqual({ fromX: 0.1, fromY: 0.5, toX: 0.1, toY: 0.5, pressure: 0.2 });
    expect(ink.segment(sample(Move, 0.3, 0.4), 1)).toEqual({ fromX: 0.1, fromY: 0.5, toX: 0.3, toY: 0.5, pressure: 0.4 });
  });

  it("joins nothing to the line of another stroke", () => {
    const ink = new Ink();
    ink.segment(sample(Down, 0.1), 1);
    expect(ink.segment(sample(Move, 0.5), 2)).toMatchObject({ fromX: 0.5, toX: 0.5 });
  });

  it.each([Up, Cancel, Hover])("draws nothing for phase %i, and starts anew after it", (end) => {
    const ink = new Ink();
    ink.segment(sample(Down, 0.1), 1);
    expect(ink.segment(sample(end, 0.2, 0), 1)).toBeUndefined();
    expect(ink.segment(sample(Move, 0.3), 1)).toMatchObject({ fromX: 0.3, toX: 0.3 });
  });
});

describe("readout", () => {
  it("counts the samples of the last second", () => {
    const rate = new SampleRate();
    for (let at = 0; at < 2000; at += 100) rate.add(at);
    expect(rate.perSecond(1900)).toBe(10);
    expect(rate.perSecond(2400)).toBe(5);
    expect(rate.perSecond(9000)).toBe(0);
  });

  it("shows an angle in degrees, or a dash when unknown", () => {
    expect(degrees(Math.PI / 2)).toBe("90°");
    expect(degrees(NaN)).toBe("–");
  });
});

describe("onPageInterrupted", () => {
  function listen() {
    const page = Object.assign(new EventTarget(), { visibilityState: "visible" });
    const view = new EventTarget();
    let calls = 0;
    onPageInterrupted(page as unknown as Document, view, () => calls++);
    return { page, view, calls: () => calls };
  }

  it("reports a page that is hidden, and one that is visible again", () => {
    const { page, calls } = listen();
    page.visibilityState = "hidden";
    page.dispatchEvent(new Event("visibilitychange"));
    expect(calls()).toBe(1);
    page.visibilityState = "visible";
    page.dispatchEvent(new Event("visibilitychange"));
    expect(calls()).toBe(2);
  });

  it.each(["blur", "pagehide", "pageshow"])("reports %s", (type) => {
    const { view, calls } = listen();
    view.dispatchEvent(new Event(type));
    expect(calls()).toBe(1);
  });
});
