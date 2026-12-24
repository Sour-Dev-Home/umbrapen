// The worker's side of the picture connection: its own WebSocket, decryption and JPEG decoding off the page's thread
// (ADR 0016). The page draws, and says so. It runs once: when the connection ends, the worker closes.
import type { Edges } from "../protocol/message";
import { MirrorReader } from "../session/mirrorReader";
import { PictureChannel } from "../session/pictureChannel";

export interface WorkerScope {
  onmessage: ((event: { data: unknown }) => void) | null;
  postMessage(message: unknown, transfer?: Transferable[]): void;
  close(): void;
}

/** What the page sends. The keys go by name, never as a message that was received. */
export type ToWorker =
  | { type: "start"; url: string; mirroring: number; agentKey: Uint8Array; clientKey: Uint8Array }
  | { type: "drawn" }
  | { type: "stop" };

export type FromWorker =
  /** `edges` is the part of the monitor that it shows, in fractions of the monitor. */
  | { type: "picture"; bitmap: ImageBitmap; edges: Edges; openMs: number; decodeMs: number }
  /** A picture of no view: the whole monitor, less sharp, for behind the last picture. It is answered with "drawn" too. */
  | { type: "backdrop"; bitmap: ImageBitmap; edges: Edges }
  /** The last picture must go. It is answered with "drawn" too. */
  | { type: "paused" }
  | { type: "ended" };

export function serveMirror(
  scope: WorkerScope,
  Socket: typeof WebSocket,
  decode: (jpeg: Blob) => Promise<ImageBitmap>,
  nowMs: () => number,
): void {
  let reader: MirrorReader | undefined;
  let socket: WebSocket | undefined;
  let drawn = () => {};
  let ended = false;
  const post = (message: FromWorker, transfer?: Transferable[]) => scope.postMessage(message, transfer);

  const end = () => {
    if (ended) return;
    ended = true;
    reader?.stop();
    socket?.close();
    post({ type: "ended" });
    scope.close();
  };

  const start = ({ url, mirroring, agentKey, clientKey }: Extract<ToWorker, { type: "start" }>) => {
    const channel = PictureChannel.forClient(mirroring, agentKey, clientKey);
    agentKey.fill(0);
    clientKey.fill(0);
    const own = (socket = new Socket(url));
    own.binaryType = "arraybuffer";
    const made = (reader = new MirrorReader(channel, {
      send: (packet) => own.send(packet as Uint8Array<ArrayBuffer>),
      close: end,
      nowMs,
      draw: async ({ jpeg, view, left, top, right, bottom }, openMs) => {
        const fromMs = nowMs();
        const bitmap = await decode(new Blob([jpeg as Uint8Array<ArrayBuffer>], { type: "image/jpeg" }));
        const decodeMs = nowMs() - fromMs;
        const shown = new Promise<void>((resolve) => (drawn = resolve));
        const edges = { left, top, right, bottom };
        if (view === 0) post({ type: "backdrop", bitmap, edges }, [bitmap]);
        else post({ type: "picture", bitmap, edges, openMs, decodeMs }, [bitmap]);
        await shown;
      },
      wipe: () => {
        const wiped = new Promise<void>((resolve) => (drawn = resolve));
        post({ type: "paused" });
        return wiped;
      },
    }));
    own.onopen = () => made.open();
    own.onclose = end;
    own.onmessage = ({ data }) => (data instanceof ArrayBuffer ? made.receive(new Uint8Array(data)) : end());
  };

  scope.onmessage = ({ data }) => {
    const message = data as ToWorker;
    if (message.type === "drawn") drawn();
    else if (message.type === "stop") end();
    else if (socket === undefined && !ended) start(message);
  };
}
