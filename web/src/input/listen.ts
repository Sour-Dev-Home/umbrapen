// The only DOM code for input: it hands each pen event to the pure mapping in capture.ts, each finger's to taps.ts
// and pinch.ts, and the bar's presses and drags to page/main.ts.
import { STALE_CONTACT_US } from "../frame/frameBuilder";
import { PenPhase, type PenSample } from "../protocol/message";
import { sampleFrom } from "./capture";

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

/** Hears of the fingers on the surface: taps.ts and pinch.ts. */
export interface TouchListener {
  /** `contactPx` is the longer side of the touch, in CSS px, 0 or 1 when the browser doesn't say. */
  down(id: number, x: number, y: number, timeUs: bigint, contactPx: number): void;
  move(id: number, x: number, y: number, timeUs: bigint, contactPx: number): void;
  up(id: number, x: number, y: number, timeUs: bigint): void;
  cancel(id: number): void;
}

/**
 * Feeds every finger on the surface to each of the listeners. The surface fills the page. What lies over it and takes touches, the bar
 * and the mirroring's buttons, keeps the pointers that begin on it. The page's own scrolling and zooming are stopped by `touch-action` in
 * styles.css and in main.ts. Whether Safari's three-finger gestures can be stopped is [NEEDS VERIFICATION: on the
 * iPad].
 */
export function listenForTouches(
  surface: HTMLElement,
  nowUs: () => bigint,
  listeners: readonly TouchListener[],
  /**
   * True for a finger that went down somewhere else, so that it is no part of a tap or a gesture. `isDown` says that it goes down
   * here and now.
   */
  isElsewhere: (pointerId: number, isDown: boolean) => boolean,
): void {
  const handle = (event: Event) => {
    const { type, pointerType, pointerId, clientX, clientY, width, height, timeStamp } = event as PointerEvent;
    if (pointerType !== "touch" || isElsewhere(pointerId, type === "pointerdown")) return;
    const timeUs = timeUsOf(timeStamp, nowUs);
    const contactPx = Math.max(width || 0, height || 0);
    for (const to of listeners) {
      if (type === "pointerdown") to.down(pointerId, clientX, clientY, timeUs, contactPx);
      else if (type === "pointermove") to.move(pointerId, clientX, clientY, timeUs, contactPx);
      else if (type === "pointerup") to.up(pointerId, clientX, clientY, timeUs);
      else to.cancel(pointerId);
    }
  };
  for (const type of ["pointerdown", "pointermove", "pointerup", "pointercancel"])
    surface.addEventListener(type, handle);
}

const timeUsOf = (timeStamp: number, nowUs: () => bigint): bigint =>
  Number.isFinite(timeStamp) ? BigInt(Math.max(0, Math.round(timeStamp * 1000))) : nowUs();

/** Who may press the bar, and which pointers are its own: BarRules, in page/barRules.ts. */
export interface BarPointers {
  allows(pointerType: string, timeUs: bigint): boolean;
  took(pointerId: number): void;
  released(pointerId: number): void;
}

/** The Pencil's contacts that began on the bar or on a control, and haven't ended as far as the page was told. */
export interface Contacts {
  /** Called from the page's timer: ends those without an event for a long time. */
  tick(nowUs: bigint): void;
  /** Ends all of them, because their own end may never come. A lift that comes after all still counts. */
  end(nowUs: bigint): void;
  /** The Pencil goes down anew: nothing more of the older ones counts, not even a late lift. */
  forget(): void;
}

/** What a drag of the grip does. `dx` and `dy` are from where it began. */
export interface BarDrag {
  start(): void;
  move(dx: number, dy: number): void;
  /** `isDropped` is false when the drag was broken off. */
  end(isDropped: boolean): void;
}

export interface BarElements {
  bar: HTMLElement;
  grip: HTMLElement;
  /** Each with what one press of it does, given when the pointer lifted, and whether it can be pressed now. */
  buttons: readonly (readonly [HTMLElement, (timeUs: bigint) => void, (() => boolean)?])[];
  /** Whether a press that begins on this button now belongs to a double tap on another state of the bar: it does nothing. */
  isSecondTap(button: HTMLElement, timeUs: bigint): boolean;
}

/** Whether the pointer is on the element. */
function isOn(element: HTMLElement, { clientX, clientY }: PointerEvent): boolean {
  const { left, top, width, height } = element.getBoundingClientRect();
  const x = clientX - left;
  const y = clientY - top;
  return x >= 0 && x <= width && y >= 0 && y <= height;
}

/** So that the pointer's later events stay on the element. It can throw for a pointer that is already gone. */
function capture(element: Element, pointerId: number): void {
  try {
    element.setPointerCapture?.(pointerId);
  } catch {
    // Whoever took the pointer still knows that it began here.
  }
}

