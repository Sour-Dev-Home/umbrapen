import { describe, expect, it } from "vitest";
import { TapRecognizer, type Tap } from "../src/input/taps";
import { ButtonKind, PenPhase } from "../src/protocol/message";

const { Hover, Down, Move, Up, Cancel } = PenPhase;

const ms = (value: number) => BigInt(value) * 1000n;
const two = (atMs: number): Tap => ({ kind: ButtonKind.TwoFingerTap, timeUs: ms(atMs) });
const three = (atMs: number): Tap => ({ kind: ButtonKind.ThreeFingerTap, timeUs: ms(atMs) });

/** Fingers `ids` touch at `from` ms and lift at `to` ms, each at its own place. */
function touch(taps: TapRecognizer, ids: number[], from: number, to: number): void {
  for (const id of ids) taps.down(id, id * 50, 100, ms(from));
  for (const id of ids) taps.up(id, id * 50, 100, ms(to));
}

/** What is reported when the page's timer runs every 4 ms from `from` to `to`, and when. */
function run(taps: TapRecognizer, from: number, to: number): { tap: Tap; atMs: number }[] {
  const reported: { tap: Tap; atMs: number }[] = [];
  for (let at = from; at <= to; at += 4) {
    const tap = taps.poll(ms(at));
    if (tap !== undefined) reported.push({ tap, atMs: at });
  }
  return reported;
}

/** `from` is the last lift, or just before it: earlier, a tap is dropped for being ahead, which would prove nothing. */
const tapsOf = (taps: TapRecognizer, from: number, to = from + 1000) => run(taps, from, to).map((r) => r.tap);

describe("a tap", () => {
  it.each([
    [[1, 2], two(1100)],
    [[1, 2, 3], three(1100)],
  ])("of fingers %j is reported once, with the time of the last lift", (ids, expected) => {
    const taps = new TapRecognizer();
    touch(taps, ids, 1000, 1100);
    expect(tapsOf(taps, 1100)).toEqual([expected]);
  });

  it("is held back 100 ms, which leaves 150 ms of the agent's age limit for the way", () => {
    const taps = new TapRecognizer();
    touch(taps, [1, 2], 1000, 1100);
    expect(run(taps, 1100, 2000).map((r) => r.atMs)).toEqual([1200]);
  });

  it("is dropped when the timer comes more than 200 ms after the lift", () => {
    const taps = new TapRecognizer();
    touch(taps, [1, 2], 1000, 1100);
    expect(taps.poll(ms(1301))).toBeUndefined();
    expect(taps.poll(ms(1302))).toBeUndefined();
    touch(taps, [1, 2], 2000, 2100);
    expect(taps.poll(ms(2300))).toEqual(two(2100));
  });

  it("may have its fingers land and lift one after the other, while they overlap", () => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(1000));
    taps.down(2, 60, 10, ms(1040));
    taps.up(1, 10, 10, ms(1090));
    taps.up(2, 60, 10, ms(1130));
    expect(tapsOf(taps, 1100)).toEqual([two(1130)]);
  });

  it("is nothing with one finger, or with four", () => {
    const taps = new TapRecognizer();
    touch(taps, [1], 1000, 1100);
    expect(tapsOf(taps, 1100, 1400)).toEqual([]);
    touch(taps, [1, 2, 3, 4], 1500, 1600);
    expect(tapsOf(taps, 1600)).toEqual([]);
  });

  it("is nothing when a fourth finger was there for a moment", () => {
    const taps = new TapRecognizer();
    for (const id of [1, 2, 3, 4]) taps.down(id, id * 50, 100, ms(1000));
    taps.up(4, 200, 100, ms(1020));
    for (const id of [1, 2, 3]) taps.up(id, id * 50, 100, ms(1100));
    expect(tapsOf(taps, 1100)).toEqual([]);
  });

  it("is nothing when the fingers took turns: more touched than were ever down together", () => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(1000));
    taps.down(2, 60, 10, ms(1000));
    taps.up(1, 10, 10, ms(1050));
    taps.down(3, 90, 10, ms(1060));
    taps.up(2, 60, 10, ms(1100));
    taps.up(3, 90, 10, ms(1100));
    expect(tapsOf(taps, 1100)).toEqual([]);
  });

  it.each([
    [1250, [two(1250)]],
    [1251, []],
  ])("lasts at most 250 ms from the first down to the last up: lifted at %i", (lift, expected) => {
    const taps = new TapRecognizer();
    touch(taps, [1, 2], 1000, lift);
    expect(tapsOf(taps, lift)).toEqual(expected);
  });

  it.each([
    ["move", 24, [two(1100)]],
    ["move", 25, []],
    ["up", 25, []],
  ] as const)("hardly moves: a %s %i px away", (event, pixels, expected) => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(1000));
    taps.down(2, 60, 10, ms(1000));
    taps[event](2, 60, 10 + pixels, ms(1050));
    if (event === "move") taps.up(2, 60, 10, ms(1100));
    taps.up(1, 10, 10, ms(1100));
    expect(tapsOf(taps, 1100)).toEqual(expected);
  });

  it("is nothing when the system cancels a finger", () => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(1000));
    taps.down(2, 60, 10, ms(1000));
    taps.cancel(1);
    taps.up(2, 60, 10, ms(1100));
    expect(tapsOf(taps, 1100)).toEqual([]);
    touch(taps, [1, 2], 3000, 3100);
    expect(tapsOf(taps, 3100, 3500)).toEqual([two(3100)]);
  });

  it("is dropped when the page is interrupted, during it or while held back", () => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(1000));
    taps.down(2, 60, 10, ms(1000));
    taps.interrupted(ms(1050));
    taps.up(1, 10, 10, ms(1100));
    taps.up(2, 60, 10, ms(1100));
    expect(tapsOf(taps, 1100, 1400)).toEqual([]);
    // After the quiet second, so that only the second interruption can drop it.
    touch(taps, [1, 2], 3000, 3100);
    taps.interrupted(ms(3150));
    expect(tapsOf(taps, 3100, 3500)).toEqual([]);
  });

  it("can follow another at once: both count", () => {
    const taps = new TapRecognizer();
    touch(taps, [1, 2], 1000, 1080);
    expect(tapsOf(taps, 1080, 1196)).toEqual([two(1080)]);
    touch(taps, [3, 4, 5], 1200, 1280);
    expect(tapsOf(taps, 1280)).toEqual([three(1280)]);
  });

  it("isn't lost when the timer comes late, with the next tap's fingers already down", () => {
    const taps = new TapRecognizer();
    touch(taps, [1, 2], 1000, 1080);
    for (const id of [3, 4]) taps.down(id, id * 50, 100, ms(1200));
    expect(tapsOf(taps, 1210, 1270)).toEqual([two(1080)]);
    for (const id of [3, 4]) taps.up(id, id * 50, 100, ms(1280));
    expect(tapsOf(taps, 1280)).toEqual([two(1280)]);
  });
});

