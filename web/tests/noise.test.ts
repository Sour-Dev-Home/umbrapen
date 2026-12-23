import { afterEach, describe, expect, it, vi } from "vitest";
import cacophony from "../../docs/protocol/vectors/noise/cacophony-nnpsk0.json";
import vectors from "../../docs/protocol/vectors/noise/session.json";
import { Channel } from "../src/session/channel";
import { Handshake, prologue } from "../src/session/envelope";
import { openWith, sealWith, startInitiator } from "../src/session/noise";
import { fromHex, respond, toHex } from "./fakeAgent";

/** When set, the curve library hands out an all-zero secret instead of refusing. */
const careless = vi.hoisted(() => ({ on: false }));
vi.mock("@noble/curves/ed25519.js", async (importOriginal) => {
  const original = await importOriginal<typeof import("@noble/curves/ed25519.js")>();
  const getSharedSecret = (ours: Uint8Array, theirs: Uint8Array) =>
    careless.on ? new Uint8Array(32) : original.x25519.getSharedSecret(ours, theirs);
  return { x25519: { ...original.x25519, getSharedSecret } };
});

const psk = fromHex(vectors.psk);
const keyId = fromHex(vectors.key_id);
const clientEphemeral = fromHex(vectors.client_ephemeral);
const reply = fromHex(vectors.handshake_reply);

const handshake = () => new Handshake({ keyId, key: psk }, clientEphemeral);
const flip = (bytes: Uint8Array, at: number) => bytes.map((b, i) => (i === at ? b ^ 1 : b));

describe("the published vector (cacophony)", () => {
  const prologueBytes = fromHex(cacophony.init_prologue);
  const [first, second, ...rest] = cacophony.messages;

  it("writes the first message, reads the second and seals the rest", () => {
    const initiator = startInitiator(
      prologueBytes,
      fromHex(cacophony.init_psks[0]!),
      fromHex(cacophony.init_ephemeral),
      fromHex(first!.payload),
    );
    expect(toHex(initiator.message)).toBe(first!.ciphertext);
    const done = initiator.finish(fromHex(second!.ciphertext))!;
    expect(toHex(done.payload)).toBe(second!.payload);
    expect(toHex(done.handshakeHash)).toBe(cacophony.handshake_hash);

    const empty = new Uint8Array();
    rest.forEach((message, i) => {
      const counter = BigInt(Math.floor(i / 2));
      if (i % 2 === 0) {
        const sealed = sealWith(done.sendKey, counter, empty, fromHex(message.payload));
        expect(toHex(sealed)).toBe(message.ciphertext);
      } else {
        const opened = openWith(done.receiveKey, counter, empty, fromHex(message.ciphertext));
        expect(toHex(opened!)).toBe(message.payload);
      }
    });
    expect(rest.length).toBeGreaterThan(1);
  });
});

describe("the shared session vector", () => {
  const channelFor = () => handshake().accept(reply)!;

  it("has our prologue and writes the same HandshakeInit", () => {
    expect(toHex(prologue(keyId))).toBe(vectors.prologue);
    expect(toHex(handshake().packet)).toBe(vectors.handshake_init);
  });

  it("accepts the reply and takes its session id", () => {
    const channel = channelFor();
    expect(channel.sessionId).toBe(vectors.session_id);
    expect(toHex(channel.handshakeHash)).toBe(vectors.handshake_hash);
  });

  it.each(vectors.sealed)("seals or opens $name", ({ from, counter, plaintext, datagram }) => {
    const channel = channelFor();
    if (from === "client") {
      channel.nextCounter = BigInt(counter);
      expect(toHex(channel.seal(fromHex(plaintext))!)).toBe(datagram);
    } else {
      expect(toHex(channel.open(fromHex(datagram))!)).toBe(plaintext);
    }
  });

  // The vector's bad packets are written towards the agent, so they run through a channel with the agent's keys.
  const asAgent = () => {
    const c = channelFor();
    return new Channel(c.sessionId, c.receiveKey, c.sendKey, c.handshakeHash);
  };

  it("opens a good packet as the agent, as a control", () => {
    expect(asAgent().open(fromHex(vectors.sealed[0]!.datagram))).toBeDefined();
  });

  it.each(vectors.rejected_by_agent)("rejects $name", ({ datagram }) => {
    expect(asAgent().open(fromHex(datagram))).toBeUndefined();
  });
});

