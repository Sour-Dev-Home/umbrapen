import { describe, expect, it } from "vitest";
import { ViewMover } from "../src/page/viewMover";
import type { Part } from "../src/page/viewPlace";
import type { ShownView } from "../src/protocol/message";

const area = { left: 0, top: 0, right: 1000, bottom: 1000 };
const surface = { width: 1000, height: 1000 };
const whole: ShownView = { number: 1, answers: 0, monitorWidth: 1000, monitorHeight: 1000, area, view: area, fingers: 3 };
const half = { left: 250, top: 250, right: 750, bottom: 750 };
const middle = { x: 500, y: 500, apart: 100 };

function setup(told: ShownView | null = whole, size = surface) {
  const sent: Part[] = [];
  let changes = 0;
  let nowMs = 1000;
  let isIdle = true;
  let isReady = true;
  const mover = new ViewMover({
    send: (part) => {
      if (!isReady) return undefined;
      sent.push(part);
      return sent.length;
    },
    surface: () => size,
    onChange: () => void changes++,
  });
  mover.told(told ?? undefined);
  const nowUs = () => BigInt(nowMs) * 1000n;
  return {
    mover,
    sent,
    changes: () => changes,
    setIdle: (value: boolean) => void (isIdle = value),
    setReady: (value: boolean) => void (isReady = value),
    /** The timer runs every 4 ms. */
    pass: (ms: number) => {
      for (const end = nowMs + ms; nowMs < end; ) {
        nowMs += 4;
        mover.tick(nowUs(), isIdle);
      }
    },
    start: (from = middle) => mover.start(from, nowUs()),
    move: (x: number, y: number) => mover.move({ x, y, apart: 0 }),
    zoom: (apart: number) => mover.move({ ...middle, apart }),
    end: () => mover.end(nowUs()),
    recenter: () => mover.recenter(nowUs()),
    answer: (view = half, number = 2, answers = sent.length) => mover.told({ ...whole, number, answers, view }),
  };
}

