// The status line's words. Pure.
import type { Status } from "../session/client";

export type PageStatus = Status | "no-code" | "bad-link" | "no-random";

const NEW_CODE = "On the PC, choose Add iPad and scan the new code.";
const CAUSES = "Check that Umbrapen is running and not paused, the PC is awake and both are on the same Wi-Fi.";

/** ADR 0012: the PC closes its port then. */
const PATIENCE = "Your PC waits only 10 minutes for an iPad that is away, or less if the PC was locked or asleep.";

const TEXT: Record<PageStatus, string> = {
  // Also what a reload shows: the keys were in memory only.
  "no-code": `Not connected, so drawing stays on this iPad. Reloading this page forgets the connection. ${NEW_CODE}`,
  "bad-link": `This code can't be read. ${NEW_CODE}`,
  "no-random": "This browser can't make secure random numbers, so it won't connect.",
  connecting: "Connecting…",
  waiting: "Waiting for approval on your PC. Choose Allow there.",
  connected: "Connected",
  "code-used": `This code was already used. Choose Deny on your PC if it asks. ${NEW_CODE}`,
  refused: `The code expired or was refused. ${NEW_CODE}`,
  // A new code in this tab loads the page again (network.ts). This is for when that didn't bring a newer one.
  update: `This page is out of date for your PC. Close this tab first. ${NEW_CODE}`,
  busy: "Another device has the pen. Close Umbrapen's page on it, or remove it on your PC. Trying again…",
  // Resume opens the port for 2 minutes only, and a later pause and resume doesn't open it again.
  paused:
    "Paused on your PC. Resume it there. If it is already resumed and this stays, choose Connect iPad there. " +
    "Trying again…",
  lost: "Connection lost. Trying again…",
  // The page still has its key, so the PC only needs to listen again (ADR 0018). Its address may have changed, though.
  unreachable:
    `Can't reach your PC. ${CAUSES} ${PATIENCE} After that, choose Connect iPad there. Still trying… ` +
    `If that doesn't help: ${NEW_CODE}`,
  "gave-up": `Can't reach your PC, so this page stopped trying. ${PATIENCE} ${CAUSES} Then: ${NEW_CODE}`,
  // The key is still there (ADR 0018). An Umbrapen that is open but no longer waits needs "Connect iPad".
  "back-soon":
    "Umbrapen was closed on your PC. This iPad stays paired for up to 10 minutes and keeps trying. Open it there again; " +
    "if it is already open, choose Connect iPad there. Don't reload this page.",
  "not-back":
    "Umbrapen was closed on your PC, and this page couldn't connect again within 10 minutes. It has stopped trying. " +
    `To connect again: ${NEW_CODE}`,
  removed: `This iPad was removed on your PC. To pair it again: ${NEW_CODE}`,
  ended: `Your PC ended the connection. To connect again: ${NEW_CODE}`,
};

export const statusText = (status: PageStatus): string => TEXT[status];
