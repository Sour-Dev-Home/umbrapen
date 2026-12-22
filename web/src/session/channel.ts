// One encrypted session (spec-v0 §5): the counters, the replay window and the `Sealed` layout.
import { HEADER_BYTES } from "../protocol/message";
import { Kind } from "./envelope";
import { openWith, RESERVED_COUNTER, sealWith, TAG_BYTES } from "./noise";

/** `kind u8, session_id u32, counter u64`: also the associated data. */
const SEALED_HEADER_BYTES = 13;
const MIN_SEALED_BYTES = SEALED_HEADER_BYTES + HEADER_BYTES + TAG_BYTES;
const MAX_SEALED_BYTES = 1200;
const WINDOW = 64n;

/** Which of the last 64 counters were accepted. `accept` is for after decryption succeeded, so a forgery is nothing. */
class ReplayWindow {
  private highest = -1n;
  /** Bit n is set when `highest - n` was accepted. */
  private seen = 0n;

  isNew(counter: bigint): boolean {
    if (counter > this.highest) return true;
    const age = this.highest - counter;
    return age < WINDOW && (this.seen & (1n << age)) === 0n;
  }

  accept(counter: bigint): void {
    if (counter <= this.highest) {
      this.seen |= 1n << (this.highest - counter);
      return;
    }
    const jump = counter - this.highest;
    this.seen = jump < WINDOW ? BigInt.asUintN(64, (this.seen << jump) | 1n) : 1n;
    this.highest = counter;
  }
}

/** Make only one channel from a set of keys: a second would start its counters again, which breaks the encryption. */
export class Channel {
  /** Only tests set it. */
  nextCounter = 0n;
  private readonly window = new ReplayWindow();

  constructor(
    readonly sessionId: number,
    readonly sendKey: Uint8Array,
    readonly receiveKey: Uint8Array,
    readonly handshakeHash: Uint8Array,
  ) {}

  /** Undefined when every counter is used up: the session must end. */
  seal(message: Uint8Array): Uint8Array | undefined {
    const length = SEALED_HEADER_BYTES + message.length + TAG_BYTES;
    if (length < MIN_SEALED_BYTES || length > MAX_SEALED_BYTES) throw new RangeError("The message can't be sent.");
    if (this.nextCounter >= RESERVED_COUNTER) return undefined;
    const counter = this.nextCounter++;
    const packet = new Uint8Array(length);
    const header = new DataView(packet.buffer);
    header.setUint8(0, Kind.Sealed);
    header.setUint32(1, this.sessionId, true);
    header.setBigUint64(5, counter, true);
    const ad = packet.subarray(0, SEALED_HEADER_BYTES);
    packet.set(sealWith(this.sendKey, counter, ad, message), SEALED_HEADER_BYTES);
    return packet;
  }

  /** The message, or undefined for anything that isn't a new, unaltered packet of this session. */
  open(datagram: Uint8Array): Uint8Array | undefined {
    if (datagram.length < MIN_SEALED_BYTES || datagram.length > MAX_SEALED_BYTES) return undefined;
    if (datagram[0] !== Kind.Sealed) return undefined;
    const header = new DataView(datagram.buffer, datagram.byteOffset, SEALED_HEADER_BYTES);
    const counter = header.getBigUint64(5, true);
    if (header.getUint32(1, true) !== this.sessionId || !this.window.isNew(counter)) return undefined;
    const ad = datagram.subarray(0, SEALED_HEADER_BYTES);
    const message = openWith(this.receiveKey, counter, ad, datagram.subarray(SEALED_HEADER_BYTES));
    if (message !== undefined) this.window.accept(counter);
    return message;
  }
}
