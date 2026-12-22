// The worker's entry: hands the browser's own things to mirrorHost.ts.
import { serveMirror, type WorkerScope } from "./mirrorHost";

serveMirror(self as unknown as WorkerScope, WebSocket, (jpeg) => createImageBitmap(jpeg), () => performance.now());
