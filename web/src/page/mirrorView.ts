// The page's side of the picture connection: starts one worker per offer, draws what it hands over on the canvas under
// the ink, and keeps the times in memory.
import type { MirrorKeys } from "../session/client";
import type { FromWorker, ToWorker } from "./mirrorHost";

export interface MirrorWorker {
  onmessage: ((event: { data: any }) => void) | null;
  postMessage(message: unknown): void;
}

export interface Figures {
  pictures: number;
  /** Medians of the latest pictures: opening is decryption, decoding the JPEG, and drawing on the canvas. */
  openMs: number;
  decodeMs: number;
  drawMs: number;
}

/** How many of the latest pictures the medians are of: ten seconds at 60 a second. */
const KEPT = 600;

const median = (values: number[]) => [...values].sort((a, b) => a - b)[Math.floor(values.length / 2)]!;

export function createMirrorView(
  canvas: HTMLCanvasElement,
  startWorker: () => MirrorWorker,
  nowMs: () => number,
  isHidden: () => boolean,
  /** The first picture came, or the pictures ended. */
  onShownChange: () => void,
) {
  let worker: MirrorWorker | undefined;
  let pictures = 0;
  let isShown = false;
  const open: number[] = [];
  const decode: number[] = [];
  const draw: number[] = [];
  const keep = (values: number[], value: number) => {
    values.push(value);
    if (values.length > KEPT) values.shift();
  };
  const setShown = (value: boolean) => {
    if (isShown === value) return;
    isShown = value;
    onShownChange();
  };
  const clear = () => {
    // The picture first: it goes whatever the ink does.
    canvas.getContext("2d")?.clearRect(0, 0, canvas.width, canvas.height);
    setShown(false);
  };
  const tell = (to: MirrorWorker, message: ToWorker) => to.postMessage(message);

  function show(from: MirrorWorker, { bitmap, openMs, decodeMs }: Extract<FromWorker, { type: "picture" }>): void {
    const fromMs = nowMs();
    // Setting a size clears the canvas, so only when it differs.
    if (canvas.width !== bitmap.width || canvas.height !== bitmap.height) {
      canvas.width = bitmap.width;
      canvas.height = bitmap.height;
    }
    canvas.getContext("2d")?.drawImage(bitmap, 0, 0);
    keep(draw, nowMs() - fromMs);
    keep(open, openMs);
    keep(decode, decodeMs);
    pictures++;
    setShown(true);
    bitmap.close();
    tell(from, { type: "drawn" });
  }

  function stop(): void {
    if (worker === undefined) return;
    tell(worker, { type: "stop" });
    worker = undefined;
    clear();
  }

  return {
    start({ mirroring, agentKey, clientKey }: MirrorKeys, url: string): void {
      stop();
      // A hidden page ends a mirroring (ADR 0016), so it begins none: the agent's offer then runs out.
      if (isHidden()) {
        agentKey.fill(0);
        clientKey.fill(0);
        return;
      }
      const own = (worker = startWorker());
      own.onmessage = ({ data }: { data: FromWorker }) => {
        // A worker that was stopped is nobody's.
        if (own !== worker) {
          if (data.type === "picture") data.bitmap.close();
        } else if (data.type === "picture") show(own, data);
        else {
          worker = undefined;
          clear();
        }
      };
      tell(own, { type: "start", url, mirroring, agentKey, clientKey });
    },
    stop,
    /** Whether a picture lies under the ink. */
    isShown: () => isShown,
    /** Undefined when nothing is mirrored, or no picture came yet. */
    figures: (): Figures | undefined =>
      worker === undefined || pictures === 0
        ? undefined
        : { pictures, openMs: median(open), decodeMs: median(decode), drawMs: median(draw) },
  };
}
