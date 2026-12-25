import { afterEach, expect, it, vi } from "vitest";
// @ts-expect-error The project has no Node types.
import { readFileSync } from "node:fs";
import { statusText, type PageStatus } from "../src/page/status";

const read = (path: string) => readFileSync(new URL(path, import.meta.url), "utf-8") as string;

function open() {
  const panel = Object.assign(new EventTarget(), { hidden: true });
  const button = new EventTarget();
  const reload = vi.fn();
  const page = Object.assign(new EventTarget(), { location: { reload } });
  // As a browser does it: every timer has the next small number, whatever its kind.
  const timers = new Map<number, () => void>();
  let last = 0;
  for (const kind of ["setTimeout", "setInterval"])
    vi.stubGlobal(kind, (run: () => void) => (timers.set(++last, run), last));
  vi.stubGlobal("clearInterval", (id: number) => timers.delete(id));
  vi.stubGlobal("window", page);
  vi.stubGlobal("document", {
    getElementById: (id: string) => ({ problem: panel, "problem-reload": button })[id],
  });
  new Function(read("../public/lastResort.js"))();
  return { panel, button, reload, page, timers };
}

/** As a browser gives it: the error itself holds what nobody may see. */
const failure = (type: string) =>
  Object.assign(new Event(type), { message: "TypeError: x is undefined", reason: new Error('{"a":1}') });

afterEach(() => void vi.unstubAllGlobals());

it.each(["error", "unhandledrejection"])("an %s shows the message, ends the stroke and stops the page", (type) => {
  const { panel, page, timers } = open();
  const interrupted = vi.fn();
  page.addEventListener("pagehide", interrupted);
  setInterval(() => {}, 4);
  expect([panel.hidden, timers.size]).toEqual([true, 1]);

  page.dispatchEvent(failure(type));
  page.dispatchEvent(failure("error"));
  page.dispatchEvent(failure("unhandledrejection"));

  expect(panel.hidden).toBe(false);
  expect(interrupted).toHaveBeenCalledTimes(1);
  // Otherwise the page would go on telling the PC that the pen is down.
  expect(timers.size).toBe(0);
});

it("an error while the stroke is ended doesn't start it all again", () => {
  const { panel, page } = open();
  let ends = 0;
  page.addEventListener("pagehide", () => {
    if (++ends < 5) page.dispatchEvent(failure("error"));
  });

  page.dispatchEvent(failure("error"));

  expect([panel.hidden, ends]).toEqual([false, 1]);
});

it("reloads only when the person says so", () => {
  const { button, reload, page } = open();
  page.dispatchEvent(failure("error"));
  expect(reload).not.toHaveBeenCalled();

  button.dispatchEvent(new Event("click"));

  expect(reload).toHaveBeenCalledTimes(1);
});

it("is loaded before the page's own code, and its words are in the page itself", () => {
  const html = read("../index.html");

  expect(html.indexOf("/lastResort.js")).toBeGreaterThan(html.indexOf('id="problem-reload"'));
  expect(html.indexOf("/lastResort.js")).toBeLessThan(html.indexOf("/src/page/main.ts"));
  expect(html).toContain("<h1>Something went wrong</h1>");
  // The page's security policy allows no script inside it, only these two files.
  const scripts = html.split(/(?=<script)/i).slice(1).map((script) => script.split("\n")[0]);
  expect(scripts).toEqual([
    '<script src="/lastResort.js"></script>',
    '<script type="module" src="/src/page/main.ts"></script>',
  ]);
  expect(html).not.toMatch(/[\s"'/]on\w+\s*=|javascript:/i);
});

/** The type makes a new status fail here until it is listed. */
const STATUSES: Record<PageStatus, true> = {
  "no-code": true, "bad-link": true, "no-random": true, connecting: true, waiting: true, connected: true,
  "code-used": true, refused: true, update: true, busy: true, paused: true, lost: true, unreachable: true,
  "gave-up": true, "back-soon": true, "not-back": true, removed: true, ended: true,
};

it("no text of the page shows code", () => {
  const html = read("../index.html");
  const texts = [
    ...[...html.matchAll(/>([^<]*\w[^<]*)</g)].map((found) => found[1]!),
    ...[...html.matchAll(/(?:title|aria-label)="([^"]*)"/g)].map((found) => found[1]!),
    ...(Object.keys(STATUSES) as PageStatus[]).map(statusText),
  ];

  expect(texts.length).toBeGreaterThan(35);
  for (const text of texts) expect(text).not.toMatch(/Exception|Error|undefined|null|[\\{}]|\w\.[a-z]/);
});
