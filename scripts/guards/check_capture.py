"""Test guard: no test may name the calls that read the real screen (ADR 0016, step 4).

Usage: check_capture.py FILE...  (files under agent/tests/)

A test that reached them would capture the screen of whoever runs it. Tests use a fake of `IDesktopFrames`. Comments
count too, so that nothing has to be told apart; nothing is allowed by exception.

What tests may call has to be told which monitor to open, as `AgentWiring.OfferTheScreen` is, so the real one needs a name
from this list. `NobodyCapturesTests` checks that nothing in the program but `Agent` hands it on.
"""

from __future__ import annotations

import pathlib
import re
import sys

NAMES = (
    "DuplicatedMonitor", "DuplicateOutput", "AcquireNextFrame",
    # Other ways that Windows offers.
    "CopyFromScreen", "BitBlt", "PrintWindow", "GraphicsCapture",
    # The whole program, which holds the capture, the real pen and the listener.
    "StartAgent", "new Agent(",
)

# The whole program made without its name after "new", or by its type. On one line; App.Tests/Capture/NobodyCapturesTests.cs
# looks into the compiled tests beside it for what is written otherwise.
PROGRAM = re.compile(r"\bAgent\b[^;\n]*\bnew\s*\(|<Agent>|\btypeof\(Agent\)")


def names_in(text: str) -> list[str]:
    found = [name for name in NAMES if name.lower() in text.lower()]
    return found or [f"making {match[0]}" for match in [PROGRAM.search(text)] if match]


def main(files: list[str]) -> int:
    bad = 0
    for file in files:
        path = pathlib.Path(file)
        for name in names_in(path.name):
            print(f"{file}: named after {name}")
            bad += 1
        if path.is_symlink():
            print(f"{file}: a test must be a file, not a link")
            bad += 1
            continue
        if not path.exists():
            continue  # git still lists a deleted file until the deletion is staged
        # Without its zero bytes, UTF-16 reads like UTF-8.
        content = path.read_bytes().replace(b"\0", b"").decode("utf-8", errors="replace")
        for number, line in enumerate(content.split("\n"), start=1):
            for name in names_in(line):
                print(f"{file}:{number}: {name} can reach the real screen. Use a fake of IDesktopFrames")
                bad += 1
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
