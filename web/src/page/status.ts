// The status line's words. Pure.
import type { Status } from "../session/client";

export type PageStatus = Status | "no-code" | "bad-link" | "no-random";

const TEXT: Record<PageStatus, string> = {
  "no-code": "No code, so drawing stays on this page. To connect, scan the code shown on your PC.",
  "bad-link": "This code can't be read. Show a new code on your PC and scan it.",
  "no-random": "This browser can't make secure random numbers, so it won't connect.",
  connecting: "Connecting…",
  waiting: "Waiting for approval on your PC",
  connected: "Connected",
  "code-used": "This code was already used: choose Deny on your PC, then show a new code.",
  refused: "The code expired or was refused. Show a new code on your PC and scan it.",
  update: "Your PC needs a newer version of this page. Reload it from your PC.",
  busy: "Another device has the pen. Trying again…",
  paused: "Paused on your PC. Trying again…",
  lost: "Connection lost. Trying again…",
  "gave-up": "Connection lost. Show a new code on your PC and scan it.",
  removed: "This device was removed on your PC. Show a new code to pair again.",
  ended: "Your PC ended the connection. Show a new code to connect again.",
};

export const statusText = (status: PageStatus): string => TEXT[status];
