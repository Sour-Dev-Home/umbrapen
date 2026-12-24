import { afterEach, describe, expect, it, vi } from "vitest";
// @ts-expect-error The project has no Node types.
import { readFileSync } from "node:fs";
import { decode } from "../src/protocol/decode";
import type { encode } from "../src/protocol/encode";
import { PenPhase, type Message } from "../src/protocol/message";
import { fromHex, respond } from "./fakeAgent";
import { DEVICE_ID, QR_ID, QR_SECRET } from "./harness";

type PenFrame = Extract<Message, { type: "PenFrame" }>;

/** Every message the page encodes, which the page itself doesn't keep. */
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
/** `hash` is the address's fragment when the page opens, `storage` its localStorage. */
async function loadPage(hash = "", storage?: unknown) {
  const sockets: FakeWebSocket[] = [];
  class Socket extends FakeWebSocket {
    constructor() {
      super();
      sockets.push(this);
    }
  }
  const line = { textContent: "", dataset: {} as Record<string, string> };
  const lines: { from: number; to: number }[] = [];
  /** How each piece was put on the canvas: drawn over what is there, or taken out of it. */
  const strokes: string[] = [];
  let cleared = 0;
  let from = 0;
  const context = {
    strokeStyle: "",
    globalCompositeOperation: "source-over",
    setTransform: () => {},
    beginPath: () => {},
    stroke: () => void strokes.push(context.globalCompositeOperation),
    clearRect: () => void cleared++,
    moveTo: (x: number) => (from = x),
    lineTo: (x: number) => lines.push({ from, to: x }),
  };
  /** An element of the bar, 50 by 50 px at the screen's corner unless it says otherwise. */
  const element = (width = 50, height = 50) => {
    const attributes: Record<string, string> = {};
    return Object.assign(new EventTarget(), {
      attributes,
      dataset: {} as Record<string, string>,
      style: {} as Record<string, string>,
      hidden: false,
      textContent: "",
      setAttribute: (name: string, value: string) => void (attributes[name] = value),
      setPointerCapture: () => {},
      getBoundingClientRect: () => ({ left: 0, top: 0, width, height }),
    });
  };
  const bar = element(50, 200);
  const areaSize = { left: 0, top: 0, width: 1000, height: 700 };
  const parts = {
    "#bar-area": Object.assign(element(), { getBoundingClientRect: () => areaSize }),
    "#bar": bar,
    "#bar-grip": element(),
    "#bar-eraser": element(),
    "#bar-undo": element(),
    "#bar-redo": element(),
    "#bar-clear": element(),
    "#bar-fold": element(),
    "#bar-view": Object.assign(element(), { hidden: true }),
  };
  const mirrorParts = {
    "#mirror": { width: 0, height: 0, style: {} as Record<string, string>, getContext: () => ({ drawImage: () => {}, clearRect: () => {} }) },
    "#mirror-backdrop": { width: 0, height: 0, style: {} as Record<string, string>, getContext: () => ({ drawImage: () => {}, clearRect: () => {} }) },
    "#mirror-readout": { hidden: true },
    "#mirror-stop": Object.assign(new EventTarget(), { hidden: true }),
    "#mirror-ink": Object.assign(element(), { hidden: true }),
    "#mirror-paused": element(),
    "#mirror-pictures": { textContent: "" },
    "#mirror-open": { textContent: "" },
    "#mirror-decode": { textContent: "" },
    "#mirror-draw": { textContent: "" },
  };
  let size = 100;
  const canvas = Object.assign(new EventTarget(), {
    getContext: () => context,
    getBoundingClientRect: () => ({ left: 0, top: 0, width: size, height: size }),
    setPointerCapture: () => {},
  });
  const page = Object.assign(new EventTarget(), {
    visibilityState: "visible",
    body: { classList: { toggle: () => {}, remove: () => {} }, dataset: {} as Record<string, string> },
    querySelector: (selector: string) =>
      selector === "#surface"
        ? canvas
        : selector === "#status"
          ? line
          : ({ ...parts, ...mirrorParts }[selector as keyof typeof parts] ?? {}),
  });
  const location = { hash, pathname: "/", search: "", protocol: "http:", host: "localhost" };
  const view = Object.assign(new EventTarget(), {
    location,
    history: { replaceState: () => void (location.hash = "") },
    crypto: globalThis.crypto,
    WebSocket: Socket,
    localStorage: storage,
  });
  vi.stubGlobal("document", page);
  vi.stubGlobal("window", view);
  vi.stubGlobal("devicePixelRatio", 1);
  // Every length is 1.
  vi.stubGlobal("getComputedStyle", () => ({ getPropertyValue: () => "1" }));
  vi.useFakeTimers({ toFake: ["setInterval", "clearInterval", "performance"] });
  await import("../src/page/main");

  const pen = (type: string, clientX: number, pointerId = 1, isPrimary = true, extra: object = {}) => {
    const fields = { pointerType: "pen", pointerId, isPrimary, clientX, clientY: 50, buttons: 1, pressure: 0.5, ...extra };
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
  const finger = (type: string, pointerId: number, clientX = pointerId * 20, width = 1) => {
    const fields = { pointerType: "touch", pointerId, clientX, clientY: 50, buttons: 1, width, height: 1 };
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
  /** A pointer event at an element. The fake elements don't bubble, so the bar and the page are told in turn. */
  const point = (
    part: keyof typeof parts,
    type: string,
    pointerType: string,
    x = 10,
    y = 10,
    pointerId = 9,
    buttons = 1,
  ) => {
    for (const target of [parts[part], ...(part === "#bar" ? [] : [bar]), page]) {
      const event = Object.assign(new Event(type), { pointerType, pointerId, clientX: x, clientY: y, buttons });
      Object.defineProperty(event, "timeStamp", { value: performance.now() });
      target.dispatchEvent(event);
    }
  };
  const press = (part: keyof typeof parts, pointerType = "touch") => {
    point(part, "pointerdown", pointerType);
    point(part, "pointerup", pointerType);
  };
  const erasing = () => parts["#bar-eraser"].attributes["aria-pressed"] === "true";
  return {
    pen,
    finger,
    twoFingerTap,
    page,
    view,
    lines,
    frames,
    phases,
    collapse,
    resizeTo,
    pass,
    sockets,
    line,
    point,
    press,
    erasing,
    parts,
    mirrorParts,
    areaSize,
    strokes,
    cleared: () => cleared,
  };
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
    /** Waits until fingers count again, unless told otherwise. */
    ack: (waitMs = 1_000) => {
      session.send({
        type: "HelloAck",
        seq: seq++,
        version: 0,
        maxRateHz: 240,
        contactTimeoutMs: 100,
        rangeTimeoutMs: 250,
      });
      vi.advanceTimersByTime(waitMs);
    },
  };
}

/** A contact that goes down and lifts on the switch of the page's own strokes. */
function tapSwitch(on: EventTarget, pointerType = "touch", types = ["pointerdown", "pointerup"], x = 10) {
  for (const type of types)
    on.dispatchEvent(Object.assign(new Event(type), { pointerType, pointerId: 9, clientX: x, clientY: 10 }));
}

const code = `#${btoa(String.fromCharCode(1, ...fromHex(QR_ID), ...QR_SECRET))
  .replace(/\+/g, "-")
  .replace(/\//g, "_")
  .replace(/=/g, "")}`;

/** A `localStorage` that outlives the page, with what it holds of the bar. */
function storageWith(bar?: string) {
  const items = new Map(bar === undefined ? [] : [["umbrapen.bar", bar]]);
  const storage = {
    getItem: (key: string) => items.get(key) ?? null,
    setItem: (key: string, value: string) => void items.set(key, value),
  };
  return { items, storage };
}

/** The page with a session that takes input. */
async function connectedPage(storage?: unknown) {
  const loaded = await loadPage(code, storage);
  const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
  const session = pair(loaded.sockets, encode);
  session.ack();
  let sessionId = 3;
  /** The connection goes, and the page's next one is answered. */
  const reconnect = () => {
    // Nothing hears it when the page has left this one already.
    loaded.sockets.at(-1)!.onclose!();
    const before = loaded.sockets.length;
    while (loaded.sockets.length === before) loaded.pass(100);
    const socket = loaded.sockets.at(-1)!;
    socket.onopen!();
    const agent = respond(socket.sent[0]!, new Uint8Array(32).fill(0x22), { sessionId: sessionId++ });
    socket.onmessage!({ data: agent.reply.slice().buffer });
    let seq = 0;
    const send = (message: Message) => socket.onmessage!({ data: agent.channel.seal(encode(message))!.slice().buffer });
    return {
      ack: () =>
        send({ type: "HelloAck", seq: seq++, version: 0, maxRateHz: 240, contactTimeoutMs: 100, rangeTimeoutMs: 250 }),
      ping: () => send({ type: "Ping", seq: seq++, sentUs: 1n }),
    };
  };
  /** How many presses of Undo and Redo the page has sent. */
  const tools = () => loaded.frames().filter((message) => (message as Message).type === "ToolEvent").length;
  return { ...loaded, session, reconnect, tools };
}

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

  it("shows the mirroring's figures only while its pictures come", async () => {
    const workers: { onmessage: (event: { data: unknown }) => void }[] = [];
    vi.stubGlobal(
      "Worker",
      class {
        onmessage = () => {};
        constructor() {
          workers.push(this);
        }
        postMessage() {}
      },
    );
    const { sockets, pass, mirrorParts } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    const list = mirrorParts["#mirror-readout"];
    session.ack();
    session.send({
      type: "MirrorOffer",
      seq: 90,
      mirroring: 7,
      agentKey: new Uint8Array(32),
      clientKey: new Uint8Array(32).fill(1),
    });
    pass(100);
    expect(list.hidden).toBe(true);

    const bitmap = { width: 64, height: 48, close: () => {} };
    workers[0]!.onmessage({ data: { type: "picture", bitmap, openMs: 3.21, decodeMs: 9 } });
    pass(100);
    expect(list.hidden).toBe(false);
    expect(mirrorParts["#mirror-pictures"].textContent).toBe("1");
    expect(mirrorParts["#mirror-open"].textContent).toBe("3.2");

    workers[0]!.onmessage({ data: { type: "ended" } });
    pass(100);
    expect(list.hidden).toBe(true);
  });

  it("stops at the Stop button, and draws ink with an edge only over a picture", async () => {
    const posted: { type: string }[] = [];
    const workers: { onmessage: (event: { data: unknown }) => void }[] = [];
    vi.stubGlobal(
      "Worker",
      class {
        onmessage = () => {};
        constructor() {
          workers.push(this);
        }
        postMessage(message: { type: string }) {
          posted.push(message);
        }
      },
    );
    const { sockets, pass, mirrorParts, pen, press, strokes, cleared } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    const stop = mirrorParts["#mirror-stop"];
    const stroke = () => {
      strokes.length = 0;
      pen("pointerdown", 10);
      pen("pointerup", 10);
      return [...strokes];
    };
    session.ack();
    pass(100);
    expect(stop.hidden).toBe(true);
    expect(stroke()).toEqual(["source-over"]);
    session.send({
      type: "MirrorOffer",
      seq: 90,
      mirroring: 7,
      agentKey: new Uint8Array(32),
      clientKey: new Uint8Array(32).fill(1),
    });
    const bitmap = { width: 64, height: 48, close: () => {} };
    const before = cleared();
    // Only the first picture takes the paper's ink away, not what is drawn over the pictures.
    workers[0]!.onmessage({ data: { type: "picture", bitmap, openMs: 3, decodeMs: 9 } });
    workers[0]!.onmessage({ data: { type: "picture", bitmap, openMs: 3, decodeMs: 9 } });
    expect(cleared()).toBe(before + 1);
    pass(1_000);

    expect(stop.hidden).toBe(false);
    tapSwitch(mirrorParts["#mirror-ink"]);
    expect(stroke()).toEqual(["source-over", "destination-over"]);
    pass(1_000);
    press("#bar-eraser");
    expect(stroke()).toEqual(["destination-out"]);
    // The connection stays: losing it would hold the next finger back.
    session.send({ type: "Ping", seq: 91, sentUs: 1n });

    stop.dispatchEvent(new Event("pointerup"));
    pass(100);
    expect(posted.at(-1)).toEqual({ type: "stop" });
    expect(cleared()).toBe(before + 2);
    expect(stop.hidden).toBe(true);
    pass(1_000);
    press("#bar-eraser");
    expect(stroke()).toEqual(["source-over"]);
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

describe("the bar on the page", () => {
  const flags = (frames: PenFrame[]) => frames.map((f) => f.real[0]!.flags);

  it("turns the eraser on and off, and takes lines away while it is on", async () => {
    const { pen, press, erasing, frames, strokes, pass } = await loadPage();
    press("#bar-eraser");
    expect(erasing()).toBe(true);
    pen("pointerdown", 10);
    pen("pointerup", 10);
    pass(100);
    expect(new Set(flags(frames()))).toEqual(new Set([16]));
    expect(strokes).toEqual(["destination-out"]);
    pass(500);
    press("#bar-eraser");
    expect(erasing()).toBe(false);
    pen("pointerdown", 20);
    expect(flags(frames()).at(-1)).toBe(0);
    expect(strokes.at(-1)).toBe("source-over");
  });

  it("ignores a finger while the Pencil touches and shortly after, not the Pencil", async () => {
    const { pen, press, erasing, pass } = await loadPage();
    pen("pointerdown", 10);
    press("#bar-eraser");
    expect(erasing()).toBe(false);
    pen("pointerup", 10);
    pass(400);
    press("#bar-eraser");
    expect(erasing()).toBe(false);
    press("#bar-eraser", "pen");
    expect(erasing()).toBe(true);
    // The Pencil's own press on the bar is a contact too.
    pass(500);
    press("#bar-eraser");
    expect(erasing()).toBe(false);
  });

  it("presses nothing when the pointer lifts somewhere else", async () => {
    const { point, erasing } = await loadPage();
    point("#bar-eraser", "pointerdown", "touch");
    point("#bar-eraser", "pointerup", "touch", 300);
    expect(erasing()).toBe(false);
  });

  it("never makes a stroke or a tap of a touch that began on the bar", async () => {
    const { point, pen, finger, frames, lines, sockets, pass } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    session.ack();
    session.skip();
    // The Pencil and a finger go down on the bar and slide on to the surface.
    point("#bar", "pointerdown", "pen", 10, 10, 1);
    pen("pointermove", 40);
    point("#bar", "pointerup", "pen", 10, 10, 1);
    pass(500);
    point("#bar", "pointerdown", "touch", 10, 10, 9);
    // Two fingers tap the surface meanwhile: the bar's finger is no part of that, so it neither adds to it nor spoils it.
    finger("pointerdown", 7);
    finger("pointerdown", 8);
    finger("pointermove", 9);
    finger("pointerup", 9);
    finger("pointerup", 7);
    finger("pointerup", 8);
    pass(200);
    expect([frames().filter((f) => f.type === "PenFrame"), lines]).toEqual([[], []]);
    const kinds = session.received().flatMap((r) => (r.ok && r.message.type === "ButtonEvent" ? [r.message.kind] : []));
    expect(kinds).toEqual([3]);
    // The next contact on the surface draws, whatever its pointer's number.
    pen("pointerdown", 20);
    pen("pointermove", 30);
    expect(lines).toHaveLength(2);
  });

  it("sends undo and redo as tool ids, once a press, for a finger and for the Pencil", async () => {
    const { point, press, pass, sockets } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    session.ack();
    session.skip();
    const tools = () => {
      const got = session.received().flatMap((r) => (r.ok && r.message.type === "ToolEvent" ? [r.message] : []));
      session.skip();
      return got;
    };
    point("#bar-undo", "pointerdown", "touch");
    pass(1_000);
    // Held: nothing yet, and nothing repeats.
    expect(tools()).toEqual([]);
    session.send({ type: "Ping", seq: 100, sentUs: 1n });
    const liftUs = BigInt(Math.round(performance.now() * 1000));
    point("#bar-undo", "pointerup", "touch");
    expect(tools()).toEqual([expect.objectContaining({ tool: 1, phase: 2, timeUs: liftUs })]);
    press("#bar-redo", "pen");
    expect(tools().map((e) => e.tool)).toEqual([2]);
  });

  it("sends no tool for a finger while the Pencil touches", async () => {
    const { pen, press, sockets } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    session.ack();
    session.skip();
    pen("pointerdown", 10);
    press("#bar-undo");
    expect(session.received().filter((r) => r.ok && r.message.type === "ToolEvent")).toEqual([]);
  });

  const buttons = [
    "#bar-grip",
    "#bar-eraser",
    "#bar-undo",
    "#bar-redo",
    "#bar-clear",
    "#bar-fold",
  ] as const;

  it.each([
    ["#bar-undo", "paused", 4],
    ["#bar-redo", "paused", 4],
    ["#bar-undo", "back soon", 6],
  ] as const)("has %s unavailable while the PC is %s", async (part, _name, reason) => {
    const { press, point, parts, pass, session, reconnect, tools } = await connectedPage();
    const state = () => [parts[part].attributes["aria-disabled"], parts[part].dataset["press"], tools()];
    press(part, "pen");
    expect(state()).toEqual(["false", "done", 1]);
    parts[part].dispatchEvent(new Event("animationend"));

    session.send({ type: "Bye", seq: 100, reason });
    // The Pencil, which no quiet time holds back.
    point(part, "pointerdown", "pen");
    expect(state()).toEqual(["true", undefined, 1]);
    point(part, "pointerup", "pen");
    parts[part].dispatchEvent(Object.assign(new Event("click"), { detail: 0 }));
    expect(state()).toEqual(["true", undefined, 1]);

    reconnect().ack();
    pass(1_000);
    press(part);
    expect(state()).toEqual(["false", "done", 2]);
  });

  it.each(["touch", "pen"])("forgets a press of a %s on Undo when the connection changes under it", async (type) => {
    const { point, parts, sockets, reconnect, tools } = await connectedPage();
    const lit = () => parts["#bar-undo"].dataset["press"];
    point("#bar-undo", "pointerdown", type);
    expect(lit()).toBe("down");
    sockets.at(-1)!.onclose!();
    expect(lit()).toBeUndefined();
    reconnect().ack();
    point("#bar-undo", "pointerup", type);
    expect([lit(), tools()]).toEqual([undefined, 0]);
  });

  it("counts no finger for a second after the connection is back, though a still Pencil sent nothing", async () => {
    const { point, press, twoFingerTap, pass, reconnect, tools, frames } = await connectedPage();
    const taps = () => frames().filter((message) => (message as Message).type === "ButtonEvent").length;
    point("#bar", "pointerdown", "pen", 10, 10, 5);
    reconnect().ack();
    pass(600);
    press("#bar-undo");
    twoFingerTap();
    pass(200);
    expect([tools(), taps()]).toEqual([0, 0]);
    pass(300);
    press("#bar-undo");
    twoFingerTap();
    pass(200);
    expect([tools(), taps()]).toEqual([1, 1]);
  });

  it.each(buttons)("lights %s while it is pressed", async (part) => {
    const { point, parts } = await connectedPage();
    point(part, "pointerdown", "touch");
    expect(parts[part].dataset["press"]).toBe("down");
    point(part, "pointerup", "touch");
    expect(parts[part].dataset["press"]).not.toBe("down");
  });

  it.each(["#bar-eraser", "#bar-undo", "#bar-redo", "#bar-clear", "#bar-fold"] as const)(
    "leaves %s glowing after a press that counted",
    async (part) => {
      const { press, parts, pass } = await connectedPage();
      press(part, "pen");
      expect(parts[part].dataset["press"]).toBe("done");
      // Gone when the glow is over, so that a click without a pointer glows again.
      parts[part].dispatchEvent(new Event("animationend"));
      expect(parts[part].dataset["press"]).toBeUndefined();
      // Less ignores a second tap.
      pass(400);
      const click = Object.assign(new Event("click"), { detail: 0 });
      Object.defineProperty(click, "timeStamp", { value: performance.now() });
      parts[part].dispatchEvent(click);
      expect(parts[part].dataset["press"]).toBe("done");
    },
  );

  it("doesn't light for a finger that is ignored because of the Pencil", async () => {
    const { point, pen, pass, parts } = await connectedPage();
    const lit = () => parts["#bar-undo"].dataset["press"];
    pen("pointerdown", 10);
    point("#bar-undo", "pointerdown", "touch");
    expect(lit()).toBeUndefined();
    pen("pointerup", 10);
    point("#bar-undo", "pointerdown", "touch");
    expect(lit()).toBeUndefined();
    // The control: the same finger once the palm's time is over.
    pass(600);
    point("#bar-undo", "pointerdown", "touch");
    expect(lit()).toBe("down");
  });

  it("goes out while the finger is off the button, and lights again when it is back", async () => {
    const { point, parts } = await connectedPage();
    const lit = () => parts["#bar-undo"].dataset["press"];
    point("#bar-undo", "pointerdown", "touch");
    point("#bar-undo", "pointermove", "touch", 300);
    expect(lit()).toBeUndefined();
    point("#bar-undo", "pointermove", "touch");
    expect(lit()).toBe("down");
    point("#bar-undo", "pointerup", "touch", 300);
    expect(lit()).toBeUndefined();
  });

  it.each(["pointercancel", "lostpointercapture"])("goes out, with no glow, at %s", async (type) => {
    const { point, parts } = await connectedPage();
    point("#bar-undo", "pointerdown", "touch");
    expect(parts["#bar-undo"].dataset["press"]).toBe("down");
    point("#bar-undo", type, "touch");
    expect(parts["#bar-undo"].dataset["press"]).toBeUndefined();
  });

  it.each(["pointercancel", "lostpointercapture"])("puts the grip out and the bar back at %s", async (type) => {
    const { point, parts } = await loadPage();
    const { left, top } = parts["#bar"].style;
    point("#bar-grip", "pointerdown", "touch", 0, 0);
    point("#bar-grip", "pointermove", "touch", 500, 0);
    expect(parts["#bar-grip"].dataset["press"]).toBe("down");
    expect(parts["#bar"].style["left"]).not.toBe(left);

    point("#bar-grip", type, "touch", 500, 0);

    expect(parts["#bar-grip"].dataset["press"]).toBeUndefined();
    expect(parts["#bar"].dataset["dragging"]).toBe("false");
    expect(parts["#bar"].style).toMatchObject({ left, top });
  });

  it("goes out when the Pencil takes over, and the Pencil's own press stays lit", async () => {
    const { point, pen, parts } = await connectedPage();
    point("#bar-undo", "pointerdown", "touch");
    point("#bar-grip", "pointerdown", "touch", 0, 0, 11);
    point("#bar-redo", "pointerdown", "pen", 10, 10, 2);
    point("#bar", "pointerdown", "pen", 10, 10, 2);
    const lit = () => [parts["#bar-undo"], parts["#bar-grip"], parts["#bar-redo"]].map((b) => b.dataset["press"]);
    expect(lit()).toEqual([undefined, undefined, "down"]);
    point("#bar-redo", "pointerup", "pen", 10, 10, 2);
    point("#bar-undo", "pointerup", "touch");
    expect(lit()).toEqual([undefined, undefined, "done"]);
    pen("pointerdown", 10);
  });

  it.each(["touch", "pen"])("puts every light of a %s out when the page is interrupted", async (type) => {
    const { point, parts, view } = await connectedPage();
    point("#bar-undo", "pointerdown", type);
    point("#bar-grip", "pointerdown", type, 0, 0, 11);
    expect([parts["#bar-undo"].dataset["press"], parts["#bar-grip"].dataset["press"]]).toEqual(["down", "down"]);
    view.dispatchEvent(new Event("blur"));
    expect([parts["#bar-undo"].dataset["press"], parts["#bar-grip"].dataset["press"]]).toEqual([undefined, undefined]);
    // The press and the drag are over: a late lift does nothing.
    point("#bar-undo", "pointerup", type);
    point("#bar-grip", "pointerup", type, 950, 0, 11);
    expect(parts["#bar-undo"].dataset["press"]).toBeUndefined();
    expect(parts["#bar"].dataset["edge"]).toBe("left");
  });

  it("doesn't let a key that is held on a button press it again", async () => {
    const { parts } = await loadPage();
    const held = (repeat: boolean) => {
      const event = Object.assign(new Event("keydown", { cancelable: true }), { repeat });
      parts["#bar-undo"].dispatchEvent(event);
      return event.defaultPrevented;
    };
    expect([held(false), held(true)]).toEqual([false, true]);
  });

  it("clears the lines on the iPad and sends nothing", async () => {
    const { press, cleared, frames } = await loadPage();
    const before = cleared();
    press("#bar-clear");
    expect(cleared()).toBe(before + 1);
    expect(frames()).toEqual([]);
  });

  it("folds and unfolds, keeping the eraser, undo and redo", async () => {
    const { press, parts, pass } = await loadPage();
    press("#bar-fold");
    pass(400);
    const kept = ["#bar-eraser", "#bar-undo", "#bar-redo"] as const;
    expect([parts["#bar-clear"].hidden, ...kept.map((part) => parts[part].hidden)]).toEqual([true, false, false, false]);
    expect(parts["#bar-fold"].attributes["aria-expanded"]).toBe("false");
    press("#bar-fold");
    expect(parts["#bar-clear"].hidden).toBe(false);
  });

  it("follows the grip and snaps to the nearest edge, also when storage throws", async () => {
    const broken = () => {
      throw new Error("SecurityError");
    };
    const { point, parts, page } = await loadPage("", { getItem: broken, setItem: broken });
    const { style, dataset } = parts["#bar"];
    expect(dataset["edge"]).toBe("left");
    point("#bar-grip", "pointerdown", "touch", 0, 0);
    point("#bar-grip", "pointermove", "touch", 400, 250);
    expect(style).toMatchObject({ left: "400px", top: "500px" });
    point("#bar-grip", "pointerup", "touch", 400, 250);
    expect(dataset["edge"]).toBe("bottom");
    expect(page.body.dataset["barEdge"]).toBe("bottom");
  });

  it("opens at the stored place and stores a new one", async () => {
    const { items, storage } = storageWith('{"edge":"left","along":0.5}');
    const { point, parts } = await loadPage("", storage);
    expect(parts["#bar"].style).toMatchObject({ left: "0px", top: "250px" });
    point("#bar-grip", "pointerdown", "pen", 0, 0);
    point("#bar-grip", "pointerup", "pen", 400, -250);
    expect(JSON.parse(items.get("umbrapen.bar")!).edge).toBe("top");
    expect(items.size).toBe(1);
  });

  it("puts the bar back when the Pencil touches during a finger's drag", async () => {
    const { point, pen, parts } = await loadPage();
    point("#bar-grip", "pointerdown", "touch", 0, 0);
    point("#bar-grip", "pointermove", "touch", 600, 0);
    pen("pointerdown", 10);
    point("#bar-grip", "pointermove", "touch", 700, 0);
    point("#bar-grip", "pointerup", "touch", 700, 0);
    expect(parts["#bar"].dataset["edge"]).toBe("left");
    expect(parts["#bar"].style["left"]).toBe("0px");
  });

  it("never presses or drags for a finger that was down when the Pencil touched, however late it lifts", async () => {
    const { point, pen, pass, erasing, parts } = await loadPage();
    point("#bar-eraser", "pointerdown", "touch");
    point("#bar-grip", "pointerdown", "touch", 0, 0, 11);
    pen("pointerdown", 10);
    pen("pointerup", 10);
    pass(600);
    point("#bar-grip", "pointermove", "touch", 600, 0, 11);
    point("#bar-grip", "pointerup", "touch", 600, 0, 11);
    point("#bar-eraser", "pointerup", "touch");
    expect(erasing()).toBe(false);
    expect([parts["#bar"].dataset["edge"], parts["#bar"].style["left"]]).toEqual(["left", "0px"]);
  });

  it.each(["pointerdown", "pointercancel"])("keeps the Pencil's press through a palm's %s on the same button", async (type) => {
    const { point, erasing } = await loadPage();
    point("#bar-eraser", "pointerdown", "pen", 10, 10, 2);
    point("#bar", "pointerdown", "pen", 10, 10, 2);
    point("#bar-eraser", type, "touch");
    point("#bar-eraser", "pointerup", "pen", 10, 10, 2);
    expect(erasing()).toBe(true);
  });

  it("lets the Pencil take the grip from a resting finger", async () => {
    const { point, parts } = await loadPage();
    point("#bar-grip", "pointerdown", "touch", 0, 0, 11);
    point("#bar-grip", "pointerdown", "pen", 0, 0, 2);
    point("#bar", "pointerdown", "pen", 0, 0, 2);
    point("#bar-grip", "pointerup", "pen", 950, 0, 2);
    expect(parts["#bar"].dataset["edge"]).toBe("right");
  });

  it.each(["pointerup", "pointercancel"])(
    "takes a Pencil on the bar, until its %s, as the Pencil touching",
    async (end) => {
      const { point, press, erasing, pass } = await loadPage();
      point("#bar-eraser", "pointerdown", "touch");
      point("#bar", "pointerdown", "pen", 10, 10, 2);
      press("#bar-eraser");
      expect(erasing()).toBe(false);
      point("#bar", end, "pen", 10, 10, 2);
      pass(400);
      press("#bar-eraser");
      expect(erasing()).toBe(false);
      pass(200);
      press("#bar-eraser");
      expect(erasing()).toBe(true);
    },
  );

  it("counts no tap while the Pencil is on the bar, or shortly after", async () => {
    const { point, twoFingerTap, sockets, pass } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    session.ack();
    session.skip();
    const taps = () => {
      const got = session.received().filter((r) => r.ok && r.message.type === "ButtonEvent");
      session.skip();
      return got.length;
    };
    point("#bar", "pointerdown", "pen", 10, 10, 2);
    twoFingerTap();
    pass(200);
    expect(taps()).toBe(0);
    point("#bar", "pointerup", "pen", 10, 10, 2);
    twoFingerTap();
    pass(200);
    expect(taps()).toBe(0);
    pass(500);
    twoFingerTap();
    pass(200);
    expect(taps()).toBe(1);
  });

  it("ends a stroke whose end was lost when the Pencil touches the bar", async () => {
    const { point, pen, phases, pass } = await loadPage();
    pen("pointerdown", 10);
    point("#bar", "pointerdown", "pen", 10, 10, 2);
    expect(phases()).toEqual([Down, Cancel]);
    pass(500);
    expect(phases()).toEqual([Down, Cancel, Cancel, Cancel]);
  });

  it("puts the bar at its place again when the screen changes", async () => {
    const { parts, areaSize, view } = await loadPage("", storageWith('{"edge":"right","along":0.5}').storage);
    Object.assign(areaSize, { width: 700, height: 1000 });
    view.dispatchEvent(new Event("resize"));
    expect(parts["#bar"].style).toMatchObject({ left: "650px", top: "400px" });
  });

  it.each([
    ["off after a pause, also when it was pressed during it", 4, false],
    ["on when a lost connection comes back by itself", undefined, true],
  ])("leaves the eraser %s", async (_name, byeReason, isOn) => {
    const { press, erasing, sockets, line, pass } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    pair(sockets, encode).ack();
    sockets.at(-1)!.onclose!();
    let sessionId = 3;
    /** The page connects again by itself, and the PC sends this. */
    const reconnect = (message: Message) => {
      const before = sockets.length;
      while (sockets.length === before) pass(100);
      const socket = sockets.at(-1)!;
      socket.onopen!();
      const agent = respond(socket.sent[0]!, new Uint8Array(32).fill(0x22), { sessionId: sessionId++ });
      socket.onmessage!({ data: agent.reply.slice().buffer });
      socket.onmessage!({ data: agent.channel.seal(encode(message))!.slice().buffer });
    };
    if (byeReason !== undefined) {
      reconnect({ type: "Bye", seq: 0, reason: byeReason });
      expect(line.dataset["status"]).toBe("paused");
    }
    // The Pencil: a finger is held back right after the connection changed.
    press("#bar-eraser", "pen");
    expect(erasing()).toBe(true);
    reconnect({ type: "HelloAck", seq: 0, version: 0, maxRateHz: 240, contactTimeoutMs: 100, rangeTimeoutMs: 250 });
    expect(line.dataset["status"]).toBe("connected");
    expect(erasing()).toBe(isOn);
  });

  it("turns the eraser off at a pause, not when the connection is lost", async () => {
    const { press, erasing, sockets, line, pass } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const first = pair(sockets, encode);
    first.ack();
    press("#bar-eraser");
    sockets.at(-1)!.onclose!();
    expect(line.dataset["status"]).toBe("lost");
    expect(erasing()).toBe(true);
    // It comes back by itself, and the PC then says that it is paused.
    pass(2_000);
    const socket = sockets.at(-1)!;
    socket.onopen!();
    const agent = respond(socket.sent[0]!, new Uint8Array(32).fill(0x22), { sessionId: 3 });
    socket.onmessage!({ data: agent.reply.slice().buffer });
    const bye = encode({ type: "Bye", seq: 0, reason: 4 });
    socket.onmessage!({ data: agent.channel.seal(bye)!.slice().buffer });
    expect(line.dataset["status"]).toBe("paused");
    expect(erasing()).toBe(false);
  });
});

describe("the bar's place and its button Less", () => {
  type Page = Awaited<ReturnType<typeof loadPage>>;
  /** How long the second tap of a double tap is ignored, and the bar waits before it folds. */
  const WAIT_MS = 400;
  /** One step of the page's timer. */
  const STEP_MS = 4;
  const said = ({ parts }: Page) => parts["#bar-fold"].textContent;
  /** Its edge, and its corner in whole pixels: a height kept as a fraction isn't exact. */
  const at = ({ parts }: Page) => {
    const { left, top } = parts["#bar"].style;
    return [parts["#bar"].dataset["edge"], ...[left, top].map((length) => `${Math.round(parseFloat(length!))}px`)];
  };
  const click = ({ parts }: Page) => {
    const event = Object.assign(new Event("click"), { detail: 0 });
    Object.defineProperty(event, "timeStamp", { value: performance.now() });
    parts["#bar-fold"].dispatchEvent(event);
  };
  const dragBy = ({ point }: Page, x: number, y: number) => {
    point("#bar-grip", "pointerdown", "pen", 0, 0);
    point("#bar-grip", "pointerup", "pen", x, y);
  };
  /** The page is opened again with the same storage. */
  const reload = (storage: unknown) => {
    vi.resetModules();
    return loadPage("", storage);
  };

  it("starts on the left, in the middle, and stores nothing by itself", async () => {
    const { items, storage } = storageWith();
    const page = await loadPage("", storage);
    expect(at(page)).toEqual(["left", "0px", "250px"]);
    expect(items.size).toBe(0);
  });

  it("is the same before the script runs", () => {
    const html = readFileSync(new URL("../index.html", import.meta.url), "utf-8") as string;
    expect(/<div id="bar"[^>]*>/.exec(html)![0]).toContain('data-edge="left"');
    expect(/<button[^>]*id="bar-fold"[^>]*>/.exec(html)![0]).toContain('aria-controls="bar-clear"');
    expect(html).not.toContain("bar-hand");
  });

  it.each([
    ["finger", (page: Page) => page.press("#bar-fold", "touch")],
    ["Pencil", (page: Page) => page.press("#bar-fold", "pen")],
    ["screen reader", click],
  ] as const)("says More at once, waits for a second tap of the %s, and only then folds", async (_name, tap) => {
    const page = await loadPage();
    const clear = page.parts["#bar-clear"];
    tap(page);
    expect([said(page), clear.hidden]).toEqual(["More", false]);
    page.pass(WAIT_MS - STEP_MS);
    tap(page);
    expect([said(page), clear.hidden]).toEqual(["More", false]);
    page.pass(STEP_MS);
    expect([said(page), clear.hidden]).toEqual(["More", true]);
    // The Pencil's own press doesn't hold itself back, and the second tap began no wait of its own.
    tap(page);
    expect(said(page)).toBe("Less");
  });

  it("ignores a press that begins in the wait and lifts after it", async () => {
    const page = await loadPage();
    page.press("#bar-fold");
    page.pass(WAIT_MS - STEP_MS);
    page.point("#bar-fold", "pointerdown", "touch");
    page.pass(100);
    page.point("#bar-fold", "pointerup", "touch");
    expect(said(page)).toBe("More");
  });

  it("keeps a dragged bar's place through a reload, and through a turn", async () => {
    const { storage } = storageWith();
    dragBy(await loadPage("", storage), 950, 150);
    const again = await reload(storage);
    expect(at(again)).toEqual(["right", "950px", "400px"]);
    Object.assign(again.areaSize, { width: 700, height: 1000 });
    again.view.dispatchEvent(new Event("resize"));
    expect(at(again)).toEqual(["right", "650px", "614px"]);
  });

  it.each(["{", "7", '{"edge":"middle","along":9}'])(
    "starts on the left when %s is stored, and can then be dragged",
    async (rubbish) => {
      const { storage } = storageWith(rubbish);
      const page = await loadPage("", storage);
      expect(at(page)).toEqual(["left", "0px", "250px"]);
      dragBy(page, 950, 150);
      expect(at(await reload(storage))).toEqual(["right", "950px", "400px"]);
    },
  );

  it("neither draws, taps nor sends when the Pencil folds it", async () => {
    const page = await connectedPage();
    const before = [page.lines.length, page.cleared()];
    page.session.skip();
    page.press("#bar-fold", "pen");
    expect(said(page)).toBe("More");
    // The Pencil slides on over the surface, where the button was.
    page.point("#bar-fold", "pointerdown", "pen");
    page.pen("pointermove", 90, 9);
    page.pass(300);
    page.point("#bar-fold", "pointerup", "pen", 300);
    page.pass(700);
    expect(said(page)).toBe("More");
    expect([page.lines.length, page.cleared()]).toEqual(before);
    const kinds = page.session.received().flatMap((r) => (r.ok ? [r.message.type] : []));
    expect(kinds.filter((kind) => ["PenFrame", "ButtonEvent", "ToolEvent"].includes(kind))).toEqual([]);
  });

  it("is no part of a tap beside a finger that is on it, and doesn't spoil that tap", async () => {
    const page = await connectedPage();
    page.session.skip();
    page.point("#bar-fold", "pointerdown", "touch");
    page.finger("pointermove", 9, 40);
    page.finger("pointermove", 9, 90);
    page.finger("pointerdown", 7);
    page.finger("pointerdown", 8);
    page.finger("pointermove", 9, 40);
    page.pass(80);
    page.finger("pointerup", 7);
    page.finger("pointerup", 8);
    page.pass(200);
    page.point("#bar-fold", "pointerup", "touch", 300);
    page.pass(700);
    const messages = page.session.received().flatMap((r) => (r.ok ? [r.message] : []));
    expect(messages.flatMap((m) => (m.type === "ButtonEvent" ? [m.kind] : []))).toEqual([3]);
    expect(messages.filter((m) => m.type === "PenFrame" || m.type === "ToolEvent")).toEqual([]);
  });

  it("isn't folded by a finger while the Pencil touches or shortly after", async () => {
    const page = await loadPage();
    page.pen("pointerdown", 10);
    page.press("#bar-fold");
    page.pen("pointerup", 10);
    page.pass(400);
    page.press("#bar-fold");
    expect(said(page)).not.toBe("More");
    page.pass(200);
    page.press("#bar-fold");
    expect(said(page)).toBe("More");
  });

  it("stays where it was dragged through a reconnect, and fingers wait a second as before", async () => {
    const page = await connectedPage();
    dragBy(page, 0, 100);
    const place = ["left", "0px", "350px"];
    page.reconnect().ack();
    expect(at(page)).toEqual(place);
    page.pass(900);
    page.press("#bar-fold");
    expect(said(page)).not.toBe("More");
    page.pass(200);
    page.press("#bar-fold");
    expect([said(page), at(page)]).toEqual(["More", place]);
  });
});

describe("a second tap on More", () => {
  const WAIT_MS = 400;
  type Page = Awaited<ReturnType<typeof connectedPage>>;
  /** Lays a button of the bar at this height, 50 px high. */
  const lay = ({ parts }: Page, part: "#bar-undo" | "#bar-clear" | "#bar-fold", top: number) => {
    parts[part].getBoundingClientRect = () => ({ left: 0, top, width: 50, height: 50 });
  };
  const tap = (page: Page, part: "#bar-undo" | "#bar-clear" | "#bar-fold", type = "touch") => {
    const y = parseInt(String(page.parts[part].getBoundingClientRect().top)) + 10;
    page.point(part, "pointerdown", type, 10, y);
    page.point(part, "pointerup", type, 10, y);
  };
  /** Unfolds a bar whose More was at 200 px. Clear lines then lies just below. */
  const unfolded = async (undoTop: number) => {
    const page = await connectedPage();
    tap(page, "#bar-fold");
    lay(page, "#bar-fold", 200);
    page.pass(1_000);
    tap(page, "#bar-fold");
    expect(page.parts["#bar-clear"].hidden).toBe(false);
    lay(page, "#bar-undo", undoTop);
    lay(page, "#bar-clear", 254);
    lay(page, "#bar-fold", 308);
    return page;
  };

  it.each(["touch", "pen"])("by a %s doesn't press Clear lines until 400 ms are over", async (type) => {
    const page = await unfolded(100);
    const cleared = page.cleared();
    tap(page, "#bar-clear", type);
    page.pass(WAIT_MS - 1);
    tap(page, "#bar-clear", type);
    expect(page.cleared()).toBe(cleared);
    page.pass(1);
    tap(page, "#bar-clear", type);
    expect(page.cleared()).toBe(cleared + 1);
  });

  it.each([
    ["doesn't press Undo when that lies there now", 170, 0],
    ["leaves Undo as quick as it was when that lies elsewhere", 100, 1],
    ["leaves Undo as quick when that only touches the place", 150, 1],
  ])("%s", async (_name, undoTop, presses) => {
    const page = await unfolded(undoTop);
    page.pass(WAIT_MS - 1);
    tap(page, "#bar-undo");
    expect(page.tools()).toBe(presses);
    page.pass(1);
    tap(page, "#bar-undo");
    expect(page.tools()).toBe(presses + 1);
  });

  it("doesn't fold the bar again when the button stays in its place, and folding holds nothing back", async () => {
    const page = await unfolded(100);
    lay(page, "#bar-fold", 200);
    tap(page, "#bar-fold");
    expect(page.parts["#bar-clear"].hidden).toBe(false);
    page.pass(WAIT_MS);
    tap(page, "#bar-fold");
    lay(page, "#bar-undo", 200);
    tap(page, "#bar-undo");
    expect(page.tools()).toBe(1);
    page.pass(WAIT_MS);
    expect(page.parts["#bar-clear"].hidden).toBe(true);
  });
});

describe("a second tap on Less", () => {
  const WAIT_MS = 400;
  const STEP_MS = 4;
  type Page = Awaited<ReturnType<typeof loadPage>>;
  /** A page whose bar is 200 px high when open and 100 when folded. */
  const opened = async () => {
    const page = await connectedPage();
    const { "#bar": bar, "#bar-clear": clear } = page.parts;
    bar.getBoundingClientRect = () => ({ left: 0, top: 0, width: 50, height: clear.hidden ? 100 : 200 });
    return page;
  };
  const label = ({ parts }: Page) => [parts["#bar-fold"].textContent, parts["#bar-fold"].attributes["aria-expanded"]];
  const shown = ({ parts }: Page) => [parts["#bar-clear"].hidden, parts["#bar"].dataset["edge"], parts["#bar"].style["top"]];
  const OPEN = [false, "left", "250px"];
  const FOLDED = [true, "left", "300px"];

  it.each(["touch", "pen"])("by a %s does nothing on a bar that keeps its size until 400 ms are over", async (type) => {
    const page = await opened();
    page.press("#bar-fold", type);
    expect([label(page), shown(page)]).toEqual([["More", "false"], OPEN]);
    page.pass(WAIT_MS - STEP_MS);
    page.press("#bar-fold", type);
    expect([label(page), shown(page)]).toEqual([["More", "false"], OPEN]);
    page.pass(STEP_MS);
    expect([label(page), shown(page)]).toEqual([["More", "false"], FOLDED]);
    // The button works again, and opens at once.
    page.press("#bar-fold", type);
    expect([label(page), shown(page)]).toEqual([["Less", "true"], OPEN]);
  });

  it("doesn't undo a turn or a reconnect in the wait", async () => {
    const page = await opened();
    page.press("#bar-fold");
    Object.assign(page.areaSize, { width: 700, height: 1000 });
    page.view.dispatchEvent(new Event("resize"));
    expect(shown(page)).toEqual([false, "left", "400px"]);
    page.reconnect().ack();
    page.pass(WAIT_MS);
    expect(shown(page)).toEqual([true, "left", "450px"]);
  });

  it("folds a bar that is dragged in the wait where it was dropped, and never under the hand that drags", async () => {
    const page = await opened();
    page.press("#bar-fold");
    page.point("#bar-grip", "pointerdown", "touch", 0, 0, 11);
    page.point("#bar-grip", "pointermove", "touch", 900, 100, 11);
    page.pass(WAIT_MS);
    expect([page.parts["#bar"].style["left"], page.parts["#bar"].style["top"]]).toEqual(["900px", "350px"]);
    page.point("#bar-grip", "pointerup", "touch", 900, 100, 11);
    expect(shown(page).slice(0, 2)).toEqual([true, "right"]);

    page.press("#bar-fold");
    page.pass(WAIT_MS);
    page.press("#bar-fold");
    page.point("#bar-grip", "pointerdown", "touch", 0, 0, 11);
    page.point("#bar-grip", "pointerup", "touch", -900, 0, 11);
    expect(shown(page).slice(0, 2)).toEqual([false, "left"]);
    page.pass(WAIT_MS);
    expect(shown(page).slice(0, 2)).toEqual([true, "left"]);
  });
});

describe("the page's own strokes over the pictures", () => {
  async function mirrored() {
    const workers: { onmessage: (event: { data: unknown }) => void }[] = [];
    vi.stubGlobal(
      "Worker",
      class {
        onmessage = () => {};
        constructor() {
          workers.push(this);
        }
        postMessage(message: unknown) {
          posted.push(message);
        }
      },
    );
    /** What the page told its workers. */
    const posted: unknown[] = [];
    const loaded = await connectedPage();
    const { session } = loaded;
    let mirroring = 7;
    const startPictures = () => {
      const keys = { agentKey: new Uint8Array(32), clientKey: new Uint8Array(32).fill(1) };
      session.send({ type: "MirrorOffer", seq: 90 + mirroring, mirroring: mirroring++, ...keys });
      const bitmap = { width: 64, height: 48, close: () => {} };
      workers.at(-1)!.onmessage({ data: { type: "picture", bitmap, openMs: 3, decodeMs: 9 } });
      loaded.pass(100);
    };
    const endPictures = () => {
      workers.at(-1)!.onmessage({ data: { type: "ended" } });
      loaded.pass(100);
    };
    const pausePictures = () => {
      workers.at(-1)!.onmessage({ data: { type: "paused" } });
      loaded.pass(100);
    };
    /** The kinds of the MirrorSignals sent since the last call: 1 is a touch, 2 a stop. */
    let looked = 0;
    const signals = () => {
      const messages = loaded.frames().slice(looked) as Message[];
      looked += messages.length;
      return messages.flatMap((m) => (m.type === "MirrorSignal" ? [m.kind] : []));
    };
    const toggle = loaded.mirrorParts["#mirror-ink"];
    /** Whether a new stroke appears on the page. */
    const stroke = () => {
      loaded.strokes.length = 0;
      loaded.pen("pointerdown", 10);
      loaded.pen("pointermove", 20);
      loaded.pen("pointerup", 20);
      return loaded.strokes.length > 0;
    };
    const ping = (seq: number) => session.send({ type: "Ping", seq, sentUs: 5n });
    const captured: number[] = [];
    for (const part of ["#mirror-ink", "#mirror-stop", "#mirror-paused"] as const)
      Object.assign(loaded.mirrorParts[part], { setPointerCapture: (id: number) => void captured.push(id) });
    /** A pointer event at a control. The fake elements don't bubble, so the page is told after it. */
    type Control = "#mirror-ink" | "#mirror-stop" | "#mirror-paused";
    const contact = (part: Control, type: string, pointerType: string, buttons = 1) => {
      for (const target of [loaded.mirrorParts[part], loaded.page]) {
        const fields = { pointerType, pointerId: 9, clientX: 10, clientY: 10, buttons };
        const event = Object.assign(new Event(type), fields);
        Object.defineProperty(event, "timeStamp", { value: performance.now() });
        target.dispatchEvent(event);
      }
    };
    const offer = () => {
      const keys = { agentKey: new Uint8Array(32), clientKey: new Uint8Array(32).fill(1) };
      session.send({ type: "MirrorOffer", seq: 90 + mirroring, mirroring: mirroring++, ...keys });
    };
    const bye = (reason: number) => session.send({ type: "Bye", seq: 90 + mirroring, reason });
    const started = () => workers.length;
    return {
      ...loaded, toggle, stroke, startPictures, endPictures, pausePictures, signals, offer, started, ping, contact,
      captured, posted, bye,
    };
  }

  describe("while the PC pauses them", () => {
    const paused = async () => {
      const t = await mirrored();
      const overlay = t.mirrorParts["#mirror-paused"];
      t.startPictures();
      return { ...t, isDark: () => overlay.dataset["shown"] === "true" };
    };
    const input = (t: Awaited<ReturnType<typeof paused>>) =>
      (t.frames() as Message[]).filter((m) => ["PenFrame", "ButtonEvent", "ToolEvent", "WantedView"].includes(m.type));

    it("show that the page is dark, with Stop still there, until the next picture", async () => {
      const t = await paused();
      expect(t.isDark()).toBe(false);

      t.pausePictures();
      expect(t.isDark()).toBe(true);
      expect(t.mirrorParts["#mirror-stop"].hidden).toBe(false);

      t.startPictures();
      expect(t.isDark()).toBe(false);
      t.pausePictures();
      t.endPictures();
      expect(t.isDark()).toBe(false);
    });

    it.each(["pen", "touch"] as const)("send a %s that wakes them as a touch, and as nothing else", async (type) => {
      const t = await paused();
      t.pausePictures();
      t.signals();

      t.contact("#mirror-paused", "pointerdown", type);
      expect(t.signals()).toEqual([1]);
      // The picture comes while the contact is still there, so the surface gets what follows.
      t.startPictures();
      if (type === "pen") t.pen("pointermove", 20, 9);
      else t.finger("pointermove", 9);
      t.pass(80);
      t.contact("#mirror-paused", "pointerup", type);
      if (type === "pen") t.pen("pointerup", 20, 9);
      else t.finger("pointerup", 9);
      t.pass(1_000);

      expect(input(t)).toEqual([]);
      expect(t.signals()).toEqual([]);
      // The next one counts.
      t.stroke();
      expect(input(t).length).toBeGreaterThan(0);
    });

    it("keep a stroke that began while a picture showed", async () => {
      const t = await paused();
      t.pen("pointerdown", 10);
      t.pausePictures();
      const before = input(t).length;

      t.pen("pointermove", 20);

      expect(input(t).length).toBeGreaterThan(before);
    });
  });

  it("tell the PC of each touch, by pen or finger, wherever it is but on Stop, and only while mirrored", async () => {
    const t = await mirrored();
    t.finger("pointerdown", 7);
    t.finger("pointerup", 7);
    t.stroke();
    expect(t.signals()).toEqual([]);

    t.startPictures();
    t.finger("pointerdown", 7);
    t.finger("pointermove", 7);
    t.finger("pointerup", 7);
    expect(t.signals()).toEqual([1]);
    t.stroke();
    expect(t.signals()).toEqual([1]);
    t.pen("pointermove", 30, 1, true, { buttons: 0, pressure: 0 });
    expect(t.signals()).toEqual([]);
    t.press("#bar-clear");
    expect(t.signals()).toEqual([1]);
    t.contact("#mirror-ink", "pointerdown", "touch");
    expect(t.signals()).toEqual([1]);
    t.contact("#mirror-stop", "pointerdown", "touch");
    expect(t.signals()).toEqual([]);
  });

  describe("when the page is hidden and shows again", () => {
    async function hidden(isPaused = false) {
      const t = await mirrored();
      t.startPictures();
      if (isPaused) t.pausePictures();
      t.signals();
      let wiped = 0;
      const context = { drawImage: () => {}, clearRect: () => void wiped++ };
      Object.assign(t.mirrorParts["#mirror"], { getContext: () => context });
      const see = (visibility: string) => {
        t.page.visibilityState = visibility;
        t.page.dispatchEvent(new Event("visibilitychange"));
      };
      return { ...t, see, wiped: () => wiped };
    }

    it.each([false, true])("wipe the picture at once and close, but don't tell the PC to stop (paused: %s)", async (isPaused) => {
      const t = await hidden(isPaused);

      t.see("hidden");

      expect(t.wiped()).toBe(1);
      expect(t.posted.at(-1)).toEqual({ type: "stop" });
      expect(t.signals()).toEqual([]);
    });

    it("come back with the offer that came meanwhile, and without a touch", async () => {
      const t = await hidden();
      t.see("hidden");
      const started = t.started();
      t.offer();
      t.pass(1_000);
      expect(t.started()).toBe(started);

      t.see("visible");

      expect(t.started()).toBe(started + 1);
      expect(t.signals()).toEqual([]);
    });

    it("come back with the next offer when the one that came meanwhile is over", async () => {
      const t = await hidden();
      t.see("hidden");
      t.offer();
      t.see("visible");
      const started = t.started();

      t.endPictures();
      t.offer();

      expect(t.started()).toBe(started + 1);
    });

    it("keep no keys of an offer that ran out while the page stayed hidden", async () => {
      const t = await hidden();
      t.see("hidden");
      const slice = vi.spyOn(Uint8Array.prototype, "slice");
      t.offer();
      const isKey = (made: Uint8Array) => made.length === 32 && made.every((byte) => byte === 1);
      const kept = slice.mock.results.map((result) => result.value as Uint8Array).filter(isKey).at(-1)!;
      slice.mockRestore();

      // The session goes on: losing it would wipe them too.
      for (let seq = 300; seq < 305; seq++) {
        t.pass(1_980);
        t.ping(seq);
      }
      expect(isKey(kept)).toBe(true);
      t.pass(200);

      expect(isKey(kept)).toBe(false);
    });

    it("drop the offer of a session that was lost meanwhile", async () => {
      const t = await hidden();
      t.see("hidden");
      const started = t.started();
      t.offer();
      t.sockets.at(-1)!.onclose!();

      t.see("visible");

      expect(t.started()).toBe(started);
    });

    it("can still be stopped for good", async () => {
      const t = await hidden();
      t.see("hidden");
      t.see("visible");
      t.startPictures();
      expect(t.signals()).toEqual([]);

      t.contact("#mirror-stop", "pointerup", "touch");

      expect(t.signals()).toEqual([2]);
    });
  });

  describe("that went, but may still go on at the PC", () => {
    const stopOf = (t: Awaited<ReturnType<typeof mirrored>>) => t.mirrorParts["#mirror-stop"];
    const see = (t: Awaited<ReturnType<typeof mirrored>>, visibility: string) => {
      t.page.visibilityState = visibility;
      t.page.dispatchEvent(new Event("visibilitychange"));
    };
    const ways = {
      "a hidden page": (t: Awaited<ReturnType<typeof mirrored>>) => {
        see(t, "hidden");
        see(t, "visible");
      },
      "a lost picture connection": (t: Awaited<ReturnType<typeof mirrored>>) => t.endPictures(),
      "a lost session": (t: Awaited<ReturnType<typeof mirrored>>) => t.sockets.at(-1)!.onclose!(),
    };

    it.each(Object.keys(ways) as (keyof typeof ways)[])("keep Stop for 65 s after %s", async (way) => {
      const t = await mirrored();
      t.startPictures();

      ways[way](t);
      t.pass(100);
      expect(stopOf(t).hidden).toBe(false);
      t.pass(64_700);
      expect(stopOf(t).hidden).toBe(false);
      t.pass(300);
      expect(stopOf(t).hidden).toBe(true);
    });

    it("can be stopped meanwhile: the PC is told at once, and Stop goes", async () => {
      const t = await mirrored();
      t.startPictures();
      ways["a hidden page"](t);
      t.pass(100);
      t.signals();
      expect(stopOf(t).hidden).toBe(false);

      t.contact("#mirror-stop", "pointerdown", "touch");
      t.contact("#mirror-stop", "pointerup", "touch");
      t.pass(100);

      expect(t.signals()).toEqual([2]);
      expect(stopOf(t).hidden).toBe(true);
    });

    it("can be stopped without a connection: the PC is told with the next one", async () => {
      const t = await mirrored();
      t.startPictures();
      ways["a lost session"](t);
      t.pass(100);
      t.signals();
      expect(stopOf(t).hidden).toBe(false);

      t.contact("#mirror-stop", "pointerup", "touch");
      expect(t.signals()).toEqual([]);

      t.reconnect().ack();
      t.pass(100);
      expect(t.signals()).toEqual([2]);
      expect(stopOf(t).hidden).toBe(true);
    });

    it("wipe an offer that waits when they are stopped", async () => {
      const t = await mirrored();
      t.startPictures();
      see(t, "hidden");
      const started = t.started();
      t.offer();

      t.contact("#mirror-stop", "pointerup", "touch");
      see(t, "visible");

      expect(t.started()).toBe(started);
    });

    it("don't keep Stop when the PC ended the session, as when it is paused", async () => {
      const t = await mirrored();
      t.startPictures();

      t.bye(4);
      t.pass(100);

      expect(stopOf(t).hidden).toBe(true);
    });

    it("don't show Stop when no picture ever came", async () => {
      const t = await mirrored();
      t.offer();
      t.endPictures();

      expect(stopOf(t).hidden).toBe(true);
    });
  });

  it.each(["Stop", "Stop while paused"])("tell the PC that %s ends it for good", async (how) => {
    const t = await mirrored();
    t.startPictures();
    if (how === "Stop while paused") t.pausePictures();
    t.signals();

    t.contact("#mirror-stop", "pointerup", "touch");
    t.mirrorParts["#mirror-stop"].dispatchEvent(new Event("click"));

    expect(t.signals()).toEqual([2]);
    // An offer that the PC sent before it heard of it.
    const started = t.started();
    t.offer();
    expect(t.started()).toBe(started);
    t.ping(300);
    t.pass(2_000);
    t.offer();
    expect(t.started()).toBe(started + 1);
  });

  it("tell a stop again to the next connection", async () => {
    const t = await connectedPage();
    const stop = t.mirrorParts["#mirror-stop"];
    vi.stubGlobal("Worker", class { postMessage() {} });
    const keys = { agentKey: new Uint8Array(32), clientKey: new Uint8Array(32).fill(1) };
    t.session.send({ type: "MirrorOffer", seq: 90, mirroring: 7, ...keys });
    stop.dispatchEvent(new Event("pointerup"));
    const stops = () => (t.frames() as Message[]).filter((m) => m.type === "MirrorSignal" && m.kind === 2).length;
    expect(stops()).toBe(1);

    t.reconnect().ack();

    expect(stops()).toBe(2);
  });

  it("aren't drawn while pictures show, and the switch shows only then", async () => {
    const t = await mirrored();
    expect(t.toggle.hidden).toBe(true);
    expect(t.stroke()).toBe(true);

    t.startPictures();
    expect(t.toggle.hidden).toBe(false);
    expect(t.stroke()).toBe(false);

    t.endPictures();
    expect(t.toggle.hidden).toBe(true);
    expect(t.stroke()).toBe(true);
  });

  it("send the PC the same whether they are shown or not", async () => {
    const t = await mirrored();
    t.startPictures();
    let pingSeq = 200;
    const run = () => {
      t.pass(1_000);
      // Each run begins with a PC that was just heard from.
      t.ping(pingSeq++);
      const before = t.frames().length;
      t.stroke();
      t.press("#bar-eraser", "pen");
      t.stroke();
      t.press("#bar-eraser", "pen");
      t.press("#bar-undo", "pen");
      t.pass(1_000);
      t.twoFingerTap();
      t.pass(500);
      return t
        .frames()
        .slice(before)
        .flatMap((message): unknown[] => {
          if (message.type === "PenFrame")
            return message.real.map(({ phase, x, y, pressure, flags }) => [phase, x, y, pressure, flags]);
          const type = (message as Message).type;
          return type === "Ping" || type === "Pong" || type === "Diagnostics" ? [] : [type];
        });
    };

    const hidden = run();
    expect(t.strokes).toEqual([]);
    tapSwitch(t.toggle);
    const shown = run();

    expect(t.strokes.length).toBeGreaterThan(0);
    expect(hidden.length).toBeGreaterThan(6);
    expect(shown).toEqual(hidden);
  });

  it("are turned on and off at once in the middle of a stroke, and what was drawn goes", async () => {
    const t = await mirrored();
    t.startPictures();
    t.strokes.length = 0;
    t.pen("pointerdown", 10);
    t.pen("pointermove", 20);
    expect(t.strokes).toEqual([]);
    const cleared = t.cleared();

    tapSwitch(t.toggle);
    expect(t.toggle.attributes["aria-pressed"]).toBe("true");
    expect(t.cleared()).toBe(cleared);
    t.lines.length = 0;
    t.pen("pointermove", 30);
    // From the last point on: what came before isn't drawn afterwards.
    expect(t.lines).toEqual([{ from: 20, to: 30 }]);

    tapSwitch(t.toggle);
    expect(t.toggle.attributes["aria-pressed"]).toBe("false");
    expect(t.cleared()).toBe(cleared + 1);
    t.strokes.length = 0;
    t.pen("pointermove", 40);
    expect(t.strokes).toEqual([]);
  });

  it("stay as chosen in a second mirroring, and the ink still goes when pictures come and end", async () => {
    const t = await mirrored();
    t.startPictures();
    tapSwitch(t.toggle);
    let cleared = t.cleared();
    t.endPictures();
    expect(t.cleared()).toBe(++cleared);

    t.startPictures();
    expect(t.cleared()).toBe(++cleared);
    expect(t.toggle.attributes["aria-pressed"]).toBe("true");
    expect(t.stroke()).toBe(true);

    tapSwitch(t.toggle);
    t.endPictures();
    expect(t.stroke()).toBe(true);
    t.startPictures();
    expect(t.stroke()).toBe(false);
  });

  it("aren't switched by a lift of a contact that began elsewhere, slid off or was broken off", async () => {
    const t = await mirrored();
    t.startPictures();

    tapSwitch(t.toggle, "pen", ["pointerup"]);
    tapSwitch(t.toggle, "touch", ["pointerdown", "pointercancel", "pointerup"]);
    tapSwitch(t.toggle, "touch", ["pointerdown"]);
    tapSwitch(t.toggle, "touch", ["pointerup"], 500);

    expect(t.stroke()).toBe(false);
  });

  it("are switched by a keyboard or a screen reader, once for a click", async () => {
    const t = await mirrored();
    t.startPictures();

    // A pointer's own click follows its lift.
    tapSwitch(t.toggle);
    t.toggle.dispatchEvent(Object.assign(new Event("click"), { detail: 1 }));
    expect(t.stroke()).toBe(true);

    t.toggle.dispatchEvent(Object.assign(new Event("click"), { detail: 0 }));
    expect(t.stroke()).toBe(false);
    const held = Object.assign(new Event("keydown", { cancelable: true }), { repeat: true });
    t.toggle.dispatchEvent(held);
    expect(held.defaultPrevented).toBe(true);
  });

  it("change nothing of a stroke that the switch is turned in twice, through its lift and copies", async () => {
    const t = await mirrored();
    t.startPictures();
    let pingSeq = 200;
    const tilted = { tiltX: 30, tiltY: -20 };
    const run = (atEachStep: () => void) => {
      t.pass(1_000);
      t.ping(pingSeq++);
      const before = t.frames().length;
      t.pen("pointerdown", 10, 1, true, tilted);
      t.pass(20);
      atEachStep();
      t.pen("pointermove", 20, 1, true, tilted);
      t.pass(20);
      atEachStep();
      t.pen("pointermove", 30, 1, true, tilted);
      t.pass(20);
      t.pen("pointerup", 30, 1, true, tilted);
      t.pass(100);
      return t
        .frames()
        .slice(before)
        .flatMap((message) => (message.type === "PenFrame" ? [message] : []));
    };
    const content = (frames: PenFrame[]) =>
      frames.map(({ stroke, real }) => ({
        stroke: stroke - frames[0]!.stroke,
        samples: real.map(({ timeUs: _, ...sample }) => sample),
      }));

    const untoggled = run(() => {});
    const toggled = run(() => tapSwitch(t.toggle));

    expect(t.toggle.attributes["aria-pressed"]).toBe("false");
    // More than the three contacts and the lift: its copies.
    expect(untoggled.length).toBeGreaterThan(4);
    expect(untoggled[0]!.real[0]!.altitudeRad).toBeGreaterThan(0);
    expect(toggled[0]!.stroke).toBe(untoggled[0]!.stroke + 1);
    expect(content(toggled)).toEqual(content(untoggled));
  });

  describe.each(["#mirror-ink", "#mirror-stop"] as const)("a contact that began on %s", (part) => {
    async function resting(pointerType: "pen" | "touch") {
      const t = await mirrored();
      t.startPictures();
      t.contact(part, "pointerdown", pointerType);
      /** What the surface gets when the control no longer holds the contact: hidden, or slid off. */
      const onSurface = (type: string) => {
        t.pen(type, 20, 9);
        t.pass(20);
      };
      const penFrames = () => t.frames().filter((message) => message.type === "PenFrame").length;
      return { ...t, onSurface, penFrames };
    }

    it.each(["pen", "touch"] as const)("never draws, also when the pictures end under a resting %s", async (type) => {
      const t = await resting(type);
      t.endPictures();
      const before = t.penFrames();

      t.onSurface("pointermove");

      expect(t.penFrames()).toBe(before);
    });

    it("never draws when it slides off, and keeps the pointer's events", async () => {
      const t = await resting("pen");
      const before = t.penFrames();

      t.onSurface("pointermove");

      expect(t.penFrames()).toBe(before);
      expect(t.captured).toEqual([9]);
    });

    it.each(["pointerup", "pointercancel"])("is let go at %s, also after the pictures ended", async (end) => {
      const t = await resting("pen");
      t.endPictures();
      t.contact(part, end, "pen");
      const before = t.penFrames();

      // A Move, which a taken pointer's wouldn't pass.
      t.onSurface("pointermove");

      expect(t.penFrames()).toBeGreaterThan(before);
    });

    it.each([0, 1])("stays taken when its capture is lost, with buttons %i", async (buttons) => {
      const t = await resting("pen");
      const before = t.penFrames();

      t.contact(part, "lostpointercapture", "pen", buttons);
      t.onSurface("pointermove");

      expect(t.penFrames()).toBe(before);
    });

    /** How many two-finger taps the PC was told of, after one more of them. */
    async function tapping(t: Awaited<ReturnType<typeof resting>>) {
      t.twoFingerTap();
      t.pass(300);
      return t.frames().filter((message) => (message as Message).type === "ButtonEvent").length;
    }

    it("lets no tap count while the Pencil is on it, or just after its lift", async () => {
      const t = await resting("pen");
      expect(await tapping(t)).toBe(0);
      t.contact(part, "pointerup", "pen");
      expect(await tapping({ ...t, pass: () => t.pass(100) })).toBe(0);

      t.pass(1_000);
      expect(await tapping(t)).toBe(1);
    });

    it.each(["pointercancel", "lostpointercapture"])("counts the contact as ended at %s", async (end) => {
      const t = await resting("pen");
      t.contact(part, end, "pen");
      expect(await tapping({ ...t, pass: () => t.pass(100) })).toBe(0);

      t.pass(1_000);
      expect(await tapping(t)).toBe(1);
    });

    it("counts a Pencil that still moves on it as touching again", async () => {
      const t = await resting("pen");
      t.contact(part, "lostpointercapture", "pen");
      t.pass(1_000);

      t.contact(part, "pointermove", "pen");

      expect(await tapping(t)).toBe(0);
    });

    it("counts a contact with no end as touching for 10 s after its last event, not for ever", async () => {
      const t = await resting("pen");
      let seq = 200;
      /** Time passes, and the PC stays heard from. */
      const wait = (ms: number) => {
        for (let passed = 0; passed < ms; passed += 1_000) {
          t.pass(1_000);
          t.ping(seq++);
        }
      };
      wait(8_000);
      expect(await tapping(t)).toBe(0);

      wait(3_000);

      expect(await tapping(t)).toBe(1);
    });

    it("counts a Pencil that slides over the surface after its capture was lost as touching", async () => {
      const t = await resting("pen");
      t.contact(part, "lostpointercapture", "pen");
      t.pass(1_000);

      t.onSurface("pointermove");

      expect(await tapping(t)).toBe(0);
    });

    it.each(["pointerup", "pointercancel"])("lets no tap count just after a %s that follows a lost capture", async (end) => {
      const t = await resting("pen");
      t.contact(part, "lostpointercapture", "pen");
      t.pass(1_000);

      t.contact(part, end, "pen");

      expect(await tapping({ ...t, pass: () => t.pass(100) })).toBe(0);
      t.pass(1_000);
      expect(await tapping(t)).toBe(1);
    });

    describe("whose end got lost", () => {
      /** The Pencil rests on the surface when the old contact's 10 s are over. How many taps count then. */
      async function tapsLater(between: (t: Awaited<ReturnType<typeof resting>>) => void) {
        const t = await resting("pen");
        let seq = 200;
        const wait = (seconds: number) => {
          for (let i = 0; i < seconds; i++) {
            t.pass(1_000);
            t.ping(seq++);
          }
        };
        wait(5);
        between(t);
        wait(6);
        return tapping(t);
      }

      it("doesn't end the contact of a later stroke", async () => {
        expect(await tapsLater((t) => t.pen("pointerdown", 20))).toBe(0);
      });

      it("doesn't end it when the Pencil went down on the bar", async () => {
        expect(await tapsLater((t) => t.point("#bar", "pointerdown", "pen", 10, 10, 2))).toBe(0);
      });

      it.each(["blur", "pagehide"])("is forgotten at %s", async (type) => {
        const taps = await tapsLater((t) => {
          t.view.dispatchEvent(new Event(type));
          t.pen("pointermove", 20);
        });
        expect(taps).toBe(0);
      });

      it("is forgotten when the page is hidden", async () => {
        const taps = await tapsLater((t) => {
          t.page.visibilityState = "hidden";
          t.page.dispatchEvent(new Event("visibilitychange"));
          t.page.visibilityState = "visible";
          t.pen("pointermove", 20);
        });
        expect(taps).toBe(0);
      });
    });

    it.each(["the connection is lost", "a session starts"])("is forgotten when %s", async (when) => {
      const { mirrorParts, page, pen, press, erasing, sockets, pass, reconnect } = await connectedPage();
      const down = () => {
        for (const target of [mirrorParts[part], page]) {
          const event = Object.assign(new Event("pointerdown"), { pointerType: "pen", pointerId: 9, buttons: 1 });
          Object.defineProperty(event, "timeStamp", { value: performance.now() });
          target.dispatchEvent(event);
        }
      };
      let ping = () => {};
      if (when === "a session starts") {
        const session = reconnect();
        down();
        session.ack();
        ping = session.ping;
      } else {
        down();
        sockets.at(-1)!.onclose!();
      }
      // The Pencil still rests on the surface when the old contact's 10 s are over.
      pen("pointermove", 20);
      for (let i = 0; i < 11; i++) {
        pass(1_000);
        ping();
      }

      press("#bar-eraser");

      expect(erasing()).toBe(false);
    });

    it("ends a stroke whose lift was lost when the Pencil goes down on it", async () => {
      const t = await mirrored();
      t.startPictures();
      t.pen("pointerdown", 10);
      const phases = () =>
        t.frames().flatMap((frame) => (frame.type === "PenFrame" ? frame.real.map((s) => s.phase) : []));
      expect(phases()).not.toContain(Cancel);

      t.contact(part, "pointerdown", "pen");

      expect(phases().at(-1)).toBe(Cancel);
    });

    it("leaves a tap to two fingers, one of them with the number of a finger whose lift on it was lost", async () => {
      const t = await resting("touch");

      t.finger("pointerdown", 9);
      t.finger("pointerdown", 8);
      t.pass(80);
      t.finger("pointerup", 9);
      t.finger("pointerup", 8);
      t.pass(300);

      expect(t.frames().filter((message) => (message as Message).type === "ButtonEvent")).toHaveLength(1);
    });

    it("leaves the next stroke of the same pointer as usual", async () => {
      const t = await resting("pen");
      t.endPictures();
      const before = t.penFrames();

      // Even when the lift never came.
      t.onSurface("pointerdown");
      t.onSurface("pointerup");

      expect(t.penFrames()).toBeGreaterThan(before);
    });
  });

  it("leave the paper's ink alone when the switch is lifted after the pictures ended", async () => {
    const t = await mirrored();
    t.startPictures();
    tapSwitch(t.toggle);
    tapSwitch(t.toggle, "touch", ["pointerdown"]);
    t.endPictures();
    t.stroke();
    const cleared = t.cleared();

    tapSwitch(t.toggle, "touch", ["pointerup"]);

    expect(t.cleared()).toBe(cleared);
    expect(t.toggle.attributes["aria-pressed"]).toBe("true");
  });
});

describe("the view on the page", () => {
  const area = { left: 0, top: 0, right: 1000, bottom: 1000 };
  const half = { left: 250, top: 250, right: 750, bottom: 750 };

  async function connected(waitMs?: number) {
    const workers: any[] = [];
    vi.stubGlobal(
      "Worker",
      class {
        constructor() {
          workers.push(this);
        }
        postMessage() {}
      },
    );
    const t = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(t.sockets, encode);
    let seq = 100;
    const tell = (view = area, number = 1, answers = 0, fingers = 3) =>
      session.send({
        type: "ShownView", seq: seq++, number, answers, monitorWidth: 1000, monitorHeight: 1000, area, view, fingers,
      });
    tell();
    session.ack(waitMs);
    session.skip();
    const got = () => {
      const messages = session.received().flatMap((r) => (r.ok ? [r.message] : []));
      session.skip();
      return messages;
    };
    const wishes = () => got().flatMap((m) => (m.type === "WantedView" ? [m] : []));
    /** Pictures of the whole monitor. */
    const mirror = () => {
      const keys = { agentKey: new Uint8Array(32), clientKey: new Uint8Array(32).fill(1) };
      session.send({ type: "MirrorOffer", seq: seq++, mirroring: 7, ...keys });
      const bitmap = { width: 64, height: 64, close: () => {} };
      const edges = { left: 0, top: 0, right: 1, bottom: 1 };
      workers[0]!.onmessage({ data: { type: "picture", bitmap, edges, openMs: 3, decodeMs: 9 } });
    };
    /** Two fingers around the middle of the page, 50 px apart when the gesture begins, then twice that. */
    const spread = () => {
      t.finger("pointerdown", 7, 50);
      t.finger("pointerdown", 8, 50);
      t.finger("pointermove", 7, 25);
      t.finger("pointermove", 8, 75);
      t.finger("pointermove", 7, 0);
      t.finger("pointermove", 8, 100);
    };
    const lift = () => {
      t.finger("pointerup", 7, 0);
      t.finger("pointerup", 8, 100);
    };
    return { ...t, tell, got, wishes, mirror, spread, lift, style: t.mirrorParts["#mirror"].style };
  }

  it("moves the picture under two fingers at once, tells the PC, and never sends undo", async () => {
    const t = await connected();
    t.mirror();
    expect(t.style).toMatchObject({ left: "0px", width: "100px" });

    t.spread();
    const width = parseFloat(t.style["width"]!);
    expect(width).toBeGreaterThan(150);
    t.pass(150);
    t.lift();
    t.pass(20);

    const messages = t.got();
    const wish = messages.flatMap((m) => (m.type === "WantedView" ? [m] : []))[0]!;
    expect(wish.size).toBeCloseTo(100 / width, 3);
    t.pass(1_500);
    expect([...messages, ...t.got()].filter((m) => m.type === "ButtonEvent" || m.type === "ToolEvent")).toEqual([]);
    // Nobody answered, so the PC's own view shows again.
    expect(t.style).toMatchObject({ left: "0px", width: "100px" });
  });

  it("puts an old picture where it belongs in a new view, and names that view in the pen's frames", async () => {
    const t = await connected();
    t.mirror();
    t.tell(half, 2);
    expect(t.style).toMatchObject({ left: "-50px", top: "-50px", width: "200px", height: "200px" });
    expect(t.style["clipPath"]).toBe("inset(50px 50px 50px 50px)");
    sent.length = 0;
    t.pen("pointerdown", 20);
    expect(t.frames().find((message) => message.type === "PenFrame")!.view).toBe(2);
  });

  it("takes the page's own lines away when the PC's view is another part, and only then", async () => {
    const t = await connected();
    const before = t.cleared();
    t.tell(area, 2);
    expect(t.cleared()).toBe(before);
    t.tell(half, 3);
    expect(t.cleared()).toBe(before + 1);
    t.tell(half, 4);
    expect(t.cleared()).toBe(before + 1);
  });

  it("moves nothing while the Pencil touches, and a touch breaks the gesture off", async () => {
    const t = await connected();
    t.mirror();
    t.pen("pointerdown", 20);
    t.spread();
    t.lift();
    expect(t.style["width"]).toBe("100px");
    t.pen("pointerup", 20);
    t.pass(400);
    t.spread();
    expect(t.style["width"]).not.toBe("100px");
    t.pass(50);
    t.pen("pointerdown", 20);
    expect(t.style["width"]).toBe("100px");
    t.pass(300);
    expect(t.wishes()).toEqual([]);
  });

  it("isn't moved by a finger that began on the bar", async () => {
    const t = await connected();
    t.point("#bar", "pointerdown", "touch", 10, 10, 7);
    t.finger("pointerdown", 8, 50);
    t.finger("pointermove", 7, 10);
    t.finger("pointermove", 8, 100);
    t.pass(300);
    expect(t.wishes()).toEqual([]);
  });

  it("isn't moved by a finger on a button of the bar, which doesn't keep another finger from moving it", async () => {
    const t = await connected();
    t.tell(half, 2);
    t.wishes();
    const slide = (pointerId: number) => {
      t.finger("pointermove", pointerId, 40);
      t.finger("pointermove", pointerId, 10);
      t.pass(300);
      return t.wishes().length;
    };
    t.point("#bar-eraser", "pointerdown", "touch");
    expect(slide(9)).toBe(0);
    t.finger("pointerdown", 8, 80);
    t.finger("pointermove", 9, 40);
    expect(slide(8)).toBeGreaterThan(0);
  });

  it("moves with one finger, up to the monitor's edge", async () => {
    const t = await connected();
    t.tell(half, 2);
    t.wishes();
    t.finger("pointerdown", 7, 80);
    t.finger("pointermove", 7, 50);
    t.finger("pointermove", 7, -900);
    t.pass(150);
    t.finger("pointerup", 7, -900);
    expect(t.wishes()).toEqual([expect.objectContaining({ left: 0.5, top: 0.25, size: 0.5 })]);
  });

  /** The page with a picture, right after one finger swiped at 700 px a second. */
  async function swiped(prefersLessMotion = false) {
    const t = await connected();
    const asked = vi.fn((_query: string) => ({ matches: prefersLessMotion }));
    vi.stubGlobal("matchMedia", asked);
    t.mirror();
    t.tell(half, 2);
    t.wishes();
    t.finger("pointerdown", 7, 80);
    t.pass(40);
    t.finger("pointermove", 7, 50);
    t.pass(10);
    t.finger("pointermove", 7, 45);
    t.finger("pointerup", 7, 45);
    return { ...t, asked, left: () => parseFloat(t.style["left"]!) };
  }

  it("glides on after a fast swipe, and tells the PC once where it will rest", async () => {
    const t = await swiped();
    const lifted = t.left();
    t.pass(12);
    expect(t.left()).toBeLessThan(lifted);
    t.pass(1_000);
    expect(t.left()).toBeCloseTo(-100, 5);
    expect(t.wishes()).toEqual([expect.objectContaining({ left: 0.5, top: 0.25, size: 0.5 })]);
  });

  it("doesn't glide where the user wants less motion", async () => {
    const t = await swiped(true);
    const lifted = t.left();
    t.pass(300);
    expect(t.left()).toBe(lifted);
    expect(t.asked).toHaveBeenCalledWith("(prefers-reduced-motion: reduce)");
  });

  it("stops gliding where it is when a finger lands, also on the bar, or when the page loses focus", async () => {
    const stops: ((t: Awaited<ReturnType<typeof swiped>>) => void)[] = [
      (t) => t.point("#bar", "pointerdown", "touch"),
      (t) => void t.page.dispatchEvent(Object.assign(new Event("pointerdown"), { pointerType: "touch" })),
      (t) => void t.view.dispatchEvent(new Event("blur")),
    ];
    for (const stop of stops) {
      const t = await swiped();
      const lifted = t.left();
      t.pass(12);
      stop(t);
      const stopped = t.left();
      expect(stopped).toBeLessThan(lifted);
      t.pass(300);
      expect(t.left()).toBe(stopped);
      vi.useRealTimers();
      vi.resetModules();
    }
  });

  it("goes back to the PC's view when the Pencil touches in a glide", async () => {
    const t = await swiped();
    const lifted = t.left();
    t.pass(12);
    expect(t.left()).toBeLessThan(lifted);
    t.pen("pointerdown", 20);
    t.pass(300);
    expect(t.left()).toBe(-50);
  });

  it("isn't moved by one finger that is wide, or that began on the bar, or once the PC says so", async () => {
    const t = await connected();
    t.tell(half, 2);
    const slides = (width = 1) => {
      t.finger("pointerdown", 7, 80, width);
      t.finger("pointermove", 7, 40, width);
      t.finger("pointermove", 7, 10, width);
      t.pass(300);
      t.finger("pointerup", 7, 10);
      return t.wishes();
    };
    expect(slides(200)).toEqual([]);
    t.point("#bar", "pointerdown", "touch", 10, 10, 7);
    t.finger("pointermove", 7, 90);
    t.pass(300);
    expect(t.wishes()).toEqual([]);
    t.point("#bar", "pointerup", "touch", 10, 10, 7);
    t.tell(half, 2, 0, 2);
    expect(slides()).toEqual([]);
    t.tell(half, 2, 0, 1);
    expect(slides()).not.toEqual([]);
  });

  it("takes neither one finger nor a finger's press on Recenter for a second after the connection changed", async () => {
    const t = await connected(0);
    t.tell(half, 2);
    const slides = () => {
      t.finger("pointerdown", 7, 80);
      t.finger("pointermove", 7, 40);
      t.finger("pointermove", 7, 10);
      t.pass(200);
      t.finger("pointerup", 7, 10);
      return t.wishes().length;
    };
    expect(slides()).toBe(0);
    t.press("#bar-view");
    t.pass(100);
    expect(t.wishes()).toEqual([]);

    t.pass(700);
    expect(slides()).toBeGreaterThan(0);
    t.pass(1_500);
    t.wishes();
    t.press("#bar-view");
    t.pass(100);
    expect(t.wishes()).toEqual([expect.objectContaining({ left: 0, top: 0, size: 1 })]);
  });

  it("shows the button Recenter only while the view isn't at the start, also when the bar is folded", async () => {
    const t = await connected();
    const button = t.parts["#bar-view"];
    expect(button.hidden).toBe(true);
    t.tell(half, 2);
    expect(button.hidden).toBe(false);
    t.press("#bar-fold");
    t.pass(400);
    expect(button.hidden).toBe(false);

    t.press("#bar-view");
    t.pass(8);
    expect(t.wishes()).toEqual([expect.objectContaining({ left: 0, top: 0, size: 1 })]);
    t.tell(area, 3);
    t.pass(392);
    expect(button.hidden).toBe(true);
  });

  it.each(["touch", "pen"])("ignores a second tap of a %s on Recenter, which stays for 400 ms", async (type) => {
    const t = await connected();
    const button = t.parts["#bar-view"];
    t.tell(half, 2);
    t.press("#bar-view", type);
    t.pass(8);
    expect(t.wishes()).toHaveLength(1);
    t.tell(area, 3);
    // The PC's view moves on meanwhile, so that a press that counted would send something.
    t.tell(half, 4);
    t.pass(388);
    t.press("#bar-view", type);
    expect(button.hidden).toBe(false);
    t.tell(area, 5);
    expect(button.hidden).toBe(false);
    t.pass(4);
    expect([button.hidden, t.wishes()]).toEqual([true, []]);

    // Not ignored for good.
    t.tell(half, 6);
    expect(button.hidden).toBe(false);
    t.press("#bar-view", type);
    t.pass(300);
    expect(t.wishes()).toHaveLength(1);
  });

  it.each(["touch", "pen"])("doesn't let a second tap of a %s on Less reach Recenter", async (type) => {
    const t = await connected();
    t.tell(half, 2);
    t.press("#bar-fold", type);
    t.pass(396);
    // Nothing has moved: Less is still under the finger.
    expect(t.parts["#bar-clear"].hidden).toBe(false);
    t.press("#bar-fold", type);
    t.pass(4);
    expect([t.parts["#bar-clear"].hidden, t.parts["#bar-fold"].textContent, t.wishes()]).toEqual([true, "More", []]);
  });

  it("waits for the later of two waits, so that neither second tap finds the surface", async () => {
    const t = await connected();
    const shown = () => [t.parts["#bar-clear"].hidden, t.parts["#bar-view"].hidden];
    t.tell(half, 2);
    t.press("#bar-view");
    t.tell(area, 3);
    t.pass(200);
    t.press("#bar-fold");
    t.pass(396);
    expect(shown()).toEqual([false, false]);
    t.pass(4);
    expect(shown()).toEqual([true, true]);
  });

  it("takes Recenter away after the wait when the session ended in it, and opens the bar at once", async () => {
    const t = await connected();
    const button = t.parts["#bar-view"];
    t.press("#bar-fold");
    t.pass(1_000);
    t.tell(half, 2);
    t.press("#bar-view");
    t.pass(100);
    t.sockets.at(-1)!.onclose!();
    expect(button.hidden).toBe(false);
    t.press("#bar-fold", "pen");
    expect([t.parts["#bar-clear"].hidden, button.hidden]).toEqual([false, false]);
    t.pass(400);
    expect([t.parts["#bar-clear"].hidden, button.hidden]).toEqual([false, true]);
  });

  it.each(["touch", "pen"])("takes a press of the button by %s", async (pointerType) => {
    const t = await connected();
    t.tell(half, 2);
    t.press("#bar-view", pointerType);
    t.pass(8);
    expect(t.wishes()).toHaveLength(1);
  });

  it("forgets the view with the session", async () => {
    const t = await connected();
    t.tell(half, 2);
    t.sockets.at(-1)!.onclose!();
    expect(t.parts["#bar-view"].hidden).toBe(true);
    sent.length = 0;
    t.pen("pointerdown", 20);
    expect(t.frames().filter((f) => f.type === "PenFrame")[0]!.view).toBeUndefined();
  });

  it("breaks the gesture off when the page's size changes", async () => {
    const t = await connected();
    t.spread();
    t.resizeTo(200);
    t.finger("pointermove", 8, 60);
    t.pass(300);
    expect(t.wishes()).toEqual([]);
  });
});

describe("the page connecting again", () => {
  it("tries at once when it is visible again, not when it is hidden", async () => {
    const { sockets, page, pass } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    pair(sockets, encode).ack();
    sockets.at(-1)!.onclose!();
    pass(100);
    const before = sockets.length;
    page.visibilityState = "hidden";
    page.dispatchEvent(new Event("visibilitychange"));
    expect(sockets).toHaveLength(before);
    page.visibilityState = "visible";
    page.dispatchEvent(new Event("visibilitychange"));
    expect(sockets).toHaveLength(before + 1);
  });

  it("forgets the open line and the drawing state when a session starts", async () => {
    const { sockets, page } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const { Ink } = await import("../src/page/ink");
    // Nothing shows the reset: whatever is drawn next belongs to a new stroke, which joins nothing anyway.
    const reset = vi.spyOn(Ink.prototype, "reset");
    const removed: string[] = [];
    page.body.classList.remove = (name?: string) => void removed.push(name!);
    pair(sockets, encode).ack();
    expect(reset).toHaveBeenCalled();
    expect(removed).toContain("drawing");
  });

  it.each([
    ["lifted before it", false],
    ["still down at it", true],
  ])("sends no finger tap from before the session, its fingers %s", async (_name, isStillDown) => {
    const { finger, twoFingerTap, sockets, pass } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    const session = pair(sockets, encode);
    if (isStillDown) {
      finger("pointerdown", 7);
      finger("pointerdown", 8);
    } else twoFingerTap();
    session.ack(0);
    if (isStillDown) {
      finger("pointerup", 7);
      finger("pointerup", 8);
    }
    pass(150);
    // Each packet can be opened once only.
    const newTaps = () => {
      const got = session.received().filter((r) => r.ok && r.message.type === "ButtonEvent");
      session.skip();
      return got;
    };
    expect(newTaps()).toHaveLength(0);
    // Once the quiet time is over, a tap counts as ever.
    pass(1_000);
    twoFingerTap();
    pass(150);
    expect(newTaps()).toHaveLength(1);
  });

  it("carries no stroke into the new session", async () => {
    const { pen, sockets, line, lines, pass } = await loadPage(code);
    const { encode } = await vi.importActual<typeof import("../src/protocol/encode")>("../src/protocol/encode");
    pair(sockets, encode).ack();
    pen("pointerdown", 10);
    sockets.at(-1)!.onclose!();
    pen("pointermove", 20);
    pass(600);
    const socket = sockets.at(-1)!;
    socket.onopen!();
    const agent = respond(socket.sent[0]!, new Uint8Array(32).fill(0x22), { sessionId: 3 });
    socket.onmessage!({ data: agent.reply.slice().buffer });
    const ack = { type: "HelloAck", seq: 0, version: 0, maxRateHz: 240, contactTimeoutMs: 100, rangeTimeoutMs: 250 };
    socket.onmessage!({ data: agent.channel.seal(encode(ack as Message))!.slice().buffer });
    expect(line.dataset["status"]).toBe("connected");
    let read = socket.sent.length;
    const newFrames = () => {
      const got = socket.sent.slice(read).map((d) => decode(agent.channel.open(d)!));
      read = socket.sent.length;
      return got.filter((r) => r.ok && r.message.type === "PenFrame") as { message: PenFrame }[];
    };
    const drawn = lines.length;
    pen("pointermove", 30);
    pass(200);
    pen("pointermove", 40);
    pen("pointerup", 40);
    pass(100);
    expect(newFrames()).toEqual([]);
    expect(lines).toHaveLength(drawn);
    // The next contact is a stroke like any other.
    pen("pointerdown", 70);
    expect(newFrames().map((f) => f.message.real[0]!.phase)).toEqual([Down]);
    expect(lines.at(-1)).toEqual({ from: 70, to: 70 });
  });
});

describe("the bar when events are lost", () => {
  it("still knows a Pencil that rests on it after a blur, and not one that only hovers", async () => {
    const { point, press, erasing, view, pass } = await loadPage();
    // Its own number: a finger's lift with the same one would end the contact.
    point("#bar", "pointerdown", "pen", 10, 10, 5);
    view.dispatchEvent(new Event("blur"));
    point("#bar", "pointermove", "pen", 10, 10, 5, 0);
    pass(600);
    press("#bar-eraser");
    expect(erasing()).toBe(true);
    pass(600);
    point("#bar", "pointermove", "pen", 10, 10, 5, 1);
    pass(600);
    press("#bar-eraser");
    expect(erasing()).toBe(true);
  });

  it("takes a resting Pencil as touching again after its capture was lost", async () => {
    const { point, press, erasing, pass } = await loadPage();
    point("#bar", "pointerdown", "pen", 10, 10, 5);
    point("#bar", "lostpointercapture", "pen", 10, 10, 5);
    point("#bar", "pointermove", "pen", 10, 10, 5, 1);
    pass(600);
    press("#bar-eraser");
    expect(erasing()).toBe(false);
  });

  it.each(["lostpointercapture", "pointerup", "pointercancel"])(
    "doesn't end a stroke when an older contact's %s comes late",
    async (type) => {
      const { point, pen, press, erasing, pass } = await loadPage();
      point("#bar", "pointerdown", "pen", 10, 10, 5);
      pen("pointerdown", 20);
      point("#bar", type, "pen", 10, 10, 5);
      pass(600);
      press("#bar-eraser");
      expect(erasing()).toBe(false);
    },
  );

  it("hears of a Pencil's lift on the bar once", async () => {
    const { point } = await loadPage();
    const { BarRules } = await import("../src/page/barRules");
    const heard = vi.spyOn(BarRules.prototype, "pen");
    point("#bar", "pointerdown", "pen", 10, 10, 5);
    point("#bar", "pointerup", "pen", 10, 10, 5);
    expect(heard.mock.calls.map(([phase]) => phase)).toEqual([Down, Up]);
  });

  it("ends a Pencil's contact whose end is lost when its capture goes", async () => {
    const { point, press, erasing, pass } = await loadPage();
    point("#bar", "pointerdown", "pen");
    point("#bar", "lostpointercapture", "pen");
    pass(600);
    press("#bar-eraser");
    expect(erasing()).toBe(true);
  });
});
