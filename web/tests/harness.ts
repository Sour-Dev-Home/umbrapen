// A fake socket, clock and agent around the client session.
import { decode } from "../src/protocol/decode";
import { encode } from "../src/protocol/encode";
import type { Message, ShownView } from "../src/protocol/message";
import type { Channel } from "../src/session/channel";
import { Client, type MirrorKeys, type Status } from "../src/session/client";
import type { SocketEvents } from "../src/session/transport";
import { fromHex, respond, toHex } from "./fakeAgent";

export const QR_ID = "a0a1a2a3a4a5a6a7a8a9aaabacadaeaf";
export const DEVICE_ID = "d0d1d2d3d4d5d6d7d8d9dadbdcdddedf";
export const QR_SECRET = new Uint8Array(32).fill(0x11);
export const DEVICE_SECRET = new Uint8Array(32).fill(0x22);

export interface FakeSocket {
  events: SocketEvents;
  sent: Uint8Array[];
  buffered: number;
  closed: boolean;
}

type Body = Message extends infer M ? (M extends Message ? Omit<M, "seq"> : never) : never;

/** The agent's end of one session on one socket. */
export class AgentSession {
  private read = 0;
  private seq = 0;
  readonly got: Message[] = [];

  constructor(
    readonly socket: FakeSocket,
    readonly channel: Channel,
  ) {}

  /** Every message the client has sent in this session so far. */
  messages(): Message[] {
    for (; this.read < this.socket.sent.length; this.read++) {
      const bytes = this.channel.open(this.socket.sent[this.read]!);
      if (bytes === undefined) continue;
      const result = decode(bytes);
      if (!result.ok) throw new Error(result.error);
      this.got.push(result.message);
    }
    return this.got;
  }

  of<T extends Message["type"]>(type: T): Extract<Message, { type: T }>[] {
    return this.messages().filter((m): m is Extract<Message, { type: T }> => m.type === type);
  }

  seal(body: Body): Uint8Array {
    return this.channel.seal(encode({ ...body, seq: this.seq++ } as Message))!;
  }

  send(body: Body): void {
    this.socket.events.message(this.seal(body));
  }

  ping(sentUs = 5n): void {
    this.send({ type: "Ping", sentUs });
  }

  ack(): void {
    this.send({ type: "HelloAck", version: 0, maxRateHz: 240, contactTimeoutMs: 100, rangeTimeoutMs: 250 });
  }

  key(): void {
    this.send({ type: "PairingKey", keyId: fromHex(DEVICE_ID), key: DEVICE_SECRET.slice() });
  }

  bye(reason: number): void {
    this.send({ type: "Bye", reason });
  }
}

export function setup() {
  let nowUs = 1_000_000n;
  let dateMs = 1_800_000_000_000;
  const sockets: FakeSocket[] = [];
  const statuses: Status[] = [];
  const surface = { width: 1000, height: 700 };
  let draws = 0;
  let offered: (offer: MirrorKeys) => void = () => {};
  let mirrorEnds = 0;
  const views: (ShownView | undefined)[] = [];
  const client = new Client({
    onView: (view) => void views.push(view),
    onMirrorOffer: (offer) => offered(offer),
    onMirrorEnd: () => void mirrorEnds++,
    connect: (events) => {
      const socket: FakeSocket = { events, sent: [], buffered: 0, closed: false };
      sockets.push(socket);
      return {
        send: (bytes) => void socket.sent.push(bytes),
        buffered: () => socket.buffered,
        sentBytes: () => socket.sent.reduce((sum, bytes) => sum + bytes.length, 0),
        close: () => void (socket.closed = true),
      };
    },
    random: (length) => new Uint8Array(length).fill(++draws),
    nowUs: () => nowUs,
    dateMs: () => dateMs,
    surface: () => surface,
    deviceName: "Test pad",
    onStatus: (status) => void statuses.push(status),
  });

  const socket = () => sockets.at(-1)!;
  const status = () => statuses.at(-1);
  /** Time passes, and the page's timer calls tick every 10 ms. */
  const pass = (ms: number) => {
    for (let i = 0; i < ms / 10; i++) {
      nowUs += 10_000n;
      dateMs += 10;
      client.tick();
    }
  };
  /** Only the date moves on, as when a browser's own clock stands still while the iPad sleeps. */
  const sleepWithStoppedClock = (ms: number) => void (dateMs += ms);
  /** Time passes and no timer runs, as when the iPad slept. */
  const sleep = (ms: number) => {
    nowUs += BigInt(ms) * 1000n;
    dateMs += ms;
  };
  /** The key id each handshake packet of a socket names. */
  const keyIdOf = (packet: Uint8Array) => toHex(packet.subarray(2, 18));
  const start = () => {
    client.start({ keyId: fromHex(QR_ID), key: QR_SECRET.slice() });
    socket().events.open();
  };
  /** Answers the latest HandshakeInit as the agent. */
  const answer = (psk = keyIdOf(socket().sent[0]!) === QR_ID ? QR_SECRET : DEVICE_SECRET) => {
    const agent = respond(socket().sent[0]!, psk, { sessionId: sockets.length });
    socket().events.message(agent.reply);
    return new AgentSession(socket(), agent.channel);
  };
  /** Pairs, and returns the pen session that follows, not yet acknowledged. */
  const paired = () => {
    start();
    const pairing = answer();
    pairing.ping();
    pairing.key();
    pairing.bye(1);
    socket().events.open();
    return answer();
  };
  const connected = () => {
    const session = paired();
    session.ack();
    return session;
  };
  const onOffer = (listener: (offer: MirrorKeys) => void) => void (offered = listener);
  return {
    client, sockets, socket, statuses, status, surface, pass, sleep, start, answer, paired, connected, keyIdOf,
    onOffer, sleepWithStoppedClock, views,
    mirrorEnds: () => mirrorEnds,
  };
}
