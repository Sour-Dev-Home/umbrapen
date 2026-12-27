// The wire format of live mirroring (spec-v0 §5, "Mirroring"). Nothing in the page uses it yet.
import { chacha20poly1305 } from "@noble/ciphers/chacha.js";
import { describe, expect, it } from "vitest";
import vectorFile from "../../docs/protocol/vectors/noise/mirroring.json";
import pictureFile from "../../docs/protocol/vectors/pictures.json";
import { decode } from "../src/protocol/decode";
import { encode } from "../src/protocol/encode";
import type { Message } from "../src/protocol/message";
import { decodePicture, MAX_PICTURE_BYTES, PICTURE_HEADER_BYTES } from "../src/protocol/picture";
import { Channel } from "../src/session/channel";
import { Link } from "../src/session/link";
import { PictureChannel } from "../src/session/pictureChannel";

const fromHex = (hex: string) => Uint8Array.from(hex.match(/../g) ?? [], (pair) => parseInt(pair, 16));
const toHex = (bytes: Uint8Array) => Array.from(bytes, (b) => b.toString(16).padStart(2, "0")).join("");

const { mirroring } = vectorFile;
const agentKey = fromHex(vectorFile.agent_key);
const clientKey = fromHex(vectorFile.client_key);
const channelFor = (side: string, first = 0n) =>
  side === "agent"
    ? PictureChannel.forAgent(mirroring, agentKey, clientKey, first)
    : PictureChannel.forClient(mirroring, agentKey, clientKey, first);

interface PictureVector {
  name: string;
  hex: string;
  picture?: {
    view: number;
    width: number;
    height: number;
    left: number;
    top: number;
    right: number;
    bottom: number;
    jpeg: string;
  } | null;
  paused?: boolean;
  error?: string;
}

describe.each(pictureFile as PictureVector[])("picture content: $name", (vector) => {
  it("decodes as documented", () => {
    const result = decodePicture(fromHex(vector.hex));

    if (vector.error !== undefined) return void expect(result).toEqual({ ok: false, error: vector.error });
    if (!result.ok) throw new Error(`Rejected: ${result.error}`);
    const p = result.picture;
    const actual = p && {
      view: p.view,
      width: p.width,
      height: p.height,
      left: p.left,
      top: p.top,
      right: p.right,
      bottom: p.bottom,
      jpeg: toHex(p.jpeg),
    };
    expect(actual ?? null).toEqual(vector.picture);
    expect(result.paused ?? false).toBe(vector.paused ?? false);
  });
});

it("rejects picture content above the largest size", () => {
  const bytes = new Uint8Array(MAX_PICTURE_BYTES + 1);
  bytes.set(fromHex((pictureFile as PictureVector[]).find((v) => v.picture)!.hex).subarray(0, PICTURE_HEADER_BYTES));

  expect(decodePicture(bytes.subarray(0, MAX_PICTURE_BYTES)).ok).toBe(true);
  expect(decodePicture(bytes)).toEqual({ ok: false, error: "OutOfRange" });
});

