import { afterEach, describe, expect, it, vi } from "vitest";
import { serveMirror, type WorkerScope } from "../src/page/mirrorHost";
import { createMirrorView, type MirrorWorker, type Placing } from "../src/page/mirrorView";
import { startNetwork, type View } from "../src/page/network";
import { decode } from "../src/protocol/decode";
import { encode } from "../src/protocol/encode";
import type { Edges } from "../src/protocol/message";
import type { Picture } from "../src/protocol/picture";
import type { MirrorKeys } from "../src/session/client";
import { MirrorReader } from "../src/session/mirrorReader";
import { PictureChannel } from "../src/session/pictureChannel";
import { fromHex, respond } from "./fakeAgent";
import { DEVICE_SECRET, QR_ID, QR_SECRET, setup } from "./harness";
import { jpeg } from "./jpegBytes";

const mirroring = 7;
const agentKey = new Uint8Array(32).fill(1);
const clientKey = new Uint8Array(32).fill(2);
const offer = () => ({ mirroring, agentKey: agentKey.slice(), clientKey: clientKey.slice() });
const agentEnd = () => PictureChannel.forAgent(mirroring, agentKey, clientKey);

/** A picture's content (spec-v0 §5): 23 header bytes, then the beginning of a JPEG. */
function pictureBytes(width = 64, content = jpeg(width, 48), viewNumber = 1): Uint8Array {
  const bytes = new Uint8Array(23 + content.length);
  const view = new DataView(bytes.buffer);
  bytes.set([1, 23, viewNumber]);
  view.setUint16(3, width, true);
  view.setUint16(5, 48, true);
  view.setFloat32(15, 1, true);
  view.setFloat32(19, 1, true);
  bytes.set(content, 23);
  return bytes;
}
const KEEP_ALIVE = new Uint8Array([2]);
const PAUSED = new Uint8Array([3]);
const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

/** The `shown` of every packet the page sent. */
function answers(agent: PictureChannel, sent: Uint8Array[]): bigint[] {
  return sent.splice(0).map((packet) => {
    const message = decode(agent.open(packet)!);
    if (!message.ok || message.message.type !== "PictureShown") throw new Error("Not an answer");
    return message.message.shown;
  });
}

function reader() {
  const agent = agentEnd();
  const sent: Uint8Array[] = [];
  const drawn: Picture[] = [];
  const state = { closed: 0, wiped: 0, finish: () => {}, fail: (_: Error) => {} };
  const made = new MirrorReader(PictureChannel.forClient(mirroring, agentKey, clientKey), {
    send: (packet) => void sent.push(packet),
    close: () => void state.closed++,
    draw: (picture) => {
      drawn.push(picture);
      return new Promise((resolve, reject) => {
        state.finish = resolve;
        state.fail = reject;
      });
    },
    wipe: () => {
      state.wiped++;
      return new Promise((resolve) => (state.finish = resolve));
    },
    nowMs: () => 0,
  });
  const send =(content: Uint8Array) => made.receive(agent.seal(content)!);
  made.open();
  return { made, agent, sent, drawn, state, send };
}

