// Wiring only: the canvas, the bar, the connection and the timer around the pure parts.
import { FrameBuilder } from "../frame/frameBuilder";
import {
  listenForBar,
  listenForPen,
  listenForSwitch,
  listenForTouches,
  onPageInterrupted,
  takeContacts,
} from "../input/listen";
import { PinchRecognizer } from "../input/pinch";
import { TapRecognizer } from "../input/taps";
import { MirrorSignalKind, PenPhase, ToolId, type Edges, type ShownView } from "../protocol/message";
import { MirrorStops } from "../session/mirrorStops";
import { PageDelay } from "../session/pageDelay";
import {
  inside,
  loadBar,
  otherHand,
  overlaps,
  position,
  saveBar,
  snap,
  type BarStore,
  type Place,
  type Point,
} from "./barPlace";
import { BarRules, endsEraser } from "./barRules";
import { Ink, strokeWidth, type Segment } from "./ink";
import { createMirrorView, type MirrorWorker, type Placing } from "./mirrorView";
import { startNetwork } from "./network";
import type { PageStatus } from "./status";
import "./styles.css";
import { ViewMover } from "./viewMover";
import { isSame, placed, viewBox } from "./viewPlace";

/** Well under the 8 ms between the copies of a terminal sample. */
const TICK_MS = 4;
/** How often the PC is told the delay figures (spec-v0 §3, "Diagnostics"). */
const REPORT_MS = 1_000;
/** How often the mirroring's figures are shown anew. */
const READOUT_MS = 100;
/** The second tap of a double tap comes within this time, and does nothing on a bar that changed. A first guess. */
const SECOND_TAP_US = 400_000n;

function element<T extends Element>(selector: string): T {
  const found = document.querySelector<T>(selector);
  if (found === null) throw new Error(`index.html has no ${selector}`);
  return found;
}

const canvas = element<HTMLCanvasElement>("#surface");
const context = canvas.getContext("2d")!;
const mirrorReadout = {
  list: element<HTMLElement>("#mirror-readout"),
  pictures: element("#mirror-pictures"),
  open: element("#mirror-open"),
  decode: element("#mirror-decode"),
  draw: element("#mirror-draw"),
};
const mirrorStop = element<HTMLElement>("#mirror-stop");
const mirrorPaused = element<HTMLElement>("#mirror-paused");
const inkSwitch = element<HTMLElement>("#mirror-ink");
/** Over pictures, which show the real lines: off until the switch turns it on, and kept while the page is open. */
let showsOwnStrokes = false;

// PointerEvent.timeStamp and performance.now() have the same zero [NEEDS VERIFICATION: in Safari].
const nowUs = () => BigInt(Math.round(performance.now() * 1000));

// Under the ink: the pictures of a mirroring, which only a development build of the agent offers (ADR 0016).
const mirror = createMirrorView(
  element<HTMLCanvasElement>("#mirror"),
  // The cast: the view reads only a message's data, which a test can give without a whole MessageEvent.
  () => new Worker(new URL("./mirrorWorker.ts", import.meta.url), { type: "module" }) as unknown as MirrorWorker,
  () => performance.now(),
  () => Date.now(),
  () => document.visibilityState === "hidden",
  () => {
    // Ink has other colours over a picture than on the paper, and pictures of the monitor show the real lines. Only
    // the page's own trace goes: the program on the PC keeps what was drawn.
    clearInk();
    mirrorPaused.dataset["shown"] = String(mirror.isPaused());
    stops.sees(mirror.isShown() || mirror.isPaused(), nowUs());
  },
  placeOfPicture,
);
/** The user's stops, which the PC must hear of: it goes on by itself after a lost connection. */
const stops = new MirrorStops(() => network.sendMirrorSignal(MirrorSignalKind.Stop, nowUs()));

function stopMirroring(): void {
  stops.stop(nowUs());
  mirror.stop();
}

// A hidden page keeps no picture and closes the pictures' connection. The PC isn't told to stop: to it the iPad is away,
// and may come back within the minute (ADR 0016, "States").
document.addEventListener("visibilitychange", () => {
  if (document.visibilityState === "hidden") mirror.stop();
});

