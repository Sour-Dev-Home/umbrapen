import { describe, expect, it } from "vitest";
import { encode } from "../src/protocol/encode";
import { decode } from "../src/protocol/decode";
import { PageDelay } from "../src/session/pageDelay";
import { ButtonKind, ButtonPhase, MirrorSignalKind, PenPhase, ToolId } from "../src/protocol/message";
import { DEVICE_ID, DEVICE_SECRET, QR_ID, setup, type AgentSession } from "./harness";
import { fromHex, toHex } from "./fakeAgent";

const flip = (bytes: Uint8Array) => bytes.map((b, i) => (i === bytes.length - 1 ? b ^ 1 : b));
const refused = (keyId: string, reason: number) => fromHex(`04${keyId}0${reason}`);

/** A PenFrame as FrameBuilder writes it, with its own seq. */
const frame = () =>
  encode({
    type: "PenFrame",
    seq: 77,
    stroke: 1,
    sentUs: 1n,
    real: [
      {
        timeUs: 1n,
        x: 0.5,
        y: 0.5,
        pressure: 0.5,
        altitudeRad: NaN,
        azimuthRad: NaN,
        hoverZ: NaN,
        phase: PenPhase.Move,
        flags: 0,
        updateIndex: 0,
      },
    ],
    predicted: [],
  });

describe("the handshake", () => {
  it("sends HandshakeInit once the socket is open, and the same one every 250 ms for 5 s", () => {
    const t = setup();
    t.client.start({ keyId: fromHex(QR_ID), key: new Uint8Array(32) });
    expect(t.socket().sent).toHaveLength(0);
    t.socket().events.open();
    expect(t.socket().sent[0]).toHaveLength(66);
    t.pass(240);
    expect(t.socket().sent).toHaveLength(1);
    t.pass(10);
    expect(t.socket().sent).toHaveLength(2);
    t.pass(10_000);
    expect(t.socket().sent).toHaveLength(20);
    expect(new Set(t.socket().sent.map(toHex)).size).toBe(1);
    expect(t.status()).toBe("refused");
    expect(t.socket().closed).toBe(true);
  });

  it("says it can't connect when the socket never opened", () => {
    const t = setup();
    t.client.start({ keyId: fromHex(QR_ID), key: new Uint8Array(32) });
    t.socket().events.closed();
    t.pass(5_000);
    expect(t.sockets.length).toBeGreaterThan(1);
    expect(t.status()).toBe("gave-up");
  });

  it("survives a forged reply and takes the true one", () => {
    const t = setup();
    t.start();
    t.socket().events.message(Uint8Array.from([2, ...fromHex(QR_ID), ...new Uint8Array(52).fill(3)]));
    const session = t.answer();
    expect(session.of("DeviceName")).toHaveLength(1);
  });

  it.each([
    [2, "code-used"],
    [1, "update"],
  ])("shows a Refused with reason %i as a hint only", (reason, shown) => {
    const t = setup();
    t.start();
    t.socket().events.message(refused(QR_ID, reason));
    expect(t.status()).toBe(shown);
    t.pass(250);
    expect(t.socket().sent).toHaveLength(2); // It goes on resending.
    const session = t.answer();
    expect(session.of("DeviceName")).toHaveLength(1);
  });

  it("ends with the hint when no reply comes", () => {
    const t = setup();
    t.start();
    t.socket().events.message(refused(QR_ID, 2));
    t.pass(5_000);
    expect(t.status()).toBe("code-used");
    expect(t.sockets).toHaveLength(1);
  });

  it("ignores a Refused for another key id, and one after the handshake", () => {
    const t = setup();
    t.start();
    t.socket().events.message(refused(DEVICE_ID, 2));
    expect(t.status()).toBe("connecting");
    const session = t.answer();
    session.ping();
    t.socket().events.message(refused(QR_ID, 2));
    expect(t.status()).toBe("waiting");
  });
});

