// Samples to PenFrame bytes (spec-v0 §3 and §4). Pure: the caller passes the time and calls `tick`.
import { encode } from "../protocol/encode";
import { ERASER_FLAG, MAX_SAMPLES, PenPhase, type PenSample } from "../protocol/message";

/**
 * Where finished frames go: the bytes of one PenFrame message. `endsStroke` is true when it holds an Up, Cancel or
 * Leave, which a sink must not drop.
 */
export type FrameSink = (frame: Uint8Array, endsStroke: boolean) => void;

/** spec-v0 §4 rule 3: Up, Cancel and Leave are sent three times, about 8 ms apart. */
const TERMINAL_COPIES = 3;
const TERMINAL_GAP_US = 8_000n;
/**
 * spec-v0 §4 rule 4: the agent lifts a pen that is silent for 100 ms (`contact_timeout_ms`). At 25 ms, three repeats
 * in a row can be lost or late before that happens, and 40 frames of 54 bytes a second cost next to nothing.
 */
const KEEPALIVE_US = 25_000n;
/** spec-v0 §4 rule 4: after this long without a frame (`contact_timeout_ms`), the PC has lifted the pen. */
const CONTACT_TIMEOUT_US = 100_000n;
/**
 * A stroke with no pointer event for this long is taken as one whose end got lost, and is cancelled rather than
 * repeated for ever. A pen held still for over 5 s must stay down, and whether a still Pencil sends events in Safari is
 * unknown [NEEDS VERIFICATION], so this is twice that.
 */
export const STALE_CONTACT_US = 10_000_000n;
/**
 * A sample time further than this from now, either way, is taken as wrong. Events arrive within a few frames, so one
 * second is far beyond a real delay, and far inside the 2^31 µs that `dt_us` can hold (spec-v0 §3).
 */
const MAX_TIME_SKEW_US = 1_000_000n;

const withTool = (sample: PenSample, eraser: boolean): PenSample =>
  eraser ? { ...sample, flags: sample.flags | ERASER_FLAG } : sample;

interface Copy {
  sample: PenSample;
  stroke: number;
}

export class FrameBuilder {
  /** The number of the PC's view that the pen draws in. The PC drops a frame that names another one. */
  view = 0;
  private seq = 0;
  private stroke = 0;
  private lastSentUs = 0n;
  /** The latest sample time sent. */
  private lastSampleUs = 0n;
  /** The last sample while the pen is in contact, else undefined. */
  private contact: PenSample | undefined;
  private inRange = false;
  /** The pointer whose stroke is open, and when a real event of it last came. */
  private contactPointerId = 0;
  private contactEventUs = 0n;
  private abandonedPointerId: number | undefined;
  /** Where the pen last was, on the surface. */
  private position = { x: 0, y: 0 };
  /** Samples of the current stroke that haven't been sent yet. */
  private batch: PenSample[] = [];
  private copies: Copy[] = [];
  private copyDueUs = 0n;

  /** Whether the eraser is chosen. A stroke takes this when it starts and keeps it (ADR 0014). */
  eraser = false;
  private erases = false;

  constructor(private readonly sink: FrameSink) {}

  /** The number of the latest stroke, as sent in its frames. */
  get strokeNumber(): number {
    return this.stroke;
  }

  /** Whether the latest stroke is the eraser's. */
  get strokeErases(): boolean {
    return this.erases;
  }

  /** False when the samples are ignored: another pointer's stroke is open, or this one's stroke was abandoned. */
  add(samples: readonly PenSample[], nowUs: bigint, pointerId: number, isPrimary: boolean): boolean {
    if (pointerId === this.abandonedPointerId) {
      if (samples[0]?.phase === PenPhase.Move) return false;
      this.abandonedPointerId = undefined;
    }
    if (this.contact !== undefined && pointerId !== this.contactPointerId) {
      // A primary pointer's Down while a stroke is open means that stroke's end got lost. That `isPrimary` is true
      // for each new Pencil contact in Safari is [NEEDS VERIFICATION].
      if (!isPrimary || samples[0]?.phase !== PenPhase.Down) return false;
    }
    this.contactPointerId = pointerId;
    for (const sample of samples) this.take(sample, nowUs);
    this.flush(nowUs);
    return true;
  }

  /**
   * Sends what is due: the next copy of a terminal sample, or a repeat of a pen that is down and still. Cancels the
   * stroke instead when the PC has already lifted the pen, or when its events stopped long ago.
   */
  tick(nowUs: bigint): void {
    if (this.copies.length > 0) {
      if (nowUs < this.copyDueUs) return;
      const { sample, stroke } = this.copies.shift()!;
      this.copyDueUs = nowUs + TERMINAL_GAP_US;
      this.send([sample], stroke, nowUs);
    } else if (this.contact !== undefined && nowUs - this.lastSentUs >= KEEPALIVE_US) {
      if (this.wasLifted(nowUs) || nowUs - this.contactEventUs >= STALE_CONTACT_US) return this.cancel(nowUs);
      this.contact = { ...this.contact, phase: PenPhase.Move, timeUs: nowUs };
      this.send([this.contact], this.stroke, nowUs);
    }
  }

  /** Ends an open stroke, for when its events may never arrive: the page was hidden. */
  cancel(nowUs: bigint): void {
    this.endContact(nowUs, nowUs);
    this.flush(nowUs);
  }

