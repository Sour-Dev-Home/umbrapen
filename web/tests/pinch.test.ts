import { describe, expect, it } from "vitest";
import type { TouchListener } from "../src/input/listen";
import { PinchRecognizer, type Fingers } from "../src/input/pinch";
import { TapRecognizer } from "../src/input/taps";
import { PenPhase, ViewFingers } from "../src/protocol/message";

const ms = (value: number) => BigInt(value) * 1000n;
const BOTH = ViewFingers.One | ViewFingers.Two;

/** Both recognisers hear the same fingers, as in main.ts. */
function setup(allowed: number = BOTH) {
  const log: string[] = [];
  const at: Fingers[] = [];
  const pinch = new PinchRecognizer({
    start: (from) => {
      log.push("start");
      at.push(from);
    },
    move: (to) => {
      log.push("move");
      at.push(to);
    },
    end: () => void log.push("end"),
    abort: () => void log.push("abort"),
  });
  pinch.allow(allowed);
  const taps = new TapRecognizer();
  const both: (TouchListener & Pick<TapRecognizer, "pen">)[] = [pinch, taps];
  return {
    log,
    at,
    pinch,
    down: (id: number, x: number, y: number, t: number, wide = 40) => both.forEach((r) => r.down(id, x, y, ms(t), wide)),
    move: (id: number, x: number, y: number, t: number, wide = 40) => both.forEach((r) => r.move(id, x, y, ms(t), wide)),
    up: (id: number, x: number, y: number, t: number) => both.forEach((r) => r.up(id, x, y, ms(t))),
    cancel: (id: number) => both.forEach((r) => r.cancel(id)),
    pen: (phase: PenPhase, t: number) => both.forEach((r) => r.pen(phase, ms(t))),
    /** Any tap that is due within a second. */
    tap: (from: number) => {
      for (let t = from; t < from + 1000; t += 4) if (taps.poll(ms(t)) !== undefined) return true;
      return false;
    },
  };
}

function twoDown(t = setup(), from = 1000) {
  t.down(1, 100, 100, from);
  t.down(2, 200, 100, from + 20);
  return t;
}

