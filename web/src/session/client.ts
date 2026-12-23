// The client's side of spec-v0 §5 as a state machine: pair with the QR code's secret, reconnect with the device key,
// and keep the pen session going. Pure: the socket, the clock and the randomness are passed in. Keys live in memory
// only.
import type { Diagnostics } from "../protocol/diagnostics";
import type { Message, MirrorSignalKind, ShownView, ToolId } from "../protocol/message";
import { Attempt } from "./attempt";
import type { PairingKeys } from "./envelope";
import { Link } from "./link";
import { PairingPhase } from "./pairingPhase";
import { PenPhase, type Surface, type WantedPart } from "./penPhase";
import type { Connect, Socket } from "./transport";

export type Status =
  | "connecting"
  | "waiting"
  | "connected"
  | "code-used"
  | "refused"
  | "update"
  | "busy"
  | "paused"
  | "lost"
  | "unreachable"
  | "gave-up"
  | "back-soon"
  | "not-back"
  | "removed"
  | "ended";

/**
 * The waits before each new try with the device key. After the last the client gives up, unless the PC said it is
 * paused or busy: that can take long, and giving up would cost the user a new pairing.
 */
const RETRY_DELAYS_US = [500n, 1_000n, 2_000n, 4_000n, 8_000n, 16_000n, 30_000n, 30_000n].map((ms) => ms * 1000n);
/** After this many tries without success, the status names what may be wrong. */
const TRIES_BEFORE_UNREACHABLE = 4;
const PATIENT_DELAY_US = 30_000_000n;
/** The longest wait while the PC is paused, because the user looks at the iPad when they resume. */
const PAUSED_DELAY_US = 2_000_000n;
/** A wake this soon after one that made a try is ignored. */
const WAKE_GAP_US = 1_000_000n;
/** How long the key is kept once the PC said that it is back soon (ADR 0018). */
const BACK_SOON_KEPT_MS = 600_000;
/** The wait before each try in that time. A try lasts 5 s, so a PC that is back is found within about 15 s. */
const BACK_SOON_DELAY_US = 10_000_000n;
/** The session's idle limit (link.ts), by the date. */
const MAX_SILENCE_MS = 3_000;
const EPHEMERAL_BYTES = 32;
const ByeReason = { Busy: 2, PairingDenied: 3, Paused: 4, DeviceRemoved: 5, BackSoon: 6 } as const;

/** What opens one picture connection. */
export interface MirrorKeys {
  mirroring: number;
  agentKey: Uint8Array;
  clientKey: Uint8Array;
}

export interface ClientDeps {
  /** A new offer of the pen session. The keys are cleared when this returns, so it takes copies. */
  onMirrorOffer?: (offer: MirrorKeys) => void;
  /** The pen session's connection is gone, whatever the reason. */
  onMirrorEnd?: () => void;
  /** The PC's view: the part of its monitor that the iPad covers. Undefined once the session that it belongs to is over. */
  onView?: (view: ShownView | undefined) => void;
  connect: Connect;
  /** Fresh secure random bytes. */
  random: (length: number) => Uint8Array;
  nowUs: () => bigint;
  /** The date, in milliseconds. `nowUs` may stand still while the iPad sleeps [NEEDS VERIFICATION: in Safari]. */
  dateMs: () => number;
  surface: () => Surface;
  deviceName: string;
  onStatus: (status: Status) => void;
}

type State =
  | { at: "off" }
  | { at: "handshake"; attempt: Attempt }
  | { at: "pairing"; phase: PairingPhase }
  | { at: "pen"; phase: PenPhase }
  | { at: "backoff"; untilUs: bigint };

export class Client {
  private state: State = { at: "off" };
  private socket: Socket | undefined;
  private socketOpen = false;
  /** True when a socket of the current attempt has opened. */
  private reached = false;
  private code: PairingKeys | undefined;
  private device: PairingKeys | undefined;
  private retries = 0;
  /** What to say while retrying. */
  private trouble: Status = "lost";
  private codeRetried = false;
  private status: Status | undefined;
  private wokenUs: bigint | undefined;
  /** A wake came too soon after the last. It is made up for once the gap is over: the Wi-Fi may only be back now. */
  private wakesAgain = false;
  /** When the PC said that it is back soon, by both clocks. Kept until a session works again. */
  private backSoonAt: { us: bigint; ms: number } | undefined;
  /** The date of the pen session's last valid message, or of its start. */
  private heardMs = 0;
  /** Whether the PC has told its view in this session. */
  private hasView = false;

