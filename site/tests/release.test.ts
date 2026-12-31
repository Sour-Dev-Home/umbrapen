// Before the release and after it: what settings.ts changes, in really built sites.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { check } from "../lib/check.ts";
import { Refused } from "../lib/refused.ts";
import { readRelease } from "../lib/release.ts";
import { settings } from "../settings.ts";
import { Copy } from "./copy.ts";

const microsoftStore = "https://apps.microsoft.com/detail/abc123";
const appStore = "https://apps.apple.com/app/id1";
const testflight = "https://testflight.apple.com/join/abc";

const copies: Copy[] = [];
const copy = () => {
  const made = new Copy();
  copies.push(made);
  return made;
};
after(() => copies.forEach((one) => one.remove()));

const APPLE = "In the test version, Apple sends us crash logs and usage data.";
const MONITOR = "Whoever holds the iPad can then see it and use the PC.";
const count = (page: string, words: string) => page.split(words).length - 1;

test("before the release there is no link to a store on any page", () => {
  const site = copy();
  site.settings(false, appStore); // Even with links that are already there.
  site.build();
  const page = site.read("index.html");
  for (const words of ["Microsoft Store: not out yet", "App Store: not out yet", "The first version will also show your PC’s screen under the pen, once you allow that on the PC."]) assert.ok(page.includes(words), words);
  for (const name of ["index.html", "privacy.html", "support.html", "404.html"]) {
    assert.doesNotMatch(site.read(name), /class="store"|apps\.microsoft|apps\.apple|testflight\.apple/, name);
  }
  assert.equal(count(page, APPLE), 0);
  assert.equal(count(page, MONITOR), 0);
});

for (const [link, words, times] of [[appStore, "Get it in the App Store", 0], [testflight, "Get the test version in TestFlight", 2]] as const) {
  test(`after it both links are there, and what they mean: ${words}`, () => {
    const site = copy();
    site.release(link);
    const page = site.build().read("index.html");
    assert.ok(page.includes(`href="${microsoftStore}">Get it in the Microsoft Store</a>`));
    assert.ok(page.includes(`href="${link}">${words}</a>`));
    assert.doesNotMatch(page, /not out yet|being tested|the first version will/i);
    assert.equal(count(page, APPLE), times, "only a link to TestFlight says, twice, what Apple sends us");
    assert.equal(count(page, MONITOR), 1);
  });
}

test("a released site doesn't say that it isn't. PRIVACY.md does today, and this alone stops it", () => {
  const site = copy();
  site.settings(true, appStore);
  site.refuses(/privacy\.html: says “not released yet”/);
});

test("no page of a released site says it in other words either", () => {
  const site = copy();
  site.release(appStore);
  site.build();
  const expected = { texts: ["privacy", "support"], released: true };
  check(site.upload, expected);
  const page = site.read("404.html");
  for (const words of ["Only development builds", "not out yet", "not released yet", "isn’t released", "isn't released", "being tested",
    "isn’t ready yet", "isn't ready yet", "The first version will"]) {
    site.write("site/upload/404.html", `${page}<p>${words}</p>`);
    assert.throws(() => check(site.upload, expected), new RegExp(`404\\.html: says “${words}”`), words);
  }
});

test("it refuses a release without both real links", () => {
  for (const links of [
    { microsoftStore: "", appStore },
    { microsoftStore, appStore: "" },
    { microsoftStore, appStore: "https://example.com/app" },
    { microsoftStore: "https://apps.microsoft.com.example.com/detail/a", appStore },
    { microsoftStore, appStore: 'https://apps.apple.com/"onclick' },
  ]) assert.throws(() => readRelease({ released: true, ...links }), /isn't a link into that store/, JSON.stringify(links));
  assert.equal(readRelease({ released: true, microsoftStore, appStore }).testflight, false);
  assert.equal(readRelease({ released: true, microsoftStore, appStore: testflight }).testflight, true);
});

test("it refuses other settings, and takes today's", () => {
  for (const wrong of [
    { released: false, microsoftStore },
    { released: "false", microsoftStore, appStore },
    { released: false, microsoftStore, appStore, x: 1 },
  ]) assert.throws(() => readRelease(wrong), Refused, JSON.stringify(wrong));
  readRelease(settings);
});
