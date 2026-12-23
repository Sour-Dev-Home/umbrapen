// A stop on the iPad must reach the PC, which could go on with a mirroring after a lost connection. Pure: the sending
// and the time are passed in.

/**
 * How long after a stop an offer still belongs to what was stopped. The PC shows its question for this long before a yes
 * counts (ADR 0016), so none that the user meant comes sooner.
 */
const CROSSING_US = 2_000_000n;

export class MirrorStops {
  /** Whether the PC may think that a mirroring goes on. */
  private goesOn = false;
  private isOwed = false;
  private sentUs: bigint | undefined;

  /** `send` says whether there was a connection to send it on. */
  constructor(private readonly send: () => boolean) {}

  /** Whether to take an offer that comes now. */
  takes(nowUs: bigint): boolean {
    if (this.isOwed && (this.sentUs === undefined || nowUs - this.sentUs < CROSSING_US)) return false;
    this.isOwed = false;
    this.goesOn = true;
    return true;
  }

  /** The user pressed Stop, or the page was hidden. */
  stop(nowUs: bigint): void {
    if (!this.goesOn) return;
    this.goesOn = false;
    this.isOwed = true;
    this.sentUs = undefined;
    this.tell(nowUs);
  }

  /** The PC takes input again. Whether it heard the last stop isn't known. */
  connected(nowUs: bigint): void {
    if (this.isOwed) this.tell(nowUs);
  }

  private tell(nowUs: bigint): void {
    if (this.send()) this.sentUs = nowUs;
  }
}
