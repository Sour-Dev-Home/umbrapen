"""What would tell which PC built a file: the repository's folder, the profile folder, the account's name and the PC's
name. The release guard (check_release.py) searches every file of a release for them.

A value is never printed, returned or put in an error: only its kind is, because a public log may hold the output.

Each value is searched as UTF-8 and UTF-16, ignoring case, with either slash, also doubled, and as JSON and web
addresses write other letters than a to z. How strictly depends on what the value is:

- A folder: always the whole path, with its drive. Under 3 characters after the drive it can turn up by chance (a
  runtime file holds F:\\12), so such a folder is refused: the search can't be trusted there.
- A name of 8 characters or more: anywhere, also inside a longer word.
- A name of 4 to 7 characters: as a word of its own, or "anna" would be found in "Hosanna".
- A shorter name, or an everyday word ("user" is in over a hundred files of .NET): only where it can be nothing else,
  which is Users\\NAME for an account and \\\\NAME\\share for a PC. A note says so, so that it doesn't pass silently.

A common name that .NET holds as a word of its own is a false alarm, which stops the release: louder is safer.
Not found: a short or everyday name on its own, a name in pieces or shortened (NAME~1), and a name of 4 to 7 characters
right after a letter or digit, which in a .NET file can also be the byte with a text's length. In a worktree, the main
repository's folder isn't searched for, also when the worktree lies inside it: only the worktree's own path is.
"""

from __future__ import annotations

import getpass
import json
import os
import pathlib
import re
import socket
import urllib.parse

REPOSITORY, PROFILE = "the repository folder", "the profile folder"
ACCOUNT, PC = "the account name", "the PC's name"
KINDS = (REPOSITORY, PROFILE, ACCOUNT, PC)
NAMES = (ACCOUNT, PC)

SHORTEST_FOLDER = 3  # characters after the drive
SHORTEST_NAME = 4
LONG_NAME = 8

# Words that .NET, libsodium or our own files hold for other reasons.
EVERYDAY = frozenset("""
account admin administrator agent apps build builder computer containeradministrator containeruser default defaultuser
desktop developer device docker family game gamer games gaming guest home host laptop local localhost machine main mark
microsoft office owner public release root runner server service student studio surface system tablet test tester
umbrapen user username users virtual windows work workstation
""".split())

# Capitals become small and / becomes \, in UTF-16 too. That also changes the low byte of some other letters, but in the
# same way in a file and in what is sought.
_FOLD = bytes.maketrans(b"ABCDEFGHIJKLMNOPQRSTUVWXYZ/", b"abcdefghijklmnopqrstuvwxyz\\")
_CODINGS = ("utf-8", "utf-16-le")


def values(root: pathlib.Path) -> dict[str, set[str]]:
    """The real values of this PC, by kind. A kind that Windows doesn't tell is empty, and Search refuses that."""
    home = pathlib.Path.home()
    names = {os.environ.get(name, "") for name in ("USERNAME", "USER", "LOGNAME")} | {home.name}
    try:
        names.add(getpass.getuser())
    except (ImportError, KeyError, OSError):
        pass  # The names above are enough, and none at all is refused.
    pcs = {os.environ.get("COMPUTERNAME", ""), socket.gethostname().split(".")[0]}
    found = {REPOSITORY: {str(root), str(root.resolve())}, PROFILE: {str(home)}, ACCOUNT: names, PC: pcs}
    return {kind: {value.strip() for value in some if value.strip()} for kind, some in found.items()}


def _spellings(text: str, coding: str) -> list[bytes]:
    plain = {text, text.lower(), text.upper()}
    spelled = plain | {json.dumps(t)[1:-1] for t in plain} | {urllib.parse.quote(t) for t in plain}
    return sorted({t.encode(coding, "surrogatepass").translate(_FOLD) for t in spelled}, key=len, reverse=True)


