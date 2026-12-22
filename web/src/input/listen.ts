// The only DOM code for input: it hands each pen event to the pure mapping in capture.ts, and each finger's to taps.ts.
import type { PenSample } from "../protocol/message";
import { sampleFrom } from "./capture";
import type { TapRecognizer } from "./taps";

const EVENTS = ["pointerdown", "pointermove", "pointerup", "pointercancel", "lostpointercapture", "pointerleave"];

export function listenForPen(
  surface: HTMLElement,
  nowUs: () => bigint,
  /** `eventMs` and `handlerMs` are when the event happened and when it got here, for the delay figures. */
  onSample: (sample: PenSample, pointerId: number, isPrimary: boolean, eventMs: number, handlerMs: number) => void,
): void {
  const handle = (event: Event) => {
    const handlerMs = performance.now();
    const pointer = event as PointerEvent;
    const sample = sampleFrom(pointer, surface.getBoundingClientRect(), nowUs());
    if (sample === undefined) return;
    event.preventDefault();
    const eventMs = Number.isFinite(pointer.timeStamp) ? pointer.timeStamp : handlerMs;
    onSample(sample, pointer.pointerId, pointer.isPrimary, eventMs, handlerMs);
    // So that the stroke's moves and its end still arrive here when the pen leaves the surface. Last, because it can
    // throw, and the sample must go out all the same.
    if (pointer.type === "pointerdown") surface.setPointerCapture(pointer.pointerId);
  };
  for (const type of EVENTS) surface.addEventListener(type, handle);
}

/**
 * Feeds every finger on the surface to `taps`. The surface fills the page, and what lies over it takes no pointer
 * events (styles.css), so no finger is missed. The page's own scrolling and zooming are stopped by `touch-action` in
 * styles.css and in main.ts. Whether Safari's three-finger gestures can be stopped is [NEEDS VERIFICATION: on the
 * iPad].
 */
export function listenForTouches(surface: HTMLElement, nowUs: () => bigint, taps: TapRecognizer): void {
  const handle = (event: Event) => {
    const { type, pointerType, pointerId, clientX, clientY, timeStamp } = event as PointerEvent;
    if (pointerType !== "touch") return;
    const timeUs = Number.isFinite(timeStamp) ? BigInt(Math.max(0, Math.round(timeStamp * 1000))) : nowUs();
    if (type === "pointerdown") taps.down(pointerId, clientX, clientY, timeUs);
    else if (type === "pointermove") taps.move(pointerId, clientX, clientY, timeUs);
    else if (type === "pointerup") taps.up(pointerId, clientX, clientY, timeUs);
    else taps.cancel(pointerId);
  };
  for (const type of ["pointerdown", "pointermove", "pointerup", "pointercancel"])
    surface.addEventListener(type, handle);
}

/**
 * Calls `interrupted` when the pen's events may have stopped arriving: the page is hidden or loses focus, and again
 * when it comes back. Without this, a stroke whose end never came would hold the PC's pen down.
 */
export function onPageInterrupted(page: Document, view: EventTarget, interrupted: () => void): void {
  page.addEventListener("visibilitychange", () => interrupted());
  for (const type of ["blur", "pagehide", "pageshow"]) view.addEventListener(type, () => interrupted());
}
