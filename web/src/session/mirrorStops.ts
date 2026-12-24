// A stop on the iPad must reach the PC, which could go on with a mirroring after a lost connection. Pure: the sending
// and the time are passed in.

/**
 * How long after a stop an offer still belongs to what was stopped. The PC shows its question for this long before a yes
 * counts (ADR 0016), so none that the user meant comes sooner.
 */
const CROSSING_US = 2_000_000n;
/**
 * After that long without a picture the PC has ended it: its minute (ADR 0016, "States"), and 5 s because it can notice
 * a loss about 3 s late. Here it only hides the button.
 */
const MAX_AWAY_US = 65_000_000n;

export class MirrorStops {
  /** Whether the PC may think that a mirroring goes on. */
  private goesOn = false;
  private isOwed = false;
  private sentUs: bigint | undefined;
  private isSeen = false;
  /** Since when the page shows nothing of a mirroring that may go on. */
  private lostUs: bigint | undefined;

  /** `send` says whether there was a connection to send it on. */
  constructor(private readonly send: () => boolean) {}

  /** Whether to take an offer that comes now. */
  takes(nowUs: bigint): boolean {
    if (this.isOwed && (this.sentUs === undefined || nowUs - this.sentUs < CROSSING_US)) return false;
    this.isOwed = false;
    this.goesOn = true;
    return true;
  }

  /** The user pressed Stop. */
  stop(nowUs: bigint): void {
    if (!this.goesOn) return;
    this.goesOn = false;
    this.lostUs = undefined;
    this.isOwed = true;
    this.sentUs = undefined;
    this.tell(nowUs);
  }

  /** Whether the page shows a picture or "paused" now. */
  sees(isSeen: boolean, nowUs: bigint): void {
    if (this.isSeen && !isSeen && this.goesOn) this.lostUs = nowUs;
    if (isSeen) this.lostUs = undefined;
    this.isSeen = isSeen;
  }

  /** The PC itself ended the session, and the mirroring with it. */
  over(): void {
    this.goesOn = false;
    this.lostUs = undefined;
  }

  /** Whether to show the button: there is something to stop, or there may be at the PC, which then holds the pen. */
  canStop(nowUs: bigint): boolean {
    return this.isSeen || (this.lostUs !== undefined && nowUs - this.lostUs < MAX_AWAY_US);
  }

  /** The PC takes input again. Whether it heard the last stop isn't known. */
  connected(nowUs: bigint): void {
    if (this.isOwed) this.tell(nowUs);
  }

  private tell(nowUs: bigint): void {
    if (this.send()) this.sentUs = nowUs;
  }
}
