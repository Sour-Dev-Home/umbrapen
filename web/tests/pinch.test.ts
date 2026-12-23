import { describe, expect, it } from "vitest";
import { PinchRecognizer, type Fingers } from "../src/input/pinch";
import { TapRecognizer } from "../src/input/taps";
import { PenPhase } from "../src/protocol/message";

const ms = (value: number) => BigInt(value) * 1000n;

/** Both recognisers hear the same fingers, as in main.ts. */
function setup() {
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
  const taps = new TapRecognizer();
  const both = [pinch, taps];
  return {
    log,
    at,
    pinch,
    down: (id: number, x: number, y: number, t: number) => both.forEach((r) => r.down(id, x, y, ms(t))),
    move: (id: number, x: number, y: number, t: number) => both.forEach((r) => r.move(id, x, y, ms(t))),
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

  it("isn't made by one finger or by three", () => {
    const one = setup();
    one.down(1, 100, 100, 1000);
    one.move(1, 300, 100, 1050);
    expect(one.log).toEqual([]);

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
});