describe("pairing", () => {
  it("sends DeviceName every 250 ms and waits only once the agent pings", () => {
    const t = setup();
    t.start();
    const session = t.answer();
    t.pass(500);
    expect(session.of("DeviceName").map((m) => m.name)).toEqual(["Test pad", "Test pad", "Test pad"]);
    expect(session.of("Hello")).toHaveLength(0);
    expect(t.status()).toBe("connecting");
    session.ping(42n);
    expect(t.status()).toBe("waiting");
    const [pong] = session.of("Pong");
    expect(pong).toMatchObject({ pingUs: 42n, receivedUs: 1_500_000n, sentUs: 1_500_000n });
  });

  it("answers every copy of the key and reconnects with it after Bye (finished)", () => {
    const t = setup();
    t.start();
    const session = t.answer();
    session.ping();
    session.key();
    session.key();
    expect(session.of("PairingKeyAck").map((m) => toHex(m.keyId))).toEqual([DEVICE_ID, DEVICE_ID]);
    const names = session.of("DeviceName").length;
    t.pass(500);
    expect(session.of("DeviceName")).toHaveLength(names);
    expect(t.sockets).toHaveLength(1);

    session.bye(1);
    expect(t.sockets).toHaveLength(2);
    expect(t.sockets[0]!.closed).toBe(true);
    t.socket().events.open();
    expect(t.keyIdOf(t.socket().sent[0]!)).toBe(DEVICE_ID);
    expect(t.answer().of("Hello")).toHaveLength(1);
  });

  it("tries the device key when the connection is lost after it has the key", () => {
    const t = setup();
    t.start();
    const session = t.answer();
    session.key();
    t.socket().events.closed();
    t.pass(500);
    t.socket().events.open();
    expect(t.keyIdOf(t.socket().sent[0]!)).toBe(DEVICE_ID);
  });

  it("starts one new handshake with the code when the agent never answers the name", () => {
    const t = setup();
    t.start();
    t.answer();
    t.pass(3_010);
    expect(t.sockets).toHaveLength(2);
    t.socket().events.open();
    expect(t.keyIdOf(t.socket().sent[0]!)).toBe(QR_ID);
    t.answer();
    t.pass(10_000);
    expect(t.sockets).toHaveLength(2);
    expect(t.status()).toBe("gave-up");
  });

  it("never uses the code again once the agent was heard", () => {
    const t = setup();
    t.start();
    t.answer().ping();
    t.pass(20_000);
    expect(t.sockets).toHaveLength(1);
    expect(t.status()).toBe("gave-up");
  });

  it.each([
    [1, "refused"],
    [2, "busy"],
    [3, "refused"],
    [4, "paused"],
    [5, "removed"],
    [99, "refused"],
  ])("stops at Bye %i without a key, showing %s", (reason, shown) => {
    const t = setup();
    t.start();
    const session = t.answer();
    session.ping();
    session.bye(reason);
    expect(t.status()).toBe(shown);
    t.pass(60_000);
    expect(t.sockets).toHaveLength(1);
    expect(t.socket().closed).toBe(true);
  });

  it("forgets the key when the PC couldn't save the device (Bye pairing denied)", () => {
    const t = setup();
    t.start();
    const session = t.answer();
    session.key();
    session.bye(3);
    t.pass(60_000);
    expect(t.sockets).toHaveLength(1);
    expect(t.status()).toBe("refused");
  });
});