describe("the view on the iPad", () => {
  it("is the PC's, and none without a session", () => {
    const t = setup(null);
    expect(t.mover.shown).toBeUndefined();
    expect(t.mover.number).toBe(0);
    expect(t.mover.isAtStart).toBe(true);
    t.start();
    t.zoom(200);
    t.recenter();
    t.pass(500);
    expect(t.sent).toEqual([]);

    t.answer(half, 7, 0);
    expect(t.mover.shown).toEqual(half);
    expect(t.mover.number).toBe(7);
    expect(t.mover.isAtStart).toBe(false);
    expect(t.mover.isPreview).toBe(false);
  });

  it("goes on from what shows when a second finger joins the first, and no later to the PC", () => {
    const t = setup({ ...whole, view: half });
    t.start({ x: 500, y: 500, apart: 0 });
    t.move(300, 500);
    const moved = { ...half, left: 350, right: 850 };
    expect(t.mover.shown).toEqual(moved);
    t.pass(60);

    // The second lands far from the first, so the point between them lies elsewhere.
    t.start({ x: 500, y: 700, apart: 400 });
    expect(t.mover.shown).toEqual(moved);
    t.mover.move({ x: 500, y: 700, apart: 400 });
    expect(t.mover.shown).toEqual(moved);

    // 100 ms after the first finger's start.
    t.pass(48);
    expect(t.sent).toEqual([{ left: 0.35, top: 0.25, size: 0.5 }]);
  });

  it("follows the fingers at once, and the PC hears of it after 100 ms", () => {
    const t = setup();
    t.start();
    t.zoom(200);
    expect(t.mover.shown).toEqual(half);
    expect(t.mover.isPreview).toBe(true);
    // The pen's frames still name the view that the PC has.
    expect(t.mover.number).toBe(1);

    t.pass(96);
    expect(t.sent).toEqual([]);
    t.pass(8);
    expect(t.sent).toEqual([{ left: 0.25, top: 0.25, size: 0.5 }]);
  });

  it("sends 30 a second at most, one at a time, and only the newest", () => {
    const t = setup();
    t.start();
    t.pass(104);
    let most = 0;
    for (let apart = 101; apart <= 200; apart++) {
      t.zoom(apart);
      const before = t.sent.length;
      t.pass(4);
      if (t.sent.length > before) t.answer();
      most = t.sent.length;
    }
    // 400 ms of moving.
    expect(most).toBeGreaterThanOrEqual(8);
    expect(most).toBeLessThanOrEqual(13);

    t.zoom(300);
    t.pass(40);
    t.zoom(400);
    t.zoom(500);
    const count = t.sent.length;
    // Without an answer it waits, for 250 ms.
    t.pass(200);
    expect(t.sent.length).toBe(count);
    t.pass(60);
    expect(t.sent.length).toBe(count + 1);
    expect(t.sent.at(-1)!.size).toBeCloseTo(0.2);
  });

  it("waits while the socket holds something back: the pen goes first", () => {
    const t = setup();
    t.setIdle(false);
    t.start();
    t.zoom(200);
    t.pass(500);
    expect(t.sent).toEqual([]);
    t.setIdle(true);
    t.pass(4);
    expect(t.sent).toHaveLength(1);
  });

  it("keeps what the fingers did until the PC answers the last of it", () => {
    const t = setup();
    t.start();
    t.zoom(200);
    t.pass(104);
    t.zoom(400);
    t.end();
    const wanted = { left: 375, top: 375, right: 625, bottom: 625 };
    t.answer(half, 2, 1);
    expect(t.mover.shown).toEqual(wanted);

    t.pass(40);
    expect(t.sent).toHaveLength(2);
    // A pixel off, as the PC rounds: from here on its word counts.
    t.answer({ ...wanted, left: 374 }, 3, 2);
    expect(t.mover.shown!.left).toBe(374);
    expect(t.mover.isPreview).toBe(false);
    t.pass(500);
    expect(t.sent).toHaveLength(2);
  });

  it("goes back to the PC's view when no answer comes for a second", () => {
    const t = setup();
    t.start();
    t.zoom(200);
    t.pass(104);
    t.end();
    t.pass(900);
    expect(t.mover.shown).toEqual(half);
    t.pass(110);
    expect(t.mover.shown).toEqual(area);
    const count = t.sent.length;
    t.pass(1000);
    expect(t.sent).toHaveLength(count);
  });

  it("sends nothing of a gesture that the Pencil breaks off early", () => {
    const t = setup();
    t.start();
    t.zoom(200);
    t.pass(80);
    t.mover.abort();
    expect(t.mover.shown).toEqual(area);
    t.pass(1000);
    expect(t.sent).toEqual([]);
    // What the hand still does counts for nothing.
    t.zoom(400);
    expect(t.mover.shown).toEqual(area);
  });

  it("starts the next gesture where the last one ended, also before the answer", () => {
    const t = setup();
    t.start();
    t.zoom(200);
    t.end();
    t.start();
    t.zoom(200);
    expect(t.mover.shown).toEqual({ left: 375, top: 375, right: 625, bottom: 625 });
  });

  it("ends a gesture when the PC's monitor changes", () => {
    const t = setup();
    t.start();
    t.zoom(200);
    const other = { ...area, right: 500 };
    t.mover.told({ ...whole, number: 5, monitorWidth: 500, area: other, view: other });
    expect(t.mover.shown).toEqual(other);
    t.zoom(400);
    expect(t.mover.shown).toEqual(other);
    t.pass(500);
    expect(t.sent).toEqual([]);
  });

  it.each([
    ["a part", half],
    ["the whole monitor", area],
  ])("goes from %s back to the start at once by the button", (_name, view) => {
    // An iPad half as wide as high.
    const t = setup({ ...whole, view }, { width: 500, height: 1000 });
    t.recenter();
    const start = { left: 250, top: 0, right: 750, bottom: 1000 };
    expect(t.mover.shown).toEqual(start);
    // The button stays until the PC has said so.
    expect(t.mover.isAtStart).toBe(false);
    t.pass(4);
    expect(t.sent).toEqual([{ left: 0.25, top: 0, size: 0.5 }]);
    t.answer(start, 3, 1);
    expect(t.mover.isAtStart).toBe(true);
    expect(t.mover.isPreview).toBe(false);
  });

  it("forgets everything with the session", () => {
    const t = setup();
    t.start();
    t.zoom(200);
    t.mover.told(undefined);
    expect(t.mover.shown).toBeUndefined();
    t.mover.told(whole);
    t.zoom(300);
    t.pass(500);
    expect(t.mover.shown).toEqual(area);
    expect(t.sent).toEqual([]);
  });

  it("says when what it shows changes", () => {
    const t = setup();
    const before = t.changes();
    t.start();
    t.zoom(200);
    expect(t.changes()).toBe(before + 1);
    t.mover.abort();
    expect(t.changes()).toBe(before + 2);
    t.mover.abort();
    expect(t.changes()).toBe(before + 2);
  });

  it("tries again when a wish couldn't be sent", () => {
    const t = setup();
    t.setReady(false);
    t.start();
    t.zoom(200);
    t.pass(200);
    t.setReady(true);
    t.pass(40);
    expect(t.sent).toHaveLength(1);
  });
});
