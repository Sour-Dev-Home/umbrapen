// The pen session, opened with the device key: Hello, then pen frames and finger taps (spec-v0 §5, "Session lifetime").
import type { Diagnostics } from "../protocol/diagnostics";
import {
  ButtonPhase,
  ClientKind,
  MirrorSignalKind,
  PROTOCOL_VERSION,
  type Message,
  type ToolId,
} from "../protocol/message";
import type { Link } from "./link";

const HELLO_EVERY_US = 250_000n;
/** `caps` bits 0 and 1 (spec-v0 §3): hover and angles. */
const CAPABILITIES = 0b11;
/**
 * Pen movement is dropped, not queued, while the socket holds more than this many bytes back: one datagram of the
 * largest size, which is 14 frames of one sample (84 bytes each), about 60 ms at 240 frames a second. That is under
 * the 100 ms after which the PC lifts a silent pen, and well under the 250 ms after which it drops a frame as old. The
 * end of a stroke is always sent: it must arrive, however late. `bufferedAmount` doesn't count what the operating
 * system has buffered [NEEDS VERIFICATION: in Safari].
 */
export const MAX_BUFFERED_BYTES = 1_200;

export interface Surface {
  width: number;
  height: number;
}

/** A part of the PC's monitor, as a WantedView has it (spec-v0 §3). */
export interface WantedPart {
  left: number;
  top: number;
  size: number;
}

export class PenPhase {
  /** True once the agent has acknowledged a Hello: from then on it takes pen input. */
  ready = false;
  private helloDue = true;
  private nextHelloUs = 0n;
  private told: Surface = { width: 0, height: 0 };

  constructor(
    readonly link: Link,
    private readonly surface: () => Surface,
  ) {}

  /** Says Hello until it is acknowledged, at first and after every change of size. */
  tick(nowUs: bigint): void {
    const { width, height } = this.surface();
    // The agent refuses a surface without a size.
    if (width <= 0 || height <= 0) return;
    if (width !== this.told.width || height !== this.told.height) {
      this.helloDue = true;
      this.nextHelloUs = nowUs;
    }
    if (!this.helloDue || nowUs < this.nextHelloUs) return;
    this.nextHelloUs = nowUs + HELLO_EVERY_US;
    this.told = { width, height };
    this.link.send({
      type: "Hello",
      minVersion: PROTOCOL_VERSION,
      maxVersion: PROTOCOL_VERSION,
      clientKind: ClientKind.Web,
      capabilities: CAPABILITIES,
      surfaceWidthPt: width,
      surfaceHeightPt: height,
    });
  }

  receive(message: Message): void {
    if (message.type !== "HelloAck") return;
    this.ready = true;
    this.helloDue = false;
  }

  /** False when the frame was dropped. */
  sendFrame(frame: Uint8Array, endsStroke: boolean, buffered: number): boolean {
    if (!this.ready || (!endsStroke && buffered > MAX_BUFFERED_BYTES)) return false;
    this.link.sendEncoded(frame);
    return true;
  }

  /** Never behind anything else: the figures must not make the pen wait. */
  sendDiagnostics(figures: Diagnostics, buffered: number): void {
    if (this.ready && buffered === 0) this.link.send({ type: "Diagnostics", ...figures });
  }

  /** A backed-up socket would hold the tap and send it late, so it is dropped then, as pen movement is. */
  sendTap(kind: number, timeUs: bigint, buffered: number): void {
    if (!this.ready || buffered > MAX_BUFFERED_BYTES) return;
    this.link.send({ type: "ButtonEvent", timeUs, kind, phase: ButtonPhase.Ended });
  }

  /** A press of a button on the bar, dropped as a tap is. */
  sendTool(tool: ToolId, timeUs: bigint, buffered: number): void {
    if (!this.ready || buffered > MAX_BUFFERED_BYTES) return;
    this.link.send({ type: "ToolEvent", timeUs, tool, phase: ButtonPhase.Ended });
  }

  /** A stop goes out however much waits. A touch that would wait is dropped: the next one says the same. */
  sendMirrorSignal(kind: MirrorSignalKind, timeUs: bigint, buffered: number): boolean {
    if (!this.ready || (kind === MirrorSignalKind.Touch && buffered > MAX_BUFFERED_BYTES)) return false;
    this.link.send({ type: "MirrorSignal", timeUs, kind });
    return true;
  }

  /** The view that the user asks for, never behind anything else: the pen goes first. Undefined when it wasn't sent. */
  sendView({ left, top, size }: WantedPart, timeUs: bigint, buffered: number): number | undefined {
    if (!this.ready || buffered > 0) return undefined;
    return this.link.send({ type: "WantedView", timeUs, left, top, size });
  }
}
