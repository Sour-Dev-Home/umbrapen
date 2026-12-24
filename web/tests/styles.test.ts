import { expect, it } from "vitest";
// @ts-expect-error The project has no Node types.
import { readFileSync } from "node:fs";

// Not imported: Vitest empties every CSS module that its `css` option doesn't include, also with `?raw`.
const styles = readFileSync(new URL("../src/page/styles.css", import.meta.url), "utf-8") as string;

// The tests have no layout, so this only holds the rules. Whether the boxes are clear was measured in a browser.
it.each([
  ["bottom", "#status"],
  ["top", "#mirror-controls"],
])("a bar at the %s edge moves %s out of its way", (edge, what) => {
  const [, rule] = styles.split(`[data-bar-edge="${edge}"] ${what} {`);

  expect(rule?.split("}")[0]).toMatch(new RegExp(`^\\s*${edge}: calc\\(.*var\\(--bar-target\\)`));
});
