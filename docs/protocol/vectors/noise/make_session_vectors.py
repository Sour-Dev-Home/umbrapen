"""Writes session.json next to this script: a whole session of spec-v0.md section 5, byte by byte.

Usage: python docs/protocol/vectors/noise/make_session_vectors.py [--check]

--check writes nothing and fails when the file differs from what this script would write; scripts/check.sh runs it.

The cryptography is written out here from RFC 7748, RFC 8439 and the Noise specification, in plain Python, so that it
shares no code with any product. It is slow and leaks timing: for test data only. It first proves itself on the
published vector in cacophony-nnpsk0.json. Every key in here is a public test value.
"""

from __future__ import annotations

import hashlib
import hmac
import json
import pathlib
import struct
import sys

FOLDER = pathlib.Path(__file__).resolve().parent
P = 2**255 - 19
SUITE = 1
KEY_ID = bytes(range(0xA0, 0xB0))
PSK = bytes(range(0x20, 0x40))
CLIENT_PRIVATE = bytes(range(0x40, 0x60))
AGENT_PRIVATE = bytes(range(0x60, 0x80))
SESSION_ID = 0x01020304


def x25519(private: bytes, public: bytes) -> bytes:
    """RFC 7748, section 5."""
    k = bytearray(private)
    k[0] &= 248
    k[31] = (k[31] & 127) | 64
    scalar = int.from_bytes(k, "little")
    x1 = (int.from_bytes(public, "little") & (2**255 - 1)) % P
    x2, z2, x3, z3, swap = 1, 0, x1, 1, 0
    for t in range(254, -1, -1):
        bit = (scalar >> t) & 1
        if swap ^ bit:
            x2, x3, z2, z3 = x3, x2, z3, z2
        swap = bit
        a, b, c, d = x2 + z2, x2 - z2, x3 + z3, x3 - z3
        aa, bb, da, cb = a * a % P, b * b % P, d * a % P, c * b % P
        e = aa - bb
        x3, z3 = (da + cb) ** 2 % P, x1 * (da - cb) ** 2 % P
        x2, z2 = aa * bb % P, e * (aa + 121665 * e) % P
    if swap:
        x2, z2 = x3, z3
    return (x2 * pow(z2, P - 2, P) % P).to_bytes(32, "little")


def chacha20_block(key: bytes, counter: int, nonce: bytes) -> bytes:
    """RFC 8439, section 2.3."""
    start = list(struct.unpack("<16I", b"expand 32-byte k" + key + struct.pack("<I", counter) + nonce))
    s = start[:]
    rounds = ((0, 4, 8, 12), (1, 5, 9, 13), (2, 6, 10, 14), (3, 7, 11, 15),
              (0, 5, 10, 15), (1, 6, 11, 12), (2, 7, 8, 13), (3, 4, 9, 14))
    for _ in range(10):
        for a, b, c, d in rounds:
            for x, y, z, turn in ((a, b, d, 16), (c, d, b, 12), (a, b, d, 8), (c, d, b, 7)):
                s[x] = (s[x] + s[y]) & 0xFFFFFFFF
                mixed = s[z] ^ s[x]
                s[z] = ((mixed << turn) | (mixed >> (32 - turn))) & 0xFFFFFFFF
    return struct.pack("<16I", *((a + b) & 0xFFFFFFFF for a, b in zip(s, start)))


