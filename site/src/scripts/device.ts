export type Device = "ipad" | "phone" | "pc" | "mac" | "other";

export function deviceOf(userAgent: string, touchPoints: number): Device {
  // An iPad calls itself a Mac, but a Mac has no touch screen.
  if (/iPad/.test(userAgent) || (/Macintosh/.test(userAgent) && touchPoints > 1)) return "ipad";
  if (/iPhone|iPod|Android|Mobile/.test(userAgent)) return "phone";
  if (/Windows NT/.test(userAgent)) return "pc";
  return /Macintosh/.test(userAgent) ? "mac" : "other";
}
