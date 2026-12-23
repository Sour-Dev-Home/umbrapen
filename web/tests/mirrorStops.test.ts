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
});