describe("the gesture of two fingers", () => {
  it("begins once a finger moved further than a tap may, and never makes a tap", () => {
    const t = twoDown();
    t.move(2, 224, 100, 1040);
    expect(t.log).toEqual([]);

    t.move(2, 225, 100, 1050);
    t.move(1, 80, 100, 1060);
    t.up(1, 80, 100, 1100);
    t.up(2, 225, 100, 1110);

    // From where the fingers are when it begins, so that nothing jumps.
    expect(t.log).toEqual(["start", "move", "end"]);
    expect(t.at).toEqual([
      { x: 162.5, y: 100, apart: 125 },
      { x: 152.5, y: 100, apart: 145 },
    ]);
    expect(t.tap(1110)).toBe(false);
  });

  it("leaves a tap of two and of three fingers alone, however little they move", () => {
    const two = twoDown();
    two.move(1, 110, 115, 1050);
    two.up(1, 110, 115, 1100);
    two.up(2, 200, 100, 1110);
    expect(two.log).toEqual([]);
    expect(two.tap(1110)).toBe(true);

    const three = twoDown();
    three.down(3, 300, 100, 1030);
    three.up(1, 100, 100, 1100);
    three.up(2, 200, 100, 1110);
    three.up(3, 300, 100, 1120);
    expect(three.log).toEqual([]);
    expect(three.tap(1120)).toBe(true);
  });

  it("isn't made by three", () => {
    const three = twoDown();
    three.down(3, 300, 100, 1030);
    three.move(3, 400, 100, 1050);
    three.up(3, 400, 100, 1100);
    three.move(1, 0, 0, 1150);
    expect(three.log).toEqual([]);
  });

  it("ends when a third finger lands or one lifts, until all of them are gone", () => {
    const t = twoDown();
    t.move(1, 50, 100, 1050);
    t.down(3, 300, 300, 1100);
    t.move(1, 0, 100, 1150);
    t.up(3, 300, 300, 1200);
    t.move(1, 100, 100, 1250);
    expect(t.log).toEqual(["start", "end"]);

    t.up(1, 0, 0, 1300);
    t.down(4, 100, 300, 1310);
    t.move(4, 200, 300, 1320);
    expect(t.log).toEqual(["start", "end"]);
    t.up(4, 0, 0, 1330);
    t.up(2, 0, 0, 1340);

    twoDown(t, 2000);
    t.move(1, 50, 100, 2050);
    expect(t.log).toEqual(["start", "end", "start"]);
  });

  it.each([
    ["is on the glass", [[PenPhase.Down, 900]]],
    ["lifted less than 300 ms before", [[PenPhase.Down, 700], [PenPhase.Up, 701]]],
    ["touches between the landing and the first move", [[PenPhase.Down, 1030], [PenPhase.Up, 1035]]],
  ] as const)("moves nothing when the Pencil %s", (_name, contacts) => {
    const t = setup();
    for (const [phase, at] of contacts.filter(([, at]) => at < 1000)) t.pen(phase, at);
    twoDown(t);
    for (const [phase, at] of contacts.filter(([, at]) => at >= 1000)) t.pen(phase, at);
    t.move(1, 0, 100, 1050);
    t.move(1, 300, 100, 1500);
    expect(t.log).toEqual([]);
  });

  it("works again 300 ms after the Pencil lifted", () => {
    const t = setup();
    t.pen(PenPhase.Down, 600);
    t.pen(PenPhase.Up, 700);
    twoDown(t);
    t.move(1, 50, 100, 1050);
    expect(t.log).toEqual(["start"]);
  });

  it("is broken off by the Pencil, and goes on no more", () => {
    const t = twoDown();
    t.move(1, 50, 100, 1050);
    t.pen(PenPhase.Down, 1060);
    t.move(1, 0, 100, 1070);
    t.pen(PenPhase.Up, 1080);
    t.move(1, 50, 100, 1090);
    expect(t.log).toEqual(["start", "abort"]);
  });

  it("isn't broken off by a Pencil that only hovers", () => {
    const t = twoDown();
    t.move(1, 50, 100, 1050);
    t.pen(PenPhase.Hover, 1060);
    t.move(1, 40, 100, 1070);
    expect(t.log).toEqual(["start", "move"]);
  });

  it("isn't made by a palm that rests and slides later", () => {
    const t = twoDown();
    t.move(1, 105, 100, 1500);
    t.move(1, 150, 100, 2100);
    t.move(2, 300, 100, 2150);
    expect(t.log).toEqual([]);
  });

  it("isn't made by a finger beside a palm that has rested", () => {
    const t = setup();
    t.down(1, 100, 100, 1000);
    t.down(2, 400, 100, 1400);
    t.move(2, 500, 100, 1450);
    expect(t.log).toEqual([]);
  });

  it("is broken off when the system takes a touch or events may be lost", () => {
    const t = twoDown();
    t.move(1, 50, 100, 1050);
    t.cancel(2);
    expect(t.log).toEqual(["start", "abort"]);

    const u = twoDown();
    u.move(1, 50, 100, 1050);
    u.pinch.interrupted(ms(1100));
    expect(u.log).toEqual(["start", "abort"]);
    // As for taps: a hand may lie there, forgotten.
    twoDown(u, 1500);
    u.move(1, 50, 100, 1550);
    expect(u.log).toEqual(["start", "abort"]);
  });

  it("isn't made with a finger that was forgotten", () => {
    const t = setup();
    t.move(5, 10, 10, 1000);
    t.down(6, 100, 100, 1010);
    t.move(6, 200, 100, 1050);
    expect(t.log).toEqual([]);
  });

  it("begun in one session of the PC doesn't go on in the next, and none begins right after it", () => {
    const t = twoDown();
    t.move(1, 50, 100, 1050);
    t.pinch.quiet(ms(1060));
    t.move(1, 0, 100, 1100);
    expect(t.log).toEqual(["start", "abort"]);
    for (const from of [2000, 2100]) {
      t.up(1, 0, 100, from - 20);
      t.up(2, 200, 100, from - 10);
      twoDown(t, from);
      t.move(1, 50, 100, from + 50);
      expect(t.log.length).toBe(from === 2000 ? 2 : 3);
    }
  });

  it.each([
    ["first contact lands wide", [120, 40], 40],
    ["second contact lands wide", [40, 120], 40],
    ["contact grows wide before it begins", [40, 40], 120],
  ] as const)("isn't made when the %s: that is a palm", (_name, [first, second], later) => {
    const t = setup();
    t.down(1, 100, 100, 1000, first);
    t.down(2, 200, 100, 1020, second);
    t.move(1, 102, 100, 1030, later);
    // The narrow one slides, with the palm beside it.
    t.move(2, 240, 100, 1050);
    t.move(2, 300, 100, 1060);
    expect(t.log).toEqual([]);
  });

  it("goes on when a finger flattens in the middle of it", () => {
    const t = twoDown();
    t.move(2, 230, 100, 1050);
    t.move(1, 90, 100, 1060, 120);
    t.move(2, 240, 100, 1070);
    t.up(2, 240, 100, 1100);
    expect(t.log).toEqual(["start", "move", "move", "end"]);
  });

  it("isn't made while the PC allows one finger only, or none", () => {
    for (const allowed of [ViewFingers.One, 0]) {
      const t = twoDown(setup(allowed));
      t.move(1, 50, 100, 1050);
      t.move(2, 300, 100, 1100);
      expect(t.log).toEqual([]);
    }
  });
});

