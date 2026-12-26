// The drawing on the start page: what is drawn on the iPad's picture also shows on the PC's.
import { firstPoints, sea, twig, type Stroke } from "./strokes.ts";

const find = <T extends Element>(id: string) => document.getElementById(id) as unknown as T;
const desk = find<HTMLElement>("desk");
const pad = find<HTMLCanvasElement>("pad");
const pc = find<HTMLCanvasElement>("pc");
const pencil = find<SVGSVGElement>("pencil").firstElementChild!;
const said = find<HTMLElement>("said");
const calm = matchMedia("(prefers-reduced-motion: reduce)");

let strokes = twig();
let now: { id: number; stroke: Stroke } | null = null;
let touched = false;
let frame = 0;
let next = 0;

/** The line has the canvas's `color` from demo.css. The PC shows the iPad's shape, 4:3, in its middle. */
function paint(canvas: HTMLCanvasElement, inMiddle = false) {
  const g = canvas.getContext("2d")!;
  const height = canvas.height;
  const width = inMiddle ? (height * 4) / 3 : canvas.width;
  const left = (canvas.width - width) / 2;
  g.clearRect(0, 0, canvas.width, height);
  g.strokeStyle = getComputedStyle(canvas).color;
  g.lineCap = "round";
  for (const stroke of strokes) {
    let from = stroke[0];
    for (const to of stroke) {
      g.lineWidth = Math.max(1, to[2] * height);
      g.beginPath();
      g.moveTo(left + from![0] * width, from![1] * height);
      g.lineTo(left + to[0] * width + 0.01, to[1] * height);
      g.stroke();
      from = to;
    }
  }
}

/** The pencil stands on its shadow, where the line ends. */
function stand() {
  const around = desk.getBoundingClientRect();
  const place = pad.getBoundingClientRect();
  const [x, y] = strokes.at(-1)?.at(-1) ?? [0.5, 0.6];
  const scale = Math.max(0.75, Math.min(1.25, place.width / 300));
  pencil.setAttribute("transform",
    `translate(${place.left - around.left + x * place.width} ${place.top - around.top + y * place.height}) scale(${scale})`);
}

function show() {
  paint(pad);
  paint(pc, true);
  stand();
}

function fit() {
  for (const canvas of [pad, pc]) {
    const { width, height } = canvas.getBoundingClientRect();
    if (!width) return;
    canvas.width = width * devicePixelRatio;
    canvas.height = height * devicePixelRatio;
  }
  show();
}

function stop() {
  cancelAnimationFrame(frame);
  frame = 0;
}

const inside = (value: number) => Math.max(0, Math.min(1, value));

function add(event: PointerEvent, stroke: Stroke) {
  const place = pad.getBoundingClientRect();
  const x = (event.clientX - place.left) / place.width;
  const y = (event.clientY - place.top) / place.height;
  const last = stroke.at(-1);
  let width = 0.012;
  if (event.pointerType === "pen" && event.pressure) width = 0.003 + event.pressure * 0.035;
  // A finger or a mouse can't press harder, so the line gets thicker when it goes slower.
  else if (last) width = last[2] * 0.8 + 0.2 * Math.max(0.005, 0.032 - Math.hypot(x - last[0], y - last[1]) * 0.5);
  stroke.push([inside(x), inside(y), width]);
}

pad.addEventListener("pointerdown", (event) => {
  if (now || event.button) return;
  stop();
  pad.setPointerCapture(event.pointerId);
  if (!touched) strokes = [];
  touched = true;
  now = { id: event.pointerId, stroke: [] };
  strokes.push(now.stroke);
  add(event, now.stroke);
  show();
});
pad.addEventListener("pointermove", (event) => {
  if (now?.id !== event.pointerId) return;
  const between = event.getCoalescedEvents?.() ?? [];
  for (const one of between.length ? between : [event]) add(one, now.stroke);
  show();
});
for (const name of ["pointerup", "pointercancel"] as const) {
  pad.addEventListener(name, (event) => {
    if (now?.id === event.pointerId) now = null;
  });
}

find("clear").addEventListener("click", () => {
  stop();
  strokes = [];
  touched = true;
  now = null;
  show();
  said.textContent = "Cleared";
});

// For the keyboard, and for everyone who would rather watch: about two and a half seconds, then it's still.
const DURATION = 2500;
const DRAWINGS = [
  { name: "the sun over the sea", make: sea },
  { name: "a twig with leaves", make: twig },
] as const;

find("auto").addEventListener("click", () => {
  stop();
  now = null;
  touched = false;
  const { name, make } = DRAWINGS[next++ % 2]!;
  const whole = make();
  const end = () => {
    frame = 0;
    strokes = whole;
    show();
    said.textContent = `Drawn: ${name}`;
  };
  if (calm.matches) return end();
  const count = whole.reduce((sum, stroke) => sum + stroke.length, 0);
  const start = performance.now();
  const step = (time: number) => {
    const drawn = Math.ceil((count * Math.max(0, time - start)) / DURATION);
    if (drawn >= count) return end();
    strokes = firstPoints(whole, drawn);
    show();
    frame = requestAnimationFrame(step);
  };
  frame = requestAnimationFrame(step);
});

new ResizeObserver(fit).observe(desk);
fit();
