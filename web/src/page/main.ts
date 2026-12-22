// Wiring only: the canvas, the readout, the connection and the timer around the pure parts.
import { FrameBuilder } from "../frame/frameBuilder";
import { listenForBar, listenForPen, listenForTouches, onPageInterrupted } from "../input/listen";
import { TapRecognizer } from "../input/taps";
import { PenPhase, type PenSample } from "../protocol/message";
import { PageDelay } from "../session/pageDelay";
import { inside, loadPlace, position, savePlace, snap, type PlaceStore, type Point } from "./barPlace";
import { BarRules, endsEraser } from "./barRules";
import { Ink, strokeWidth, type Segment } from "./ink";
import { startNetwork } from "./network";
import { degrees, SampleRate } from "./readout";
import "./styles.css";

/** Well under the 8 ms between the copies of a terminal sample. */
const TICK_MS = 4;
const READOUT_MS = 100;
/** How often the PC is told the delay figures (spec-v0 §3, "Diagnostics"). */
const REPORT_MS = 1_000;

function element<T extends Element>(selector: string): T {
  const found = document.querySelector<T>(selector);
  if (found === null) throw new Error(`index.html has no ${selector}`);
  return found;
}

const canvas = element<HTMLCanvasElement>("#surface");
const context = canvas.getContext("2d")!;
const readout = {
  pressure: element("#pressure"),
  altitude: element("#altitude"),
  azimuth: element("#azimuth"),
  rate: element("#rate"),
  frames: element("#frames"),
  bytes: element("#bytes"),
};

// PointerEvent.timeStamp and performance.now() have the same zero [NEEDS VERIFICATION: in Safari].
const nowUs = () => BigInt(Math.round(performance.now() * 1000));

/** The drawing surface in CSS pixels, as the PC is told it. */
let size = { width: 0, height: 0 };
/** From a "paused" until the next "connected". */
let wasPaused = false;
// Before anything else happens with the page: it takes the code out of the address bar.
const network = startNetwork(window, element<HTMLElement>("#status"), {
  nowUs,
  surface: () => size,
  // Only statuses of a connection turn it off, and those come after `builder` below exists.
  onStatus: (status) => {
    // The eraser may have been pressed during a pause, and the client doesn't repeat "paused".
    const isBack = status === "connected" && wasPaused;
    if (status === "paused" || status === "connected") wasPaused = status === "paused";
    if (isBack || endsEraser(status)) setEraser(false);
    // A new session: a stroke begun before it doesn't go on in it.
    if (status === "connected") {
      builder.abandon();
      taps.drop();
      ink.reset();
      document.body.classList.remove("drawing");
    }
  },
});

let frames = 0;
let bytes = 0;
const delay = new PageDelay();
/** While a pen event is being handled: when it happened and when its handler began. Otherwise NaN. */
let eventMs = NaN;
let handlerMs = NaN;
let reportedMs = 0;

const builder = new FrameBuilder((frame, endsStroke) => {
  frames += 1;
  bytes += frame.length;
  const builtMs = performance.now();
  const before = network.buffered();
  // Only frames that a pen event made are timed, not the repeats and copies of the timer.
  if (!network.sendFrame(frame, endsStroke) || Number.isNaN(eventMs)) return;
  const handedMs = performance.now();
  delay.frame(eventMs, handlerMs, builtMs, handedMs);
  delay.queued(before, network.sentBytes(), handedMs);
});

/** Times what has left the socket, and tells the PC the figures when the next second is over. */
function measure(nowMs: number): void {
  delay.tick(nowMs, document.visibilityState === "hidden");
  delay.drain(network.sentBytes(), network.buffered(), nowMs);
  // Later, when the socket holds something back: the figures then go on adding up.
  if (nowMs - reportedMs < REPORT_MS || network.buffered() > 0) return;
  reportedMs = nowMs;
  const figures = delay.take();
  if (figures !== undefined) network.sendDiagnostics(figures);
}

const ink = new Ink();
const rate = new SampleRate();
let latest: PenSample | undefined;

function draw(segment: Segment): void {
  const style = getComputedStyle(canvas);
  const token = (name: string) => parseFloat(style.getPropertyValue(name));
  const { width, height } = canvas.getBoundingClientRect();
  // The eraser leaves a wide trace close to the paper's colour, over the lines: they are only this page's picture.
  const erases = builder.strokeErases;
  context.strokeStyle = style.getPropertyValue(erases ? "--eraser-trace" : "--ink");
  context.lineCap = "round";
  context.lineWidth = erases
    ? token("--eraser-width")
    : strokeWidth(segment.pressure, token("--stroke-min"), token("--stroke-max"));
  context.beginPath();
  context.moveTo(segment.fromX * width, segment.fromY * height);
  context.lineTo(segment.toX * width, segment.toY * height);
  context.stroke();
}

/** Matches the backing store to the screen's pixels. It clears the drawing. */
function resize(): void {
  const { width, height } = canvas.getBoundingClientRect();
  size = { width, height };
  canvas.width = Math.round(width * devicePixelRatio);
  canvas.height = Math.round(height * devicePixelRatio);
  context.setTransform(devicePixelRatio, 0, 0, devicePixelRatio, 0, 0);
  // At once: the PC maps what comes next with the size it knows.
  network.tick();
}

function show(): void {
  readout.pressure.textContent = (latest?.pressure ?? 0).toFixed(2);
  readout.altitude.textContent = degrees(latest?.altitudeRad ?? NaN);
  readout.azimuth.textContent = degrees(latest?.azimuthRad ?? NaN);
  readout.rate.textContent = String(rate.perSecond(performance.now()));
  readout.frames.textContent = String(frames);
  readout.bytes.textContent = String(bytes);
}