describe("the pen session", () => {
  it("says Hello every 250 ms until HelloAck, and then it is connected", () => {
    const t = setup();
    const session = t.paired();
    t.pass(500);
    expect(session.of("Hello")).toHaveLength(3);
    expect(session.of("Hello")[0]).toMatchObject({
      minVersion: 0,
      maxVersion: 0,
      clientKind: 1,
      // Not bit 7: the page has no pen feel of its own.
      capabilities: 0b11,
      surfaceWidthPt: 1000,
      surfaceHeightPt: 700,
    });
    session.ack();
    t.pass(1_000);
    expect(session.of("Hello")).toHaveLength(3);
    expect(t.status()).toBe("connected");
  });

  it("says Hello again when the surface changes size, until it is acknowledged", () => {
    const t = setup();
    const session = t.connected();
    t.surface.width = 700;
    t.surface.height = 1000;
    t.pass(260);
    expect(session.of("Hello").slice(1).map((m) => m.surfaceWidthPt)).toEqual([700, 700]);
    session.ack();
    t.pass(1_000);
    expect(session.of("Hello")).toHaveLength(3);
  });

  it("waits for a surface with a size before it says Hello", () => {
    const t = setup();
    t.surface.width = 0;
    const session = t.paired();
    t.pass(500);
    expect(session.of("Hello")).toHaveLength(0);
    t.surface.width = 10;
    t.pass(10);
    expect(session.of("Hello")).toHaveLength(1);
  });

  it("sends no pen input before it accepts it, at any step", () => {
    const t = setup();
    const frames = (s: AgentSession) => s.of("PenFrame").length;
    t.client.sendFrame(frame(), false);
    t.start();
    t.client.sendFrame(frame(), true);
    expect(t.socket().sent).toHaveLength(1);
    const pairing = t.answer();
    t.client.sendFrame(frame(), true);
    pairing.key();
    t.client.sendFrame(frame(), true);
    pairing.bye(1);
    t.socket().events.open();
    const session = t.answer();
    t.client.sendFrame(frame(), true);
    expect([frames(pairing), frames(session)]).toEqual([0, 0]);
    session.ack();
    t.client.sendFrame(frame(), false);
    expect(frames(session)).toBe(1);
  });

  it("numbers frames with the session's own seq, without changing the builder's bytes", () => {
    const t = setup();
    const session = t.connected();
    const original = frame();
    t.client.sendFrame(original, false);
    t.client.sendFrame(original, false);
    expect(session.messages().map((m) => m.seq)).toEqual([0, 1, 2]);
    const decoded = decode(original);
    expect(decoded.ok && decoded.message.seq).toBe(77);
  });

  it("drops movement while the socket is backed up, but never the end of a stroke", () => {
    const t = setup();
    const session = t.connected();
    t.socket().buffered = 1_200;
    t.client.sendFrame(frame(), false);
    expect(session.of("PenFrame")).toHaveLength(1);
    t.socket().buffered = 1_201;
    t.client.sendFrame(frame(), false);
    expect(session.of("PenFrame")).toHaveLength(1);
    t.client.sendFrame(frame(), true);
    expect(session.of("PenFrame")).toHaveLength(2);
  });

  it("says whether it handed a frame to the socket", () => {
    const t = setup();
    expect(t.client.sendFrame(frame(), true)).toBe(false);
    t.connected();
    expect(t.client.sendFrame(frame(), false)).toBe(true);
    t.socket().buffered = 5_000;
    expect([t.client.sendFrame(frame(), false), t.client.sendFrame(frame(), true)]).toEqual([false, true]);
    expect(t.client.sentBytes()).toBeGreaterThan(100);
    expect(t.client.buffered()).toBe(5_000);
  });

  it("sends the page's figures in an open pen session, and only when nothing waits in the socket", () => {
    const t = setup();
    const figures = new PageDelay();
    figures.frame(0, 1, 2, 3);
    const report = figures.take()!;
    t.client.sendDiagnostics(report); // No session at all.
    const session = t.connected();
    t.socket().buffered = 1;
    t.client.sendDiagnostics(report);
    expect(session.of("Diagnostics")).toHaveLength(0);
    t.socket().buffered = 0;
    t.client.sendDiagnostics(report);
    expect(session.of("Diagnostics")).toEqual([expect.objectContaining({ event: report.event })]);
  });

  it("sends a finger tap once, as one ButtonEvent that has ended", () => {
    const t = setup();
    const session = t.connected();
    t.client.sendTap(ButtonKind.TwoFingerTap, 123n);
    t.pass(1_000);
    expect(session.of("ButtonEvent")).toEqual([
      expect.objectContaining({ kind: 3, phase: ButtonPhase.Ended, timeUs: 123n }),
    ]);
  });

  it("drops a tap outside an open pen session, and never sends it later", () => {
    const t = setup();
    t.client.sendTap(ButtonKind.TwoFingerTap, 1n); // No session at all.
    t.start();
    const pairing = t.answer();
    t.client.sendTap(ButtonKind.TwoFingerTap, 2n); // A pairing session.
    pairing.ping();
    pairing.key();
    pairing.bye(1);
    t.socket().events.open();
    const session = t.answer();
    t.client.sendTap(ButtonKind.TwoFingerTap, 3n); // Before HelloAck.
    session.ack();
    t.socket().buffered = 100_000;
    t.client.sendTap(ButtonKind.TwoFingerTap, 4n); // A backed-up socket would queue it.
    t.socket().buffered = 0;
    t.socket().events.closed();
    t.client.sendTap(ButtonKind.TwoFingerTap, 5n); // The connection is lost.
    t.pass(500);
    t.socket().events.open();
    const again = t.answer();
    again.ack();
    t.pass(1_000);
    expect([...pairing.of("ButtonEvent"), ...session.of("ButtonEvent"), ...again.of("ButtonEvent")]).toEqual([]);
    t.client.sendTap(ButtonKind.ThreeFingerTap, 6n); // The control: the new session takes taps.
    expect(again.of("ButtonEvent").map((e) => e.timeUs)).toEqual([6n]);
  });

  it("sends a button of the bar once, as one ToolEvent, and only in an open pen session", () => {
    const t = setup();
    t.client.sendTool(ToolId.Undo, 1n); // No session at all.
    const session = t.connected();
    t.socket().buffered = 100_000;
    t.client.sendTool(ToolId.Undo, 2n); // A backed-up socket would queue it.
    t.socket().buffered = 0;
    t.client.sendTool(ToolId.Redo, 3n);
    t.pass(1_000);
    expect(session.of("ToolEvent")).toEqual([
      expect.objectContaining({ tool: 2, phase: ButtonPhase.Ended, timeUs: 3n }),
    ]);
  });

  it("sends a touch while mirroring only when nothing waits, and a stop always, in an open pen session", () => {
    const t = setup();
    expect(t.client.sendMirrorSignal(MirrorSignalKind.Stop, 1n)).toBe(false); // No session at all.
    const session = t.connected();
    t.socket().buffered = 100_000;
    expect(t.client.sendMirrorSignal(MirrorSignalKind.Touch, 2n)).toBe(false);
    expect(t.client.sendMirrorSignal(MirrorSignalKind.Stop, 3n)).toBe(true);
    t.socket().buffered = 0;
    expect(t.client.sendMirrorSignal(MirrorSignalKind.Touch, 4n)).toBe(true);
    expect(session.of("MirrorSignal")).toEqual([
      expect.objectContaining({ kind: 2, timeUs: 3n }),
      expect.objectContaining({ kind: 1, timeUs: 4n }),
    ]);
  });

  it("sends a wished view once, says its number, and only in an open pen session", () => {
    const t = setup();
    const part = { left: 0.25, top: 0.5, size: 0.5 };
    expect(t.client.sendView(part, 1n)).toBeUndefined(); // No session at all.
    const session = t.connected();
    t.socket().buffered = 100_000;
    expect(t.client.sendView(part, 2n)).toBeUndefined(); // A backed-up socket would queue it.
    t.socket().buffered = 0;
    const seq = t.client.sendView(part, 3n);
    t.pass(1_000);
    expect(session.of("WantedView")).toEqual([expect.objectContaining({ ...part, timeUs: 3n, seq })]);
  });

  it("hands on the PC's view, and that there is none once the session is over", () => {
    const t = setup();
    const session = t.connected();
    const area = { left: 0, top: 0, right: 1920, bottom: 1080 };
    const view = { left: 0, top: 0, right: 960, bottom: 540 };
    const shown = { type: "ShownView", number: 3, answers: 9, monitorWidth: 1920, monitorHeight: 1080, area, view, fingers: 1 } as const;
    session.send(shown);
    expect(t.views.at(-1)).toMatchObject({ number: 3, answers: 9, area, view, fingers: 1 });
    t.socket().events.closed();
    expect(t.views.at(-1)).toBeUndefined();
    expect(t.views).toHaveLength(2);
  });

  // 0x17 is the PC's address, which is for the app; 0x7e stands for whatever a later PC says that this page doesn't know.
  it.each([
    ["0x17", 0x17],
    ["0x7e", 0x7e],
  ])("connects and draws when the PC says %s before each acknowledgement", (_name, type) => {
    const t = setup();
    const session = t.paired();
    const body = [192, 168, 1, 20];
    const packet = () => session.channel.seal(new Uint8Array([0, type, 8 + body.length, 0, 0, 0, 0, 0, ...body]))!;
    for (let i = 0; i < 2; i++) {
      t.socket().events.message(packet());
      session.ack();
    }
    expect(t.status()).toBe("connected");
    expect(t.client.sendFrame(frame(), true)).toBe(true);
    expect(session.of("PenFrame")).toHaveLength(1);
    expect(t.sockets.filter((s) => !s.closed)).toEqual([t.socket()]);
    expect(JSON.stringify(t.statuses)).not.toContain("192");
  });

  it("answers pings in any order, once each, and ignores forged packets", () => {
    const t = setup();
    const session = t.connected();
    const first = session.seal({ type: "Ping", sentUs: 1n });
    const second = session.seal({ type: "Ping", sentUs: 2n });
    t.socket().events.message(second);
    t.socket().events.message(flip(first));
    t.socket().events.message(first);
    t.socket().events.message(first);
    t.socket().events.message(second);
    expect(session.of("Pong").map((m) => m.pingUs)).toEqual([2n, 1n]);
  });

  it("ends after 3 s without a valid packet: forged and repeated ones don't count", () => {
    const t = setup();
    const session = t.connected();
    const packet = session.seal({ type: "Ping", sentUs: 1n });
    t.socket().events.message(packet);
    for (let i = 0; i < 4; i++) {
      t.pass(750);
      t.socket().events.message(packet);
      t.socket().events.message(flip(packet));
    }
    expect(t.status()).toBe("connected");
    t.pass(20);
    expect(t.status()).toBe("lost");
  });

  it("is not revived by a packet that comes after the limit", () => {
    const t = setup();
    const session = t.connected();
    const late = session.seal({ type: "Ping", sentUs: 1n });
    const before = session.of("Pong").length;
    // The timer slept: only the clock moved on.
    t.sleep(4_000);
    t.socket().events.message(late);
    expect(session.of("Pong")).toHaveLength(before);
    expect(t.status()).toBe("lost");
  });

  it("retries with the device key, with a growing delay and an end", () => {
    const t = setup();
    t.connected();
    t.socket().events.closed();
    expect(t.status()).toBe("lost");
    const before = t.sockets.length;
    const delays: number[] = [];
    for (let attempt = 0; attempt < 8; attempt++) {
      let waited = 0;
      while (t.sockets.length === before + attempt) {
        t.pass(100);
        waited += 100;
      }
      delays.push(waited);
      t.socket().events.open();
      expect(t.keyIdOf(t.socket().sent[0]!)).toBe(DEVICE_ID);
      expect(t.socket().sent[0]![1]).toBe(1); // The same suite.
      t.pass(5_000);
    }
    expect(delays).toEqual([500, 1_000, 2_000, 4_000, 8_000, 16_000, 30_000, 30_000]);
    t.pass(120_000);
    expect(t.sockets).toHaveLength(before + 8);
    expect(t.status()).toBe("gave-up");
  });

  it("starts the delays over after a session that worked", () => {
    const t = setup();
    t.connected();
    for (let i = 0; i < 3; i++) {
      t.socket().events.closed();
      const count = t.sockets.length;
      t.pass(500);
      expect(t.sockets).toHaveLength(count + 1);
      t.socket().events.open();
      t.answer().ack();
      expect(t.status()).toBe("connected");
    }
  });

  it.each([
    [2, "busy"],
    [4, "paused"],
  ])("tries again after Bye %i, and keeps saying %s", (reason, shown) => {
    const t = setup();
    const session = t.connected();
    session.bye(reason);
    expect(t.status()).toBe(shown);
    t.pass(500);
    expect(t.sockets).toHaveLength(3);
    t.socket().events.open();
    const next = t.answer();
    expect(t.status()).toBe(shown);
    next.ack();
    expect(t.status()).toBe("connected");
  });

  it.each([
    [2, "busy"],
    [4, "paused"],
  ])("doesn't give up after Bye %i: the user may take long", (reason, shown) => {
    const t = setup();
    t.connected().bye(reason);
    // A paused agent answers nothing at all.
    t.pass(600_000);
    expect(t.status()).toBe(shown);
    const count = t.sockets.length;
    t.pass(36_000);
    expect(t.sockets.length).toBeGreaterThan(count);
  });

  it("comes back within 2.5 s of the PC answering again, however long the pause was", () => {
    const t = setup();
    t.connected().bye(4);
    t.pass(600_000);
    // The worst moment: a try has just ended.
    let count = t.sockets.length;
    while (t.sockets.length === count) t.pass(10);
    t.pass(5_000);
    count = t.sockets.length;
    t.pass(2_500);
    expect(t.sockets.length).toBeGreaterThan(count);
    t.socket().events.open();
    t.answer().ack();
    expect(t.status()).toBe("connected");
  });

  it("keeps its key when the connection drops just as it comes back from a long pause", () => {
    const t = setup();
    t.connected().bye(4);
    t.pass(600_000);
    const count = t.sockets.length;
    while (t.sockets.length === count) t.pass(10);
    t.socket().events.open();
    t.answer();
    t.socket().events.closed();
    expect(t.status()).toBe("paused");
    t.pass(2_500);
    t.socket().events.open();
    t.answer().ack();
    expect(t.status()).toBe("connected");
  });

  it("starts every handshake with a new ephemeral key", () => {
    // The agent answers a repeated packet with its old reply, and the same keys would count from 0 again.
    const t = setup();
    t.start();
    t.answer();
    t.pass(3_010);
    t.socket().events.open();
    const pairing = t.answer();
    pairing.key();
    pairing.bye(1);
    for (let i = 0; i < 3; i++) {
      t.socket().events.open();
      t.answer().ack();
      t.socket().events.closed();
      t.pass(500);
    }
    const inits = t.sockets.filter((s) => s.sent.length > 0).map((s) => toHex(s.sent[0]!.subarray(18, 50)));
    expect(inits).toHaveLength(5);
    expect(new Set(inits).size).toBe(5);
  });

  it("wipes both keys when it is done with them", () => {
    const t = setup();
    const keys = t.client as unknown as { code?: { key: Uint8Array }; device?: { key: Uint8Array } };
    t.start();
    const code = keys.code!.key;
    const pairing = t.answer();
    pairing.key();
    pairing.bye(1);
    expect(code.every((byte) => byte === 0)).toBe(true);

    const device = keys.device!.key;
    expect(device).toEqual(DEVICE_SECRET);
    t.client.stop();
    expect(device.every((byte) => byte === 0)).toBe(true);
    expect([keys.code, keys.device]).toEqual([undefined, undefined]);
  });

  it.each([
    [1, "ended"],
    [3, "refused"],
    [5, "removed"],
    [0, "ended"],
    [7, "ended"],
  ])("stops at Bye %i, showing %s", (reason, shown) => {
    const t = setup();
    t.connected().bye(reason);
    expect(t.status()).toBe(shown);
    t.pass(120_000);
    expect(t.sockets).toHaveLength(2);
    expect(t.socket().closed).toBe(true);
    t.client.sendFrame(frame(), true);
  });

  it("stays removed when the PC closes the connection right behind its goodbye", () => {
    const t = setup();
    const session = t.connected();
    const shown = t.statuses.length;
    session.bye(5);
    t.socket().events.closed();
    t.pass(120_000);
    t.client.wake();
    t.pass(1_000);
    expect(t.statuses.slice(shown)).toEqual(["removed"]);
    expect(t.sockets).toHaveLength(2);
  });

  it("ignores events of a socket it has left", () => {
    const t = setup();
    t.connected();
    t.sockets[0]!.events.closed();
    expect(t.status()).toBe("connected");
  });

  it("stops for good", () => {
    const t = setup();
    t.connected();
    t.client.stop();
    t.pass(60_000);
    expect(t.sockets).toHaveLength(2);
    expect(t.socket().closed).toBe(true);
  });
});

