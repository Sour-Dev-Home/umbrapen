export interface Socket {
  send(datagram: Uint8Array): void;
  /** Bytes taken but not yet sent. */
  buffered(): number;
  /** Bytes taken in all, sent or not. */
  sentBytes(): number;
  close(): void;
}

export interface SocketEvents {
  open(): void;
  message(datagram: Uint8Array): void;
  closed(): void;
}

export type Connect = (events: SocketEvents) => Socket;

/** The path the agent's listener answers on, on the host that served the page. */
export const PEN_PATH = "/pen";
/** `WebSocket.OPEN`. */
const OPEN = 1;

/** The second path, for mirroring's pictures. Only a development build of the agent answers on it. */
export const MIRROR_PATH = "/mirror";

const url = (location: { protocol: string; host: string }, path: string): string =>
  `${location.protocol === "https:" ? "wss" : "ws"}://${location.host}${path}`;

export const penUrl = (location: { protocol: string; host: string }): string => url(location, PEN_PATH);

export const mirrorUrl = (location: { protocol: string; host: string }): string => url(location, MIRROR_PATH);

/** One binary message is one datagram. A closed or unopened socket loses what is sent, as a network would. */
export function webSocketConnect(Socket: typeof WebSocket, url: string): Connect {
  return (events) => {
    const socket = new Socket(url);
    socket.binaryType = "arraybuffer";
    socket.onopen = () => events.open();
    // An error is followed by a close.
    socket.onclose = () => events.closed();
    socket.onmessage = ({ data }) => {
      if (data instanceof ArrayBuffer) events.message(new Uint8Array(data));
    };
    let sent = 0;
    return {
      send: (datagram) => {
        if (socket.readyState !== OPEN) return;
        socket.send(datagram as Uint8Array<ArrayBuffer>);
        sent += datagram.length;
      },
      buffered: () => socket.bufferedAmount,
      sentBytes: () => sent,
      close: () => socket.close(),
    };
  };
}