const taps = new TapRecognizer();
const rules = new BarRules();
listenForTouches(canvas, nowUs, taps, (pointerId) => rules.isFromBar(pointerId));

const barArea = element<HTMLElement>("#bar-area");
const bar = element<HTMLElement>("#bar");
const eraserButton = element<HTMLElement>("#bar-eraser");
const clearButton = element<HTMLElement>("#bar-clear");
const foldButton = element<HTMLElement>("#bar-fold");
/** The bar's place is all that the page stores (ADR 0014). */
const store: PlaceStore = () => window.localStorage;
let place = loadPlace(store);
/** While the grip is held: where the bar was, and where it is now. */
let dragged: { from: Point; to: Point } | undefined;

const barSizes = () => [barArea.getBoundingClientRect(), bar.getBoundingClientRect()] as const;

function moveBar({ left, top }: Point): void {
  bar.style.left = `${left}px`;
  bar.style.top = `${top}px`;
}

function placeBar(): void {
  // First, because the edge decides whether the bar stands or lies, and so its size.
  bar.dataset["edge"] = place.edge;
  document.body.dataset["barEdge"] = place.edge;
  moveBar(position(place, ...barSizes()));
}

function setEraser(isOn: boolean): void {
  builder.eraser = isOn;
  eraserButton.setAttribute("aria-pressed", String(isOn));
}

function fold(): void {
  clearButton.hidden = !clearButton.hidden;
  foldButton.textContent = clearButton.hidden ? "More" : "Less";
  foldButton.setAttribute("aria-expanded", String(!clearButton.hidden));
  placeBar();
}

/** Every contact of the Pencil, on the surface or on the bar: fingers then neither press nor tap. */
function penContact(phase: PenPhase, timeUs: bigint): void {
  rules.pen(phase, timeUs);
  taps.pen(phase, timeUs);
  if (phase === PenPhase.Down || phase === PenPhase.Move) barControls.penTouches();
}

/** Ends an open stroke whose own end may never come. */
function cancelStroke(): void {
  builder.cancel(nowUs());
  ink.reset();
  document.body.classList.remove("drawing");
}

const barControls = listenForBar(
  document,
  {
    bar,
    grip: element<HTMLElement>("#bar-grip"),
    buttons: [
      [eraserButton, () => setEraser(!builder.eraser)],
      [clearButton, () => context.clearRect(0, 0, size.width, size.height)],
      [foldButton, fold],
    ],
  },
  rules,
  nowUs,
  {
    start() {
      const at = position(place, ...barSizes());
      dragged = { from: at, to: at };
      bar.dataset["dragging"] = "true";
    },
    move(dx, dy) {
      if (dragged === undefined) return;
      dragged.to = inside(dragged.from.left + dx, dragged.from.top + dy, ...barSizes());
      moveBar(dragged.to);
    },
    end(isDropped) {
      bar.dataset["dragging"] = "false";
      if (dragged !== undefined && isDropped) {
        place = snap(dragged.to.left, dragged.to.top, ...barSizes());
        savePlace(store, place);
      }
      dragged = undefined;
      placeBar();
    },
  },
  (phase, timeUs) => {
    // As a new Down on the surface does: a stroke still open lost its end.
    if (phase === PenPhase.Down) cancelStroke();
    penContact(phase, timeUs);
  },
);

listenForPen(canvas, nowUs, (sample, pointerId, isPrimary, eventAtMs, handlerAtMs) => {
  // A contact that begins on the surface isn't the bar's, whatever its number. One that began on the bar and slid
  // here draws nothing.
  if (sample.phase === PenPhase.Down) rules.released(pointerId);
  if (rules.isFromBar(pointerId)) return;
  // Before the builder can refuse the sample: any Pencil on the glass rules out a tap.
  penContact(sample.phase, sample.timeUs);
  [eventMs, handlerMs] = [eventAtMs, handlerAtMs];
  const isTaken = builder.add([sample], nowUs(), pointerId, isPrimary);
  eventMs = NaN;
  if (!isTaken) return;
  rate.add(performance.now());
  latest = sample;
  const segment = ink.segment(sample, builder.strokeNumber);
  if (segment !== undefined) draw(segment);
  document.body.classList.toggle("drawing", sample.phase === PenPhase.Down || sample.phase === PenPhase.Move);
});

onPageInterrupted(document, window, () => {
  delay.interrupted();
  cancelStroke();
  taps.interrupted(nowUs());
  rules.interrupted(nowUs());
  barControls.interrupted();
});
// After the above, so that an open stroke has ended. The PC is tried at once, not at the next wait's end.
document.addEventListener("visibilitychange", () => {
  if (document.visibilityState === "visible") network.wake();
});

// Stops scrolling, zooming, selection and callouts that CSS alone may not [NEEDS VERIFICATION: on iPadOS].
for (const type of ["touchstart", "touchmove", "gesturestart", "dblclick", "contextmenu", "selectstart"])
  document.addEventListener(type, (event) => event.preventDefault(), { passive: false });

window.addEventListener("resize", resize);
window.addEventListener("resize", placeBar);
resize();
placeBar();
setInterval(() => {
  builder.tick(nowUs());
  network.tick();
  const tap = taps.poll(nowUs());
  if (tap !== undefined) network.sendTap(tap.kind, tap.timeUs);
  measure(performance.now());
}, TICK_MS);
setInterval(show, READOUT_MS);
