// The packets of one picture connection (spec-v0 §5, "Mirroring"), apart from `Channel`: its own keys, its own
// sizes, and no replay window, because every counter must be exactly the next one.
import { KEY_BYTES } from "../protocol/message";
import { Kind } from "./envelope";
import { openWith, RESERVED_COUNTER, sealWith, TAG_BYTES } from "./noise";

/** `kind u8, mirroring u32, counter u64`: also the associated data. */
const HEADER_BYTES = 13;
const OVERHEAD_BYTES = HEADER_BYTES + TAG_BYTES;
export const MAX_FROM_AGENT_BYTES = 1_000_000;
export const MAX_FROM_CLIENT_BYTES = 1_200;

/** Make only one channel per offer: a second would start its counters again, which breaks the encryption. */
export class PictureChannel {
  // Private fields, so that neither a log nor JSON shows a key.
  readonly #mirroring: number;
  readonly #sendKey: Uint8Array;
  readonly #receiveKey: Uint8Array;
  readonly #maxSend: number;
  readonly #maxReceive: number;
  #nextSend: bigint;
  #nextReceive: bigint;
  #opened = false;
  #broken = false;
  #wiped = false;

  private constructor(
    mirroring: number,
    sendKey: Uint8Array,
    receiveKey: Uint8Array,
    maxSend: number,
    maxReceive: number,
    firstCounter: bigint,
  ) {
    // Neither message may hold a byte of a key.
    if (sendKey.length !== KEY_BYTES || receiveKey.length !== KEY_BYTES)
      throw new RangeError("A mirroring key is 32 bytes.");
    if (sendKey.every((byte, i) => byte === receiveKey[i]))
      throw new RangeError("The two directions need different keys.");
    this.#mirroring = mirroring;
    this.#sendKey = sendKey.slice();
    this.#receiveKey = receiveKey.slice();
    this.#maxSend = maxSend;
    this.#maxReceive = maxReceive;
    this.#nextSend = this.#nextReceive = firstCounter;
  }

  /** The page's end. Only tests give a first counter. */
  static forClient(mirroring: number, agentKey: Uint8Array, clientKey: Uint8Array, firstCounter = 0n): PictureChannel {
    return new PictureChannel(mirroring, clientKey, agentKey, MAX_FROM_CLIENT_BYTES, MAX_FROM_AGENT_BYTES, firstCounter);
  }

  /** The agent's end, for tests. */
  static forAgent(mirroring: number, agentKey: Uint8Array, clientKey: Uint8Array, firstCounter = 0n): PictureChannel {
    return new PictureChannel(mirroring, agentKey, clientKey, MAX_FROM_AGENT_BYTES, MAX_FROM_CLIENT_BYTES, firstCounter);
  }

  /** Clears this channel's copies of the keys. From then on it seals and opens nothing. */
  wipe(): void {
    this.#wiped = true;
    this.#sendKey.fill(0);
    this.#receiveKey.fill(0);
  }

  /** Undefined when every counter is used up, or after `wipe`: the mirroring must end. */
  seal(plaintext: Uint8Array): Uint8Array | undefined {
    if (this.#wiped) return undefined;
    const length = plaintext.length + OVERHEAD_BYTES;
    if (plaintext.length === 0 || length > this.#maxSend) throw new RangeError("The bytes can't be sent.");
    if (this.#nextSend >= RESERVED_COUNTER) return undefined;
    const counter = this.#nextSend++;
    const packet = new Uint8Array(length);
    const header = new DataView(packet.buffer);
    header.setUint8(0, Kind.SealedPicture);
    header.setUint32(1, this.#mirroring, true);
    header.setBigUint64(5, counter, true);
    packet.set(sealWith(this.#sendKey, counter, packet.subarray(0, HEADER_BYTES), plaintext), HEADER_BYTES);
    return packet;
  }

  /**
   * What is inside the unaltered packet with the next counter; undefined for anything else, and the caller then closes
   * the connection. After a packet was taken, one that isn't ends the channel; before that it changes nothing, so a
   * stranger's connection can't spend the offer.
   */
  open(packet: Uint8Array): Uint8Array | undefined {
    if (this.#broken || this.#wiped) return undefined;
    const plaintext = this.#openNext(packet);
    if (plaintext === undefined) {
      this.#broken = this.#opened;
      return undefined;
    }
    this.#opened = true;
    this.#nextReceive++;
    return plaintext;
  }

  #openNext(packet: Uint8Array): Uint8Array | undefined {
    // The size first: nothing is decrypted or reserved for a packet over it. At least one byte inside.
    if (packet.length <= OVERHEAD_BYTES || packet.length > this.#maxReceive) return undefined;
    if (packet[0] !== Kind.SealedPicture) return undefined;
    const header = new DataView(packet.buffer, packet.byteOffset, HEADER_BYTES);
    if (header.getUint32(1, true) !== this.#mirroring) return undefined;
    if (header.getBigUint64(5, true) !== this.#nextReceive) return undefined;
    const ad = packet.subarray(0, HEADER_BYTES);
    return openWith(this.#receiveKey, this.#nextReceive, ad, packet.subarray(HEADER_BYTES));
  }
}
