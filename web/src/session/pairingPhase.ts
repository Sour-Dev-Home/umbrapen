// A session opened with the QR secret (spec-v0 §5, "Pairing", steps 3 to 5). Pen input has no place in it.
import type { Message } from "../protocol/message";
import type { PairingKeys } from "./envelope";
import type { Link } from "./link";

const NAME_EVERY_US = 250_000n;

export class PairingPhase {
  /** The key this device was given. The PC has saved it only once it says Bye (finished). */
  device: PairingKeys | undefined;
  private nextNameUs = 0n;

  constructor(
    readonly link: Link,
    private readonly name: string,
  ) {}

  /** Sends the name until the agent answers it. */
  tick(nowUs: bigint): void {
    if (this.device !== undefined || nowUs < this.nextNameUs) return;
    this.nextNameUs = nowUs + NAME_EVERY_US;
    this.link.send({ type: "DeviceName", name: this.name });
  }

  /** Keeps the key, then answers every copy of it. */
  receive(message: Message): void {
    if (message.type !== "PairingKey") return;
    this.device = { keyId: message.keyId.slice(), key: message.key.slice() };
    this.link.send({ type: "PairingKeyAck", keyId: this.device.keyId });
  }
}