describe("the Pencil", () => {
  it("lets no tap count while it touches", () => {
    const taps = new TapRecognizer();
    taps.pen(Down, ms(500));
    taps.pen(Move, ms(900));
    touch(taps, [1, 2], 1000, 1100);
    expect(tapsOf(taps, 1100)).toEqual([]);
  });

  it("lets no tap count that it touched in, however briefly", () => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(1000));
    taps.pen(Down, ms(1010));
    taps.pen(Up, ms(1020));
    taps.down(2, 60, 10, ms(1030));
    taps.up(1, 10, 10, ms(1100));
    taps.up(2, 60, 10, ms(1100));
    expect(tapsOf(taps, 1100)).toEqual([]);
  });

  it.each([
    [1299, []],
    [1300, [two(1400)]],
  ])("blocks a tap that starts less than 300 ms after its contact ended: at %i", (start, expected) => {
    const taps = new TapRecognizer();
    taps.pen(Down, ms(900));
    taps.pen(Up, ms(1000));
    taps.pen(Hover, ms(1250)); // Hovering afterwards is no contact.
    touch(taps, [1, 2], start, 1400);
    expect(tapsOf(taps, 1400)).toEqual(expected);
  });

  it("drops the tap it follows before that is reported", () => {
    const taps = new TapRecognizer();
    touch(taps, [1, 2], 1000, 1100);
    taps.pen(Down, ms(1196));
    taps.pen(Up, ms(1197));
    expect(tapsOf(taps, 1100)).toEqual([]);
  });

  it("doesn't block forever when the page was interrupted in mid-stroke", () => {
    const taps = new TapRecognizer();
    taps.pen(Down, ms(500));
    taps.interrupted(ms(600));
    touch(taps, [1, 2], 1600, 1700); // As soon as the quiet second is over.
    expect(tapsOf(taps, 1700)).toEqual([two(1700)]);
  });
});

