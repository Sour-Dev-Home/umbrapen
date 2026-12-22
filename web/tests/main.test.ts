import { afterEach, describe, expect, it, vi } from "vitest";
import { decode } from "../src/protocol/decode";
import { PenPhase, type Message } from "../src/protocol/message";

type PenFrame = Extract<Message, { type: "PenFrame" }>;

/** The frames the page's builder sends: the page itself only counts them. */
const sent = vi.hoisted(() => [] as Uint8Array[]);
vi.mock("../src/protocol/encode", async (importOriginal) => {
  const original = await importOriginal<typeof import("../src/protocol/encode")>();
  return {
    encode: (message: Message) => {
      const bytes = original.encode(message);
      sent.push(bytes);
      return bytes;
    },
  };
});

/** Just enough of a browser for page/main.ts to wire itself up. */
async function loadPage() {
  const lines: { from: number; to: number }[] = [];
  let from = 0;
  const context = {
    setTransform: () => {},
    beginPath: () => {},
    stroke: () => {},
    moveTo: (x: number) => (from = x),
    lineTo: (x: number) => lines.push({ from, to: x }),
  };
  let size = 100;
  const canvas = Object.assign(new EventTarget(), {
    getContext: () => context,
    getBoundingClientRect: () => ({ left: 0, top: 0, width: size, height: size }),
    setPointerCapture: () => {},
  });
  const page = Object.assign(new EventTarget(), {
    visibilityState: "visible",
    body: { classList: { toggle: () => {}, remove: () => {} } },
    querySelector: (selector: string) => (selector === "#surface" ? canvas : {}),
  });
  const view = new EventTarget();
  vi.stubGlobal("document", page);
  vi.stubGlobal("window", view);
  vi.stubGlobal("devicePixelRatio", 1);
  vi.stubGlobal("getComputedStyle", () => ({ getPropertyValue: () => "1" }));
  vi.useFakeTimers({ toFake: ["setInterval", "clearInterval", "performance"] });
  await import("../src/page/main");

  const pen = (type: string, clientX: number, pointerId = 1, isPrimary = true) => {
    const fields = { pointerType: "pen", pointerId, isPrimary, clientX, clientY: 50, buttons: 1, pressure: 0.5 };
    const event = Object.assign(new Event(type), fields);
    Object.defineProperty(event, "timeStamp", { value: performance.now() });
    canvas.dispatchEvent(event);
  };
  const frames = () =>
    sent.map((bytes) => {
      const result = decode(bytes);
      if (!result.ok) throw new Error(result.error);
      return result.message as PenFrame;
    });
  const phases = () => frames().flatMap((f) => f.real.map((s) => s.phase));
  const collapse = () => void (size = 0);
  const pass = (ms: number) => vi.advanceTimersByTime(ms);
  return { pen, page, view, lines, frames, phases, collapse, pass };
}

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
  vi.resetModules();
  sent.length = 0;
});

const { Down, Move, Up, Cancel } = PenPhase;

describe("the page", () => {
  it("joins nothing across a blur in mid-stroke", async () => {
    const { pen, view, lines } = await loadPage();
    pen("pointerdown", 10);
    view.dispatchEvent(new Event("blur"));
    pen("pointermove", 90);
    expect(lines).toEqual([
      { from: 10, to: 10 },
      { from: 90, to: 90 },
    ]);
  });

  it.each([
    ["a stall", 150, true],
    ["the 10 s cancel", 10_100, false],
  ])("joins nothing across %s", async (_name, ms, stalled) => {
    const { pen, lines, pass } = await loadPage();
    pen("pointerdown", 10);
    if (stalled) vi.clearAllTimers(); // The clock runs on, and the page's timers don't.
    pass(ms);
    pen("pointermove", 50);
    expect(lines).toEqual([
      { from: 10, to: 10 },
      { from: 50, to: 50 },
    ]);
  });

  it("starts the stroke of a new primary pointer when the old one's end got lost", async () => {
    const { pen, frames } = await loadPage();
    pen("pointerdown", 10);
    pen("pointerdown", 50, 2);
    expect(frames().map((f) => [f.stroke, f.real[0]!.phase])).toEqual([
      [1, Down],
      [1, Cancel],
      [2, Down],
    ]);
  });

  it("repeats a pen that is down and still", async () => {
    const { pen, phases, pass } = await loadPage();
    pen("pointerdown", 10);
    pass(100);
    expect(phases().length).toBeGreaterThanOrEqual(4);
    expect(new Set(phases().slice(1))).toEqual(new Set([Move]));
  });

  it.each([
    ["blur", "view", "visible"],
    ["pagehide", "view", "visible"],
    ["pageshow", "view", "visible"],
    ["visibilitychange", "page", "hidden"],
    ["visibilitychange", "page", "visible"],
  ])("cancels the stroke at %s on the %s, %s", async (type, target, visibility) => {
    const { pen, page, view, phases, pass } = await loadPage();
    pen("pointerdown", 10);
    page.visibilityState = visibility;
    (target === "page" ? page : view).dispatchEvent(new Event(type));
    expect(phases()).toEqual([Down, Cancel]);
    pass(500);
    expect(phases()).toEqual([Down, Cancel, Cancel, Cancel]);
  });

  it("ends the stroke when the pen goes up on a surface that lost its size", async () => {
    const { pen, phases, frames, collapse, pass } = await loadPage();
    pen("pointerdown", 10);
    collapse();
    pen("pointerup", 10);
    pen("lostpointercapture", 10);
    pass(500);
    expect(phases()).toEqual([Down, Up, Up, Up]);
    expect(frames().at(-1)!.real[0]!.x).toBeCloseTo(0.1);
  });

  it("neither sends nor draws a second pen while the first is down", async () => {
    const { pen, lines, frames } = await loadPage();
    pen("pointerdown", 10);
    pen("pointerdown", 50, 2, false);
    pen("pointerup", 50, 2, false);
    pen("pointermove", 20);
    expect(frames().map((f) => f.stroke)).toEqual([1, 1]);
    expect(lines).toEqual([
      { from: 10, to: 10 },
      { from: 10, to: 20 },
    ]);
  });
});