describe("the picture channel", () => {
  it("has examples from the agent whose content decodes", () => {
    const contents = vectorFile.sealed.filter((v) => v.from === "agent").map((v) => decodePicture(fromHex(v.plaintext)));

    expect(contents.length).toBeGreaterThan(0);
    expect(contents.filter((content) => !content.ok)).toEqual([]);
  });

  // The page never says that it takes tiles, so no PC sends it any (ADR 0023).
  it("has nothing to draw or to wipe in a packet of tiles", () => {
    const tiles = vectorFile.sealed.find((v) => v.name === "tiles with padding")!;

    const opened = channelFor("client", BigInt(tiles.counter)).open(fromHex(tiles.datagram))!;

    expect(opened[0]).toBe(4);
    expect(decodePicture(opened)).toEqual({ ok: true, picture: undefined });
  });

  it.each(vectorFile.sealed)("seals and opens as documented: $name", (vector) => {
    const first = BigInt(vector.counter);
    const receiver = vector.from === "agent" ? "client" : "agent";

    expect(toHex(channelFor(vector.from, first).seal(fromHex(vector.plaintext))!)).toBe(vector.datagram);
    expect(toHex(channelFor(receiver, first).open(fromHex(vector.datagram))!)).toBe(vector.plaintext);
  });

  it.each(vectorFile.sequences)("takes only unaltered packets in their exact order, $name", (vector) => {
    const receiver = channelFor(vector.receiver);

    const accepted = vector.packets.map((p) => receiver.open(fromHex(p.datagram)) !== undefined);

    expect(accepted).toEqual(vector.packets.map((p) => p.accepted));
  });

  it.each(vectorFile.sizes)("has its direction's largest size, $name", (vector) => {
    // Sealed here with a true tag, so that only the size can be what is refused.
    const packet = new Uint8Array(vector.plaintext_length + 29);
    packet[0] = 5;
    new DataView(packet.buffer).setUint32(1, mirroring, true);
    const key = vector.receiver === "agent" ? clientKey : agentKey;
    const cipher = chacha20poly1305(key, new Uint8Array(12), packet.subarray(0, 13));
    packet.set(cipher.encrypt(new Uint8Array(vector.plaintext_length)), 13);

    expect(channelFor(vector.receiver).open(packet) !== undefined).toBe(vector.accepted);
  });

  it.each([
    ["agent", 999_971],
    ["client", 1_171],
  ])("lets the %s seal at most %i bytes", (side, most) => {
    const channel = channelFor(side as string);

    expect(channel.seal(new Uint8Array(most as number))).toHaveLength((most as number) + 29);
    expect(() => channel.seal(new Uint8Array((most as number) + 1))).toThrow(RangeError);
    expect(() => channel.seal(new Uint8Array())).toThrow(RangeError);
  });

  it("stops before the reserved counter", () => {
    const channel = channelFor("agent", 2n ** 64n - 2n);

    expect(channel.seal(new Uint8Array([2]))).toBeDefined();
    expect(channel.seal(new Uint8Array([2]))).toBeUndefined();
    expect(channel.seal(new Uint8Array([2]))).toBeUndefined();
  });

  it("refuses bad keys without naming them", () => {
    const key = new Uint8Array(32).fill(0xab);

    expect(() => PictureChannel.forClient(1, key, key)).toThrow(/^The two directions need different keys\.$/);
    expect(() => PictureChannel.forClient(1, key.subarray(1), clientKey)).toThrow(/^A mirroring key is 32 bytes\.$/);
  });

  it("shows no key when printed", () => {
    expect(JSON.stringify(channelFor("client"))).toBe("{}");
  });

  it("keeps its own copy of the keys", () => {
    const own = agentKey.slice();
    const channel = PictureChannel.forClient(mirroring, own, clientKey);
    own.fill(0);

    const fromAgent = channelFor("agent").seal(new Uint8Array([2]))!;

    expect(channel.open(fromAgent)).toEqual(new Uint8Array([2]));
  });
});

it("shows no key of a received offer when it is printed or turned into JSON", () => {
  const received = decode(encode({ type: "MirrorOffer", seq: 1, mirroring: 7, agentKey, clientKey }));
  if (!received.ok || received.message.type !== "MirrorOffer") throw new Error("Not an offer");

  expect(JSON.stringify(received.message)).toBe('{"type":"MirrorOffer","seq":1,"mirroring":7}');
  // What a log or a copy goes through.
  expect(Object.keys(received.message)).toEqual(["type", "seq", "mirroring"]);
  // The keys are still there for who asks for them.
  expect(received.message.agentKey).toEqual(agentKey);
  expect(received.message.clientKey).toEqual(clientKey);
});

it.each<Message>([{ type: "PictureShown", seq: 1, shown: 0n }])("the page drops a $type it receives in a session", (message) => {
  const one = new Uint8Array(32).fill(1);
  const two = new Uint8Array(32).fill(2);
  const agent = new Channel(7, one, two, new Uint8Array(32));
  const sent: Uint8Array[] = [];
  const link = new Link(new Channel(7, two, one, new Uint8Array(32)), (bytes) => sent.push(bytes), 0n);

  expect(link.receive(agent.seal(encode(message))!, 1n)).toBeUndefined();
  expect(sent).toHaveLength(0);
  // It still shows that the agent is there, as a message that can't be read does.
  expect(link.heard).toBe(true);
});
