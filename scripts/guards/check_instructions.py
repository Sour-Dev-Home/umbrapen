"""Commit guard: the instructions to the agents name only files and folders that this repository has.

Usage: check_instructions.py  (from the repository root; it finds the files itself)

Read: every AGENTS.md and CLAUDE.md, docs/agents/*.md and .claude/agents/*.md. A name is a relative link, or a word with a
slash or a known ending between backticks. git must track it, as written:

- from the file's own folder or the repository's root (a link: from the file's folder only);
- a name without a slash: anywhere;
- in an AGENTS.md or CLAUDE.md: anywhere below its folder;
- below a folder that the same file names (`noise/session.json` beside `docs/protocol/vectors/`).

Also reported: an absolute link, a code fence that doesn't close, an odd number of backticks in a paragraph (a name
behind it could be missed) and an instruction file that is a link.

Not looked at: what git ignores, `~/...`, `/...`, `origin/...`, drive letters, and patterns with * or <...>.
"""

from __future__ import annotations

import pathlib
import posixpath
import re
import subprocess
import sys

DOCUMENTS = re.compile(r"(.*/)?(AGENTS|CLAUDE)\.md|docs/agents/[^/]+\.md|\.claude/agents/[^/]+\.md")

# (file, name) -> why the name is right although git doesn't track it. An entry that isn't needed any more fails.
KNOWN: dict[tuple[str, str], str] = {
    ("docs/agents/brief.md", "docs/agents/workflow.md"): "a file of metaphor-accessibility, credited",
    ("agent/AGENTS.md", "LICENSE.txt"): "a file of the installed .NET",
    ("agent/AGENTS.md", "ThirdPartyNotices.txt"): "a file of the installed .NET",
    ("swift/AGENTS.md", "Sources/Crypto/Message Authentication Codes/HMAC/HMAC.swift"): "a file of swift-crypto",
    ("swift/AGENTS.md", "HKDF.swift"): "a file of swift-crypto",
    ("swift/AGENTS.md", "ChaChaPoly_boring.swift"): "a file of swift-crypto",
    ("docs/agents/code-design.md", "raw-sources/windows-synthetic-pointer-api.md"): "a code comment as an example",
}

ENDINGS = (
    "cs|csproj|css|dll|exe|html|js|json|jsonc|lock|md|mjs|msix|props|ps1|py|resolved|sh|slnx|swift|targets|toml|ts|tsx|"
    "txt|xml|yaml|yml"
)
FILE_NAME = re.compile(rf"[^/]*\.({ENDINGS})")
NOT_A_NAME = re.compile(r"[*<>$\\{}|=?]|\.\.\.|://|^[~/-]|^[A-Za-z]:|^origin/")
FENCE = re.compile(r"[ \t]*(`{3,}|~{3,})(.*)")
SPAN = re.compile(r"`((?:[^`\n]|\n(?![ \t]*\n))+)`")  # may wrap, but not across a blank line
# Neither pattern looks for a closing bracket: that took seconds on a long line of openings.
LINK = re.compile(r"\]\(\s*([^)\s]+)")
REFERENCE = re.compile(r"^[ \t]{0,3}\[(?!\^)[^\]\n]+\]:[ \t]*(<[^>\n]*>|\S+)", re.MULTILINE)


def git(root: pathlib.Path, *args: str, stdin: str = "") -> str:
    done = subprocess.run(["git", "-c", "core.quotePath=false", "-c", "core.excludesFile=", *args], cwd=root,
                          input=stdin.encode("utf-8"), capture_output=True, check=False)
    if done.returncode not in (0, 1) or (done.returncode == 1 and args[0] != "check-ignore"):
        # Not what git said: that can hold the local path.
        raise RuntimeError(f"git {args[0]} failed")
    return done.stdout.decode("utf-8")


def clean(word: str) -> str:
    """The name in a word: without the punctuation around it, a line number or an anchor."""
    word = word.lstrip("(\"'[").rstrip(")\"'],.;:")
    return re.sub(r"(#|:\d).*$", "", word)


def words(span: str) -> list[tuple[int, str]]:
    """The words of a backtick span with their places. A path with spaces in it is one word."""
    found = [(match.start(), match[0]) for match in re.finditer(r"\S+", span)]
    if len(found) > 1 and "/" in found[0][1] and FILE_NAME.fullmatch(found[-1][1].rsplit("/", 1)[-1]):
        if not any(word.startswith("-") for _, word in found):
            return [(0, " ".join(word for _, word in found))]
    return found


def split_fences(text: str) -> tuple[str, list[tuple[int, str]], int]:
    """The text with its code blocks blanked, their words with line numbers, and the line of a block left open (or 0)."""
    prose: list[str] = []
    code: list[tuple[int, str]] = []
    fence, opened = "", 0
    for number, line in enumerate(text.split("\n"), 1):
        mark = FENCE.match(line)
        if not fence and mark and not (mark[1][0] == "`" and "`" in mark[2]):
            fence, opened = mark[1], number
        elif not fence:
            prose.append(line)
            continue
        elif mark and mark[1].startswith(fence) and not mark[2].strip():
            fence, opened = "", 0
        else:
            code += [(number, word) for word in line.split()]
        prose.append("")
    return "\n".join(prose), code, opened