/** The drawing surface in CSS pixels, as the PC is told it. */
let size = { width: 0, height: 0 };
/** The part of the PC's monitor that the iPad shows. The last picture goes with it at once. */
const mover = new ViewMover({
  send: (part) => network.sendView(part, nowUs()),
  surface: () => size,
  onChange: () => mirror.place(),
});

function placeOfPicture(edges: Edges): Placing | undefined {
  const { shown, monitor } = mover;
  if (shown === undefined || monitor === undefined) return undefined;
  return { box: placed(edges, monitor, shown, size), clip: viewBox(shown, size) };
}

/** The PC's last view, also of a session that is over: the page's own lines were drawn in it. */
let lastView: Edges | undefined;

/** The PC's word on the view, or that the session it belonged to is over. */
function onView(view: ShownView | undefined): void {
  mover.told(view);
  pinch.allow(view?.fingers ?? 0);
  builder.view = mover.number;
  showViewButton();
  if (view === undefined) return;
  const isMoved = lastView !== undefined && !isSame(view.view, lastView);
  lastView = view.view;
  // The lines lie where the pen was on the glass, and that is another place of the drawing now.
  if (isMoved) clearInk();
}

/** The PC said goodbye, which ends its mirroring too, or the page has forgotten its key and can't tell it anything. */
const ENDS_MIRRORING: ReadonlySet<PageStatus> = new Set<PageStatus>([
  "paused", "busy", "back-soon", "ended", "removed", "gave-up", "not-back",
]);

/** From a "paused" until the next "connected". */
let wasPaused = false;
/** Whether the PC takes input now, as far as the page was told. */
let isConnected = false;
// Before anything else happens with the page: it takes the code out of the address bar.
const network = startNetwork(window, element<HTMLElement>("#status"), {
  nowUs,
  surface: () => size,
  onMirrorOffer: (offer, url) => {
    if (stops.takes(nowUs())) mirror.start(offer, url);
  },
  onMirrorEnd: () => mirror.stop(),
  onView,
  // Only statuses of a connection turn it off, and those come after `builder` below exists.
  onStatus: (status) => {
    // The eraser may have been pressed during a pause, and the client doesn't repeat "paused".
    const isBack = status === "connected" && wasPaused;
    if (status === "paused" || status === "connected") wasPaused = status === "paused";
    if (isBack || endsEraser(status)) setEraser(false);
    if (ENDS_MIRRORING.has(status)) stops.over();
    // Not for the first statuses, which come before the bar below exists: index.html has the buttons unavailable.
    if (isConnected !== (status === "connected")) {
      isConnected = !isConnected;
      for (const button of [undoButton, redoButton]) button.setAttribute("aria-disabled", String(!isConnected));
      barControls.availabilityChanged();
      endContacts();
      // A Pencil that rests still sends nothing, so it may be forgotten now.
      for (const fingers of [rules, taps, pinch]) fingers.quiet(nowUs());
    }
    // A new session: a stroke begun before it doesn't go on in it.
    if (status === "connected") {
      stops.connected(nowUs());
      builder.abandon();
      ink.reset();
      document.body.classList.remove("drawing");
    }
  },
});

const delay = new PageDelay();
/** While a pen event is being handled: when it happened and when its handler began. Otherwise NaN. */
let eventMs = NaN;
let handlerMs = NaN;
let reportedMs = 0;

