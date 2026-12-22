import { afterEach, describe, expect, it, vi } from "vitest";
import { startNetwork, type View } from "../src/page/network";
import { statusText } from "../src/page/status";
import { decode } from "../src/protocol/decode";
import { fromHex, respond } from "./fakeAgent";
import { QR_ID, QR_SECRET } from "./harness";

const code = `#${btoa(String.fromCharCode(1, ...fromHex(QR_ID), ...QR_SECRET))
  .replace(/\+/g, "-")
  .replace(/\//g, "_")
  .replace(/=/g, "")}`;

class FakeWebSocket {
  static all: FakeWebSocket[] = [];
  readyState = 1;
  bufferedAmount = 0;
  sent: Uint8Array[] = [];
  closed = false;
  binaryType = "";
  onopen: (() => void) | null = null;
  onclose: (() => void) | null = null;
  onmessage: ((event: { data: ArrayBuffer }) => void) | null = null;

  constructor(readonly url: string) {
    FakeWebSocket.all.push(this);
  }

  send(data: Uint8Array): void {
    this.sent.push(data);
  }

  close(): void {
    this.closed = true;
  }
}

function fakeView(hash: string, random = true) {
  const location = { hash, pathname: "/", search: "", protocol: "http:", host: "localhost:5173" };
  const view = Object.assign(new EventTarget(), {
    location,
    history: { replaceState: () => void (location.hash = "") },
    crypto: random ? { getRandomValues: <T>(array: T) => globalThis.crypto.getRandomValues(array as never) as T } : {},
    WebSocket: FakeWebSocket,
  });
  return view as unknown as View & EventTarget & { location: typeof location };
}

const line = { textContent: "", dataset: {} as Record<string, string> };
const start = (view: View) =>
  startNetwork(view, line, { nowUs: () => BigInt(Date.now()) * 1000n, surface: () => ({ width: 10, height: 10 }) });

afterEach(() => {
  FakeWebSocket.all = [];
  line.textContent = "";
});

describe("the page's connection", () => {
  it("opens without a code: says so and connects to nothing", () => {
    const network = start(fakeView(""));
    network.tick();
    expect(line.textContent).toBe(statusText("no-code"));
    expect(line.dataset["status"]).toBe("no-code");
    expect(FakeWebSocket.all).toHaveLength(0);
  });

  it("clears the fragment at once and connects to its own host", () => {
    const view = fakeView(code);
    start(view);
    expect(view.location.hash).toBe("");
    expect(FakeWebSocket.all.map((s) => s.url)).toEqual(["ws://localhost:5173/pen"]);
    expect(line.textContent).toBe(statusText("connecting"));
  });

  it.each([
    ["a bad link", "#nonsense", true, "bad-link"],
    ["no secure randomness", code, false, "no-random"],
  ] as const)("refuses %s, after clearing the fragment", (_name, hash, random, shown) => {
    const view = fakeView(hash, random);
    const never = vi.spyOn(Math, "random");
    start(view);
    expect(view.location.hash).toBe("");
    expect(line.textContent).toBe(statusText(shown));
    expect(FakeWebSocket.all).toHaveLength(0);
    expect(never).not.toHaveBeenCalled();
    never.mockRestore();
  });

  it("starts over with a new code put in the address of the open page", () => {
    const view = fakeView("");
    start(view);
    view.location.hash = code;
    view.dispatchEvent(new Event("hashchange"));
    expect(view.location.hash).toBe("");
    expect(FakeWebSocket.all).toHaveLength(1);
    view.location.hash = code;
    view.dispatchEvent(new Event("hashchange"));
    expect(FakeWebSocket.all[0]!.closed).toBe(true);
    expect(FakeWebSocket.all).toHaveLength(2);
  });

  it("passes frames on once the session takes pen input", () => {
    const network = start(fakeView(code));
    const frame = new Uint8Array(8);
    network.sendFrame(frame, true);
    const socket = FakeWebSocket.all[0]!;
    socket.onopen!();
    const agent = respond(socket.sent[0]!, QR_SECRET, { sessionId: 1 });
    socket.onmessage!({ data: agent.reply.slice().buffer });
    const first = decode(agent.channel.open(socket.sent.at(-1)!)!);
    expect(first.ok && first.message.type).toBe("DeviceName");
    const sent = socket.sent.length;
    network.sendFrame(frame, true);
    expect(socket.sent).toHaveLength(sent); // Pairing takes no pen input.
  });

  it.each([
    "connecting",
    "waiting",
    "connected",
    "code-used",
    "refused",
    "update",
    "busy",
    "paused",
    "lost",
    "gave-up",
    "removed",
    "ended",
    "no-code",
    "bad-link",
    "no-random",
  ] as const)("has plain words for %s", (status) => {
    expect(statusText(status).length).toBeGreaterThan(5);
  });

  it("asks for Deny when the code was used, and says when it is waiting", () => {
    expect(statusText("code-used")).toContain("choose Deny on your PC");
    expect(statusText("waiting")).toBe("Waiting for approval on your PC");
  });
});