describe("the gesture of one finger", () => {
  function oneMoves(t = setup(), from = 1000) {
    t.down(1, 100, 100, from);
    t.move(1, 125, 100, from + 50);
    return t;
  }

  it("begins once the finger moved further than a tap may, from where it is then", () => {
    const t = setup();
    t.down(1, 100, 100, 1000);
    t.move(1, 124, 100, 1050);
    expect(t.log).toEqual([]);

    t.move(1, 125, 100, 1060);
    t.move(1, 135, 90, 1070);
    t.up(1, 135, 90, 1080);

    expect(t.log).toEqual(["start", "move", "end"]);
    expect(t.at).toEqual([
      { x: 125, y: 100, apart: 0 },
      { x: 135, y: 90, apart: 0 },
    ]);
  });

  it("becomes the gesture of two whenever a second finger lands, from where both are", () => {
    const t = oneMoves();
    t.move(1, 150, 100, 2000);
    t.down(2, 250, 100, 2500);
    t.move(2, 350, 100, 2510);
    t.up(2, 350, 100, 2600);
    // The one that stays ends with it: a hand that lifts would drag the view along.
    t.move(1, 300, 100, 2650);

    expect(t.log).toEqual(["start", "move", "start", "move", "end"]);
    expect(t.at.slice(2)).toEqual([
      { x: 200, y: 100, apart: 100 },
      { x: 250, y: 100, apart: 200 },
    ]);
    expect(t.tap(2650)).toBe(false);
  });

  it("ends when a second finger lands that may not zoom, or that is a palm", () => {
    const t = oneMoves(setup(ViewFingers.One));
    t.down(2, 250, 100, 1100);
    t.move(2, 350, 100, 1110);
    expect(t.log).toEqual(["start", "end"]);

    const u = oneMoves();
    u.down(2, 250, 100, 1100, 120);
    u.move(2, 350, 100, 1110);
    expect(u.log).toEqual(["start", "end"]);
  });

  it("isn't made while the PC allows two only, or none", () => {
    for (const allowed of [ViewFingers.Two, 0]) expect(oneMoves(setup(allowed)).log).toEqual([]);
  });

  it("is broken off when the PC switches it off, and a switch that stays breaks nothing off", () => {
    const t = oneMoves();
    t.pinch.allow(BOTH);
    t.move(1, 150, 100, 1060);
    t.pinch.allow(ViewFingers.Two);
    t.move(1, 200, 100, 1070);
    expect(t.log).toEqual(["start", "move", "abort"]);
  });

  it("isn't made by a wide contact, and one that grows wide breaks it off", () => {
    const palm = setup();
    palm.down(1, 100, 100, 1000, 120);
    palm.move(1, 200, 100, 1050);
    expect(palm.log).toEqual([]);

    const grows = setup();
    grows.down(1, 100, 100, 1000);
    grows.move(1, 105, 100, 1020, 120);
    grows.move(1, 200, 100, 1050);
    expect(grows.log).toEqual([]);

    const later = oneMoves();
    later.move(1, 150, 100, 1060, 120);
    later.move(1, 200, 100, 1070);
    expect(later.log).toEqual(["start", "abort"]);
  });

  it("isn't made by a hand that rests and slides later", () => {
    const t = setup();
    t.down(1, 100, 100, 1000);
    t.move(1, 200, 100, 2001);
    t.move(1, 300, 100, 2050);
    expect(t.log).toEqual([]);
  });

  it("isn't made near the Pencil, nor after it, and a touch of it breaks it off for good", () => {
    const touching = setup();
    touching.pen(PenPhase.Down, 900);
    expect(oneMoves(touching).log).toEqual([]);

    const after = setup();
    after.pen(PenPhase.Down, 600);
    after.pen(PenPhase.Up, 701);
    expect(oneMoves(after).log).toEqual([]);
    after.up(1, 125, 100, 1060);
    expect(oneMoves(after, 1100).log).toEqual(["start"]);

    const broken = oneMoves();
    broken.pen(PenPhase.Down, 1060);
    broken.move(1, 200, 100, 1070);
    broken.pen(PenPhase.Up, 1080);
    broken.move(1, 300, 100, 1500);
    broken.down(2, 400, 100, 1510);
    broken.move(2, 500, 100, 1520);
    expect(broken.log).toEqual(["start", "abort"]);
  });
});