  constructor(private readonly deps: ClientDeps) {}

  /** Pairs with a QR code's keys. */
  start(code: PairingKeys): void {
    this.code = code;
    this.show("connecting");
    this.shake(code, true);
  }

  /** Forgets every key and closes the socket. */
  stop(): void {
    this.state = { at: "off" };
    this.wakesAgain = false;
    this.backSoonAt = undefined;
    this.drop();
    this.forgetCode();
    this.forgetDevice();
  }

  /**
   * The page is visible again, or the network is back: a try that waits or is under way is made now. It costs none of
   * the waits, so switching between apps can't use them up.
   */
  wake(): void {
    if (this.waitedTooLong()) return;
    const nowUs = this.deps.nowUs();
    // Both can come at once, and a try that has only begun must not be thrown away.
    this.wakesAgain = this.wokenUs !== undefined && nowUs - this.wokenUs < WAKE_GAP_US;
    if (this.wakesAgain) return;
    const session = this.state.at === "pairing" || this.state.at === "pen" ? this.state : undefined;
    if (session?.phase.link.isOver(nowUs)) {
      this.lost();
      // Leaving it may have tried again already.
      if (this.state.at === "handshake") return void (this.wokenUs = nowUs);
    }
    const state = this.state;
    if (state.at === "handshake") {
      const { pairing, hint } = state.attempt;
      // A new try would lose the warning to choose Deny.
      if (hint === "code-used") return;
      this.shake(pairing ? this.code! : this.device!, pairing);
    } else if (state.at === "backoff") {
      this.retries--;
      this.shake(this.device!, false);
    } else return;
    this.wokenUs = nowUs;
  }

  /** Sends what is due and applies the limits. Called every few milliseconds. */
  tick(): void {
    if (this.waitedTooLong()) return;
    const nowUs = this.deps.nowUs();
    if (this.wakesAgain && nowUs - this.wokenUs! >= WAKE_GAP_US) {
      this.wakesAgain = false;
      // A try that has reached the PC goes on.
      if (!(this.state.at === "handshake" && this.reached)) this.wake();
    }
    const state = this.state;
    if (state.at === "backoff") {
      if (nowUs >= state.untilUs) this.shake(this.device!, false);
    } else if (state.at === "handshake") {
      this.tickHandshake(state.attempt, nowUs);
    } else if (state.at !== "off") {
      if (state.phase.link.isOver(nowUs)) this.lost();
      else state.phase.tick(nowUs);
    }
  }

  /** One PenFrame message. It goes nowhere unless the agent takes pen input now; then it returns false. */
  sendFrame(frame: Uint8Array, endsStroke: boolean): boolean {
    return this.state.at === "pen" && this.state.phase.sendFrame(frame, endsStroke, this.buffered());
  }

  /** The page's own delay figures. Dropped unless the agent takes input now and nothing waits in the socket. */
  sendDiagnostics(figures: Diagnostics): void {
    if (this.state.at === "pen") this.state.phase.sendDiagnostics(figures, this.buffered());
  }

  /** Bytes that the socket holds back. */
  buffered(): number {
    return this.socket?.buffered() ?? 0;
  }

  /** Bytes given to the current socket in all. */
  sentBytes(): number {
    return this.socket?.sentBytes() ?? 0;
  }

  /** One finger tap. Dropped unless the agent takes input now: never kept for later (spec-v0 §4 rule 7). */
  sendTap(kind: number, timeUs: bigint): void {
    if (this.state.at === "pen") this.state.phase.sendTap(kind, timeUs, this.socket?.buffered() ?? 0);
  }

  /** One press of a button on the bar, dropped as a tap is. */
  sendTool(tool: ToolId, timeUs: bigint): void {
    if (this.state.at === "pen") this.state.phase.sendTool(tool, timeUs, this.socket?.buffered() ?? 0);
  }

  /** Tells the PC of a touch or a stop while mirroring. False when it wasn't sent. */
  sendMirrorSignal(kind: MirrorSignalKind, timeUs: bigint): boolean {
    return this.state.at === "pen" && this.state.phase.sendMirrorSignal(kind, timeUs, this.buffered());
  }

