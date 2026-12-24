import { describe, expect, it } from "vitest";
import { MirrorStops } from "../src/session/mirrorStops";

const SECOND = 1_000_000n;

function setup(isConnected = true) {
  const state = { isConnected, sent: 0 };
  const stops = new MirrorStops(() => {
    if (state.isConnected) state.sent++;
    return state.isConnected;
  });
  return { stops, state };
}

describe("a stop on the iPad", () => {
  it("tells the PC once, and only when a mirroring was offered", () => {
    const { stops, state } = setup();
    stops.stop(0n);
    expect(state.sent).toBe(0);

    expect(stops.takes(0n)).toBe(true);
    stops.stop(1n);
    stops.stop(2n);

    expect(state.sent).toBe(1);
  });

  it("refuses an offer that crossed it, and takes the one after a new question", () => {
    const { stops } = setup();
    stops.takes(0n);
    stops.stop(SECOND);

    // The PC asks for two seconds at least before a yes counts.
    expect(stops.takes(3n * SECOND - 1n)).toBe(false);
    expect(stops.takes(3n * SECOND)).toBe(true);
  });

  it("is told with the next connection when there was none, before any offer is taken", () => {
    const { stops, state } = setup();
    stops.takes(0n);
    state.isConnected = false;
    stops.stop(SECOND);
    expect(stops.takes(60n * SECOND)).toBe(false);
    expect(state.sent).toBe(0);

    state.isConnected = true;
    stops.connected(61n * SECOND);

    expect(state.sent).toBe(1);
    expect(stops.takes(62n * SECOND)).toBe(false);
  });

  it("is told again with each new connection, because the last one may have been lost with it", () => {
    const { stops, state } = setup();
    stops.takes(0n);
    stops.stop(SECOND);

    stops.connected(20n * SECOND);
    expect(state.sent).toBe(2);

    // A new yes on the PC ends that.
    expect(stops.takes(30n * SECOND)).toBe(true);
    stops.connected(40n * SECOND);
    expect(state.sent).toBe(2);
  });

  describe("can be made", () => {
    const shown = () => {
      const t = setup();
      t.stops.takes(0n);
      expect(t.stops.canStop(0n)).toBe(false);
      t.stops.sees(true, 0n);
      expect(t.stops.canStop(0n)).toBe(true);
      return t.stops;
    };

    // The PC's minute, and 5 s for the PC to notice the loss: 3 s for a picture without an answer, and its ticks.
    it("for 65 s after the picture went, and a new try that shows nothing doesn't stretch it", () => {
      const stops = shown();
      stops.sees(false, SECOND);
      stops.takes(30n * SECOND);
      stops.sees(false, 40n * SECOND);

      expect(stops.canStop(66n * SECOND - 1n)).toBe(true);
      expect(stops.canStop(66n * SECOND)).toBe(false);
    });

    it("for as long as a picture is back, and then for a time of its own", () => {
      const stops = shown();
      stops.sees(false, SECOND);
      stops.sees(true, 30n * SECOND);
      expect(stops.canStop(500n * SECOND)).toBe(true);
      stops.sees(false, 500n * SECOND);

      expect(stops.canStop(559n * SECOND)).toBe(true);
    });

    it("no more once it was made, before or after the picture went", () => {
      const before = shown();
      before.stop(SECOND);
      before.sees(false, SECOND);
      expect(before.canStop(SECOND)).toBe(false);

      const after = shown();
      after.sees(false, SECOND);
      after.stop(2n * SECOND);
      expect(after.canStop(2n * SECOND)).toBe(false);
    });

    it("no more once the PC ended the session, and never when no picture came", () => {
      const ended = shown();
      ended.sees(false, SECOND);
      ended.over();
      expect(ended.canStop(SECOND)).toBe(false);

      const { stops } = setup();
      stops.takes(0n);
      stops.sees(false, SECOND);
      expect(stops.canStop(SECOND)).toBe(false);
    });
  });
});
