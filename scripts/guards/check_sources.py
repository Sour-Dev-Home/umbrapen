"""Commit guard: a saved source must say where it came from, when it was read and under which licence.

Usage: check_sources.py FILE...  (files under docs/raw-sources/)

The header is the block before the first blank line. The folder's own README.md is exempt.
"""

from __future__ import annotations

import datetime
import pathlib
import re
import sys

FIELD = re.compile(r"- (URL|Read|Licence):[ \t]*(\S.*)")
READ_DATE = re.compile(r"(\d{4}-\d{2}-\d{2})(?: \(.+\))?")  # a note in brackets may follow the date


def header_problems(text: str) -> list[str]:
    fields: dict[str, str] = {}
    for line in text.splitlines():
        if not line.strip():
            break
        if match := FIELD.fullmatch(line):
            fields.setdefault(match[1], match[2].strip())
    problems = [f"no `- {name}:` value in the header" for name in ("URL", "Read", "Licence") if name not in fields]
    if "Read" in fields:
        try:
            match = READ_DATE.fullmatch(fields["Read"])
            datetime.date.fromisoformat(match[1] if match else "")
        except ValueError:
            problems.append("`- Read:` is not a YYYY-MM-DD date")
    return problems


def main(files: list[str]) -> int:
    bad = 0
    for name in files:
        path = pathlib.Path(name)
        if path.is_symlink():
            print(f"{name}: a saved source must be a file, not a link")
            bad += 1
            continue
        if name.replace("\\", "/") == "docs/raw-sources/README.md" or not path.exists():
            continue  # git still lists a deleted file until the deletion is staged
        for problem in header_problems(path.read_text(encoding="utf-8-sig", errors="replace")):
            print(f"{name}: {problem}")
            bad += 1
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