describe("the picture connection's reader", () => {
  it("opens with 0, and answers a picture only once it is drawn", async () => {
    const t = reader();
    expect(answers(t.agent, t.sent)).toEqual([0n]);

    t.send(pictureBytes());
    await settle();
    expect(t.drawn.map((p) => p.width)).toEqual([64]);
    expect(t.sent).toEqual([]);
    t.state.finish();
    await settle();

    expect(answers(t.agent, t.sent)).toEqual([1n]);
  });

  it("answers a pause only once the last picture is wiped", async () => {
    const t = reader();
    answers(t.agent, t.sent);

    t.send(PAUSED);
    await settle();
    expect(t.state.wiped).toBe(1);
    expect(t.sent).toEqual([]);
    t.state.finish();
    await settle();

    expect(answers(t.agent, t.sent)).toEqual([1n]);
    expect(t.drawn).toEqual([]);
  });

  it("answers a keep-alive and an unknown type without drawing", async () => {
    const t = reader();
    answers(t.agent, t.sent);

    t.send(KEEP_ALIVE);
    t.send(new Uint8Array([9, 9]));
    await settle();

    expect(answers(t.agent, t.sent)).toEqual([1n, 2n]);
    expect(t.drawn).toEqual([]);
    expect(t.state.closed).toBe(0);
  });

  it.each([
    ["content that can't be decoded", (t: ReturnType<typeof reader>) => t.send(new Uint8Array([2, 0]))],
    ["an altered packet", (t: ReturnType<typeof reader>) => t.made.receive(new Uint8Array(40))],
    [
      "a replayed packet",
      (t: ReturnType<typeof reader>) => {
        const packet = t.agent.seal(KEEP_ALIVE)!;
        t.made.receive(packet);
        t.made.receive(packet);
      },
    ],
  ])("closes without an answer for %s", async (_name, act) => {
    const t = reader();
    answers(t.agent, t.sent);

    act(t);
    await settle();
    t.send(KEEP_ALIVE);
    await settle();

    expect(t.state.closed).toBe(1);
    expect(t.sent).toEqual([]);
  });

  it("closes without an answer when the picture can't be drawn", async () => {
    const t = reader();
    answers(t.agent, t.sent);
    t.send(pictureBytes());
    await settle();

    t.state.fail(new Error("not a JPEG"));
    await settle();

    expect(t.state.closed).toBe(1);
    expect(t.sent).toEqual([]);
  });

  it.each([
    ["a wider JPEG than the header says", jpeg(65, 48)],
    ["a higher JPEG than the header says", jpeg(64, 49)],
    ["a JPEG far over the limit", jpeg(60000, 60000)],
    ["bytes that say no size", Uint8Array.of(0xff, 0xd8, 0xff, 0xd9)],
  ])("closes without decoding for %s", async (_name, content) => {
    const t = reader();
    answers(t.agent, t.sent);

    t.send(pictureBytes(64, content));
    await settle();

    expect(t.drawn).toEqual([]);
    expect(t.state.closed).toBe(1);
    expect(t.sent).toEqual([]);
  });

  it("takes nothing and answers nothing once stopped, with its keys cleared", async () => {
    const wipe = vi.spyOn(PictureChannel.prototype, "wipe");
    const t = reader();
    answers(t.agent, t.sent);
    t.send(pictureBytes());
    await settle();

    t.made.stop();
    t.state.finish();
    t.send(KEEP_ALIVE);
    await settle();

    expect(t.sent).toEqual([]);
    expect(wipe).toHaveBeenCalledOnce();
    wipe.mockRestore();
  });
});

it("a wiped picture channel seals and opens nothing", () => {
  const channel = PictureChannel.forClient(mirroring, agentKey, clientKey);

  channel.wipe();

  expect(channel.seal(KEEP_ALIVE)).toBeUndefined();
  expect(channel.open(agentEnd().seal(KEEP_ALIVE)!)).toBeUndefined();
});

