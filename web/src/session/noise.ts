// Noise_NNpsk0_25519_ChaChaPoly_SHA256, the client's side only (spec-v0 §5, ADR 0011). The names are those of the
// Noise specification, §5. The C# twin is agent/src/Session/Noise.
import { chacha20poly1305 } from "@noble/ciphers/chacha.js";
import { x25519 } from "@noble/curves/ed25519.js";
import { hkdf } from "@noble/hashes/hkdf.js";
import { sha256 } from "@noble/hashes/sha2.js";

const PROTOCOL_NAME = "Noise_NNpsk0_25519_ChaChaPoly_SHA256";
const BLOCK = 32;
const PUBLIC_KEY_BYTES = 32;
export const TAG_BYTES = 16;
/** Noise §5.1 reserves this counter: it is never sent or accepted. */
export const RESERVED_COUNTER = 2n ** 64n - 1n;

/** Noise §12.3: 32 bits of zeros, then the counter in little-endian. */
function nonce(counter: bigint): Uint8Array {
  const bytes = new Uint8Array(12);
  new DataView(bytes.buffer).setBigUint64(4, counter, true);
  return bytes;
}

export function sealWith(key: Uint8Array, counter: bigint, ad: Uint8Array, plaintext: Uint8Array): Uint8Array {
  if (counter >= RESERVED_COUNTER) throw new RangeError("The counter is used up.");
  return chacha20poly1305(key, nonce(counter), ad).encrypt(plaintext);
}

/** Undefined when anything was altered. */
export function openWith(
  key: Uint8Array,
  counter: bigint,
  ad: Uint8Array,
  ciphertext: Uint8Array,
): Uint8Array | undefined {
  if (ciphertext.length < TAG_BYTES || counter >= RESERVED_COUNTER) return undefined;
  try {
    return chacha20poly1305(key, nonce(counter), ad).decrypt(ciphertext);
  } catch {
    // With the sizes checked, the one thing decrypt() throws for is a wrong tag.
    return undefined;
  }
}

const join = (a: Uint8Array, b: Uint8Array): Uint8Array => {
  const out = new Uint8Array(a.length + b.length);
  out.set(a);
  out.set(b, a.length);
  return out;
};

/** Noise's SymmetricState, started with the protocol name, the prologue and the `psk` token. */
export class SymmetricState {
  private chainingKey: Uint8Array;
  private key = new Uint8Array();
  private counter = 0n;
  hash: Uint8Array;

  constructor(prologue: Uint8Array, psk: Uint8Array) {
    // The name is longer than a hash, so Noise starts from its hash.
    this.hash = sha256(new TextEncoder().encode(PROTOCOL_NAME));
    this.chainingKey = this.hash;
    this.mixHash(prologue);
    const output = this.derive(psk, 3);
    this.chainingKey = output.slice(0, BLOCK);
    this.mixHash(output.subarray(BLOCK, 2 * BLOCK));
    this.setKey(output.slice(2 * BLOCK));
  }

  /** A copy to try a reply on: nothing done to it changes this one. No method writes into an array it holds. */
  clone(): SymmetricState {
    return Object.assign(Object.create(SymmetricState.prototype) as SymmetricState, this);
  }

  mixKey(input: Uint8Array): void {
    const output = this.derive(input, 2);
    this.chainingKey = output.slice(0, BLOCK);
    this.setKey(output.slice(BLOCK));
  }

  /** The `e` token. With a pre-shared key it also changes the key (§9.2). */
  mixEphemeral(publicKey: Uint8Array): void {
    this.mixHash(publicKey);
    this.mixKey(publicKey);
  }

  encryptAndHash(plaintext: Uint8Array): Uint8Array {
    const ciphertext = sealWith(this.key, this.counter++, this.hash, plaintext);
    this.mixHash(ciphertext);
    return ciphertext;
  }

  decryptAndHash(ciphertext: Uint8Array): Uint8Array | undefined {
    const plaintext = openWith(this.key, this.counter, this.hash, ciphertext);
    if (plaintext === undefined) return undefined;
    this.counter++;
    this.mixHash(ciphertext);
    return plaintext;
  }

  /** The initiator's key, then the responder's. */
  split(): [Uint8Array, Uint8Array] {
    const output = this.derive(new Uint8Array(), 2);
    return [output.slice(0, BLOCK), output.slice(BLOCK)];
  }

  private mixHash(data: Uint8Array): void {
    this.hash = sha256(join(this.hash, data));
  }

  private setKey(key: Uint8Array<ArrayBuffer>): void {
    this.key = key;
    this.counter = 0n;
  }

  /** Noise's HKDF (§4.3) is RFC 5869 with the chaining key as the salt and no info. */
  private derive(input: Uint8Array, blocks: number) {
    return hkdf(sha256, input, this.chainingKey, undefined, blocks * BLOCK);
  }
}

export interface Keys {
  payload: Uint8Array;
  sendKey: Uint8Array;
  receiveKey: Uint8Array;
  handshakeHash: Uint8Array;
}

/** The `ee` token. Undefined for a public key that gives an all-zero secret, which only an attacker sends. */
function sharedSecret(ours: Uint8Array, theirs: Uint8Array): Uint8Array | undefined {
  let secret: Uint8Array;
  try {
    secret = x25519.getSharedSecret(ours, theirs);
  } catch {
    // noble refuses low-order points by throwing.
    return undefined;
  }
  return secret.some((byte) => byte !== 0) ? secret : undefined;
}

/**
 * Writes the first message. `finish` tries a reply on a copy of the state, so a forged one leaves the handshake open.
 */
export function startInitiator(prologue: Uint8Array, psk: Uint8Array, ephemeral: Uint8Array, payload: Uint8Array) {
  const state = new SymmetricState(prologue, psk);
  const publicKey = x25519.getPublicKey(ephemeral);
  state.mixEphemeral(publicKey);
  const message = join(publicKey, state.encryptAndHash(payload));

  const finish = (reply: Uint8Array): Keys | undefined => {
    if (reply.length < PUBLIC_KEY_BYTES + TAG_BYTES) return undefined;
    const attempt = state.clone();
    const theirs = reply.subarray(0, PUBLIC_KEY_BYTES);
    attempt.mixEphemeral(theirs);
    const secret = sharedSecret(ephemeral, theirs);
    if (secret === undefined) return undefined;
    attempt.mixKey(secret);
    const opened = attempt.decryptAndHash(reply.subarray(PUBLIC_KEY_BYTES));
    if (opened === undefined) return undefined;
    const [sendKey, receiveKey] = attempt.split();
    return { payload: opened, sendKey, receiveKey, handshakeHash: attempt.hash };
  };
  return { message, finish };
}
