// The agent's side of the handshake, for tests. It shares SymmetricState with the client, which the published vectors
// check; the agent in C# is the real other side.
import { x25519 } from "@noble/curves/ed25519.js";
import { Channel } from "../src/session/channel";
import { prologue } from "../src/session/envelope";
import { SymmetricState } from "../src/session/noise";

export const fromHex = (hex: string) => Uint8Array.from(hex.match(/../g) ?? [], (pair) => parseInt(pair, 16));
export const toHex = (bytes: Uint8Array) => Array.from(bytes, (b) => b.toString(16).padStart(2, "0")).join("");

const EPHEMERAL = new Uint8Array(32).fill(9);

export interface Answer {
  sessionId: number;
  /** A forged public key: the secret is then taken as 32 zeros. */
  ephemeralPublic?: Uint8Array;
}

export function respond(init: Uint8Array, psk: Uint8Array, answer: Answer): { reply: Uint8Array; channel: Channel } {
  const keyId = init.slice(2, 18);
  const theirs = init.slice(18, 50);
  const state = new SymmetricState(prologue(keyId), psk);
  state.mixEphemeral(theirs);
  if (state.decryptAndHash(init.slice(50)) === undefined) throw new Error("The init doesn't open.");

  const ours = answer.ephemeralPublic ?? x25519.getPublicKey(EPHEMERAL);
  state.mixEphemeral(ours);
  state.mixKey(answer.ephemeralPublic ? new Uint8Array(32) : x25519.getSharedSecret(EPHEMERAL, theirs));
  const payload = new Uint8Array(4);
  new DataView(payload.buffer).setUint32(0, answer.sessionId, true);
  const reply = Uint8Array.from([2, ...keyId, ...ours, ...state.encryptAndHash(payload)]);
  const [fromClient, fromAgent] = state.split();
  return { reply, channel: new Channel(answer.sessionId, fromAgent, fromClient, state.hash) };
}
