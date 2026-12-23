// Joins the browser to the client session: the address bar, the randomness, the socket and the status line.
import type { Diagnostics } from "../protocol/diagnostics";
import type { MirrorSignalKind, ShownView, ToolId } from "../protocol/message";
import { Client, type MirrorKeys } from "../session/client";
import { takePairingLink, type AddressBar, type PairingLink } from "../session/pairingLink";
import type { Surface, WantedPart } from "../session/penPhase";
import { mirrorUrl, penUrl, webSocketConnect } from "../session/transport";
import { statusText, type PageStatus } from "./status";

const DEVICE_NAME = "Safari page";

/** What the connection needs of `window`. */
export interface View {
  location: AddressBar & { protocol: string; host: string; reload(): void };
  history: Pick<History, "replaceState">;
  crypto?: Partial<Pick<Crypto, "getRandomValues">>;
  WebSocket: typeof WebSocket;
  addEventListener(type: "hashchange" | "online", listener: () => void): void;
}

export interface StatusLine {
  textContent: string | null;
  dataset: DOMStringMap;
}

export interface PageSources {
  nowUs: () => bigint;
  surface: () => Surface;
  onStatus?: (status: PageStatus) => void;
  /** An offer of a picture connection, and where to open it. The keys are cleared when this returns. */
  onMirrorOffer?: (offer: MirrorKeys, url: string) => void;
  onMirrorEnd?: () => void;
  onView?: (view: ShownView | undefined) => void;
}

export interface Network {
  tick(): void;
  /** The page is visible again. */
  wake(): void;
  sendFrame(frame: Uint8Array, endsStroke: boolean): boolean;
  sendTap(kind: number, timeUs: bigint): void;
  sendTool(tool: ToolId, timeUs: bigint): void;
  sendView(part: WantedPart, timeUs: bigint): number | undefined;
  sendMirrorSignal(kind: MirrorSignalKind, timeUs: bigint): boolean;
  sendDiagnostics(figures: Diagnostics): void;
  buffered(): number;
  sentBytes(): number;
}

export function startNetwork(view: View, line: StatusLine, page: PageSources): Network {
  const show = (status: PageStatus) => {
    line.textContent = statusText(status);
    line.dataset["status"] = status;
    page.onStatus?.(status);
  };
  let client: Client | undefined;

  const open = (link: PairingLink) => {
    if (link.kind !== "code") return show(link.kind === "none" ? "no-code" : "bad-link");
    // crypto.getRandomValues works on a plain http page, where crypto.subtle doesn't (MDN, quoted in
    // docs/raw-sources/noise-and-crypto-libraries.md; not tried in Safari). Without it, no keys: never Math.random.
    const source = view.crypto;
    if (typeof source?.getRandomValues !== "function") return show("no-random");
    client = new Client({
      connect: webSocketConnect(view.WebSocket, penUrl(view.location)),
      random: (length) => source.getRandomValues!(new Uint8Array(length)),
      nowUs: page.nowUs,
      dateMs: () => Date.now(),
      surface: page.surface,
      deviceName: DEVICE_NAME,
      onStatus: show,
      onMirrorOffer: (offer) => page.onMirrorOffer?.(offer, mirrorUrl(view.location)),
      onMirrorEnd: () => page.onMirrorEnd?.(),
      onView: (view) => page.onView?.(view),
    });
    client.start(link.keys);
  };

  // First of all, so that the secret leaves the address bar at once.
  open(takePairingLink(view.location, view.history));
  // A new code opened in this tab only changes the fragment, so this page would stay, even when the PC serves a newer
  // one since its update. Loading again gets that one (the PC sends no-store), and it takes the code from the address,
  // which is why this page leaves it there. The start above never loads again, so this can't go round in a loop.
  // Asking first whether the page changed isn't possible: the PC's policy lets this page open its socket only.
  view.addEventListener("hashchange", () => {
    if (view.location.hash !== "") view.location.reload();
  });

  view.addEventListener("online", () => client?.wake());

  return {
    tick: () => client?.tick(),
    wake: () => client?.wake(),
    sendFrame: (frame, endsStroke) => client?.sendFrame(frame, endsStroke) ?? false,
    sendTap: (kind, timeUs) => client?.sendTap(kind, timeUs),
    sendTool: (tool, timeUs) => client?.sendTool(tool, timeUs),
    sendView: (part, timeUs) => client?.sendView(part, timeUs),
    sendMirrorSignal: (kind, timeUs) => client?.sendMirrorSignal(kind, timeUs) ?? false,
    sendDiagnostics: (figures) => client?.sendDiagnostics(figures),
    buffered: () => client?.buffered() ?? 0,
    sentBytes: () => client?.sentBytes() ?? 0,
  };
}
