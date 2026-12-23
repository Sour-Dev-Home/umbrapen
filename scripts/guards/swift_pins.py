"""Prints what check.sh may fetch for the Swift core: one line `URL VERSION COMMIT` for each package that is pinned.

Usage: swift_pins.py Package.resolved

Only Apple's packages on GitHub, each at a released version and a full commit. Anything else fails: the lines become
arguments of git in a container with a network.
"""

from __future__ import annotations

import json
import pathlib
import re
import sys

URL = re.compile(r"https://github\.com/apple/[a-z0-9-]+\.git")
VERSION = re.compile(r"\d+\.\d+\.\d+")
COMMIT = re.compile(r"[0-9a-f]{40}")


def line_of(pin: dict) -> str:
    fields = (pin["location"], pin["state"]["version"], pin["state"]["revision"])
    for pattern, value in zip((URL, VERSION, COMMIT), fields, strict=True):
        if not pattern.fullmatch(value):
            raise ValueError(f"{value!r} is not allowed here")
    if pin["kind"] != "remoteSourceControl":
        raise ValueError(f"{pin['kind']!r} is not allowed here")
    return " ".join(fields)


def main(file: str) -> int:
    try:
        lines = [line_of(pin) for pin in json.loads(pathlib.Path(file).read_text(encoding="utf-8"))["pins"]]
    except (OSError, ValueError, KeyError, TypeError) as error:
        print(f"{file}: {type(error).__name__}: {error}", file=sys.stderr)
        return 1
    # Bash would keep the \r that Windows adds.
    sys.stdout.reconfigure(newline="\n")
    print("\n".join(lines))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
