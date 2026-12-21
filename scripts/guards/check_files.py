"""Commit guard: block signing material, Apple toolchain archives, built packages and oversized files.

Usage: check_files.py FILE...  (pre-commit passes the staged files)

Checks every suffix of the name (so `cert.p12.bak` is caught), well-known key file names, and the content's first
bytes (DER/PKCS#12/CMS blobs and PEM headers), because a renamed file keeps its content. .gitignore alone is not a
guard: `git add -f` gets past it.
"""

from __future__ import annotations

import pathlib
import re
import sys

BLOCKED_SUFFIXES = {
    ".p12": "signing certificate", ".pfx": "signing certificate", ".cer": "certificate", ".crt": "certificate",
    ".der": "certificate or key", ".p7b": "certificate bundle", ".pem": "key or certificate", ".key": "private key",
    ".ppk": "PuTTY private key", ".jks": "Java keystore", ".keystore": "keystore",
    ".p8": "App Store Connect API key", ".mobileprovision": "provisioning profile",
    ".provisionprofile": "provisioning profile", ".mobileconfig": "configuration profile",
    ".xip": "Xcode archive", ".xcarchive": "Xcode archive", ".ipa": "built iPad app",
    ".msix": "built Windows package", ".msixbundle": "built Windows package", ".appx": "built Windows package",
    ".env": "environment file with secrets",
}
BLOCKED_NAMES = {"id_rsa", "id_dsa", "id_ecdsa", "id_ed25519", ".env"}
ENV_TEMPLATES = {".env.example", ".env.sample", ".env.template"}
MAX_BYTES = 1_000_000


INNER_TAGS = {0x30, 0x02, 0x06, 0xA0}  # SEQUENCE, INTEGER, OID, [0]: how certificates, keys and CMS start
# Built from parts so this file doesn't contain the header it searches for.
PEM_HEADER = re.compile(b"-----" + rb"BEGIN [A-Z0-9 ]*(PRIVATE KEY|CERTI" + rb"FICATE)-----")


def read_tlv(data: bytes, i: int, limit: int) -> tuple[int, int, int] | None:
    """Parse one DER element at i: (tag, value start, end), or None if it doesn't fit before limit."""
    if i + 2 > limit:
        return None
    tag, first = data[i], data[i + 1]
    if first < 0x80:
        start, length = i + 2, first
    else:
        n = first & 0x7F
        if n == 0 or n > 4 or i + 2 + n > limit:
            return None
        start, length = i + 2 + n, int.from_bytes(data[i + 2:i + 2 + n], "big")
    end = start + length
    return (tag, start, end) if end <= limit else None


def looks_like_der(data: bytes) -> bool:
    """The whole file is one or more DER SEQUENCEs (a certificate, a key, a chain, PKCS#12, a signed profile),
    each opening with a plausible inner element. Text that merely starts with "0" doesn't parse that way."""
    if len(data) >= 3 and data[0] == 0x30 and data[1] == 0x80:  # indefinite length (CMS/BER)
        return data[2] in INNER_TAGS
    i = 0
    while i < len(data):
        outer = read_tlv(data, i, len(data))
        if outer is None or outer[0] != 0x30:
            return False
        inner = read_tlv(data, outer[1], outer[2])
        if inner is None or inner[0] not in INNER_TAGS:
            return False
        i = outer[2]
    return i > 0


def content_reason(data: bytes) -> str | None:
    if looks_like_der(data):
        return "DER-encoded certificate, key, PKCS#12 or signed profile"
    text = data.decode("utf-16", errors="replace").encode("utf-8") if data[:2] in (b"\xff\xfe", b"\xfe\xff") else data
    if PEM_HEADER.search(text):
        return "PEM key or certificate"
    return None


def main(files: list[str]) -> int:
    bad = 0
    for name in files:
        p = pathlib.Path(name)
        rel = name.replace("\\", "/")
        why = next((BLOCKED_SUFFIXES[s.lower()] for s in p.suffixes if s.lower() in BLOCKED_SUFFIXES), None)
        lower = p.name.lower()
        if lower in ENV_TEMPLATES:
            why = None  # committed on purpose: placeholders only
        elif why is None and (lower in BLOCKED_NAMES or lower.startswith(".env.")):
            why = "key or credential file name"
        if why is None and p.is_file() and not p.is_symlink():
            if p.stat().st_size > MAX_BYTES:
                why = f"larger than {MAX_BYTES} bytes"
            else:
                why = content_reason(p.read_bytes())  # whole file: capped at MAX_BYTES above
        if why:
            print(f"{rel}: blocked ({why})")
            bad += 1
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
