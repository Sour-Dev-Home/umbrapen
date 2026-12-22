import { afterEach, describe, expect, it, vi } from "vitest";
import { decode } from "../src/protocol/decode";
import type { encode } from "../src/protocol/encode";
import { PenPhase, type Message } from "../src/protocol/message";
import { fromHex, respond } from "./fakeAgent";
import { DEVICE_ID, QR_ID, QR_SECRET } from "./harness";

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

class FakeWebSocket {
  readyState = 1;
  bufferedAmount = 0;
  binaryType = "";
  sent: Uint8Array[] = [];
  onopen: (() => void) | null = null;
  onclose: (() => void) | null = null;
  onmessage: ((event: { data: ArrayBuffer }) => void) | null = null;
  send(data: Uint8Array): void {
    this.sent.push(data);
  }
  close(): void {}
}

/** Just enough of a browser for page/main.ts to wire itself up. */
/** `hash` is the address's fragment when the page opens. */
async function loadPage(hash = "") {
  const sockets: FakeWebSocket[] = [];
  class Socket extends FakeWebSocket {
    constructor() {
      super();
      sockets.push(this);
    }
  }
  const line = { textContent: "", dataset: {} as Record<string, string> };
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
    querySelector: (selector: string) => (selector === "#surface" ? canvas : selector === "#status" ? line : {}),
  });
  const location = { hash, pathname: "/", search: "", protocol: "http:", host: "localhost" };
  const view = Object.assign(new EventTarget(), {
    location,
    history: { replaceState: () => void (location.hash = "") },
    crypto: globalThis.crypto,
    WebSocket: Socket,
  });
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
  /** A touch on the canvas, which fills the page (styles.css: what lies over it takes no pointer events). */
  const finger = (type: string, pointerId: number) => {
    const fields = { pointerType: "touch", pointerId, clientX: pointerId * 20, clientY: 50, buttons: 1 };
    const event = Object.assign(new Event(type, { bubbles: true }), fields);
    Object.defineProperty(event, "timeStamp", { value: performance.now() });
    canvas.dispatchEvent(event);
  };
  /** Two fingers touch for 80 ms. Returns when they lifted, in µs. */
  const twoFingerTap = () => {
    finger("pointerdown", 7);
    finger("pointerdown", 8);
    pass(80);
    const liftUs = BigInt(Math.round(performance.now() * 1000));
    finger("pointerup", 7);
    finger("pointerup", 8);
    return liftUs;
  };
  const collapse = () => void (size = 0);
  const resizeTo = (pixels: number) => {
    size = pixels;
    view.dispatchEvent(new Event("resize"));
  };
  const pass = (ms: number) => vi.advanceTimersByTime(ms);
  return { pen, finger, twoFingerTap, page, view, lines, frames, phases, collapse, resizeTo, pass, sockets, line };
}

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
  vi.resetModules();
  sent.length = 0;
});

const { Down, Move, Up, Cancel } = PenPhase;

/** Takes the page through pairing as the agent would, up to a pen session that hasn't acknowledged Hello. */
function pair(sockets: FakeWebSocket[], seal: typeof encode) {
  let seq = 0;
  const answer = (psk: Uint8Array) => {
    const socket = sockets.at(-1)!;
    socket.onopen!();
    const agent = respond(socket.sent[0]!, psk, { sessionId: sockets.length });
    socket.onmessage!({ data: agent.reply.slice().buffer });
    const send = (message: Message) => socket.onmessage!({ data: agent.channel.seal(seal(message))!.slice().buffer });
    let read = 1;
    const received = () => socket.sent.slice(read).map((d) => decode(agent.channel.open(d)!));
    return { send, received, skip: () => void (read = socket.sent.length) };
  };
  const deviceKey = new Uint8Array(32).fill(0x22);
  const pairing = answer(QR_SECRET);
  pairing.send({ type: "PairingKey", seq: seq++, keyId: fromHex(DEVICE_ID), key: deviceKey });
  pairing.send({ type: "Bye", seq: seq++, reason: 1 });
  const session = answer(deviceKey);
  return {
    ...session,
    ack: () =>
      session.send({
        type: "HelloAck",
        seq: seq++,
        version: 0,
        maxRateHz: 240,
        contactTimeoutMs: 100,
        rangeTimeoutMs: 250,
      }),
  };
}

