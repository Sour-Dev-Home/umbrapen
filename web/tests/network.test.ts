import { afterEach, describe, expect, it, vi } from "vitest";
// @ts-expect-error The project has no Node types.
import { readFileSync } from "node:fs";
import { startNetwork, type View } from "../src/page/network";
import { statusText } from "../src/page/status";
import { decode } from "../src/protocol/decode";
import { encode } from "../src/protocol/encode";
import type { Message } from "../src/protocol/message";
import { fromHex, respond } from "./fakeAgent";
import { DEVICE_SECRET, QR_ID, QR_SECRET } from "./harness";

const code = `#${btoa(String.fromCharCode(1, ...fromHex(QR_ID), ...QR_SECRET))
  .replace(/\+/g, "-")
  .replace(/\//g, "_")
  .replace(/=/g, "")}`;

class FakeWebSocket {
  static all: FakeWebSocket[] = [];
  readyState = 1;
  bufferedAmount = 0;
  sent: Uint8Array[] = [];
  closed = false;
  binaryType = "";
  onopen: (() => void) | null = null;
  onclose: (() => void) | null = null;
  onmessage: ((event: { data: ArrayBuffer }) => void) | null = null;

  constructor(readonly url: string) {
    FakeWebSocket.all.push(this);
  }

  send(data: Uint8Array): void {
    this.sent.push(data);
  }

  close(): void {
    this.closed = true;
  }
}

function fakeView(hash: string, random = true) {
  const location = { hash, pathname: "/", search: "", protocol: "http:", host: "localhost:5173", reload: vi.fn() };
  const view = Object.assign(new EventTarget(), {
    location,
    history: { replaceState: () => void (location.hash = "") },
    crypto: random ? { getRandomValues: <T>(array: T) => globalThis.crypto.getRandomValues(array as never) as T } : {},
    WebSocket: FakeWebSocket,
  });
  return view as unknown as View & EventTarget & { location: typeof location };
}

const line = { textContent: "", dataset: {} as Record<string, string> };
const start = (view: View) =>
  startNetwork(view, line, { nowUs: () => BigInt(Date.now()) * 1000n, surface: () => ({ width: 10, height: 10 }) });

afterEach(() => {
  FakeWebSocket.all = [];
  line.textContent = "";
});