/**
 * The contacts that begin on the bar or on a control. Such a pointer is taken, so that it never draws: not when it
 * slides off, and not when the element is hidden under it. It is let go at its lift or cancel, or by the surface at its
 * next Down. `onPen` hears of the Pencil's contact there, and of its lift wherever that is.
 */
export function takeContacts(
  page: Document,
  element: HTMLElement,
  pointers: BarPointers,
  nowUs: () => bigint,
  onPen: (phase: PenPhase, timeUs: bigint) => void,
): Contacts {
  /** The Pencil's pointers that went down here and haven't lifted, as far as the page was told: each's last event. */
  const pens = new Map<number, bigint>();
  /** The Pencil's pointers that went down here, until they lift: also when their contact seemed to have ended. */
  const taken = new Set<number>();
  const touches = (phase: PenPhase, { pointerId, timeStamp }: PointerEvent) => {
    const timeUs = timeUsOf(timeStamp, nowUs);
    // First, because the page forgets every older contact at a Down.
    onPen(phase, timeUs);
    pens.set(pointerId, timeUs);
  };
  element.addEventListener("pointerdown", (event) => {
    pointers.took(event.pointerId);
    capture((event.target as Element | null) ?? element, event.pointerId);
    if (event.pointerType !== "pen") return;
    touches(PenPhase.Down, event);
    taken.add(event.pointerId);
  });
  // On the page, so that it comes after the surface's own handlers, wherever the pointer lifts.
  for (const type of ["pointerup", "pointercancel"])
    page.addEventListener(type, (event) => {
      const { pointerId, timeStamp } = event as PointerEvent;
      pointers.released(pointerId);
      const isTaken = taken.delete(pointerId);
      if (pens.delete(pointerId) || isTaken)
        onPen(type === "pointerup" ? PenPhase.Up : PenPhase.Cancel, timeUsOf(timeStamp, nowUs));
    });
  // A Pencil still resting there after its contact ended without a lift: the page lost focus, or capture was lost.
  element.addEventListener("pointermove", (event) => {
    if (event.pointerType === "pen" && (event.buttons & 1) !== 0) touches(PenPhase.Move, event);
  });
  // After the page's own handlers for a lift, so this is left for a contact whose end got lost.
  element.addEventListener("lostpointercapture", (event) => {
    if (pens.delete(event.pointerId)) onPen(PenPhase.Cancel, timeUsOf(event.timeStamp, nowUs));
  });
  return {
    tick(atUs) {
      for (const [pointerId, lastUs] of pens)
        if (atUs - lastUs >= STALE_CONTACT_US && pens.delete(pointerId)) onPen(PenPhase.Cancel, atUs);
    },
    end(atUs) {
      if (pens.size === 0) return;
      pens.clear();
      onPen(PenPhase.Cancel, atUs);
    },
    forget() {
      pens.clear();
      taken.clear();
    },
  };
}

/**
 * A switch outside the bar. It takes a contact that goes down and lifts on it, and a keyboard's or screen reader's
 * click. Unlike the bar's buttons it takes a finger while the Pencil touches: it is for use in the middle of a stroke,
 * and changes only what the page shows.
 */
export function listenForSwitch(button: HTMLElement, toggle: () => void): void {
  let pressed: number | undefined;
  button.addEventListener("pointerdown", (event) => (pressed = event.pointerId));
  button.addEventListener("pointercancel", () => (pressed = undefined));
  button.addEventListener("pointerup", (event) => {
    const isTaken = event.pointerId === pressed && isOn(button, event);
    pressed = undefined;
    if (isTaken) toggle();
  });
  button.addEventListener("keydown", (event) => {
    if (event.repeat) event.preventDefault();
  });
  // A pointer's own click has a `detail` above 0, and was handled above.
  button.addEventListener("click", (event) => {
    if (event.detail === 0) toggle();
  });
}

/**
 * The bar's presses and drags, and `onPen` for the Pencil's contact with the bar. Returns what to call when the Pencil
 * touches anywhere, and when the page's events may have stopped arriving, and the Pencil's contacts with the bar.
 */
