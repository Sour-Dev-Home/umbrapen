// What the scripts in the start page work out, without a browser.
import assert from "node:assert/strict";
import { test } from "node:test";
import { deviceOf } from "../src/scripts/device.ts";
import { firstPoints, sea, twig } from "../src/scripts/strokes.ts";

test("the half for the visitor's device comes first", () => {
  const mac = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.0 Safari/605.1.15";
  for (const [agent, touch, device] of [
    ["Mozilla/5.0 (Windows NT 10.0; Win64; x64)", 10, "pc"],
    [mac, 0, "mac"],
    [mac, 5, "ipad"],
    ["Mozilla/5.0 (iPhone; CPU iPhone OS 26_0 like Mac OS X)", 5, "phone"],
    ["Mozilla/5.0 (X11; Linux x86_64)", 0, "other"],
  ] as const) assert.equal(deviceOf(agent, touch), device, agent);
});

test("the demo's own drawings stay on the iPad and end where the last line does", () => {
  for (const strokes of [twig(), sea()]) {
    for (const [x, y, width] of strokes.flat()) assert.ok(x >= 0 && x <= 1 && y >= 0 && y <= 1 && width > 0 && width < 0.05);
    const all = strokes.flat().length;
    for (const count of [0, 1, 41, 42, all]) assert.equal(firstPoints(strokes, count).flat().length, count);
  }
});