describe("the worker", () => {
  function worker() {
    const sockets: FakeSocket[] = [];
    class FakeSocket {
      sent: Uint8Array[] = [];
      closed = false;
      binaryType = "";
      onopen: (() => void) | null = null;
      onclose: (() => void) | null = null;
      onmessage: ((event: { data: unknown }) => void) | null = null;
      constructor(readonly url: string) {
        sockets.push(this);
      }
      send(data: Uint8Array) {
        this.sent.push(data);
      }
      close() {
        this.closed = true;
      }
    }
    const posted: { message: any; transfer?: Transferable[] }[] = [];
    let closed = false;
    const scope: WorkerScope = {
      onmessage: null,
      postMessage: (message, transfer) => void posted.push({ message, transfer }),
      close: () => void (closed = true),
    };
    const bitmap = { width: 64, height: 48 } as ImageBitmap;
    serveMirror(scope, FakeSocket as unknown as typeof WebSocket, async () => bitmap, () => 0);
    const keys = offer();
    scope.onmessage?.({ data: { type: "start", url: "ws://localhost/mirror", ...keys } });
    const socket = () => sockets[0]!;
    const open = () => {
      socket().onopen?.();
      socket().onmessage?.({ data: agentEnd().seal(pictureBytes())!.buffer });
    };
    return { scope, sockets, socket, posted, keys, bitmap, open, isClosed: () => closed };
  }

  it("connects to the given address and clears the keys it was handed", () => {
    const t = worker();

    expect(t.sockets.map((s) => s.url)).toEqual(["ws://localhost/mirror"]);
    expect(t.keys.agentKey).toEqual(new Uint8Array(32));
    expect(t.keys.clientKey).toEqual(new Uint8Array(32));
  });

  it("hands over the picture and answers it once the page says it is drawn", async () => {
    const t = worker();
    t.open();
    await settle();

    expect(t.posted.map((p) => p.message.type)).toEqual(["picture"]);
    expect(t.posted[0]!.message.bitmap).toBe(t.bitmap);
    expect(t.posted[0]!.message.edges).toEqual({ left: 0, top: 0, right: 1, bottom: 1 });
    expect(t.posted[0]!.transfer).toEqual([t.bitmap]);
    expect(t.socket().sent).toHaveLength(1); // The opening one.
    t.scope.onmessage?.({ data: { type: "drawn" } });
    await settle();

    expect(t.socket().sent).toHaveLength(2);
  });

  it("hands a picture of no view over as a backdrop, and answers it like any other", async () => {
    const t = worker();
    t.socket().onopen?.();
    t.socket().onmessage?.({ data: agentEnd().seal(pictureBytes(64, jpeg(64, 48), 0))!.buffer });
    await settle();

    const edges = { left: 0, top: 0, right: 1, bottom: 1 };
    expect(t.posted).toEqual([{ message: { type: "backdrop", bitmap: t.bitmap, edges }, transfer: [t.bitmap] }]);
    expect(t.socket().sent).toHaveLength(1);
    t.scope.onmessage?.({ data: { type: "drawn" } });
    await settle();

    expect(t.socket().sent).toHaveLength(2);
  });

  it("hands a pause over and answers it once the page says the picture is gone", async () => {
    const t = worker();
    t.socket().onopen?.();
    t.socket().onmessage?.({ data: agentEnd().seal(PAUSED)!.buffer });
    await settle();
    expect(t.posted.map((p) => p.message)).toEqual([{ type: "paused" }]);
    expect(t.socket().sent).toHaveLength(1);

    t.scope.onmessage?.({ data: { type: "drawn" } });
    await settle();

    expect(t.socket().sent).toHaveLength(2);
  });

  it.each([
    ["the connection closes", (t: ReturnType<typeof worker>) => t.socket().onclose?.()],
    ["a text message comes", (t: ReturnType<typeof worker>) => t.socket().onmessage?.({ data: "hello" })],
    ["the page stops it", (t: ReturnType<typeof worker>) => t.scope.onmessage?.({ data: { type: "stop" } })],
  ])("closes itself when %s, and never connects again", async (_name, act) => {
    const t = worker();
    t.open();
    await settle();

    act(t);
    await settle();

    expect(t.socket().closed).toBe(true);
    expect(t.isClosed()).toBe(true);
    expect(t.posted.at(-1)!.message.type).toBe("ended");
    expect(t.sockets).toHaveLength(1);
  });
});