  /** Asks for another view. Gives the message's number, which the answer names, or undefined when it wasn't sent. */
  sendView(part: WantedPart, timeUs: bigint): number | undefined {
    return this.state.at === "pen" ? this.state.phase.sendView(part, timeUs, this.buffered()) : undefined;
  }

  /**
   * Forgets the key when the PC wasn't back in time. Asked before anything else happens, because a page that slept
   * runs its timers, its events and its messages in any order. The clock that moved further counts.
   */
  private waitedTooLong(): boolean {
    if (this.backSoonAt === undefined) return false;
    const byClockMs = Number(this.deps.nowUs() - this.backSoonAt.us) / 1000;
    const byDateMs = this.deps.dateMs() - this.backSoonAt.ms;
    if (Math.max(byClockMs, byDateMs) < BACK_SOON_KEPT_MS) return false;
    this.finish("not-back");
    return true;
  }

  private tickHandshake(attempt: Attempt, nowUs: bigint): void {
    if (attempt.isOver(nowUs)) return this.unanswered(attempt);
    const packet = attempt.due(nowUs);
    if (packet === undefined) return;
    if (this.socket === undefined) this.open();
    else if (this.socketOpen) this.socket.send(packet);
  }

  private shake(keys: PairingKeys, pairing: boolean): void {
    const ephemeral = this.deps.random(EPHEMERAL_BYTES);
    const attempt = new Attempt(keys, pairing, ephemeral, this.deps.nowUs());
    this.state = { at: "handshake", attempt };
    this.reached = false;
    this.drop();
    this.open();
  }

  private unanswered(attempt: Attempt): void {
    if (attempt.pairing) return this.finish(attempt.hint ?? (this.reached ? "refused" : "gave-up"));
    this.retry(attempt.hint ?? this.trouble);
  }

  private open(): void {
    // Events of a socket that was left are nobody's.
    let socket: Socket | undefined;
    const current = () => socket !== undefined && socket === this.socket;
    this.socketOpen = false;
    socket = this.deps.connect({
      open: () => current() && this.opened(),
      message: (bytes) => current() && this.received(bytes),
      closed: () => current() && this.closed(),
    });
    this.socket = socket;
  }

  private drop(): void {
    const socket = this.socket;
    this.socket = undefined;
    this.socketOpen = false;
    socket?.close();
    this.deps.onMirrorEnd?.();
    if (!this.hasView) return;
    this.hasView = false;
    this.deps.onView?.(undefined);
  }

  private opened(): void {
    this.socketOpen = true;
    this.reached = true;
    if (this.state.at !== "handshake") return;
    this.state.attempt.sendAgain();
    this.tick();
  }

  private closed(): void {
    this.socket = undefined;
    this.socketOpen = false;
    // A handshake opens another socket at its next send.
    if (this.state.at === "pairing" || this.state.at === "pen") this.lost();
  }

  private received(datagram: Uint8Array): void {
    if (this.waitedTooLong()) return;
    const nowUs = this.deps.nowUs();
    const state = this.state;
    if (state.at === "handshake") return this.receivedReply(state.attempt, datagram, nowUs);
    if (state.at !== "pairing" && state.at !== "pen") return;
    // What waited while the iPad slept belongs to a session that the PC ended long ago. A "back soon" among it would
    // count its 10 minutes from now.
    if (state.at === "pen" && this.deps.dateMs() - this.heardMs > MAX_SILENCE_MS) return this.lost();
    const message = state.phase.link.receive(datagram, nowUs);
    if (message === undefined) return void (state.phase.link.isOver(nowUs) && this.lost());
    this.heardMs = this.deps.dateMs();
    if (message.type === "Bye") return this.bye(message.reason);
    if (message.type === "MirrorOffer") return this.offered(message);
    if (message.type === "ShownView" && state.at === "pen") {
      this.hasView = true;
      this.deps.onView?.(message);
    }
    state.phase.receive(message);
    if (state.phase instanceof PairingPhase) {
      if (message.type === "Ping" && state.phase.device === undefined) this.show("waiting");
    } else if (state.phase.ready) {
      this.retries = 0;
      this.trouble = "lost";
      this.backSoonAt = undefined;
      this.show("connected");
    }
  }

