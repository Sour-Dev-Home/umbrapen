"""Swift guard: one file imports the crypto library, and no other file imports anything unexpected (ADR 0007).

Usage: check_crypto_import.py FILE...  (Package.swift, any Package@swift-*.swift and every file under swift/)

It names the modules that may be imported, not the forbidden ones, so that another crypto library is refused too.
Imports in comments and texts count, so that nothing has to be told apart.
"""

from __future__ import annotations

import pathlib
import re
import subprocess
import sys

CRYPTO_FILE = "swift/Sources/Umbrapen/Session/Noise/ProtectedKey.swift"
CRYPTO = {"Crypto", "CryptoKit"}

# Swift allows spaces, new lines and comments between the words, and backticks around a name.
GAP = r"(?:\s|/\*.*?\*/|//[^\n]*\n)+"
IMPORT = re.compile(
    rf"\bimport\b{GAP}(?:(?:struct|class|enum|protocol|typealias|func|let|var|actor)\b{GAP})?`?(\w+)", re.DOTALL)


def allowed_in(name: str) -> set[str]:
    if name == CRYPTO_FILE:
        return CRYPTO
    if name == "Package.swift":
        return {"PackageDescription"}
    if name.startswith("swift/Tests/"):
        return {"Foundation", "Testing", "Umbrapen"}
    return set()


def links_in_git() -> set[str]:
    """Git on Windows can write a link as a small text file, so only its own list says which files are links."""
    listed = subprocess.run(["git", "ls-files", "-s", "-z"], capture_output=True, check=True).stdout.decode("utf-8")
    entries = (entry.split("\t", 1) for entry in listed.split("\0") if entry)
    return {name for mode, name in entries if mode.startswith("120000 ")}


def main(files: list[str]) -> int:
    try:
        links = links_in_git()
    except (OSError, subprocess.CalledProcessError) as error:
        print(f"git didn't list its files: {error}")
        return 1
    bad = 0
    crypto_imported = False
    for file in files:
        name = file.replace("\\", "/")
        path = pathlib.Path(file)
        if name in links or path.is_symlink():
            print(f"{name}: must be a file, not a link")
            bad += 1
            continue
        if name.lower().startswith("package@swift-"):
            print(f"{name}: SwiftPM would take it in place of Package.swift")
            bad += 1
            continue
        if not name.endswith(".swift") or not path.exists():
            continue  # git still lists a deleted file until the deletion is staged
        text = path.read_text(encoding="utf-8-sig", errors="replace")
        for match in IMPORT.finditer(text):
            module = match[1]
            if module in allowed_in(name):
                crypto_imported = crypto_imported or module in CRYPTO
                continue
            print(f"{name}:{text.count(chr(10), 0, match.start()) + 1}: imports {module}, which isn't allowed here."
                  f" Cryptography goes through {CRYPTO_FILE}")
            bad += 1
    if not crypto_imported:
        # Otherwise a renamed file would leave the guard looking for nothing.
        print(f"{CRYPTO_FILE}: doesn't import the crypto library. If it moved, change CRYPTO_FILE")
        bad += 1
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