const builder = new FrameBuilder((frame, endsStroke) => {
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

function draw(segment: Segment): void {
  // A picture can be light or dark whatever the page's own colours are.
  const isOverPicture = mirror.isShown();
  if (isOverPicture && !showsOwnStrokes) return;
  const style = getComputedStyle(canvas);
  const token = (name: string) => parseFloat(style.getPropertyValue(name));
  const { width, height } = canvas.getBoundingClientRect();
  // The canvas is transparent over the paper, so what the eraser takes out of it shows the paper.
  const erases = builder.strokeErases;
  context.globalCompositeOperation = erases ? "destination-out" : "source-over";
  context.strokeStyle = style.getPropertyValue(isOverPicture ? "--picture-ink" : "--ink");
  context.lineCap = "round";
  context.lineWidth = erases
    ? token("--eraser-width")
    : strokeWidth(segment.pressure, token("--stroke-min"), token("--stroke-max"));
  context.beginPath();
  context.moveTo(segment.fromX * width, segment.fromY * height);
  context.lineTo(segment.toX * width, segment.toY * height);
  context.stroke();
  if (erases || !isOverPicture) return;
  // The light edge goes behind all ink, so that a piece never cuts into the one before it.
  context.globalCompositeOperation = "destination-over";
  context.strokeStyle = style.getPropertyValue("--picture-ink-edge");
  context.lineWidth += 2 * token("--picture-ink-edge-width");
  context.stroke();
}

/** Takes the page's own lines away. Nothing is sent to the PC. */
function clearInk(): void {
  context.clearRect(0, 0, size.width, size.height);
}

/** Matches the backing store to the screen's pixels. It clears the drawing. */
function resize(): void {
  const { width, height } = canvas.getBoundingClientRect();
  size = { width, height };
  canvas.width = Math.round(width * devicePixelRatio);
  canvas.height = Math.round(height * devicePixelRatio);
  context.setTransform(devicePixelRatio, 0, 0, devicePixelRatio, 0, 0);
  // What the fingers did was meant for the old size.
  pinch.drop();
  mover.abort();
  mirror.place();
  // At once: the PC maps what comes next with the size it knows.
  network.tick();
}

/**
 * The mirroring's own figures and switch, only while pictures come. Stop also while they are paused, or gone although
 * the PC may go on with them: it holds the pen then, and this frees it.
 */
function show(): void {
  mirrorStop.hidden = !stops.canStop(nowUs());
  inkSwitch.hidden = !mirror.isShown();
  document.body.classList.toggle("mirroring", mirror.isShown());
  const figures = mirror.figures();
  mirrorReadout.list.hidden = figures === undefined;
  if (figures === undefined) return;
  mirrorReadout.pictures.textContent = String(figures.pictures);
  mirrorReadout.open.textContent = figures.openMs.toFixed(1);
  mirrorReadout.decode.textContent = figures.decodeMs.toFixed(1);
  mirrorReadout.draw.textContent = figures.drawMs.toFixed(1);
}

const taps = new TapRecognizer();
const pinch = new PinchRecognizer({
  start: (from) => mover.start(from, nowUs()),
  move: (to) => mover.move(to),
  end: () => mover.end(nowUs()),
  abort: () => mover.abort(),
});
const rules = new BarRules();
listenForTouches(canvas, nowUs, [taps, pinch], (pointerId, isDown) => {
  // As for the Pencil below: a finger that goes down here isn't the bar's, whatever its number.
  if (isDown) rules.released(pointerId);
  return rules.isFromBar(pointerId);
});

// The page's part of "Stop on either side" (ADR 0016): the PC is told, and the connection closes. There is no button to
// start. A touch makes no click here, because its default is prevented below.
for (const type of ["pointerup", "click"]) mirrorStop.addEventListener(type, stopMirroring);
// "Paused" lies over the surface and the bar, and is a control like the others: a contact that begins on it draws, taps
// and moves nothing, also when the pictures come back under it.
const controlContacts = [mirrorStop, inkSwitch, mirrorPaused].map((control) =>
  takeContacts(document, control, rules, nowUs, penOffSurface),
);

listenForSwitch(inkSwitch, () => {
  // The switch can outlast the pictures until `show` runs: the paper's ink isn't its business.
  if (!mirror.isShown()) return;
  showsOwnStrokes = !showsOwnStrokes;
  inkSwitch.setAttribute("aria-pressed", String(showsOwnStrokes));
  if (!showsOwnStrokes) clearInk();
});

const barArea = element<HTMLElement>("#bar-area");
const bar = element<HTMLElement>("#bar");
const eraserButton = element<HTMLElement>("#bar-eraser");
const undoButton = element<HTMLElement>("#bar-undo");
const redoButton = element<HTMLElement>("#bar-redo");
const clearButton = element<HTMLElement>("#bar-clear");
const handButton = element<HTMLElement>("#bar-hand");
const foldButton = element<HTMLElement>("#bar-fold");
const viewButton = element<HTMLElement>("#bar-view");
/** The bar's place and the hand that draws are all that the page stores (ADR 0014). */
const store: BarStore = () => window.localStorage;
let settings = loadBar(store);
/** While the grip is held: where the bar was, and where it is now. */
let dragged: { from: Point; to: Point } | undefined;
/** Where the bar is now. After a press on Hand it follows `settings` only once `settle` runs. */
let place: Place = settings;
let isFolded = false;
/** The buttons that change the bar, each from its press until a second tap can't come any more. */
const held = new Map<HTMLElement, bigint>();
/** After a press on More: where that button was. */
let unfolded: { spot: DOMRect; untilUs: bigint } | undefined;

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

function showHand(): void {
  const [hand, other] = settings.hand === "right" ? ["Right", "left"] : ["Left", "right"];
  handButton.textContent = `Hand: ${hand}`;
  handButton.setAttribute("aria-label", `Drawing hand: ${hand}. Change to ${other}`);
}

/** Ignores this button for a while. The bar keeps its place and its buttons meanwhile, so a second tap still finds it. */
const hold = (button: HTMLElement, timeUs: bigint) => void held.set(button, timeUs + SECOND_TAP_US);

/** Gives the bar the place and the buttons that it should have, unless a second tap may still come. */
function settle(): void {
  if (held.size > 0) return;
  place = settings;
  clearButton.hidden = isFolded;
  handButton.hidden = isFolded;
  viewButton.hidden = mover.isAtStart;
  // A drag places it at its end.
  if (dragged === undefined) placeBar();
}

function endHolds(atUs: bigint): void {
  if (held.size === 0) return;
  for (const [button, untilUs] of held) if (atUs >= untilUs) held.delete(button);
  settle();
}

function changeHand(timeUs: bigint): void {
  hold(handButton, timeUs);
  settings = otherHand(settings);
  saveBar(store, settings);
  showHand();
}

/** Whether a press may be the second tap on a button that changed the bar, meant for that button and not for this. */
function isSecondTap(button: HTMLElement, timeUs: bigint): boolean {
  if (timeUs < (held.get(button) ?? timeUs)) return true;
  if (unfolded === undefined || timeUs >= unfolded.untilUs) return false;
  // The two that just appeared, and whatever lies where More was.
  return button === clearButton || button === handButton || overlaps(button.getBoundingClientRect(), unfolded.spot);
}

function setEraser(isOn: boolean): void {
  builder.eraser = isOn;
  eraserButton.setAttribute("aria-pressed", String(isOn));
}

function fold(timeUs: bigint): void {
  hold(foldButton, timeUs);
  isFolded = !isFolded;
  foldButton.textContent = isFolded ? "More" : "Less";
  foldButton.setAttribute("aria-expanded", String(!isFolded));
  // Folding waits for `settle`, because the surface would lie where the button was.
  if (isFolded) return;
  unfolded = { spot: foldButton.getBoundingClientRect(), untilUs: timeUs + SECOND_TAP_US };
  clearButton.hidden = false;
  handButton.hidden = false;
  if (dragged === undefined) placeBar();
}

function recenter(timeUs: bigint): void {
  hold(viewButton, timeUs);
  mover.recenter(nowUs());
}

/** The button that goes back to the start is there only while the PC's view is another. */
function showViewButton(): void {
  if (viewButton.hidden !== mover.isAtStart) settle();
}

// The PC pauses a mirroring that nobody touches (ADR 0016). It sees the pen, but not a single finger, nor what the page
// does by itself. Only putting something down counts, not what rests. Stop is no reason to go on.
for (const touched of [canvas, bar, inkSwitch, mirrorPaused])
  touched.addEventListener("pointerdown", () => {
    if (mirror.isOn()) network.sendMirrorSignal(MirrorSignalKind.Touch, nowUs());
  });

/** Every contact of the Pencil, on the surface or on the bar: fingers then neither press, tap nor move the view. */
function penContact(phase: PenPhase, timeUs: bigint): void {
  if (phase === PenPhase.Down) for (const contacts of allContacts()) contacts.forget();
  rules.pen(phase, timeUs);
  taps.pen(phase, timeUs);
  pinch.pen(phase, timeUs);
  if (phase !== PenPhase.Down && phase !== PenPhase.Move) return;
  barControls.penTouches();
  // The pen draws in the PC's own view, so that is the one to see.
  mover.abort();
}

const allContacts = () => [...controlContacts, barControls.contacts];

/** Ends the Pencil's contacts with the bar and the controls whose own end may never come. */
function endContacts(): void {
  for (const contacts of allContacts()) contacts.end(nowUs());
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
      [undoButton, (timeUs) => network.sendTool(ToolId.Undo, timeUs), () => isConnected],
      [redoButton, (timeUs) => network.sendTool(ToolId.Redo, timeUs), () => isConnected],
      [clearButton, clearInk],
      [handButton, changeHand],
      [foldButton, fold],
      [viewButton, recenter],
    ],
    isSecondTap,
  },
  rules,
  nowUs,
  {
    start() {
      const at = position(place,...barSizes());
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
        settings = { ...snap(dragged.to.left, dragged.to.top, ...barSizes()), hand: settings.hand };
        place = settings;
        saveBar(store, settings);
      }
      dragged = undefined;
      placeBar();
    },
  },
  penOffSurface,
);

