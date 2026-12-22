import { describe, expect, it } from "vitest";
import { takePairingLink } from "../src/session/pairingLink";
import { fromHex, toHex } from "./fakeAgent";

const keyId = "a0a1a2a3a4a5a6a7a8a9aaabacadaeaf";
const secret = "202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f";

const base64url = (bytes: Uint8Array) =>
  btoa(String.fromCharCode(...bytes)).replace(/\+/g, "-").replace(/\//g, "_").replace(/=/g, "");
const good = base64url(fromHex(`01${keyId}${secret}`));

/** A browser's address bar, as far as the page touches it. */
function open(hash: string) {
  const location = { hash, pathname: "/", search: "?x=1" };
  const replaced: unknown[][] = [];
  const history = {
    replaceState: (...args: unknown[]) => {
      replaced.push(args);
      location.hash = "";
    },
  };
  const link = takePairingLink(location, history);
  return { link, location, replaced };
}

describe("the pairing link", () => {
  it("reads the key id and the secret", () => {
    const { link } = open(`#${good}`);
    expect(link.kind).toBe("code");
    if (link.kind !== "code") return;
    expect(toHex(link.keys.keyId)).toBe(keyId);
    expect(toHex(link.keys.key)).toBe(secret);
  });

  it("is none without a fragment, and then leaves the history alone", () => {
    const { link, replaced } = open("");
    expect(link.kind).toBe("none");
    expect(replaced).toEqual([]);
  });

  it.each([
    ["one character short", good.slice(0, -1)],
    ["one character long", `${good}A`],
    ["padding", `${good}==`],
    ["the plain base64 alphabet", `+${good.slice(1)}`],
    ["a space", `${good.slice(0, 30)} ${good.slice(31)}`],
    ["another version", base64url(fromHex(`02${keyId}${secret}`))],
    ["version 0", base64url(fromHex(`00${keyId}${secret}`))],
    ["unused bits set in the last character", `${good.slice(0, -1)}${good.endsWith("w") ? "x" : "B"}`],
    ["something else", "settings"],
    ["nothing but the #", ""],
  ])("refuses %s", (_name, text) => {
    expect(open(`#${text}`).link.kind).toBe("bad");
  });

  it.each([`#${good}`, "#nonsense"])("clears %s from the address bar and the history entry", (hash) => {
    const { location, replaced } = open(hash);
    expect(location.hash).toBe("");
    // replaceState, not pushState: the entry that had the secret is overwritten.
    expect(replaced).toEqual([[null, "", "/?x=1"]]);
  });
});