class _Sought:
    """One text in one coding. The parts are joined by slashes."""

    def __init__(self, parts: list[str], coding: str, before: str = "", after: str = "", drive: str = "") -> None:
        zero = b"\0" if coding == "utf-16-le" else b""
        slash = rb"(?:\\" + zero.replace(b"\0", rb"\x00") + rb")+"
        wide = zero.replace(b"\0", rb"\x00")
        spelled = [_spellings(part, coding) for part in parts]
        # The quick look: without the longest part there is nothing to find.
        self._first = max(spelled, key=lambda some: len(some[-1]))
        pattern = slash.join(b"(?:" + b"|".join(map(re.escape, some)) + b")" for some in spelled)
        if drive:
            letter = drive[0].lower().encode()
            # C:\ and also /c/, as Git Bash writes it.
            pattern = b"(?:" + letter + wide + b":" + wide + rb"|\\" + wide + letter + wide + b")" + slash + pattern
        if before == "word":
            pattern = b"(?<![a-z0-9]" + wide + b")" + pattern
        elif before == "share":
            pattern = b"(?<!:" + wide + rb")(?:\\" + wide + b"){2,}" + pattern
        if after == "word":
            pattern += b"(?![a-z0-9]" + wide + b")"
        elif after == "share":
            pattern += slash + b"(?:[a-z0-9$._-]" + wide + b"){2}"
        self._pattern = re.compile(pattern)

    def is_in(self, folded: bytes) -> bool:
        return any(text in folded for text in self._first) and self._pattern.search(folded) is not None


class Search:
    """Looks for the values in a file. `problems` says why the search can't be trusted, `notes` what it does less of."""

    def __init__(self, sought: dict[str, set[str]]) -> None:
        self.problems: list[str] = []
        self.notes: list[str] = []
        self._sought: list[tuple[str, _Sought]] = []
        self._names = {value.casefold() for kind in NAMES for value in sought.get(kind, ())}
        samples: list[tuple[str, str]] = []
        for kind in KINDS:
            if not sought.get(kind):
                self._add(self.problems, f"{kind} of this PC is unknown, so the release can't be searched for it")
            for value in sorted(sought.get(kind, ())):
                samples.append((kind, self._folder(kind, value) if kind in (REPOSITORY, PROFILE)
                                else self._name(kind, value)))
        # The control: each value is found in a made-up text, or not finding it in a release would mean nothing.
        for kind, sample in samples:
            for text in (sample, sample.replace("\\", "/"), sample.replace("\\", "\\\\")):
                if sample and not all(kind in self.kinds_in(b"\0\0" + text.encode(coding, "surrogatepass") + b"\0\0")
                                      for coding in _CODINGS):
                    self._add(self.problems, f"the search misses {kind} in a made-up text")

    @staticmethod
    def _add(some: list[str], line: str) -> None:
        if line not in some:
            some.append(line)

    def _seek(self, kind: str, parts: list[str], **around: str) -> None:
        self._sought += [(kind, _Sought(parts, coding, **around)) for coding in _CODINGS]

    def _folder(self, kind: str, value: str) -> str:
        parts = [part for part in re.split(r"[\\/]+", value) if part]
        drive = parts.pop(0) if parts and re.fullmatch("[A-Za-z]:", parts[0]) else ""
        if sum(map(len, parts)) < SHORTEST_FOLDER:
            self._add(self.problems, f"the path of {kind} is too short to search for:"
                                     " build in a folder with a longer one")
            return ""
        self._seek(kind, parts, drive=drive, after="" if len(parts[-1]) >= LONG_NAME else "word")
        return "\\".join([drive, *parts]) + "\\x"

    def _name(self, kind: str, value: str) -> str:
        if len(value) >= SHORTEST_NAME and value.lower() not in EVERYDAY:
            around = "" if len(value) >= LONG_NAME else "word"
            self._seek(kind, [value], before=around, after=around)
            return value
        self._add(self.notes, f"{kind} is short or an everyday word: searched only as part of a path")
        if kind == ACCOUNT:
            self._seek(kind, ["Users", value], after="word")
            return "C:\\Users\\" + value + "\\x"
        self._seek(kind, [value], before="share", after="share")
        return "\\\\" + value + "\\made-up"

    def may_show(self, file: str) -> bool:
        """Whether a file's name can be printed: no name of this PC anywhere in it, however short or common."""
        if any(name in file.casefold() for name in self._names):
            return False
        return not self.kinds_in(file.encode("utf-8", "surrogatepass"))

    def kinds_in(self, content: bytes) -> list[str]:
        folded = content.translate(_FOLD)
        found = {kind for kind, sought in self._sought if sought.is_in(folded)}
        return [kind for kind in KINDS if kind in found]
