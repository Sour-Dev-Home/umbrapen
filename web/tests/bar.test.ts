import { describe, expect, it } from "vitest";
import { DEFAULT_PLACE, inside, loadPlace, position, savePlace, snap, type Place } from "../src/page/barPlace";
import { BarRules, endsEraser } from "../src/page/barRules";
import { PenPhase } from "../src/protocol/message";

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

  it("is remembered, under one key and with nothing else", () => {
    const { get, items } = store();
    savePlace(get, { edge: "top", along: 0.25 });
    expect(loadPlace(get)).toEqual({ edge: "top", along: 0.25 });
    expect([...items]).toEqual([["umbrapen.bar", '{"edge":"top","along":0.25}']]);
  });

  it.each([null, "", "{", "null", '{"edge":"middle","along":0.5}', '{"edge":"left","along":"1"}', '{"edge":"left","along":2}'])(
    "is the default when %j is stored",
    (saved) => {
      expect(loadPlace(store(saved).get)).toEqual(DEFAULT_PLACE);
    },
  );

  it("does without storage that throws", () => {
    const broken = () => {
      throw new Error("SecurityError");
    };
    expect(loadPlace(broken)).toEqual(DEFAULT_PLACE);
    expect(() => savePlace(broken, DEFAULT_PLACE)).not.toThrow();
  });
});

describe("the bar's rules", () => {
  const { Hover, Down, Move, Up, Cancel, Leave } = PenPhase;

  it("ignores fingers while the Pencil touches and for 500 ms after, never the Pencil", () => {
    const rules = new BarRules();
    expect(rules.allows("touch", 0n)).toBe(true);
    rules.pen(Down, 1_000_000n);
    expect(rules.allows("touch", 9_000_000n)).toBe(false);
    expect(rules.allows("pen", 9_000_000n)).toBe(true);
    rules.pen(Move, 9_000_000n);
    rules.pen(Up, 10_000_000n);
    expect(rules.allows("touch", 10_499_999n)).toBe(false);
    expect(rules.allows("touch", 10_500_000n)).toBe(true);
  });

  it.each([Cancel, Hover, Leave, Up])("takes phase %i as the end of the contact", (end) => {
    const rules = new BarRules();
    rules.pen(Down, 1_000_000n);
    rules.pen(end, 2_000_000n);
    expect(rules.allows("touch", 2_500_000n)).toBe(true);
    expect(rules.allows("touch", 2_400_000n)).toBe(false);
  });

  it("takes a hover without a contact before it as no rest", () => {
    const rules = new BarRules();
    rules.pen(Hover, 1_000_000n);
    expect(rules.allows("touch", 1_000_000n)).toBe(true);
  });

  it("ends a contact whose end never came when the page is interrupted", () => {
    const rules = new BarRules();
    rules.pen(Down, 1_000_000n);
    rules.interrupted(2_000_000n);
    expect(rules.allows("touch", 2_100_000n)).toBe(false);
    expect(rules.allows("touch", 2_500_000n)).toBe(true);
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