  /**
   * For a new session of the PC: nothing of the stroke so far goes to it, and nothing is sent here. The latest pointer's
   * Moves are ignored until it lifts, hovers or goes down again, also when the stroke was cancelled already.
   */
  abandon(): void {
    this.abandonedPointerId = this.contactPointerId;
    this.contact = undefined;
    this.inRange = false;
    this.batch = [];
    this.copies = [];
  }

  /** An event counts as well as a send: samples of one `add` wait in the batch before they are sent. */
  private wasLifted(nowUs: bigint): boolean {
    const aliveUs = this.lastSentUs > this.contactEventUs ? this.lastSentUs : this.contactEventUs;
    return nowUs - aliveUs > CONTACT_TIMEOUT_US;
  }

  private take(event: PenSample, nowUs: bigint): void {
    const skewUs = event.timeUs - nowUs;
    const plausible = skewUs >= -MAX_TIME_SKEW_US && skewUs <= MAX_TIME_SKEW_US;
    const sample = plausible ? event : { ...event, timeUs: nowUs };
    switch (sample.phase) {
      case PenPhase.Down:
        this.endContact(sample.timeUs, nowUs);
        this.flush(nowUs);
        // The new stroke supersedes the old one's remaining copies.
        this.copies = [];
        this.stroke = (this.stroke + 1) & 0xffff;
        this.erases = this.eraser;
        this.touch(withTool(sample, this.erases), nowUs);
        break;
      case PenPhase.Move:
        // The tip can touch without a pointerdown of its own, when the barrel button was already down. And a stroke
        // the PC has lifted can't go on: take the pen's contact as a new one.
        if (this.contact === undefined || this.wasLifted(nowUs))
          return this.take({ ...sample, phase: PenPhase.Down }, nowUs);
        this.touch(withTool(sample, this.erases), nowUs);
        break;
      case PenPhase.Hover:
        // The pen whose stroke is open now hovers: its tip was lifted, as with the barrel button held, where no
        // pointerup comes.
        this.endContact(sample.timeUs, nowUs, PenPhase.Up);
        // A Leave repeated now would take the hovering pen out of range.
        this.copies = this.copies.filter((copy) => copy.sample.phase !== PenPhase.Leave);
        this.inRange = true;
        this.position = sample;
        this.batch.push(withTool(sample, this.eraser));
        break;
      case PenPhase.Up:
        if (this.contact === undefined) return;
        this.contact = undefined;
        this.terminal(this.atLastPosition(withTool(sample, this.erases)), nowUs);
        break;
      case PenPhase.Cancel:
        this.endContact(sample.timeUs, nowUs);
        break;
      case PenPhase.Leave:
        this.endContact(sample.timeUs, nowUs);
        if (!this.inRange) return;
        this.inRange = false;
        this.terminal(this.atLastPosition(sample), nowUs);
        break;
    }
  }

  private touch(sample: PenSample, nowUs: bigint): void {
    this.contact = sample;
    this.contactEventUs = nowUs;
    this.inRange = true;
    this.position = sample;
    this.batch.push(sample);
  }

  /** An end's own position can't be trusted: the surface may have lost its size. */
  private atLastPosition(end: PenSample): PenSample {
    return { ...end, x: this.position.x, y: this.position.y };
  }

  /** Ends at the last contact position: a cancel or lost-capture event may not carry one. */
  private endContact(timeUs: bigint, nowUs: bigint, phase: PenPhase = PenPhase.Cancel): void {
    if (this.contact === undefined) return;
    const last = this.contact;
    this.contact = undefined;
    this.terminal({ ...last, phase, pressure: 0, timeUs }, nowUs);
  }

  /**
   * Sends a terminal sample and queues its copies. When an earlier one still has copies waiting, this one waits its
   * turn, so that a receiver never gets a Leave between the copies of an Up.
   */
  private terminal(sample: PenSample, nowUs: bigint): void {
    let copies = TERMINAL_COPIES;
    if (this.copies.length === 0) {
      this.batch.push(sample);
      this.copyDueUs = nowUs + TERMINAL_GAP_US;
      copies -= 1;
    }
    // Queued before anything is sent, so that a failed send doesn't lose the end of the stroke.
    for (let i = 0; i < copies; i++) this.copies.push({ sample, stroke: this.stroke });
    this.flush(nowUs);
  }

  private flush(nowUs: bigint): void {
    // Emptied first: samples whose send failed must not be in the way of later ones.
    const batch = this.batch;
    this.batch = [];
    for (let from = 0; from < batch.length; from += MAX_SAMPLES)
      this.send(batch.slice(from, from + MAX_SAMPLES), this.stroke, nowUs);
  }

  private send(samples: PenSample[], stroke: number, nowUs: bigint): void {
    // Sent times never go backwards: a repeat is stamped now, and an older event can follow it.
    const real = samples.map((sample) => {
      if (sample.timeUs < this.lastSampleUs) return { ...sample, timeUs: this.lastSampleUs };
      this.lastSampleUs = sample.timeUs;
      return sample;
    });
    const frame = encode({ type: "PenFrame", seq: this.seq, stroke, sentUs: nowUs, real, predicted: [], view: this.view });
    this.seq = (this.seq + 1) >>> 0;
    this.lastSentUs = nowUs;
    this.sink(frame, real.some((sample) => sample.phase >= PenPhase.Up));
  }
}
