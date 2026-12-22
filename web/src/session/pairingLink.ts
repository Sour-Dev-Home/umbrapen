// The secret in the QR code's address (spec-v0 §5, "Pairing", step 1). It is never stored or logged.
import { KEY_BYTES, KEY_ID_BYTES } from "../protocol/message";
import type { PairingKeys } from "./envelope";

const VERSION = 1;
const BYTES = 1 + KEY_ID_BYTES + KEY_BYTES;
/**
 * 49 bytes in base64url without padding: 66 characters. The last one carries 2 bits of the last byte and 4 unused
 * ones, which must be 0, so it is one of four.
 */
const TEXT = /^[A-Za-z0-9_-]{65}[AQgw]$/;

export type PairingLink = { kind: "none" } | { kind: "bad" } | { kind: "code"; keys: PairingKeys };

export interface AddressBar {
  hash: string;
  pathname: string;
  search: string;
}

/**
 * Reads the fragment and clears it at once, from the address bar and from the history entry. Whether Safari also keeps
 * the first address in its own history is [NEEDS VERIFICATION].
 */
export function takePairingLink(location: AddressBar, history: Pick<History, "replaceState">): PairingLink {
  const hash = location.hash;
  if (hash === "") return { kind: "none" };
  history.replaceState(null, "", location.pathname + location.search);

  const text = hash.slice(1);
  if (!TEXT.test(text)) return { kind: "bad" };
  const bytes = Uint8Array.from(atob(text.replace(/-/g, "+").replace(/_/g, "/")), (c) => c.charCodeAt(0));
  const version = bytes[0];
  const keys = { keyId: bytes.slice(1, 1 + KEY_ID_BYTES), key: bytes.slice(1 + KEY_ID_BYTES, BYTES) };
  bytes.fill(0);
  return version === VERSION ? { kind: "code", keys } : { kind: "bad" };
}