describe("the page's side of the worker", () => {
  function view() {
    const workers: (MirrorWorker & { posted: any[] })[] = [];
    const drawn: unknown[] = [];
    let cleared = 0;
    const context = { drawImage: (image: unknown) => void drawn.push(image), clearRect: () => void cleared++ };
    const style: Record<string, string> = {};
    const canvas = { width: 300, height: 150, style, getContext: () => context } as unknown as HTMLCanvasElement;
    /** What lies on the canvas behind it: undefined once it was cleared. */
    const behind = { image: undefined as unknown, style: {} as Record<string, string>, canvas: undefined as unknown };
    const backdrop = {
      width: 0,
      height: 0,
      style: behind.style,
      getContext: () => ({
        drawImage: (image: unknown) => void (behind.image = image),
        clearRect: () => void (behind.image = undefined),
      }),
    } as unknown as HTMLCanvasElement;
    behind.canvas = backdrop;
    let nowMs = 0;
    let dateMs = 0;
    /** What the page says of a picture's place, and which it was asked about. */
    const places = { now: undefined as Placing | undefined, asked: [] as Edges[] };
    const made = createMirrorView(
      canvas,
      backdrop,
      () => {
        const worker = {
          posted: [] as any[],
          onmessage: null,
          // As a browser does: only what can be copied, and only what is enumerable, arrives.
          postMessage(message: unknown) {
            this.posted.push(structuredClone(message));
          },
        };
        workers.push(worker);
        return worker;
      },
      () => (nowMs += 2),
      () => dateMs,
      () => page.hidden,
      () => changes.push(made.isShown()),
      (edges) => {
        places.asked.push(edges);
        return places.now;
      },
    );
    const changes: boolean[] = [];
    const page = { hidden: false };
    let bitmapsClosed = 0;
    const picture = (at = 0, openMs = 3, edges = { left: 0, top: 0, right: 1, bottom: 1 }) => {
      const bitmap = { width: 64, height: 48, close: () => void bitmapsClosed++ };
      workers[at]!.onmessage?.({ data: { type: "picture", bitmap, edges, openMs, decodeMs: 9 } });
      return bitmap;
    };
    const sendBackdrop = (at = 0) => {
      const bitmap = { width: 32, height: 24, close: () => void bitmapsClosed++ };
      const edges = { left: 0, top: 0, right: 1, bottom: 1 };
      workers[at]!.onmessage?.({ data: { type: "backdrop", bitmap, edges } });
      return bitmap;
    };
    const pass = (ms: number) => void (nowMs += ms);
    /** The iPad sleeps, and the page's own clock with it. */
    const sleep = (ms: number) => void (dateMs += ms);
    return { behind, sendBackdrop, sleep, style, places, made, page, workers, canvas, drawn, picture, changes, pass, cleared: () => cleared, bitmapsClosed: () => bitmapsClosed };
  }

  it("hands the keys over by name, so that the copy holds them", () => {
    const t = view();
    const received = decodedOffer();

    t.made.start(received, "ws://localhost/mirror");

    expect(t.workers[0]!.posted).toEqual([
      { type: "start", url: "ws://localhost/mirror", mirroring, agentKey, clientKey },
    ]);
  });

  it("draws a picture, says so, and keeps the figures in memory", () => {
    const t = view();
    t.made.start(offer(), "ws://localhost/mirror");

    const bitmap = t.picture();
    t.picture(0, 5);
    t.picture(0, 100);

    expect(t.drawn[0]).toBe(bitmap);
    expect([t.canvas.width, t.canvas.height]).toEqual([64, 48]);
    expect(t.workers[0]!.posted.filter((m) => m.type === "drawn")).toHaveLength(3);
    expect(t.bitmapsClosed()).toBe(3);
    expect(t.made.figures()).toEqual({ pictures: 3, openMs: 5, decodeMs: 9, drawMs: 2 });
  });

  it("puts each picture where its part of the monitor lies, and the last one again when the view moves", () => {
    const t = view();
    const edges = { left: 0.25, top: 0, right: 0.75, bottom: 0.5 };
    t.made.start(offer(), "ws://localhost/mirror");
    t.made.place();
    expect(t.places.asked).toEqual([]);

    t.places.now = {
      box: { left: -100, top: 20, width: 800, height: 600 },
      clip: { left: 0, top: 50, width: 640, height: 480 },
    };
    t.picture(0, 3, edges);

    expect(t.places.asked).toEqual([edges]);
    // Beside the view nothing shows: the inset is from the picture's own edges.
    expect(t.style).toEqual({
      left: "-100px", top: "20px", width: "800px", height: "600px", objectFit: "fill",
      clipPath: "inset(30px 60px 90px 100px)",
    });

    t.places.now = {
      box: { left: 10, top: 60, width: 80, height: 60 },
      clip: { left: 0, top: 50, width: 640, height: 480 },
    };
    t.made.place();
    expect(t.places.asked).toEqual([edges, edges]);
    expect(t.style).toMatchObject({ left: "10px", width: "80px", clipPath: "inset(0px 0px 0px 0px)" });

    // Without a view, as styles.css has it.
    t.places.now = undefined;
    t.made.place();
    expect(Object.values(t.style).join("")).toBe("");
  });

  it.each([
    ["stop", (t: ReturnType<typeof view>) => t.made.stop()],
    ["the worker's end", (t: ReturnType<typeof view>) => t.workers[0]!.onmessage?.({ data: { type: "ended" } })],
  ])("clears the picture on %s and draws nothing that comes late", (_name, end) => {
    const t = view();
    t.made.start(offer(), "ws://localhost/mirror");
    expect(t.changes).toEqual([]);
    t.picture();
    t.picture();
    expect(t.changes).toEqual([true]);
    const before = t.cleared();

    end(t);
    t.picture();

    expect(t.cleared()).toBe(before + 1);
    expect(t.changes).toEqual([true, false]);
    expect(t.drawn).toHaveLength(2);
    expect(t.bitmapsClosed()).toBe(3);
    expect(t.workers).toHaveLength(1);
  });

  it("wipes the picture at a pause before it says so, and shows the next one again", () => {
    const t = view();
    const states: [boolean, boolean][] = [];
    t.made.start(offer(), "ws://localhost/mirror");
    t.picture();
    const said = t.workers[0]!.posted.length;
    const before = t.cleared();
    const pause = () => {
      t.workers[0]!.onmessage?.({ data: { type: "paused" } });
      states.push([t.made.isShown(), t.made.isPaused()]);
    };

    pause();
    expect(t.cleared()).toBe(before + 1);
    expect(t.workers[0]!.posted.slice(said)).toEqual([{ type: "drawn" }]);
    // It is said again every second, and each time is answered.
    pause();
    expect(t.workers[0]!.posted.slice(said)).toEqual([{ type: "drawn" }, { type: "drawn" }]);
    // The last picture doesn't come back with a move of the view.
    t.made.place();
    t.picture();
    states.push([t.made.isShown(), t.made.isPaused()]);

    expect(states).toEqual([[false, true], [false, true], [true, false]]);
    expect(t.changes).toEqual([true, false, true]);
    pause();
    t.made.stop();
    expect(t.made.isPaused()).toBe(false);
  });

  describe("the backdrop", () => {
    const part = { left: 0.25, top: 0, right: 0.75, bottom: 0.5 };

    it("lies behind the picture, where the whole monitor lies in the view, and moves with it", () => {
      const t = view();
      const whole = { left: 0, top: 0, right: 1, bottom: 1 };
      const clip = { left: 0, top: 0, width: 400, height: 300 };
      t.places.now = { box: { left: -200, top: 0, width: 800, height: 600 }, clip };
      t.made.start(offer(), "ws://localhost/mirror");
      t.picture(0, 3, part);
      const said = t.workers[0]!.posted.length;

      const bitmap = t.sendBackdrop();

      expect(t.behind.image).toBe(bitmap);
      expect(t.behind.canvas).toMatchObject({ width: 32, height: 24 });
      expect(t.behind.style).toMatchObject({ left: "-200px", clipPath: "inset(0px 200px 300px 200px)" });
      expect(t.places.asked.at(-1)).toEqual(whole);
      expect(t.workers[0]!.posted.slice(said)).toEqual([{ type: "drawn" }]);
      // The picture before it stays, and the figures are of pictures only.
      expect(t.drawn).toHaveLength(1);
      expect(t.made.figures()?.pictures).toBe(1);
      expect(t.bitmapsClosed()).toBe(2);

      t.places.now = { box: { left: -100, top: 0, width: 800, height: 600 }, clip };
      t.made.place();
      expect(t.behind.style).toMatchObject({ left: "-100px" });
      // Without a view its place isn't known, and the whole monitor behind a part of it would be wrong.
      t.places.now = undefined;
      t.made.place();
      expect(t.behind.style["visibility"]).toBe("hidden");
    });

    it("never counts as a picture: without one it isn't even drawn", () => {
      const t = view();
      t.made.start(offer(), "ws://localhost/mirror");

      t.sendBackdrop();

      expect(t.behind.image).toBeUndefined();
      expect(t.made.isShown()).toBe(false);
      expect(t.changes).toEqual([]);
      expect(t.bitmapsClosed()).toBe(1);
      expect(t.workers[0]!.posted.at(-1)).toEqual({ type: "drawn" });

      t.workers[0]!.onmessage?.({ data: { type: "paused" } });
      t.sendBackdrop();
      expect([t.behind.image, t.made.isShown(), t.made.isPaused()]).toEqual([undefined, false, true]);
    });

    it.each([
      ["a pause", (t: ReturnType<typeof view>) => t.workers[0]!.onmessage?.({ data: { type: "paused" } })],
      ["stop", (t: ReturnType<typeof view>) => t.made.stop()],
      ["the worker's end", (t: ReturnType<typeof view>) => t.workers[0]!.onmessage?.({ data: { type: "ended" } })],
    ])("is wiped with the picture on %s, and doesn't come back", (_name, end) => {
      const t = view();
      t.made.start(offer(), "ws://localhost/mirror");
      t.picture(0, 3, part);
      const bitmap = t.sendBackdrop();
      expect(t.behind.image).toBe(bitmap);
      const asked = t.places.asked.length;

      end(t);
      expect(t.behind.image).toBeUndefined();
      t.sendBackdrop();
      t.made.place();

      expect(t.behind.image).toBeUndefined();
      expect(t.places.asked).toHaveLength(asked);
      expect(t.bitmapsClosed()).toBe(3);
    });

    it("is the last picture of the whole monitor when a smaller part follows it", () => {
      const t = view();
      t.made.start(offer(), "ws://localhost/mirror");
      t.picture();
      t.picture();
      expect(t.behind.image).toBeUndefined();

      t.picture(0, 3, part);

      expect(t.behind.image).toBe(t.canvas);
      expect(t.behind.canvas).toMatchObject({ width: 64, height: 48 });
      const bitmap = t.sendBackdrop();
      t.picture(0, 3, part);
      expect(t.behind.image).toBe(bitmap);
    });
  });

  it("changes nothing for the ink when a mirroring ends before its first picture", () => {
    const t = view();
    t.made.start(offer(), "ws://localhost/mirror");

    t.made.stop();

    expect(t.changes).toEqual([]);
  });

  describe("while the page is hidden", () => {
    /** An offer as the client gives it: its keys are cleared as soon as `start` returns. */
    const receive = (t: ReturnType<typeof view>, number = mirroring) => {
      const received = { ...offer(), mirroring: number };
      t.made.start(received, "ws://localhost/mirror");
      received.agentKey.fill(0);
      received.clientKey.fill(0);
    };

    it("takes no offer, and takes the newest one, once, when it shows again", () => {
      const t = view();
      t.page.hidden = true;
      receive(t, 1);
      receive(t, 2);
      t.made.resume();
      expect(t.workers).toHaveLength(0);

      t.page.hidden = false;
      t.made.resume();
      t.made.resume();

      expect(t.workers.map((worker) => worker.posted)).toEqual([
        [{ type: "start", url: "ws://localhost/mirror", mirroring: 2, agentKey, clientKey }],
      ]);
    });

    it("forgets the offer that waits when it is stopped, and clears its keys", () => {
      const t = view();
      const slice = vi.spyOn(Uint8Array.prototype, "slice");
      t.page.hidden = true;
      receive(t);
      const copies = slice.mock.results.slice(-2).map((result) => result.value as Uint8Array);
      slice.mockRestore();
      expect(copies).toEqual([agentKey, clientKey]);

      t.made.stop();
      t.page.hidden = false;
      t.made.resume();

      expect(t.workers).toHaveLength(0);
      expect(copies).toEqual([new Uint8Array(32), new Uint8Array(32)]);
    });

    it("doesn't take an offer that ran out while the page's clock stood still", () => {
      const t = view();
      t.page.hidden = true;
      receive(t);

      t.sleep(10_000);
      t.page.hidden = false;
      t.made.resume();

      expect(t.workers).toHaveLength(0);
    });

    it.each(["tick", "resume"] as const)("wipes the keys of an offer whose 10 s are over, at the next %s", (when) => {
      const t = view();
      const slice = vi.spyOn(Uint8Array.prototype, "slice");
      t.page.hidden = true;
      receive(t);
      const copies = slice.mock.results.slice(-2).map((result) => result.value as Uint8Array);
      slice.mockRestore();
      t.pass(9_990);
      t.made.tick();
      expect(copies).toEqual([agentKey, clientKey]);

      t.pass(10);
      // Without a tick, as when Safari stopped the page's timers.
      if (when === "tick") t.made.tick();
      else {
        t.page.hidden = false;
        t.made.resume();
      }

      expect(copies).toEqual([new Uint8Array(32), new Uint8Array(32)]);
      t.page.hidden = false;
      t.made.resume();
      expect(t.workers).toHaveLength(0);
    });
  });

  it("stops the worker before it starts another", () => {
    const t = view();
    t.made.start(offer(), "ws://localhost/mirror");

    t.made.start(offer(), "ws://localhost/mirror");

    expect(t.workers[0]!.posted.at(-1)).toEqual({ type: "stop" });
  });
});

