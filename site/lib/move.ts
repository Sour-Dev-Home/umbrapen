import { renameSync } from "node:fs";
import { setTimeout as wait } from "node:timers/promises";

/** What Windows says while something else still has a file of the folder open. */
const HELD = new Set(["EPERM", "EACCES", "EBUSY"]);
/** Milliseconds before each new try: 1.5 seconds altogether. */
export const WAITS = [100, 200, 300, 400, 500];

/**
 * Renames a folder, and tries again for a moment if Windows refuses. `rmSync` has `maxRetries` for that, `renameSync`
 * has nothing. Any other error, and the last refusal, goes to the caller.
 */
export async function move(from: string, to: string, rename = renameSync, pause: (ms: number) => Promise<unknown> = wait) {
  for (const ms of WAITS) {
    try {
      return rename(from, to);
    } catch (why) {
      if (!HELD.has((why as NodeJS.ErrnoException).code ?? "")) throw why;
    }
    await pause(ms);
  }
  rename(from, to);
}