  private receivedReply(attempt: Attempt, datagram: Uint8Array, nowUs: bigint): void {
    const channel = attempt.receive(datagram);
    if (channel === undefined) return void (attempt.hint !== undefined && this.show(attempt.hint));
    this.heardMs = this.deps.dateMs();
    const link = new Link(channel, (bytes) => this.socket?.send(bytes), nowUs);
    const phase = attempt.pairing
      ? new PairingPhase(link, this.deps.deviceName)
      : new PenPhase(link, this.deps.surface);
    this.state = phase instanceof PairingPhase ? { at: "pairing", phase } : { at: "pen", phase };
    // The hint of an earlier packet was wrong.
    if (attempt.pairing) this.show("connecting");
    // At once: the agent makes a session active only after its first message.
    phase.tick(nowUs);
  }

  /** Only a pen session that takes input may open a picture connection. */
  private offered(offer: Extract<Message, { type: "MirrorOffer" }>): void {
    const { mirroring, agentKey, clientKey } = offer;
    // By name: a received offer's keys aren't enumerable, so a copy of the message would lose them.
    if (this.state.at === "pen" && this.state.phase.ready)
      this.deps.onMirrorOffer?.({ mirroring, agentKey, clientKey });
    agentKey.fill(0);
    clientKey.fill(0);
  }

  /** The connection is gone, without a Bye. */
  private lost(): void {
    const state = this.state;
    // Still "paused" or "busy" when the session never worked: then the PC hasn't taken it back.
    if (state.at !== "pairing") return this.retry(this.trouble);
    if (state.phase.device !== undefined) {
      this.keep(state.phase);
      return this.retry("lost");
    }
    // Another device may have spent the code first: a new handshake gets told (spec-v0 §5). Once, and only when the
    // agent never answered.
    if (state.phase.link.heard || this.codeRetried) return this.finish("gave-up");
    this.codeRetried = true;
    this.shake(this.code!, true);
  }

  private bye(reason: number): void {
    const pairing = this.state.at === "pairing" ? this.state.phase : undefined;
    if (reason === ByeReason.PairingDenied) return this.finish("refused");
    if (reason === ByeReason.DeviceRemoved) return this.finish("removed");
    if (reason === ByeReason.Busy) return pairing ? this.finish("busy") : this.retry("busy");
    if (reason === ByeReason.Paused) return pairing ? this.finish("paused") : this.retry("paused");
    if (reason === ByeReason.BackSoon && !pairing) {
      // A second one without a session that worked in between doesn't start the time again.
      this.backSoonAt ??= { us: this.deps.nowUs(), ms: this.deps.dateMs() };
      return this.retry("back-soon");
    }
    // Every other value counts as "finished" (spec-v0 §3), and in a pairing "back soon" does too.
    if (pairing === undefined) return this.finish("ended");
    if (pairing.device === undefined) return this.finish("refused");
    this.keep(pairing);
    this.show("connecting");
    this.shake(this.device!, false);
  }

  /** The code is done with, and the device key takes its place. */
  private keep(pairing: PairingPhase): void {
    this.device = pairing.device;
    this.forgetCode();
  }

  private retry(trouble: Status): void {
    const patient = trouble === "paused" || trouble === "busy";
    let delay = RETRY_DELAYS_US[this.retries++] ?? (patient ? PATIENT_DELAY_US : undefined);
    // The 10 minutes end these tries, not their number.
    if (this.backSoonAt !== undefined && !patient) delay = BACK_SOON_DELAY_US;
    if (delay === undefined) return this.finish("gave-up");
    if (trouble === "paused" && delay > PAUSED_DELAY_US) delay = PAUSED_DELAY_US;
    this.trouble = trouble;
    this.state = { at: "backoff", untilUs: this.deps.nowUs() + delay };
    this.drop();
    this.show(trouble === "lost" && this.retries > TRIES_BEFORE_UNREACHABLE ? "unreachable" : trouble);
  }

  private finish(status: Status): void {
    this.stop();
    this.show(status);
  }

  private forgetCode(): void {
    this.code?.key.fill(0);
    this.code = undefined;
  }

  private forgetDevice(): void {
    this.device?.key.fill(0);
    this.device = undefined;
  }

  private show(status: Status): void {
    if (status === this.status) return;
    this.status = status;
    this.deps.onStatus(status);
  }
}