/** An offer as the decoder gives it: its keys can be read but aren't enumerable. */
function decodedOffer(): MirrorKeys {
  const result = decode(encode({ type: "MirrorOffer", seq: 1, mirroring, agentKey, clientKey }));
  if (!result.ok || result.message.type !== "MirrorOffer") throw new Error("Not an offer");
  return result.message;
}

describe("the client and the offer", () => {
  it("hands an offer of the pen session on, and clears its own copy of the keys", () => {
    const t = setup();
    const offers: MirrorKeys[] = [];
    const copies: MirrorKeys[] = [];
    t.onOffer((received) => {
      offers.push(received);
      copies.push({ ...received, agentKey: received.agentKey.slice(), clientKey: received.clientKey.slice() });
    });
    const session = t.connected();

    session.send({ type: "MirrorOffer", mirroring, agentKey, clientKey });

    expect(copies).toEqual([offer()]);
    expect(offers[0]!.agentKey).toEqual(new Uint8Array(32));
    expect(offers[0]!.clientKey).toEqual(new Uint8Array(32));
  });

  it("takes no offer before the session takes pen input, or in a pairing session", () => {
    const t = setup();
    const offers: MirrorKeys[] = [];
    t.onOffer((received) => offers.push(received));
    t.start();
    const pairing = t.answer();
    pairing.send({ type: "MirrorOffer", mirroring, agentKey, clientKey });
    pairing.ping();
    pairing.key();
    pairing.bye(1);
    t.socket().events.open();
    t.answer(DEVICE_SECRET).send({ type: "MirrorOffer", mirroring, agentKey, clientKey });

    expect(offers).toEqual([]);
  });

  it.each([
    ["the connection closes", (t: ReturnType<typeof setup>) => t.socket().events.closed()],
    ["the page stops", (t: ReturnType<typeof setup>) => t.client.stop()],
    ["the agent goes silent", (t: ReturnType<typeof setup>) => t.pass(3_100)],
  ])("ends the mirroring when %s", (_name, act) => {
    const t = setup();
    t.connected();
    const before = t.mirrorEnds();

    act(t);

    expect(t.mirrorEnds()).toBeGreaterThan(before);
  });

  it.each([1, 3, 4, 5])("ends the mirroring at Bye %i", (reason) => {
    const t = setup();
    const session = t.connected();
    const before = t.mirrorEnds();

    session.bye(reason);

    expect(t.mirrorEnds()).toBeGreaterThan(before);
  });
});