/** The Pencil's contact with the bar or a control. */
function penOffSurface(phase: PenPhase, timeUs: bigint): void {
  // As a new Down on the surface does: a stroke still open lost its end.
  if (phase === PenPhase.Down) cancelStroke();
  penContact(phase, timeUs);
}

listenForPen(canvas, nowUs, (sample, pointerId, isPrimary, eventAtMs, handlerAtMs) => {
  // A contact that begins on the surface isn't the bar's, whatever its number. One that began on the bar and slid
  // here draws nothing.
  if (sample.phase === PenPhase.Down) rules.released(pointerId);
  if (rules.isFromBar(pointerId)) {
    // Its control lost it, and it is still on the glass. `takeContacts` hears of its end, on the whole page.
    if (sample.phase === PenPhase.Move) penContact(sample.phase, sample.timeUs);
    return;
  }
  // Before the builder can refuse the sample: any Pencil on the glass rules out a tap.
  penContact(sample.phase, sample.timeUs);
  [eventMs, handlerMs] = [eventAtMs, handlerAtMs];
  const isTaken = builder.add([sample], nowUs(), pointerId, isPrimary);
  eventMs = NaN;
  if (!isTaken) return;
  const segment = ink.segment(sample, builder.strokeNumber);
  if (segment !== undefined) draw(segment);
  document.body.classList.toggle("drawing", sample.phase === PenPhase.Down || sample.phase === PenPhase.Move);
});