def odd_paragraphs(prose: str) -> list[int]:
    """The first line of every paragraph with an odd number of backticks."""
    odd: list[int] = []
    first, count = 0, 0
    for number, line in enumerate([*prose.split("\n"), ""], 1):
        if line.strip():
            first = first or number
            count += line.count("`")
            continue
        if count % 2:
            odd.append(first)
        first, count = 0, 0
    return odd


def names(text: str) -> tuple[list[tuple[int, str, bool]], list[tuple[int, str]]]:
    """Every name in a document, as (line, name, whether it is a link), and what keeps it from being read."""
    found: list[tuple[int, str, bool]] = []
    prose, code, opened = split_fences(text)
    broken = [(line, "an odd number of backticks in this paragraph") for line in odd_paragraphs(prose)]
    if opened:
        broken.append((opened, "a code fence that doesn't close"))

    def line_at(place: int) -> int:
        return prose.count("\n", 0, place) + 1

    def add(line: int, word: str) -> None:
        name = clean(word)
        if NOT_A_NAME.search(name) or not any(c.isalnum() for c in name):
            return
        if "/" in name or FILE_NAME.fullmatch(name):
            found.append((line, name, False))

    def blank(match: re.Match[str]) -> str:
        return re.sub(r"[^\n]", " ", match[0])

    for line, word in code:
        add(line, word)
    for span in SPAN.finditer(prose):
        for place, word in words(span[1]):
            add(line_at(span.start(1) + place), word)
    rest = SPAN.sub(blank, prose)
    for link in [*LINK.finditer(rest), *REFERENCE.finditer(rest)]:
        target = link[1].strip("<>").split("#")[0]
        # Two letters or more before the colon: one is a drive.
        if target and not re.match(r"[A-Za-z][A-Za-z0-9+.-]+:", target):
            found.append((line_at(link.start(1)), target, True))
    return sorted(found, key=lambda name: name[0]), broken


def problems(root: pathlib.Path, known: dict[tuple[str, str], str]) -> list[str]:
    entries = [entry.split("\t", 1) for entry in git(root, "ls-files", "-s", "-z").split("\0") if entry]
    files = [name for _, name in entries]
    links = {name for mode, name in entries if mode.startswith("120000 ")}
    tracked = set(files)
    for name in files:
        while "/" in name:
            name = name.rsplit("/", 1)[0]
            tracked.add(name)
    bare = {name.rsplit("/", 1)[-1] for name in tracked}
    new = git(root, "ls-files", "-z", "--others", "--exclude-standard").split("\0")
    documents = sorted(name for name in {*files, *new} if DOCUMENTS.fullmatch(name)
                       and (name in links or (root / name).is_symlink() or (root / name).is_file()))
    if not documents:
        return ["check_instructions.py: no files to check"]

    missing: list[tuple[str, int, str, list[str]]] = []
    bad: list[str] = []
    for document in documents:
        home = posixpath.dirname(document)
        if document in links or (root / document).is_symlink():
            bad.append(f"{document}:1: a link, not a file")
            continue
        found, broken = names((root / document).read_text(encoding="utf-8-sig", errors="replace"))
        bad += [f"{document}:{line}: {what}" for line, what in broken]

        def places(name: str, link: bool) -> list[str]:
            starts = [home] if link else [home, ""]
            return [posixpath.normpath(posixpath.join(start, name)) for start in starts]

        folders = {place for _, name, link in found for place in places(name, link)
                   if place in tracked and place not in files and place != "."}
        below = home and posixpath.basename(document) in ("AGENTS.md", "CLAUDE.md")
        for line, name, link in found:
            if link and re.match(r"/|[A-Za-z]:", name):
                missing.append((document, line, name, []))
                continue
            at = places(name, link)
            if any(place in tracked or place == "." for place in at):
                continue
            if not link:
                short = posixpath.normpath(name)
                if "/" not in short and short in bare:
                    continue
                if below and any(path.startswith(home + "/") and path.endswith("/" + short) for path in tracked):
                    continue
                if any(posixpath.join(folder, short) in tracked for folder in folders):
                    continue
            # As a folder too, so that `audit/` matches the ignored folder also where it doesn't exist.
            tail = "/" if name.endswith("/") else ""
            # "./", or git would read a name such as `:(bad)a/x` as a command of its own.
            missing.append((document, line, name, [f"./{place}{tail}" for place in at if not place.startswith("..")]))

    asked = "".join(place + "\0" for *_, at in missing for place in at)
    ignored = set(git(root, "check-ignore", "-z", "--stdin", stdin=asked).split("\0")) if asked else set()

    used: set[tuple[str, str]] = set()
    for document, line, name, at in missing:
        if ignored.intersection(at):
            continue
        if (document, name) in known:
            used.add((document, name))
        else:
            bad.append(f"{document}:{line}: {name}")
    bad += [f"check_instructions.py: the entry for {name} in {document} isn't needed any more"
            for document, name in known if (document, name) not in used]
    return bad


def main() -> int:
    try:
        bad = problems(pathlib.Path.cwd(), KNOWN)
    except RuntimeError as error:
        bad = [f"check_instructions.py: {error}"]
    for problem in bad:
        print(problem)
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