def seal(key: bytes, counter: int, associated: bytes, plaintext: bytes) -> bytes:
    """ChaCha20-Poly1305, RFC 8439 section 2.8, with Noise's nonce (section 12.3)."""
    nonce = bytes(4) + struct.pack("<Q", counter)
    stream = b"".join(chacha20_block(key, 1 + i, nonce) for i in range((len(plaintext) + 63) // 64))
    ciphertext = bytes(a ^ b for a, b in zip(plaintext, stream))
    one_time = chacha20_block(key, 0, nonce)[:32]
    r = int.from_bytes(one_time[:16], "little") & 0x0FFFFFFC0FFFFFFC0FFFFFFC0FFFFFFF
    data = (associated + bytes(-len(associated) % 16) + ciphertext + bytes(-len(ciphertext) % 16)
            + struct.pack("<QQ", len(associated), len(ciphertext)))
    total = 0
    for i in range(0, len(data), 16):
        total = (total + int.from_bytes(data[i:i + 16] + b"\x01", "little")) * r % (2**130 - 5)
    return ciphertext + ((total + int.from_bytes(one_time[16:], "little")) % 2**128).to_bytes(16, "little")


def hkdf(chaining_key: bytes, data: bytes, count: int) -> list[bytes]:
    """Noise, section 4.3."""
    secret = hmac.digest(chaining_key, data, "sha256")
    out, last = [], b""
    for i in range(1, count + 1):
        last = hmac.digest(secret, last + bytes([i]), "sha256")
        out.append(last)
    return out


class Handshake:
    """NNpsk0 with both sides known, so it only writes."""

    def __init__(self, prologue: bytes, psk: bytes) -> None:
        self.h = self.ck = hashlib.sha256(b"Noise_NNpsk0_25519_ChaChaPoly_SHA256").digest()
        self.mix_hash(prologue)
        self.ck, extra, self.k = hkdf(self.ck, psk, 3)
        self.mix_hash(extra)

    def mix_hash(self, data: bytes) -> None:
        self.h = hashlib.sha256(self.h + data).digest()

    def mix_key(self, data: bytes) -> None:
        self.ck, self.k = hkdf(self.ck, data, 2)

    def message(self, private: bytes, payload: bytes, theirs: bytes | None = None) -> bytes:
        public = x25519(private, struct.pack("<B31x", 9))
        self.mix_hash(public)
        self.mix_key(public)
        if theirs is not None:
            self.mix_key(x25519(private, theirs))
        # Every token sets a new key, so the handshake's counter is always 0.
        ciphertext = seal(self.k, 0, self.h, payload)
        self.mix_hash(ciphertext)
        return public + ciphertext


def prove_on_published_vector() -> None:
    v = json.loads((FOLDER / "cacophony-nnpsk0.json").read_text(encoding="utf-8"))
    field = {name: bytes.fromhex(v[name]) for name in ("init_prologue", "init_ephemeral", "resp_ephemeral")}
    payloads = [bytes.fromhex(m["payload"]) for m in v["messages"]]
    shake = Handshake(field["init_prologue"], bytes.fromhex(v["init_psks"][0]))
    first = shake.message(field["init_ephemeral"], payloads[0])
    made = [first, shake.message(field["resp_ephemeral"], payloads[1], first[:32])]
    keys = hkdf(shake.ck, b"", 2)
    made += [seal(keys[i % 2], i // 2, b"", payload) for i, payload in enumerate(payloads[2:])]
    if [m.hex() for m in made] != [m["ciphertext"] for m in v["messages"]]:
        sys.exit("make_session_vectors.py doesn't reproduce the published vector")


def sealed(key: bytes, counter: int, plaintext: bytes, session: int = SESSION_ID, kind: int = 3) -> bytes:
    header = struct.pack("<BIQ", kind, session, counter)
    return header + seal(key, counter, header, plaintext)


def session() -> dict:
    prologue = b"umbrapen-v0" + bytes([SUITE]) + KEY_ID
    shake = Handshake(prologue, PSK)
    init = shake.message(CLIENT_PRIVATE, b"")
    reply = shake.message(AGENT_PRIVATE, struct.pack("<I", SESSION_ID), init[:32])
    to_agent, to_client = hkdf(shake.ck, b"", 2)

    ping = struct.pack("<BBHIQ", 0, 0x20, 16, 1, 1000)
    pong = struct.pack("<BBHIQQQ", 0, 0x21, 32, 1, 1000, 2000, 2001)
    good = sealed(to_agent, 5, ping)

    def message(name: str, sender: str, counter: int, plaintext: bytes) -> dict:
        key = to_agent if sender == "client" else to_client
        return {"name": name, "from": sender, "counter": str(counter), "plaintext": plaintext.hex(),
                "datagram": sealed(key, counter, plaintext).hex()}

    def rejected(name: str, datagram: bytes) -> dict:
        return {"name": name, "datagram": datagram.hex()}

    return {
        "comment": "Written by make_session_vectors.py. Public test keys: never use them.",
        "suite": SUITE, "key_id": KEY_ID.hex(), "psk": PSK.hex(), "prologue": prologue.hex(),
        "client_ephemeral": CLIENT_PRIVATE.hex(), "agent_ephemeral": AGENT_PRIVATE.hex(), "session_id": SESSION_ID,
        "handshake_init": (bytes([1, SUITE]) + KEY_ID + init).hex(),
        "handshake_reply": (bytes([2]) + KEY_ID + reply).hex(),
        "handshake_hash": shake.h.hex(),
        "sealed": [
            message("the client's first message", "client", 0, ping),
            message("the agent's first message", "agent", 0, pong),
            message("a counter that needs all 8 bytes", "client", 0x0102030405060708, ping),
            message("the last counter that Noise allows", "agent", 2**64 - 2, pong),
        ],
        "rejected_by_agent": [
            rejected("another session id", sealed(to_agent, 5, ping, session=SESSION_ID + 1)),
            rejected("the session id changed after sealing", good[:1] + b"\x05" + good[2:]),
            rejected("the counter changed after sealing", good[:5] + b"\x06" + good[6:]),
            rejected("the last byte of the tag changed", good[:-1] + bytes([good[-1] ^ 1])),
            rejected("one byte short", good[:-1]),
            rejected("one byte too many", good + b"\x00"),
            rejected("sealed with the agent's own key", sealed(to_client, 5, ping)),
            rejected("the counter that Noise reserves", sealed(to_agent, 2**64 - 1, ping)),
            rejected("another kind, sealed as such", sealed(to_agent, 5, ping, kind=5)),
            rejected("only a header", good[:13]),
            rejected("a tag with nothing in it", sealed(to_agent, 5, b"")),
            rejected("36 bytes, one too few for a message header", sealed(to_agent, 5, bytes(7))),
            rejected("1,201 bytes, one more than a packet may have", sealed(to_agent, 5, bytes(1172))),
        ],
    }


def main(check: bool) -> int:
    prove_on_published_vector()
    text = json.dumps(session(), indent=1, ensure_ascii=False) + "\n"
    path = FOLDER / "session.json"
    if not check:
        path.write_text(text, encoding="utf-8", newline="\n")
        print("session.json written")
        return 0
    if path.is_file() and path.read_text(encoding="utf-8") == text:
        return 0
    print("session.json differs from what make_session_vectors.py writes. Change the script, then run it")
    return 1


if __name__ == "__main__":
    sys.exit(main(check="--check" in sys.argv[1:]))
