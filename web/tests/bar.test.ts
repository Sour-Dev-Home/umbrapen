import { describe, expect, it } from "vitest";
import { DEFAULT_BAR, inside, loadBar, position, saveBar, snap, type Place } from "../src/page/barPlace";
import { BarRules, endsEraser } from "../src/page/barRules";
import { barCases, phaseOf, us } from "./inputVectors";

const area = { width: 1000, height: 700 };
const upright = { width: 50, height: 200 };
const flat = { width: 200, height: 50 };

describe("the bar's place", () => {
  it.each([
    [10, 300, upright, "left", 400 / 700],
    [930, 100, upright, "right", 200 / 700],
    [300, 20, flat, "top", 400 / 1000],
    [500, 640, flat, "bottom", 600 / 1000],
  ] as const)("snaps a bar dropped at %i, %i to the nearest edge", (left, top, bar, edge, along) => {
    expect(snap(left, top, area, bar)).toEqual({ edge, along });
  });

  it.each([
    ["left", { left: 0, top: 250 }, upright],
    ["right", { left: 950, top: 250 }, upright],
    ["top", { left: 400, top: 0 }, flat],
    ["bottom", { left: 400, top: 650 }, flat],
  ] as const)("lies against the %s edge", (edge, at, bar) => {
    expect(position({ edge, along: 0.5 }, area, bar)).toEqual(at);
  });

  it("stays wholly on screen at either end, and after the screen turns", () => {
    const place: Place = { edge: "right", along: 1 };
    expect(position(place, area, upright)).toEqual({ left: 950, top: 500 });
    expect(position(place, { width: 700, height: 1000 }, upright)).toEqual({ left: 650, top: 800 });
    expect(position({ edge: "top", along: 0 }, area, flat)).toEqual({ left: 0, top: 0 });
    // A screen smaller than the bar: its start stays on it.
    expect(position(place, { width: 100, height: 100 }, upright)).toEqual({ left: 50, top: 0 });
  });

  it("can't be dragged off the screen", () => {
    expect(inside(-20, 900, area, flat)).toEqual({ left: 0, top: 650 });
    expect(inside(900, -5, area, flat)).toEqual({ left: 800, top: 0 });
  });

  function store(saved: string | null = null) {
    const items = new Map<string, string>();
    if (saved !== null) items.set("umbrapen.bar", saved);
    const storage = {
      getItem: (key: string) => items.get(key) ?? null,
      setItem: (key: string, value: string) => void items.set(key, value),
    };
    return { get: () => storage, items };
  }

  it("is remembered under one key and with nothing else", () => {
    const { get, items } = store();
    saveBar(get, { edge: "top", along: 0.25 });
    expect(loadBar(get)).toEqual({ edge: "top", along: 0.25 });
    expect([...items]).toEqual([["umbrapen.bar", '{"edge":"top","along":0.25}']]);
  });

  it("is on the left, in the middle, at first", () => {
    expect(loadBar(store().get)).toEqual({ edge: "left", along: 0.5 });
  });

  it("is loaded from a value that still says which hand draws", () => {
    expect(loadBar(store('{"edge":"right","along":0.2,"hand":"left"}').get)).toEqual({ edge: "right", along: 0.2 });
  });

  it.each(["", "{", "null", "7", '"left"', "[]", '{"edge":"middle","along":0.5}', '{"edge":"left","along":"1"}', '{"edge":"left","along":2}'])(
    "is the default when %j is stored",
    (saved) => {
      expect(loadBar(store(saved).get)).toEqual(DEFAULT_BAR);
    },
  );

  it("does without storage that throws", () => {
    const broken = () => {
      throw new Error("SecurityError");
    };
    expect(loadBar(broken)).toEqual(DEFAULT_BAR);
    expect(() => saveBar(broken, DEFAULT_BAR)).not.toThrow();
  });
});

describe("the bar's rules", () => {
  it.each(barCases)("as in the app: $name", ({ steps }) => {
    const rules = new BarRules();
    for (const step of steps) {
      if (step.do === "pen") rules.pen(phaseOf(step.phase), us(step.at));
      else if (step.do !== "press") rules[step.do](us(step.at));
      else expect(rules.allows(step.by === "finger" ? "touch" : "pen", us(step.at)), `at ${step.at}`).toBe(step.counts);
    }
  });

  it("knows which pointers began on the bar until they lift", () => {
    const rules = new BarRules();
    rules.took(3);
    expect([rules.isFromBar(3), rules.isFromBar(4)]).toEqual([true, false]);
    rules.released(3);
    expect(rules.isFromBar(3)).toBe(false);
  });

  it("turns the eraser off after a pause or an end, and keeps it through a lost connection", () => {
    const ends = ["paused", "ended", "gave-up", "removed", "not-back"] as const;
    expect(ends.filter(endsEraser)).toEqual(ends);
    const others = ["lost", "back-soon", "connecting", "connected", "busy", "waiting", "no-code"] as const;
    expect(others.filter(endsEraser)).toEqual([]);
  });
});