describe("connecting again when the page is woken", () => {
  it("tries at once, and the try costs none of the waits", () => {
    const t = setup();
    t.connected();
    t.socket().events.closed();
    const before = t.sockets.length;
    for (let i = 1; i <= 20; i++) {
      t.client.wake();
      expect(t.sockets).toHaveLength(before + i);
      t.socket().events.open();
      expect(t.keyIdOf(t.socket().sent[0]!)).toBe(DEVICE_ID);
      t.pass(5_010); // Unanswered: back to waiting.
    }
    expect(t.status()).toBe("lost");
  });

  it("starts a try that is under way over, at no cost either", () => {
    const t = setup();
    t.connected();
    t.socket().events.closed();
    t.pass(500);
    const before = t.sockets.length;
    for (let i = 1; i <= 20; i++) {
      t.sleep(1_000);
      t.client.wake();
    }
    expect(t.sockets).toHaveLength(before + 20);
    expect(t.status()).toBe("lost");
  });

  it("leaves a session that slept past its limit and tries at once", () => {
    const t = setup();
    t.connected();
    t.sleep(60_000);
    const before = t.sockets.length;
    t.client.wake();
    expect(t.sockets).toHaveLength(before + 1);
    expect(t.status()).toBe("lost");
    t.socket().events.open();
    t.answer().ack();
    expect(t.status()).toBe("connected");
  });

  it("starts a pairing handshake over, rather than ending it for the time it slept", () => {
    const t = setup();
    t.start();
    t.sleep(20_000);
    t.client.wake();
    expect(t.sockets).toHaveLength(2);
    t.socket().events.open();
    expect(t.keyIdOf(t.socket().sent[0]!)).toBe(QR_ID);
    expect(t.status()).toBe("connecting");
  });

  it("ignores a wake that comes within a second of the last", () => {
    const t = setup();
    t.connected();
    t.socket().events.closed();
    const before = t.sockets.length;
    t.client.wake();
    t.sleep(990);
    t.client.wake();
    expect(t.sockets).toHaveLength(before + 1);
    t.sleep(10);
    t.client.wake();
    expect(t.sockets).toHaveLength(before + 2);
  });

  it("makes up for an ignored wake when the second is over, once, unless the try has reached the PC", () => {
    for (const reached of [false, true]) {
      const t = setup();
      t.connected();
      t.socket().events.closed();
      const before = t.sockets.length;
      t.client.wake(); // Visible again, the Wi-Fi still down.
      t.sleep(600);
      t.client.wake(); // Online.
      if (reached) t.socket().events.open();
      t.pass(300);
      expect(t.sockets).toHaveLength(before + 1);
      t.pass(1_500);
      expect(t.sockets).toHaveLength(before + (reached ? 1 : 2));
    }
  });

  it("opens one socket when leaving a dead session already tries again", () => {
    const t = setup();
    t.start();
    t.answer(); // Pairing, and nothing heard from the agent yet.
    t.sleep(60_000);
    const before = t.sockets.length;
    t.client.wake();
    expect(t.sockets).toHaveLength(before + 1);
  });

  it("doesn't start over a try that was told the code is used, so that the warning stays", () => {
    const t = setup();
    t.start();
    t.socket().events.message(refused(QR_ID, 2));
    t.sleep(20_000);
    t.client.wake();
    expect(t.sockets).toHaveLength(1);
    t.pass(10);
    expect(t.status()).toBe("code-used");
  });

  it("does nothing to a session that is alive, or after an end", () => {
    const t = setup();
    t.client.wake();
    t.connected();
    const before = t.sockets.length;
    t.client.wake();
    expect(t.sockets).toHaveLength(before);
    t.client.stop();
    t.client.wake();
    expect(t.sockets).toHaveLength(before);
  });

  it("says the PC can't be reached after four tries, until it is back", () => {
    const t = setup();
    t.connected();
    t.socket().events.closed();
    // The waits of 0.5, 1, 2 and 4 s, and 5 s for each try.
    t.pass(20_000);
    expect(t.status()).toBe("lost");
    t.pass(10_000);
    expect(t.status()).toBe("unreachable");
    const before = t.sockets.length;
    while (t.sockets.length === before) t.pass(10);
    t.socket().events.open();
    t.answer().ack();
    expect(t.status()).toBe("connected");
  });
});
