import { describe, expect, it } from "vitest";
import { penUrl, webSocketConnect } from "../src/session/transport";

class FakeWebSocket {
  static last: FakeWebSocket;
  binaryType = "blob";
  readyState = 0;
  bufferedAmount = 0;
  closed = false;
  sent: unknown[] = [];
  onopen: (() => void) | null = null;
  onclose: (() => void) | null = null;
  onmessage: ((event: { data: unknown }) => void) | null = null;

  constructor(readonly url: string) {
    FakeWebSocket.last = this;
  }

  send(data: unknown): void {
    this.sent.push(data);
  }

  close(): void {
    this.closed = true;
  }
}

function open() {
  const events: unknown[] = [];
  const connect = webSocketConnect(FakeWebSocket as unknown as typeof WebSocket, "ws://pc:1/pen");
  const socket = connect({
    open: () => events.push("open"),
    message: (bytes) => events.push([...bytes]),
    closed: () => events.push("closed"),
  });
  return { socket, events, web: FakeWebSocket.last };
}

describe("the transport", () => {
  it("goes to the page's own host on /pen", () => {
    expect(penUrl({ protocol: "http:", host: "192.168.1.2:5000" })).toBe("ws://192.168.1.2:5000/pen");
    expect(penUrl({ protocol: "https:", host: "pc" })).toBe("wss://pc/pen");
  });

  it("sends one binary message per datagram, and only while open", () => {
    const { socket, web } = open();
    expect([web.url, web.binaryType]).toEqual(["ws://pc:1/pen", "arraybuffer"]);
    socket.send(Uint8Array.of(1));
    expect(web.sent).toEqual([]);
    web.readyState = 1;
    socket.send(Uint8Array.of(2, 3));
    expect(web.sent).toEqual([Uint8Array.of(2, 3)]);
    web.bufferedAmount = 99;
    expect(socket.buffered()).toBe(99);
  });

  it("counts the bytes it was given to send, which a closed socket doesn't take", () => {
    const { socket, web } = open();
    socket.send(Uint8Array.of(1));
    expect(socket.sentBytes()).toBe(0);
    web.readyState = 1;
    socket.send(Uint8Array.of(2, 3));
    socket.send(Uint8Array.of(4));
    expect(socket.sentBytes()).toBe(3);
  });

  it("passes on binary messages and ignores text", () => {
    const { events, web } = open();
    web.onopen!();
    web.onmessage!({ data: Uint8Array.of(4, 5).buffer });
    web.onmessage!({ data: "text" });
    web.onclose!();
    expect(events).toEqual(["open", [4, 5], "closed"]);
  });

  it("closes the socket", () => {
    const { socket, web } = open();
    socket.close();
    expect(web.closed).toBe(true);
  });
});
