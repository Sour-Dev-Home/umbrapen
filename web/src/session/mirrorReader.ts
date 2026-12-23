// The page's end of one picture connection (spec-v0 §5, "Mirroring"): opens each packet, has the picture drawn and
// answers it. Pure: the socket, the drawing and the clock are passed in.
import { encode } from "../protocol/encode";
import { jpegSize } from "../protocol/jpeg";
import { decodePicture, type Picture } from "../protocol/picture";
import type { PictureChannel } from "./pictureChannel";

export interface ReaderDeps {
  send(packet: Uint8Array): void;
  close(): void;
  /** Resolves once the picture is on the screen; rejects when its JPEG can't be decoded. */
  draw(picture: Picture, openMs: number): Promise<void>;
  /** The PC paused the pictures. Resolves once the last one is gone from the screen. */
  wipe(): Promise<void>;
  nowMs(): number;
}

/** Whether the JPEG is the size its header says, which the spec limits: the decoder goes by the JPEG's own. */
function hasItsOwnSize(picture: Picture | undefined): boolean {
  if (picture === undefined) return true;
  const size = jpegSize(picture.jpeg);
  return size?.width === picture.width && size.height === picture.height;
}

export class MirrorReader {
  private stopped = false;
  /** How many `PictureShown` were sent: the next one's `shown` and `seq`. */
  private answered = 0;
  private handled: Promise<void> = Promise.resolve();

  constructor(
    private readonly channel: PictureChannel,
    private readonly deps: ReaderDeps,
  ) {}

  /** The first packet, `shown` 0. */
  open(): void {
    this.answer();
  }

  /** Opens at once, because the counters need the order of arrival. Drawing and answering follow one by one. */
  receive(packet: Uint8Array): void {
    if (this.stopped) return;
    const fromMs = this.deps.nowMs();
    const inside = this.channel.open(packet);
    if (inside === undefined) return this.fail();
    const openMs = this.deps.nowMs() - fromMs;
    const result = decodePicture(inside);
    if (!result.ok || !hasItsOwnSize(result.picture)) return this.fail();
    this.handled = this.handled
      .then(async () => {
        if (this.stopped) return;
        if (result.paused) await this.deps.wipe();
        else if (result.picture !== undefined) await this.deps.draw(result.picture, openMs);
        inside.fill(0);
        this.answer();
      })
      .catch(() => this.fail());
  }

  /** Takes and answers nothing more, and clears the keys. */
  stop(): void {
    this.stopped = true;
    this.channel.wipe();
  }

  private fail(): void {
    if (this.stopped) return;
    this.stop();
    this.deps.close();
  }

  private answer(): void {
    if (this.stopped) return;
    const shown = this.answered++;
    const packet = this.channel.seal(encode({ type: "PictureShown", seq: shown, shown: BigInt(shown) }));
    if (packet === undefined) this.fail();
    else this.deps.send(packet);
  }
}