describe("the page's connection", () => {
  it("opens without a code: says so and connects to nothing", () => {
    const network = start(fakeView(""));
    network.tick();
    expect(line.textContent).toBe(statusText("no-code"));
    expect(line.dataset["status"]).toBe("no-code");
    expect(FakeWebSocket.all).toHaveLength(0);
  });

  it("clears the fragment at once and connects to its own host", () => {
    const view = fakeView(code);
    start(view);
    expect(view.location.hash).toBe("");
    expect(FakeWebSocket.all.map((s) => s.url)).toEqual(["ws://localhost:5173/pen"]);
    expect(line.textContent).toBe(statusText("connecting"));
  });

  it.each([
    ["a bad link", "#nonsense", true, "bad-link"],
    ["no secure randomness", code, false, "no-random"],
  ] as const)("refuses %s, after clearing the fragment", (_name, hash, random, shown) => {
    const view = fakeView(hash, random);
    const never = vi.spyOn(Math, "random");
    start(view);
    expect(view.location.hash).toBe("");
    expect(line.textContent).toBe(statusText(shown));
    expect(FakeWebSocket.all).toHaveLength(0);
    expect(never).not.toHaveBeenCalled();
    never.mockRestore();
  });

  // The PC may have been updated since this page was loaded, and only a load gets its page.
  it.each([
    ["a new code", code],
    ["a link that only a newer page may read", "#nonsense"],
  ])("loads itself again for %s in the open page, and leaves the address as it is", (_name, hash) => {
    const view = fakeView("");
    start(view);
    view.location.hash = hash;
    view.dispatchEvent(new Event("hashchange"));
    expect(view.location.reload).toHaveBeenCalledOnce();
    // The page that loads takes it from there: this one must not use it up.
    expect(view.location.hash).toBe(hash);
    expect(FakeWebSocket.all).toHaveLength(0);
  });

  it("stays when the fragment only goes away", () => {
    const view = fakeView(code);
    start(view);
    view.dispatchEvent(new Event("hashchange"));
    expect(view.location.reload).not.toHaveBeenCalled();
  });

  // What keeps it from loading again and again: only a change in the open page does it, never the start.
  it("never loads itself again for the code it starts with", () => {
    const view = fakeView(code);
    start(view);
    expect(view.location.reload).not.toHaveBeenCalled();
    expect(FakeWebSocket.all).toHaveLength(1);
  });

  it("passes frames on once the session takes pen input", () => {
    const network = start(fakeView(code));
    const frame = new Uint8Array(8);
    network.sendFrame(frame, true);
    const socket = FakeWebSocket.all[0]!;
    socket.onopen!();
    const agent = respond(socket.sent[0]!, QR_SECRET, { sessionId: 1 });
    socket.onmessage!({ data: agent.reply.slice().buffer });
    const first = decode(agent.channel.open(socket.sent.at(-1)!)!);
    expect(first.ok && first.message.type).toBe("DeviceName");
    const sent = socket.sent.length;
    network.sendFrame(frame, true);
    expect(socket.sent).toHaveLength(sent); // Pairing takes no pen input.
  });

  it.each([
    "connecting",
    "waiting",
    "connected",
    "code-used",
    "refused",
    "update",
    "busy",
    "paused",
    "lost",
    "gave-up",
    "removed",
    "ended",
    "unreachable",
    "back-soon",
    "not-back",
    "no-code",
    "bad-link",
    "no-random",
  ] as const)("has plain words for %s", (status) => {
    expect(statusText(status).length).toBeGreaterThan(5);
  });

  it("asks for Deny when the code was used, and says when it is waiting", () => {
    expect(statusText("code-used")).toContain("Choose Deny on your PC");
    expect(statusText("waiting")).toBe("Waiting for approval on your PC. Choose Allow there.");
  });

  it.each(["unreachable", "gave-up"] as const)("says that the PC waits only 10 minutes, for %s", (status) => {
    expect(statusText(status)).toMatch(/10 minutes.*or less if the PC was locked or asleep/);
    expect(statusText(status)).toMatch(/Add iPad.*scan the new code/);
  });

  it("needs no new code while it still has its key: Connect iPad comes first (ADR 0018)", () => {
    expect(statusText("unreachable")).toMatch(/After that, choose Connect iPad there.*choose Add iPad/);
    // It has forgotten its key by then.
    expect(statusText("gave-up")).not.toContain("Connect iPad");
  });

  it("says what to do, and for how long, when Umbrapen was closed on the PC", () => {
    expect(statusText("back-soon")).toMatch(/closed on your PC.*10 minutes.*Open it there again.*Don't reload/);
    expect(statusText("back-soon")).toContain("choose Connect iPad there");
    // The key is still there, so nothing sends the user to a new code.
    expect(statusText("back-soon")).not.toContain("Add iPad");
    expect(statusText("not-back")).toMatch(/10 minutes.*Add iPad.*scan the new code/);
  });

  it("measures the 10 minutes by the date too", async () => {
    vi.useFakeTimers();
    try {
      let nowUs = 0n;
      const network = startNetwork(fakeView(code), line, { nowUs: () => nowUs, surface: () => ({ width: 10, height: 10 }) });
      const open = (psk: Uint8Array) => {
        const socket = FakeWebSocket.all.at(-1)!;
        socket.onopen!();
        const agent = respond(socket.sent[0]!, psk, { sessionId: FakeWebSocket.all.length });
        socket.onmessage!({ data: agent.reply.slice().buffer });
        let seq = 0;
        return (message: Record<string, unknown>) =>
          socket.onmessage!({ data: agent.channel.seal(encode({ ...message, seq: seq++ } as Message))!.slice().buffer });
      };
      const pairing = open(QR_SECRET);
      pairing({ type: "PairingKey", keyId: new Uint8Array(16).fill(1), key: DEVICE_SECRET.slice() });
      pairing({ type: "Bye", reason: 1 });
      open(DEVICE_SECRET)({ type: "Bye", reason: 6 });
      expect(line.dataset["status"]).toBe("back-soon");
      // The page's own clock stands still.
      vi.setSystemTime(Date.now() + 600_000);
      network.tick();
      expect(line.dataset["status"]).toBe("not-back");
    } finally {
      vi.useRealTimers();
    }
  });

  it("says what to do when the PC was resumed long ago", () => {
    expect(statusText("paused")).toMatch(/If it is already resumed.*choose Connect iPad/);
  });

  it("names something that can be done when another device has the pen", () => {
    expect(statusText("busy")).toContain("Close Umbrapen's page on it, or remove it on your PC");
  });

  it("says to close the old page before a new code, when it is out of date", () => {
    expect(statusText("update")).toMatch(/Close this tab first.*scan the new code/);
  });

  it.each(["unreachable", "back-soon"])("gives %s the dot of the other busy states", (status) => {
    const css = readFileSync(new URL("../src/page/styles.css", import.meta.url), "utf-8") as string;
    const busy = /#status:is\(([^)]*)\)::before \{\s*background: var\(--busy\)/.exec(css);
    expect(busy?.[1]).toContain(`[data-status="${status}"]`);
  });

  it("gives not-back the dot of the other ends", () => {
    const css = readFileSync(new URL("../src/page/styles.css", import.meta.url), "utf-8") as string;
    const groups = [...css.matchAll(/#status:is\(([^)]*)\)::before/g)].map((m) => m[1]!);
    expect(groups.filter((g) => g.includes('[data-status="not-back"]'))).toEqual(
      groups.filter((g) => g.includes('[data-status="gave-up"]')),
    );
  });

  it("puts text over the pictures on an opaque ground in both themes, also while drawing", () => {
    const css = readFileSync(new URL("../src/page/styles.css", import.meta.url), "utf-8") as string;
    // One for each theme. Six digits have no transparency.
    const panels = [...css.matchAll(/--panel: ([^;]*);/g)].map((m) => m[1]);
    expect(panels).toHaveLength(2);
    for (const panel of panels) expect(panel).toMatch(/^#[0-9a-f]{6}$/);
    for (const selector of ["#mirror-readout", "#mirror-controls button", "#status"])
      expect(new RegExp(`\\n${selector} \\{([^}]*)\\}`).exec(css)?.[1]).toContain("background: var(--panel);");
    expect([...css.matchAll(/\n([^\n]*) \{\n {2}opacity: var\(--status-dimmed\)/g)].map((m) => m[1])).toEqual([
      ".drawing:not(.mirroring) #status",
    ]);
  });

  it("keeps Stop mirroring first, on the screen at every width and above the bar", () => {
    const read = (path: string) => readFileSync(new URL(path, import.meta.url), "utf-8") as string;
    const html = read("../index.html");
    expect(html.indexOf('id="mirror-stop"')).toBeLessThan(html.indexOf('id="mirror-ink"'));
    const row = /\n#mirror-controls \{([^}]*)\}/.exec(read("../src/page/styles.css"))![1]!;
    // Edge to edge and wrapping: a narrow screen gets a second line, not a button beyond its side.
    for (const rule of ["flex-wrap: wrap;", "left: max(", "right: max(", "z-index: 1;"]) expect(row).toContain(rule);
    expect(row).not.toContain("max-content");
  });

  it.each(["no-code", "bad-link", "code-used", "refused", "update", "gave-up", "removed", "ended"] as const)(
    "says how to connect again for %s",
    (status) => {
      expect(statusText(status)).toContain("Add iPad");
      expect(statusText(status)).toContain("scan the new code");
    },
  );

  it("says after a reload that the connection is forgotten", () => {
    expect(statusText("no-code")).toMatch(/^Not connected.*Reloading this page forgets the connection/);
  });

  it.each(["unreachable", "gave-up"] as const)("names the likely causes for %s", (status) => {
    for (const cause of ["Umbrapen is running", "awake", "same Wi-Fi"]) expect(statusText(status)).toContain(cause);
  });

  it("tries again at once when the network is back", () => {
    const view = fakeView(code);
    start(view);
    const socket = FakeWebSocket.all[0]!;
    socket.onopen!();
    view.dispatchEvent(new Event("online"));
    expect(FakeWebSocket.all).toHaveLength(2);
    expect(socket.closed).toBe(true);
  });
});
