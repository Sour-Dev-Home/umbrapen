// One try at a handshake: the same HandshakeInit every 250 ms for up to 5 s (spec-v0 §5, "Handshakes under attack").
import type { Channel } from "./channel";
import { Handshake, RefusalReason, type PairingKeys } from "./envelope";

const RESEND_EVERY_US = 250_000n;
const GIVE_UP_AFTER_US = 5_000_000n;

export type Hint = "update" | "code-used";

export class Attempt {
  /** What a `Refused` said. It isn't authenticated, so nothing but the status line uses it. */
  hint: Hint | undefined;
  private readonly handshake: Handshake;
  private readonly untilUs: bigint;
  private nextSendUs: bigint;

  constructor(
    keys: PairingKeys,
    /** True when `keys` are the QR code's. */
    readonly pairing: boolean,
    ephemeral: Uint8Array,
    nowUs: bigint,
  ) {
    this.handshake = new Handshake(keys, ephemeral);
    this.untilUs = nowUs + GIVE_UP_AFTER_US;
    this.nextSendUs = nowUs;
  }

  isOver(nowUs: bigint): boolean {
    return nowUs >= this.untilUs;
  }

  /** The packet, when it is time to send it. */
  due(nowUs: bigint): Uint8Array | undefined {
    if (nowUs < this.nextSendUs) return undefined;
    this.nextSendUs = nowUs + RESEND_EVERY_US;
    return this.handshake.packet;
  }

  /** For a socket that has just opened, so that the packet doesn't wait for its turn. */
  sendAgain(): void {
    this.nextSendUs = 0n;
  }

  /** The channel, when this is the agent's true reply. */
  receive(datagram: Uint8Array): Channel | undefined {
    const reason = this.handshake.refusal(datagram);
    if (reason === RefusalReason.UpdateRequired) this.hint = "update";
    if (reason === RefusalReason.CodeAlreadyUsed && this.pairing) this.hint = "code-used";
    return this.handshake.accept(datagram);
  }
}