onPageInterrupted(document, window, () => {
  delay.interrupted();
  cancelStroke();
  endContacts();
  taps.interrupted(nowUs());
  pinch.interrupted(nowUs());
  rules.interrupted(nowUs());
  barControls.interrupted();
});
// After the above, so that an open stroke has ended. The PC is tried at once, not at the next wait's end.
document.addEventListener("visibilitychange", () => {
  if (document.visibilityState !== "visible") return;
  network.wake();
  // After that: a session that was lost meanwhile takes its offer with it.
  mirror.resume();
});

// Stops scrolling, zooming, selection and callouts that CSS alone may not [NEEDS VERIFICATION: on iPadOS].
for (const type of ["touchstart", "touchmove", "gesturestart", "dblclick", "contextmenu", "selectstart"])
  document.addEventListener(type, (event) => event.preventDefault(), { passive: false });

window.addEventListener("resize", resize);
window.addEventListener("resize", placeBar);
resize();
showHand();
placeBar();
setInterval(() => {
  builder.tick(nowUs());
  endHolds(nowUs());
  // The bar's own contacts have no time limit.
  for (const contacts of controlContacts) contacts.tick(nowUs());
  network.tick();
  mirror.tick();
  mover.tick(nowUs(), network.buffered() === 0);
  const tap = taps.poll(nowUs());
  if (tap !== undefined) network.sendTap(tap.kind, tap.timeUs);
  measure(performance.now());
}, TICK_MS);
setInterval(show, READOUT_MS);
