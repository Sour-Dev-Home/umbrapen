// Wiring only: the canvas, the readout and the timer around the pure parts.
import { FrameBuilder } from "../frame/frameBuilder";
import { listenForPen, onPageInterrupted } from "../input/listen";
import { PenPhase, type PenSample } from "../protocol/message";
import { Ink, strokeWidth, type Segment } from "./ink";
import { degrees, SampleRate } from "./readout";
import "./styles.css";

/** Well under the 8 ms between the copies of a terminal sample. */
const TICK_MS = 4;
const READOUT_MS = 100;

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

// The only sink for now: it counts. The encrypted connection plugs in here.
let frames = 0;
let bytes = 0;
const builder = new FrameBuilder((frame) => {
  frames += 1;
  bytes += frame.length;
});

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
  canvas.width = Math.round(width * devicePixelRatio);
  canvas.height = Math.round(height * devicePixelRatio);
  context.setTransform(devicePixelRatio, 0, 0, devicePixelRatio, 0, 0);
}

function show(): void {
  readout.pressure.textContent = (latest?.pressure ?? 0).toFixed(2);
  readout.altitude.textContent = degrees(latest?.altitudeRad ?? NaN);
  readout.azimuth.textContent = degrees(latest?.azimuthRad ?? NaN);
  readout.rate.textContent = String(rate.perSecond(performance.now()));
  readout.frames.textContent = String(frames);
  readout.bytes.textContent = String(bytes);
}

listenForPen(canvas, nowUs, (sample, pointerId, isPrimary) => {
  if (!builder.add([sample], nowUs(), pointerId, isPrimary)) return;
  rate.add(performance.now());
  latest = sample;
  const segment = ink.segment(sample, builder.strokeNumber);
  if (segment !== undefined) draw(segment);
  document.body.classList.toggle("drawing", sample.phase === PenPhase.Down || sample.phase === PenPhase.Move);
});

onPageInterrupted(document, window, () => {
  builder.cancel(nowUs());
  ink.reset();
  document.body.classList.remove("drawing");
});

// Stops scrolling, zooming, selection and callouts that CSS alone may not [NEEDS VERIFICATION: on iPadOS].
for (const type of ["touchstart", "touchmove", "gesturestart", "dblclick", "contextmenu", "selectstart"])
  document.addEventListener(type, (event) => event.preventDefault(), { passive: false });

window.addEventListener("resize", resize);
resize();
setInterval(() => builder.tick(nowUs()), TICK_MS);
setInterval(show, READOUT_MS);
