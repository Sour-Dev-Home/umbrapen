// "Back soon" (ADR 0018): Umbrapen quit on the PC, and the page keeps its key for up to 10 minutes.
import { describe, expect, it } from "vitest";
import { DEVICE_ID, setup } from "./harness";

const BACK_SOON = 6;
const TEN_MINUTES_MS = 600_000;

type Page = ReturnType<typeof setup>;

const deviceKey = (t: Page) => (t.client as unknown as { device?: { key: Uint8Array } }).device?.key;

/** A page that was connected, was told "back soon", and its key's own bytes. */
const told = () => {
  const t = setup();
  t.connected().bye(BACK_SOON);
  return { t, key: deviceKey(t)! };
};

const isWiped = (t: Page, key: Uint8Array) => deviceKey(t) === undefined && key.every((byte) => byte === 0);

/** The PC answers the try that is under way, or the next one. */
const answered = (t: Page) => {
  const count = t.sockets.length;
  for (let ms = 0; ms < 30_000 && t.sockets.length === count; ms += 10) t.pass(10);
  expect(t.sockets).toHaveLength(count + 1);
  t.socket().events.open();
  return t.answer();
};

describe("back soon", () => {
  it("keeps the key, says so and leaves the old connection", () => {
    const { t, key } = told();
    expect(t.status()).toBe("back-soon");
    expect(key.some((byte) => byte !== 0)).toBe(true);
    expect(t.socket().closed).toBe(true);
  });

  it("tries every 10 s with the device key, and connects without a code", () => {
    const { t } = told();
    const starts: number[] = [];
    for (let ms = 0; ms < 60_000; ms += 10) {
      const count = t.sockets.length;
      t.pass(10);
      if (t.sockets.length > count) starts.push(ms + 10);
    }
    // Each try lasts 5 s.
    expect(starts).toEqual([10_000, 25_000, 40_000, 55_000]);
    expect(t.status()).toBe("back-soon");

    const session = answered(t);
    expect(t.keyIdOf(t.socket().sent[0]!)).toBe(DEVICE_ID);
    session.ack();
    expect(t.status()).toBe("connected");
  });

  it("wipes the key after 10 minutes, not before, and stops", () => {
    const { t, key } = told();
    t.pass(TEN_MINUTES_MS - 10);
    expect(t.status()).toBe("back-soon");
    expect(isWiped(t, key)).toBe(false);
    t.pass(10);
    expect(t.status()).toBe("not-back");
    expect(isWiped(t, key)).toBe(true);
    const count = t.sockets.length;
    t.pass(60_000);
    t.client.wake();
    expect(t.sockets).toHaveLength(count);
  });

  it.each([
    ["the page's timer", (t: Page) => t.client.tick()],
    ["the page becoming visible", (t: Page) => t.client.wake()],
  ])("isn't stretched by a sleep, whichever clock stood still: %s looks first", (_name, look) => {
    for (const sleep of ["sleep", "sleepWithStoppedClock"] as const) {
      const { t, key } = told();
      t.pass(1_000);
      const count = t.sockets.length;
      t[sleep](TEN_MINUTES_MS);
      look(t);
      expect(t.status()).toBe("not-back");
      expect(isWiped(t, key)).toBe(true);
      expect(t.sockets).toHaveLength(count);
    }
  });

  it("doesn't take an answer that waited while the page slept too long", () => {
    const { t, key } = told();
    const session = answered(t);
    const ack = session.seal({ type: "HelloAck", version: 0, maxRateHz: 240, contactTimeoutMs: 100, rangeTimeoutMs: 250 });
    t.sleepWithStoppedClock(TEN_MINUTES_MS);
    t.socket().events.message(ack);
    expect(t.status()).toBe("not-back");
    expect(isWiped(t, key)).toBe(true);
  });

  it("tries at once when the page is visible again, as often as that happens", () => {
    const { t } = told();
    for (let i = 0; i < 12; i++) {
      t.pass(2_000);
      const count = t.sockets.length;
      t.client.wake();
      expect(t.sockets).toHaveLength(count + 1);
      expect(t.status()).toBe("back-soon");
    }
  });

  it("isn't stretched by a second one without a real session in between", () => {
    const { t, key } = told();
    t.pass(TEN_MINUTES_MS / 2);
    answered(t).bye(BACK_SOON);
    expect(t.status()).toBe("back-soon");
    t.pass(TEN_MINUTES_MS / 2);
    expect(t.status()).toBe("not-back");
    expect(isWiped(t, key)).toBe(true);
  });

  it("counts anew after a real session", () => {
    const { t } = told();
    t.pass(TEN_MINUTES_MS / 2);
    const session = answered(t);
    session.ack();
    session.bye(BACK_SOON);
    t.pass(TEN_MINUTES_MS - 20);
    expect(t.status()).toBe("back-soon");
    t.pass(20);
    expect(t.status()).toBe("not-back");
  });

  it.each([
    [2, "busy"],
    [4, "paused"],
  ])("ends after the same 10 minutes when the PC then says Bye %i", (reason, shown) => {
    const { t, key } = told();
    answered(t).bye(reason);
    expect(t.status()).toBe(shown);
    t.pass(TEN_MINUTES_MS);
    expect(t.status()).toBe("not-back");
    expect(isWiped(t, key)).toBe(true);
  });

  it("goes on after a session that broke off before it worked", () => {
    const { t } = told();
    answered(t);
    t.socket().events.closed();
    expect(t.status()).toBe("back-soon");
    answered(t).ack();
    expect(t.status()).toBe("connected");
  });

  it("forgets the key at once when this iPad was removed", () => {
    const { t, key } = told();
    answered(t).bye(5);
    expect(t.status()).toBe("removed");
    expect(isWiped(t, key)).toBe(true);
  });

  it("leaves the end of a lost connection as it was", () => {
    const { t, key } = told();
    answered(t).ack();
    t.socket().events.closed();
    expect(t.status()).toBe("lost");
    t.pass(140_000);
    expect(t.status()).toBe("gave-up");
    expect(isWiped(t, key)).toBe(true);
  });

  it("ends a session that slept over 3 s by the date, so that no old message counts as new", () => {
    const t = setup();
    const session = t.connected();
    t.sleepWithStoppedClock(3_600_000);
    session.ping();
    expect(t.status()).toBe("lost");
    session.bye(BACK_SOON);
    expect(t.status()).toBe("lost");
  });

  it("counts as finished in a pairing: the PC never says it there", () => {
    const t = setup();
    t.start();
    t.answer().bye(BACK_SOON);
    expect(t.status()).toBe("refused");
  });

  it("takes a forged one for nothing", () => {
    const t = setup();
    const packet = t.connected().seal({ type: "Bye", reason: BACK_SOON }).slice();
    packet[packet.length - 1]! ^= 1;
    t.socket().events.message(packet);
    expect(t.status()).toBe("connected");
  });
});
