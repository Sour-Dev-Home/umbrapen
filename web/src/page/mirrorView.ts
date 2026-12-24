// The page's side of the picture connection: starts one worker per offer, draws what it hands over on the canvas under
// the ink, and keeps the times in memory.
import type { MirrorKeys } from "../session/client";
import type { Edges } from "../protocol/message";
import type { FromWorker, ToWorker } from "./mirrorHost";
import type { Box } from "./viewPlace";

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

/** Where a picture lies on the page, and the box outside which none of it shows. */
export interface Placing {
  box: Box;
  clip: Box;
}

/** How far the clip's edges lie inside the box's, as CSS takes them. */
function clipPath({ box, clip }: Placing): string {
  const insets = [
    clip.top - box.top,
    box.left + box.width - (clip.left + clip.width),
    box.top + box.height - (clip.top + clip.height),
    clip.left - box.left,
  ];
  return `inset(${insets.map((inset) => `${Math.max(0, inset)}px`).join(" ")})`;
}

const isWhole = ({ left, top, right, bottom }: Edges) => left === 0 && top === 0 && right === 1 && bottom === 1;

/** Fills the canvas with the image, at the image's own size. */
function paint(on: HTMLCanvasElement, image: ImageBitmap | HTMLCanvasElement): void {
  // Setting a size clears the canvas, so only when it differs.
  if (on.width !== image.width || on.height !== image.height) {
    on.width = image.width;
    on.height = image.height;
  }
  on.getContext("2d")?.drawImage(image, 0, 0);
}

/** How many of the latest pictures the medians are of: ten seconds at 60 a second. */
const KEPT = 600;
/** How long an offer is good for (spec-v0 §5, "Mirroring"). */
const OFFER_LASTS_MS = 10_000;

const median = (values: number[]) => [...values].sort((a, b) => a - b)[Math.floor(values.length / 2)]!;