const code = `#${btoa(String.fromCharCode(1, ...fromHex(QR_ID), ...QR_SECRET))
  .replace(/\+/g, "-")
  .replace(/\//g, "_")
  .replace(/=/g, "")}`;

describe("the page with a code", () => {
  it("sends its frames to the PC only once the session takes pen input", async () => {
    const { pen, sockets, line, pass } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    const sentFrames = () => session.received().flatMap((r) => (r.ok && r.message.type === "PenFrame" ? [r] : []));
    pen("pointerdown", 10);
    pen("pointerup", 10);
    pass(100);
    expect(sentFrames()).toHaveLength(0);
    session.skip();
    session.ack();
    expect(line.textContent).toBe("Connected");
    pen("pointerdown", 20);
    pen("pointerup", 20);
    pass(100);
    expect(sentFrames().length).toBeGreaterThanOrEqual(4);
  });

  it("tells the PC about once a second how long it took, and nothing about the pen", async () => {
    const { pen, sockets, pass } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    session.ack();
    session.skip();
    const reports = () => {
      const got = session.received().flatMap((r) => (r.ok && r.message.type === "Diagnostics" ? [r.message] : []));
      session.skip();
      return got;
    };
    pen("pointerdown", 20);
    pen("pointerup", 20);
    pass(1_000);
    const first = reports();
    expect(first).toHaveLength(1);
    const count = (counts: number[]) => counts.reduce((sum, n) => sum + n, 0);
    // The two events' frames; the copies that the timer sends later aren't timed.
    const { event, build, encrypt, wait } = first[0]!;
    expect([event, build, encrypt, wait].map((stage) => count(stage.counts))).toEqual([2, 2, 2, 2]);
    pass(1_000);
    expect(reports()).toHaveLength(0);
  });

  it("tells the PC its new size before anything drawn on it", async () => {
    const { resizeTo, sockets } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    session.ack();
    session.skip();
    resizeTo(200);
    expect(session.received().map((r) => r.ok && r.message.type)).toEqual(["Hello"]);
  });

  it("sends a two-finger tap to the PC, but none that follows the pen at once or that the page lost", async () => {
    const { pen, finger, twoFingerTap, view, sockets, pass, lines } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    session.ack();
    session.skip();
    // Each packet opens once, so what has been read is skipped.
    const taps = () => {
      const got = session.received().flatMap((r) => (r.ok && r.message.type === "ButtonEvent" ? [r.message] : []));
      session.skip();
      return got;
    };
    /** A tap that must arrive, alone: so nothing before it was sent. */
    const onlyThisTapArrives = () => {
      // The agent is still there: without a word from it the session ends after 3 s.
      session.send({ type: "Ping", seq: 100, sentUs: 1n });
      const liftUs = twoFingerTap();
      pass(200);
      expect(taps()).toEqual([expect.objectContaining({ kind: 3, phase: 2, timeUs: liftUs })]);
    };
    onlyThisTapArrives();
    expect(lines).toHaveLength(0); // Fingers draw nothing.

    pen("pointerdown", 20);
    pen("pointerup", 20);
    twoFingerTap(); // At once after the pen.
    pass(500);
    onlyThisTapArrives();

    finger("pointerdown", 7);
    finger("pointerdown", 8);
    view.dispatchEvent(new Event("blur"));
    finger("pointerup", 7);
    finger("pointerup", 8);
    pass(1_500);
    onlyThisTapArrives();

    finger("pointerdown", 7);
    finger("pointerdown", 8);
    finger("pointercancel", 7);
    finger("pointerup", 8);
    pass(500);
    onlyThisTapArrives();
  });

  it("sends the end of a stroke through a backed-up socket, and drops movement", async () => {
    const { pen, sockets, pass } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    session.ack();
    sockets.at(-1)!.bufferedAmount = 100_000;
    session.skip();
    pen("pointerdown", 20);
    pen("pointermove", 30);
    pen("pointerup", 30);
    pass(100);
    const phases = session.received().flatMap((r) =>
      r.ok && r.message.type === "PenFrame" ? r.message.real.map((s) => s.phase) : [],
    );
    expect(phases).toEqual([Up, Up, Up]);
  });
});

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