export function listenForBar(
  page: Document,
  { bar, grip, buttons, isSecondTap }: BarElements,
  pointers: BarPointers,
  nowUs: () => bigint,
  drag: BarDrag,
  onPen: (phase: PenPhase, timeUs: bigint) => void,
): { penTouches(): void; availabilityChanged(): void; interrupted(): void; contacts: Contacts } {
  const allows = (event: PointerEvent) => pointers.allows(event.pointerType, timeUsOf(event.timeStamp, nowUs));
  const contacts = takeContacts(page, bar, pointers, nowUs, onPen);

  // What styles.css shows of a press: "down" while one that counts is on the button, then "done" for one that counted.
  const light = (element: HTMLElement, state: "down" | "done" | undefined) => {
    if (state === undefined) delete element.dataset["press"];
    else element.dataset["press"] = state;
  };
  /** Each forgets the press that is under way on one button: a finger's only, or anyone's. */
  const drops: ((isFingerOnly: boolean) => void)[] = [];
  /** Those of the buttons that can't always be pressed. */
  const dropsOfLimited: typeof drops = [];
  for (const [button, press, isAvailable] of buttons) {
    let pressed: { pointerId: number; isFinger: boolean } | undefined;
    const drop = () => {
      pressed = undefined;
      light(button, undefined);
    };
    const fire = (timeUs: bigint) => {
      if (isAvailable?.() === false) return;
      light(button, "done");
      press(timeUs);
    };
    const dropPress = (isFingerOnly: boolean) => {
      if (pressed !== undefined && (pressed.isFinger || !isFingerOnly)) drop();
    };
    drops.push(dropPress);
    if (isAvailable !== undefined) dropsOfLimited.push(dropPress);
    button.addEventListener("pointerdown", (event) => {
      // A palm that lands beside the Pencil doesn't undo the Pencil's press.
      if (!allows(event) || isAvailable?.() === false) return;
      if (isSecondTap(button, timeUsOf(event.timeStamp, nowUs))) return;
      pressed = { pointerId: event.pointerId, isFinger: event.pointerType === "touch" };
      light(button, "down");
    });
    // It goes out while the pointer is off the button, where a lift presses nothing.
    button.addEventListener("pointermove", (event) => {
      if (event.pointerId === pressed?.pointerId) light(button, isOn(button, event) ? "down" : undefined);
    });
    // Capture is also lost after a lift, when nothing is pressed any more.
    for (const type of ["pointercancel", "lostpointercapture"] as const)
      button.addEventListener(type, (event) => {
        if (event.pointerId === pressed?.pointerId) drop();
      });
    button.addEventListener("pointerup", (event) => {
      if (event.pointerId !== pressed?.pointerId) return;
      drop();
      if (allows(event) && isOn(button, event)) fire(timeUsOf(event.timeStamp, nowUs));
    });
    // So that the same glow can start again.
    button.addEventListener("animationend", () => {
      if (button.dataset["press"] === "done") light(button, undefined);
    });
    // A key that is held would click again and again.
    button.addEventListener("keydown", (event) => {
      if (event.repeat) event.preventDefault();
    });
    // A keyboard or a screen reader clicks without a pointer, with `detail` 0 [NEEDS VERIFICATION: that VoiceOver and
    // a keyboard do so on iPadOS]. A pointer's own click was handled above.
    button.addEventListener("click", (event) => {
      const timeUs = timeUsOf(event.timeStamp, nowUs);
      if (event.detail === 0 && !isSecondTap(button, timeUs)) fire(timeUs);
    });
  }

  let held: { pointerId: number; isFinger: boolean; x: number; y: number } | undefined;
  const end = (isDropped: boolean) => {
    if (held === undefined) return;
    held = undefined;
    light(grip, undefined);
    drag.end(isDropped);
  };
  const move = (event: PointerEvent) => {
    if (event.pointerId !== held?.pointerId) return;
    if (!allows(event)) return end(false);
    drag.move(event.clientX - held.x, event.clientY - held.y);
  };
  grip.addEventListener("pointerdown", (event) => {
    const isFinger = event.pointerType === "touch";
    // The Pencil takes the grip from a resting finger.
    if (held?.isFinger && !isFinger) end(false);
    if (held !== undefined || !allows(event)) return;
    held = { pointerId: event.pointerId, isFinger, x: event.clientX, y: event.clientY };
    capture(grip, event.pointerId);
    light(grip, "down");
    drag.start();
  });
  grip.addEventListener("pointermove", move);
  grip.addEventListener("pointerup", (event) => {
    if (event.pointerId !== held?.pointerId) return;
    move(event);
    end(true);
  });
  // Capture is also lost after a lift, when nothing is held any more.
  for (const type of ["pointercancel", "lostpointercapture"] as const)
    grip.addEventListener(type, (event) => {
      if (event.pointerId === held?.pointerId) end(false);
    });
  return {
    contacts,
    /** A finger that is down now is a resting hand: it presses and drags nothing any more. */
    penTouches() {
      for (const drop of drops) drop(true);
      if (held?.isFinger) end(false);
    },
    /** Some buttons can or can't be pressed from now on: a press begun before that is none. */
    availabilityChanged() {
      for (const drop of dropsOfLimited) drop(false);
    },
    interrupted() {
      for (const drop of drops) drop(false);
      end(false);
    },
  };
}

/**
 * Calls `interrupted` when the pen's events may have stopped arriving: the page is hidden or loses focus, and again
 * when it comes back. Without this, a stroke whose end never came would hold the PC's pen down.
 */
export function onPageInterrupted(page: Document, view: EventTarget, interrupted: () => void): void {
  page.addEventListener("visibilitychange", () => interrupted());
  for (const type of ["blur", "pagehide", "pageshow"]) view.addEventListener(type, () => interrupted());
}