describe("the page's connection and mirroring", () => {
  afterEach(() => vi.useRealTimers());

  it("opens /mirror on the page's own host", () => {
    const code = `#${btoa(String.fromCharCode(1, ...fromHex(QR_ID), ...QR_SECRET))
      .replace(/\+/g, "-")
      .replace(/\//g, "_")
      .replace(/=/g, "")}`;
    const sockets: any[] = [];
    class Socket {
      readyState = 1;
      bufferedAmount = 0;
      sent: Uint8Array[] = [];
      constructor() {
        sockets.push(this);
      }
      send(data: Uint8Array) {
        this.sent.push(data);
      }
      close() {}
    }
    const view = Object.assign(new EventTarget(), {
      location: { hash: code, pathname: "/", search: "", protocol: "http:", host: "192.0.2.1:47810" },
      history: { replaceState: () => {} },
      crypto: globalThis.crypto,
      WebSocket: Socket,
    }) as unknown as View;
    const urls: string[] = [];
    const network = startNetwork(view, { textContent: "", dataset: {} }, {
      nowUs: () => 1_000_000n,
      surface: () => ({ width: 10, height: 10 }),
      onMirrorOffer: (_, url) => void urls.push(url),
    });
    network.tick();
    // Pairing, then the pen session on the same fake socket class.
    const answer = (psk: Uint8Array) => {
      const socket = sockets.at(-1);
      socket.onopen?.();
      const agent = respond(socket.sent[0], psk, { sessionId: sockets.length });
      socket.onmessage({ data: agent.reply.slice().buffer });
      let seq = 0;
      return (body: object) =>
        socket.onmessage({ data: agent.channel.seal(encode({ ...body, seq: seq++ } as never))!.slice().buffer });
    };
    const pairing = answer(QR_SECRET);
    pairing({ type: "Ping", sentUs: 1n });
    pairing({ type: "PairingKey", keyId: fromHex(QR_ID), key: DEVICE_SECRET.slice() });
    pairing({ type: "Bye", reason: 1 });
    const session = answer(DEVICE_SECRET);
    session({ type: "HelloAck", version: 0, maxRateHz: 240, contactTimeoutMs: 100, rangeTimeoutMs: 250 });
    session({ type: "MirrorOffer", mirroring, agentKey, clientKey });

    expect(urls).toEqual(["ws://192.0.2.1:47810/mirror"]);
  });
});