describe("the handshake", () => {
  afterEach(() => void (careless.on = false));

  it.each([
    ["a changed ephemeral", 17],
    ["a changed tag", reply.length - 1],
    ["another key id", 1],
    ["another kind", 0],
  ])("ignores a reply with %s and still takes the true one", (_name, at) => {
    const attempt = handshake();
    expect(attempt.accept(flip(reply, at))).toBeUndefined();
    expect(attempt.accept(reply)).toBeDefined();
  });

  // The agent repeats its reply. A second channel would start the counters at 0 again with the same keys.
  it("never gives a second channel for a repeated reply", () => {
    const attempt = handshake();
    expect(attempt.accept(reply)).toBeDefined();
    expect(attempt.accept(reply)).toBeUndefined();
  });

  it("ignores a reply of the wrong length", () => {
    const attempt = handshake();
    expect(attempt.accept(reply.slice(0, -1))).toBeUndefined();
    expect(attempt.accept(Uint8Array.from([...reply, 0]))).toBeUndefined();
  });

  it("refuses a public key that gives an all-zero secret", () => {
    const attempt = handshake();
    const forged = respond(attempt.packet, psk, { sessionId: 1, ephemeralPublic: new Uint8Array(32) });
    expect(attempt.accept(forged.reply)).toBeUndefined();
  });

  it("refuses an all-zero secret even from a library that hands one out", () => {
    const attempt = handshake();
    const forged = respond(attempt.packet, psk, { sessionId: 1, ephemeralPublic: new Uint8Array(32) });
    careless.on = true;
    expect(attempt.accept(forged.reply)).toBeUndefined();
  });
});

describe("the channel", () => {
  const pair = () => {
    const attempt = handshake();
    const agent = respond(attempt.packet, psk, { sessionId: 7 });
    return { client: attempt.accept(agent.reply)!, agent: agent.channel };
  };
  const message = new Uint8Array(8);

  it("counts up and never sends the reserved counter", () => {
    const { client } = pair();
    client.nextCounter = 2n ** 64n - 2n;
    expect(client.seal(message)).toBeDefined();
    expect(client.seal(message)).toBeUndefined();
    expect(client.seal(message)).toBeUndefined();
  });

  it("never uses a counter twice", () => {
    const { client } = pair();
    const counters = [client.seal(message)!, client.seal(message)!].map((d) => toHex(d.subarray(5, 13)));
    expect(counters).toEqual(["0000000000000000", "0100000000000000"]);
  });

  it("opens reordered packets once each, up to 63 behind", () => {
    const { client, agent } = pair();
    const packets = Array.from({ length: 70 }, () => agent.seal(message)!);
    const opens = (i: number) => client.open(packets[i]!) !== undefined;
    expect([opens(65), opens(65), opens(2), opens(2), opens(1), opens(69), opens(65), opens(6), opens(5)]).toEqual([
      true, false, true, false, false, true, false, true, false,
    ]);
  });

  it("leaves the window alone for a forged packet with a huge counter", () => {
    const { client, agent } = pair();
    const early = agent.seal(message)!;
    agent.nextCounter = 1_000_000n;
    expect(client.open(flip(agent.seal(message)!, 20))).toBeUndefined();
    expect(client.open(early)).toBeDefined();
  });

  it("refuses to send what doesn't fit in a datagram", () => {
    const { client } = pair();
    expect(() => client.seal(new Uint8Array(1172))).toThrow(RangeError);
    expect(() => client.seal(new Uint8Array(7))).toThrow(RangeError);
    expect(client.seal(new Uint8Array(1171))).toHaveLength(1200);
  });
});
