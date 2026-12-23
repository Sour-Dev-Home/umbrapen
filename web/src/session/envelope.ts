// The outer layout of the handshake packets (spec-v0 §5). Everything read here is still unauthenticated.
import { KEY_ID_BYTES } from "../protocol/message";
import { Channel } from "./channel";
import { startInitiator } from "./noise";

export const Kind = { HandshakeInit: 1, HandshakeReply: 2, Sealed: 3, Refused: 4, SealedPicture: 5 } as const;
export const SUITE_1 = 1;
export const RefusalReason = { UpdateRequired: 1, CodeAlreadyUsed: 2 } as const;

const REPLY_BYTES = 69;
const REFUSED_BYTES = 18;

/** A key id and the pre-shared key that goes with it: from the QR code, or a paired device's own. */
export interface PairingKeys {
  keyId: Uint8Array;
  key: Uint8Array;
}

/** What both sides mix into the handshake, so that changing the suite or key id breaks it. */
export const prologue = (keyId: Uint8Array): Uint8Array =>
  Uint8Array.from([...new TextEncoder().encode("umbrapen-v0"), SUITE_1, ...keyId]);

/** True when the packet is of this kind and size, and for this key id. */
const isFor = (packet: Uint8Array, kind: number, size: number, keyId: Uint8Array): boolean =>
  packet.length === size && packet[0] === kind && keyId.every((byte, i) => packet[1 + i] === byte);

/** One handshake: the same `packet` is sent again until a reply is accepted or time runs out. */
export class Handshake {
  readonly packet: Uint8Array;
  private readonly keyId: Uint8Array;
  /** Undefined once a reply was accepted. */
  private finish: ReturnType<typeof startInitiator>["finish"] | undefined;

  /** `ephemeral` is 32 fresh random bytes. */
  constructor(keys: PairingKeys, ephemeral: Uint8Array) {
    this.keyId = keys.keyId.slice();
    const noise = startInitiator(prologue(this.keyId), keys.key, ephemeral, new Uint8Array());
    this.finish = noise.finish;
    this.packet = Uint8Array.from([Kind.HandshakeInit, SUITE_1, ...this.keyId, ...noise.message]);
  }

  /**
   * The channel, when this is the agent's true reply to `packet`. Anything else changes nothing. There is never a second
   * channel: with the same keys it would start its counters again.
   */
  accept(datagram: Uint8Array): Channel | undefined {
    if (!isFor(datagram, Kind.HandshakeReply, REPLY_BYTES, this.keyId)) return undefined;
    const keys = this.finish?.(datagram.subarray(1 + KEY_ID_BYTES));
    if (keys === undefined || keys.payload.length !== 4) return undefined;
    this.finish = undefined;
    const sessionId = new DataView(keys.payload.buffer, keys.payload.byteOffset).getUint32(0, true);
    return new Channel(sessionId, keys.sendKey, keys.receiveKey, keys.handshakeHash);
  }

  /** The reason of a `Refused` for this handshake. It isn't authenticated, so it is only a hint. */
  refusal(datagram: Uint8Array): number | undefined {
    if (!isFor(datagram, Kind.Refused, REFUSED_BYTES, this.keyId)) return undefined;
    return datagram[REFUSED_BYTES - 1];
  }
}
