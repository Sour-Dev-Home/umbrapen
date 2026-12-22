const WINDOW_MS = 1000;

/** How many samples arrived in the last second. */
export class SampleRate {
  private times: number[] = [];

  add(nowMs: number): void {
    this.times.push(nowMs);
    this.drop(nowMs);
  }

  perSecond(nowMs: number): number {
    this.drop(nowMs);
    return this.times.length;
  }

  private drop(nowMs: number): void {
    const kept = this.times.findIndex((at) => at > nowMs - WINDOW_MS);
    this.times.splice(0, kept < 0 ? this.times.length : kept);
  }
}

export const degrees = (radians: number): string =>
  Number.isNaN(radians) ? "–" : `${Math.round((radians * 180) / Math.PI)}°`;
