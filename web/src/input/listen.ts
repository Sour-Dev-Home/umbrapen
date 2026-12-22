// The only DOM code for input: it hands each pen event to the pure mapping in capture.ts.
import type { PenSample } from "../protocol/message";
import { sampleFrom } from "./capture";

const EVENTS = ["pointerdown", "pointermove", "pointerup", "pointercancel", "lostpointercapture", "pointerleave"];

export function listenForPen(
  surface: HTMLElement,
  nowUs: () => bigint,
  onSample: (sample: PenSample, pointerId: number, isPrimary: boolean) => void,
): void {
  const handle = (event: Event) => {
    const pointer = event as PointerEvent;
    const sample = sampleFrom(pointer, surface.getBoundingClientRect(), nowUs());
    if (sample === undefined) return;
    event.preventDefault();
    onSample(sample, pointer.pointerId, pointer.isPrimary);
    // So that the stroke's moves and its end still arrive here when the pen leaves the surface. Last, because it can
    // throw, and the sample must go out all the same.
    if (pointer.type === "pointerdown") surface.setPointerCapture(pointer.pointerId);
  };
  for (const type of EVENTS) surface.addEventListener(type, handle);
}

/**
 * Calls `interrupted` when the pen's events may have stopped arriving: the page is hidden or loses focus, and again
 * when it comes back. Without this, a stroke whose end never came would hold the PC's pen down.
 */
export function onPageInterrupted(page: Document, view: EventTarget, interrupted: () => void): void {
  page.addEventListener("visibilitychange", () => interrupted());
  for (const type of ["blur", "pagehide", "pageshow"]) view.addEventListener(type, () => interrupted());
}
