// Wiring only: the canvas, the readout, the connection and the timer around the pure parts.
import { FrameBuilder } from "../frame/frameBuilder";
import { listenForPen, listenForTouches, onPageInterrupted } from "../input/listen";
import { TapRecognizer } from "../input/taps";
import { PenPhase, type PenSample } from "../protocol/message";
import { PageDelay } from "../session/pageDelay";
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
// Before anything else happens with the page: it takes the code out of the address bar.
const network = startNetwork(window, element<HTMLElement>("#status"), { nowUs, surface: () => size });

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
  context.strokeStyle = style.getPropertyValue("--ink");
  context.lineCap = "round";
  context.lineWidth = strokeWidth(segment.pressure, token("--stroke-min"), token("--stroke-max"));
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
listenForTouches(canvas, nowUs, taps);

listenForPen(canvas, nowUs, (sample, pointerId, isPrimary, eventAtMs, handlerAtMs) => {
  // Before the builder can refuse the sample: any Pencil on the glass rules out a tap.
  taps.pen(sample.phase, sample.timeUs);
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
  builder.cancel(nowUs());
  ink.reset();
  taps.interrupted(nowUs());
  document.body.classList.remove("drawing");
});

// Stops scrolling, zooming, selection and callouts that CSS alone may not [NEEDS VERIFICATION: on iPadOS].
for (const type of ["touchstart", "touchmove", "gesturestart", "dblclick", "contextmenu", "selectstart"])
  document.addEventListener(type, (event) => event.preventDefault(), { passive: false });

window.addEventListener("resize", resize);
resize();
setInterval(() => {
  builder.tick(nowUs());
  network.tick();
  const tap = taps.poll(nowUs());
  if (tap !== undefined) network.sendTap(tap.kind, tap.timeUs);
  measure(performance.now());
}, TICK_MS);
setInterval(show, READOUT_MS);