export function createMirrorView(
  canvas: HTMLCanvasElement,
  /** Right behind the first: the whole monitor, less sharp, for what a moving view uncovers (ADR 0016). */
  backdrop: HTMLCanvasElement,
  startWorker: () => MirrorWorker,
  nowMs: () => number,
  /** The time of day, which goes on when the page's own clock stands still. */
  dateMs: () => number,
  isHidden: () => boolean,
  /** Pictures came, were paused or ended: `isShown` or `isPaused` has changed. */
  onChange: () => void,
  /** The place of a picture of this part of the monitor. Undefined while no view is known. */
  placeOf: (edges: Edges) => Placing | undefined,
) {
  /** Of the last picture. */
  let edges: Edges | undefined;
  /** Of the backdrop. */
  let edgesBehind: Edges | undefined;
  let worker: MirrorWorker | undefined;
  let pictures = 0;
  let isShown = false;
  let isPaused = false;
  const open: number[] = [];
  const decode: number[] = [];
  const draw: number[] = [];
  const keep = (values: number[], value: number) => {
    values.push(value);
    if (values.length > KEPT) values.shift();
  };
  const become = (shown: boolean, paused: boolean) => {
    if (isShown === shown && isPaused === paused) return;
    [isShown, isPaused] = [shown, paused];
    onChange();
  };
  const clear = (paused = false) => {
    // The picture first: it goes whatever the ink does.
    for (const each of [canvas, backdrop]) each.getContext("2d")?.clearRect(0, 0, each.width, each.height);
    edges = edgesBehind = undefined;
    become(false, paused);
  };
  const tell = (to: MirrorWorker, message: ToWorker) => to.postMessage(message);

  function place(): void {
    if (edges !== undefined) lay(canvas, placeOf(edges));
    if (edgesBehind === undefined) return;
    const at = placeOf(edgesBehind);
    lay(backdrop, at);
    // Without a view the picture fills the page, and the whole monitor doesn't fit behind a part of it.
    backdrop.style.visibility = at === undefined ? "hidden" : "";
  }

  function lay(on: HTMLCanvasElement, at: Placing | undefined): void {
    const px = (value: number | undefined) => (value === undefined ? "" : `${value}px`);
    Object.assign(on.style, {
      left: px(at?.box.left),
      top: px(at?.box.top),
      width: px(at?.box.width),
      height: px(at?.box.height),
      // The picture's own pixels are rounded, so its shape may differ a little from its place.
      objectFit: at === undefined ? "" : "fill",
      clipPath: at === undefined ? "" : clipPath(at),
    });
  }

  function show(from: MirrorWorker, picture: Extract<FromWorker, { type: "picture" }>): void {
    const { bitmap, openMs, decodeMs } = picture;
    const fromMs = nowMs();
    // While the view is the whole monitor the PC sends no backdrop. The last picture is a good one, before a smaller part
    // takes its place.
    if (edges !== undefined && isWhole(edges) && !isWhole(picture.edges)) {
      paint(backdrop, canvas);
      edgesBehind = edges;
    }
    edges = picture.edges;
    place();
    paint(canvas, bitmap);
    keep(draw, nowMs() - fromMs);
    keep(open, openMs);
    keep(decode, decodeMs);
    pictures++;
    become(true, false);
    bitmap.close();
    tell(from, { type: "drawn" });
  }

  /** Never without a picture of the view before it, so that it alone can't look like one: `isShown` doesn't change. */
  function showBehind(from: MirrorWorker, { bitmap, edges: whole }: Extract<FromWorker, { type: "backdrop" }>): void {
    if (isShown) {
      edgesBehind = whole;
      place();
      paint(backdrop, bitmap);
    }
    bitmap.close();
    tell(from, { type: "drawn" });
  }

  /** The newest offer that came while the page was hidden, with keys of its own. */
  let waiting: { offer: MirrorKeys; url: string; sinceMs: number; sinceDateMs: number } | undefined;

  const wipeKeys = ({ agentKey, clientKey }: MirrorKeys) => {
    agentKey.fill(0);
    clientKey.fill(0);
  };

  const forgetWaiting = () => {
    if (waiting !== undefined) wipeKeys(waiting.offer);
    waiting = undefined;
  };

  /**
   * Forgets an offer that is over: the PC takes no connection for it any more, and sends the next one. The clock that
   * moved further counts, because the page's own may stand still while the iPad sleeps.
   */
  function tick(): void {
    if (waiting === undefined) return;
    const waitedMs = Math.max(nowMs() - waiting.sinceMs, dateMs() - waiting.sinceDateMs);
    if (waitedMs >= OFFER_LASTS_MS) forgetWaiting();
  }

  function stop(): void {
    forgetWaiting();
    if (worker === undefined) return;
    tell(worker, { type: "stop" });
    worker = undefined;
    clear();
  }

  function start({ mirroring, agentKey, clientKey }: MirrorKeys, url: string): void {
    stop();
    // A hidden page connects to nothing, so the PC captures nothing (ADR 0016). The offer is good for 10 s, and the
    // next one comes only after that, so without this one the user could wait that long.
    if (isHidden()) {
      const offer = { mirroring, agentKey: agentKey.slice(), clientKey: clientKey.slice() };
      waiting = { offer, url, sinceMs: nowMs(), sinceDateMs: dateMs() };
      return;
    }
    const own = (worker = startWorker());
    own.onmessage = ({ data }: { data: FromWorker }) => {
      // A worker that was stopped is nobody's.
      if (own !== worker) {
        if (data.type === "picture" || data.type === "backdrop") data.bitmap.close();
      } else if (data.type === "picture") show(own, data);
      else if (data.type === "backdrop") showBehind(own, data);
      else if (data.type === "paused") {
        // Wiped, not only covered. The PC goes by this answer.
        clear(true);
        tell(own, { type: "drawn" });
      } else {
        worker = undefined;
        clear();
      }
    };
    tell(own, { type: "start", url, mirroring, agentKey, clientKey });
  }

  return {
    /** Takes an offer, or keeps it for `resume` while the page is hidden. The caller clears its keys afterwards. */
    start,
    /** Wipes the picture and closes the connection. The PC may offer another one. */
    stop,
    /** To be called often. Safari may stop the page's timers while it is hidden, so `resume` looks too. */
    tick,
    /** The page shows again: takes the offer that waits, if it isn't over. */
    resume(): void {
      tick();
      if (waiting === undefined || isHidden()) return;
      const { offer, url } = waiting;
      waiting = undefined;
      start(offer, url);
      wipeKeys(offer);
    },
    /** Puts the last picture where it belongs in the view that shows now. */
    place,
    /** Whether a picture lies under the ink. */
    isShown: () => isShown,
    /** Whether the PC paused the pictures, so that there is nothing to see. */
    isPaused: () => isPaused,
    /** Whether an offer was taken and its connection hasn't ended. */
    isOn: () => worker !== undefined,
    /** Undefined when nothing is mirrored, or no picture came yet. */
    figures: (): Figures | undefined =>
      worker === undefined || pictures === 0
        ? undefined
        : { pictures, openMs: median(open), decodeMs: median(decode), drawMs: median(draw) },
  };
}