describe("after an interruption", () => {
  it.each([
    [1999, []],
    [2000, [two(2100)]],
  ])("starts no tap for 1 s, even with a Pencil still on the glass: at %i", (start, expected) => {
    const taps = new TapRecognizer();
    taps.pen(Down, ms(500));
    taps.interrupted(ms(1000));
    touch(taps, [1, 2], start, 2100);
    expect(tapsOf(taps, 2100)).toEqual(expected);
  });

  it.each([
    ["Up", Up],
    ["Cancel", Cancel],
  ])("a Pencil %s blocks what follows, though the contact was forgotten", (_name, end) => {
    const taps = new TapRecognizer();
    taps.pen(Down, ms(500));
    taps.interrupted(ms(600));
    taps.pen(end, ms(3000));
    touch(taps, [1, 2], 3010, 3100);
    expect(tapsOf(taps, 3100)).toEqual([]);
  });

  it("a hovering Pencil blocks nothing", () => {
    const taps = new TapRecognizer();
    taps.interrupted(ms(600));
    taps.pen(Hover, ms(3000));
    touch(taps, [1, 2], 3010, 3100);
    expect(tapsOf(taps, 3100)).toEqual([two(3100)]);
  });

  it("counts a forgotten palm again as soon as it moves", () => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(500));
    taps.interrupted(ms(1000));
    taps.move(1, 13, 10, ms(3000));
    touch(taps, [2, 3], 3100, 3200);
    expect(tapsOf(taps, 3200)).toEqual([]);
  });

  it("a forgotten palm that moves and lifts with a finger is no tap", () => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(500));
    taps.interrupted(ms(1000));
    taps.move(1, 13, 10, ms(3000));
    taps.down(2, 100, 100, ms(3050));
    taps.up(1, 13, 10, ms(3100));
    taps.up(2, 100, 100, ms(3100));
    expect(tapsOf(taps, 3100)).toEqual([]);
  });
});

describe("when the hold ends", () => {
  it("drops the tap if a finger is down again: a palm that bounced", () => {
    const taps = new TapRecognizer();
    taps.pen(Down, ms(900));
    taps.pen(Up, ms(1000));
    touch(taps, [1, 2], 1310, 1400);
    taps.down(3, 10, 10, ms(1420));
    expect(tapsOf(taps, 1400)).toEqual([]);
  });

  it.each([
    [1179, []],
    [1180, [two(1080)]],
  ])("the tap is dropped if a finger came and went meanwhile: a late third one, at %i", (landed, expected) => {
    const taps = new TapRecognizer();
    touch(taps, [1, 2], 1000, 1080);
    touch(taps, [3], landed, landed + 10);
    expect(tapsOf(taps, 1192)).toEqual(expected);
  });

  it("the tap is dropped if a forgotten Pencil lifted meanwhile", () => {
    const taps = new TapRecognizer();
    taps.pen(Down, ms(500));
    taps.interrupted(ms(600));
    touch(taps, [1, 2], 2000, 2100);
    taps.pen(Up, ms(2150));
    expect(tapsOf(taps, 2100)).toEqual([]);
  });
});

describe("a lift time ahead of the page's clock", () => {
  it.each([
    [50_000n, [two(5000)]],
    [50_001n, []],
  ])("by %s µs: 50 ms is the most that is waited for", (ahead, expected) => {
    const taps = new TapRecognizer();
    touch(taps, [1, 2], 4900, 5000);
    const reported = [taps.poll(ms(5000) - ahead), taps.poll(ms(5100))];
    expect(reported.filter((tap) => tap !== undefined)).toEqual(expected);
  });
});

describe("a finger that stays down", () => {
  it("makes no later touch a tap", () => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(1000));
    touch(taps, [2], 3000, 3100);
    expect(tapsOf(taps, 3100, 3400)).toEqual([]);
    touch(taps, [2, 3], 4000, 4100);
    expect(tapsOf(taps, 4100, 4400)).toEqual([]);
  });

  it("is forgotten after 5 s without an event, so a lost end doesn't block taps forever", () => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(1000));
    touch(taps, [2, 3], 6001, 6100);
    expect(tapsOf(taps, 6100, 6400)).toEqual([two(6100)]);
  });

  it.each([
    ["lifts", (taps: TapRecognizer) => taps.up(1, 10, 10, ms(6550))],
    ["is cancelled", (taps: TapRecognizer) => taps.cancel(1)],
  ])("drops the tap beside it when it was forgotten and %s, during the tap or the hold", (_name, end) => {
    const during = new TapRecognizer();
    during.down(1, 10, 10, ms(1000));
    for (const id of [2, 3]) during.down(id, id * 50, 100, ms(6500));
    end(during);
    for (const id of [2, 3]) during.up(id, id * 50, 100, ms(6600));
    expect(tapsOf(during, 6600)).toEqual([]);

    const held = new TapRecognizer();
    held.down(1, 10, 10, ms(1000));
    touch(held, [2, 3], 6450, 6540);
    end(held);
    expect(tapsOf(held, 6540)).toEqual([]);
  });

  it("is not forgotten while its events still come", () => {
    const taps = new TapRecognizer();
    taps.down(1, 10, 10, ms(1000));
    taps.move(1, 11, 10, ms(5000));
    touch(taps, [2, 3], 9000, 9100);
    expect(tapsOf(taps, 9100, 9400)).toEqual([]);
  });
});
