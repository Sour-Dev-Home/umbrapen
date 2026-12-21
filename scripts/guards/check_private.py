"""Commit guard: block personal information and absolute local paths.

Usage: check_private.py FILE...  (pre-commit passes the staged files, or the commit message file at commit-msg)

The private pattern list (one case-insensitive regex per line, `#` for comments) lives OUTSIDE the repository at
~/.config/dev-guards/private-patterns.txt, so every worktree sees the same list. There is deliberately no
environment-variable override: one would let any command point the guard at a harmless list.

Fails closed: a missing, empty or invalid list blocks the commit (exit 2). gpu-fleet's version skipped silently
when its git-ignored list was absent, which is how agent worktrees committed unchecked.

Never prints a matched value: findings name the file and line, or the file's position when the name itself matches.
"""

from __future__ import annotations

import os
import pathlib
import re
import sys

# A user folder must have a real name after it, so placeholders like `C:\Users\...`, `%USERNAME%` and `$USER` are
# allowed, and so is the CI runner's account (`/home/runner/`, `/Users/runner/`).
_USER = r"(?!runner[\\/])[^\s.\\/<>\"'`%$]"
GENERAL = [
    (rf"[a-z]:[\\/]+users[\\/]+{_USER}", "absolute Windows user path"),
    (rf"/[a-z]/users/{_USER}", "absolute Windows user path (Git Bash form)"),
    (rf"(?<![\w.])/users/{_USER}[^/\s]*/", "absolute macOS user path"),
    (rf"(?<![\w.])/home/{_USER}[^/\s]*/", "absolute Linux user path"),
    (r"\b[0-9a-f]{8}-[0-9a-f]{16}\b", "Apple device UDID shape"),
]

# These two files must contain path and UDID examples. Only the general patterns are skipped for them, never the
# private list, and only at these exact repository paths.
GENERAL_EXEMPT = {"scripts/guards/check_private.py", "scripts/tests/test_guards.py"}


def default_list_path() -> pathlib.Path:
    return pathlib.Path.home() / ".config" / "dev-guards" / "private-patterns.txt"


def load_private(path: pathlib.Path) -> list[re.Pattern[str]]:
    """Return the compiled private patterns, or raise SystemExit so the commit stops."""
    if not path.is_file():
        sys.exit(f"check_private: private pattern list not found at {path}. "
                 "Create it (docs/harness-plan.md, item 2). Refusing to skip the check.")
    lines = [ln.strip() for ln in path.read_text(encoding="utf-8").splitlines()]
    raw = [ln for ln in lines if ln and not ln.startswith("#")]
    if not raw:
        sys.exit(f"check_private: private pattern list at {path} has no patterns. Refusing to skip the check.")
    compiled = []
    for n, pattern in enumerate(raw, 1):
        try:
            compiled.append(re.compile(pattern, re.IGNORECASE))
        except re.error as exc:
            # The pattern itself is private, so name its position, not its text.
            sys.exit(f"check_private: pattern #{n} in the private list is not a valid regex ({exc.msg}).")
    return compiled


def decode(data: bytes) -> str:
    """Never skip a file: UTF-16 with a BOM, else UTF-8, else Latin-1 (which decodes any bytes, binary included)."""
    if data[:2] in (b"\xff\xfe", b"\xfe\xff"):
        return data.decode("utf-16", errors="replace")
    try:
        return data.decode("utf-8")
    except UnicodeDecodeError:
        return data.decode("latin-1")


def main(files: list[str], list_path: pathlib.Path | None = None) -> int:
    private = load_private(list_path or default_list_path())
    general = [(re.compile(p, re.IGNORECASE), why) for p, why in GENERAL]
    bad = 0
    for k, name in enumerate(files, 1):
        rel = name.replace("\\", "/")
        if any(r.search(rel) for r in private):
            print(f"file #{k} of {len(files)}: its name matches a private pattern (name withheld)")
            bad += 1
        path = pathlib.Path(name)
        try:
            # Git commits a symlink's target text as its content, so check that text.
            text = os.readlink(path) if path.is_symlink() else decode(path.read_bytes())
        except OSError:
            continue  # deleted or unreadable: nothing is committed from it
        # No special case for a scissors line: with `git commit -F` git keeps text below it, so cutting there would
        # let private text through. A `git commit -v` that shows the guards' own examples may be refused instead.
        hit_lines = set()
        for n, line in enumerate(text.splitlines(), 1):
            if any(r.search(line) for r in private):
                print(f"{rel}:{n}: matches a private pattern")
                hit_lines.add(n)
                bad += 1
            if rel not in GENERAL_EXEMPT:
                for r, why in general:
                    if r.search(line):
                        print(f"{rel}:{n}: {why}")
                        bad += 1
        # A value wrapped across lines (prose is wrapped at 120 columns) or split by a non-breaking space.
        if not hit_lines:
            flat = re.sub(r"\s+", " ", text.replace("\u00a0", " "))
            if any(r.search(flat) for r in private):
                print(f"{rel}: matches a private pattern across a line break")
                bad += 1
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
