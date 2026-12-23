// The client's end of one session, whatever it is for: messages in and out, pings and the idle limit (spec-v0 §5,
// "Session lifetime"). The C# twin is agent/src/Session/Sessions/SessionLink.cs.
import { decode } from "../protocol/decode";
import { encode } from "../protocol/encode";
import type { Message } from "../protocol/message";
import type { Channel } from "./channel";

const MAX_SILENCE_US = 3_000_000n;
/** Where `seq` sits in a message (spec-v0 §3). */
const SEQ_OFFSET = 4;

/** A message without its `seq`, which the link numbers. */
export type Body = Message extends infer M ? (M extends Message ? Omit<M, "seq"> : never) : never;

export class Link {
  /** True once a valid packet of the agent has come. */
  heard = false;
  private lastHeardUs: bigint;
  private seq = 0;
  private usedUp = false;

  constructor(
    private readonly channel: Channel,
    private readonly transmit: (datagram: Uint8Array) => void,
    nowUs: bigint,
  ) {
    this.lastHeardUs = nowUs;
  }

  /** True after 3 s without a valid packet, or when every counter is used up. */
  isOver(nowUs: bigint): boolean {
    return this.usedUp || nowUs - this.lastHeardUs > MAX_SILENCE_US;
  }

  /** Gives the message's `seq`, which an answer names. */
  send(body: Body): number {
    const seq = this.nextSeq();
    this.seal(encode({ ...body, seq } as Message));
    return seq;
  }

  /** Sends an encoded message under this session's own `seq`. The caller's bytes stay as they are. */
  sendEncoded(message: Uint8Array): void {
    const bytes = message.slice();
    new DataView(bytes.buffer).setUint32(SEQ_OFFSET, this.nextSeq(), true);
    this.seal(bytes);
  }

  /**
   * The message of a new, unaltered packet, after answering it if it is a Ping. Undefined for anything else, and for
   * a message that can't be read, which still shows that the agent is there.
   */
  receive(datagram: Uint8Array, nowUs: bigint): Message | undefined {
    // A packet that arrives after the limit never revives the session.
    if (this.isOver(nowUs)) return undefined;
    const bytes = this.channel.open(datagram);
    if (bytes === undefined) return undefined;
    this.heard = true;
    this.lastHeardUs = nowUs;
    const result = decode(bytes);
    if (!result.ok) return undefined;
    const { message } = result;
    // PictureShown goes on the picture connection only: in a session it has no place.
    if (message.type === "PictureShown") return undefined;
    // The same clock as the frames' times: the agent maps them to its own by this answer.
    if (message.type === "Ping")
      this.send({ type: "Pong", pingUs: message.sentUs, receivedUs: nowUs, sentUs: nowUs });
    return message;
  }

  private nextSeq(): number {
    const seq = this.seq;
    this.seq = (seq + 1) >>> 0;
    return seq;
  }

  private seal(message: Uint8Array): void {
    const datagram = this.channel.seal(message);
    if (datagram === undefined) this.usedUp = true;
    else this.transmit(datagram);
  }
}
