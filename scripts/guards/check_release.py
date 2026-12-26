"""Release guard: a released Umbrapen holds no mirroring yet, so no `/mirror` and no capture (ADR 0016, step 4), and no
file of `--log-lost-strokes`. The event log, which is in a release, uses the watch for lost strokes too. It also holds
no delay table, never names the Camera app and holds no path of the PC that built it, and it must ask for the crash
report flag (docs/release-listener-plan.md, steps 1, 3, 4 and 6).

Usage: check_release.py [DEBUG_DIR RELEASE_DIR]  (the defaults are the app's build folders)

Searches the built Umbrapen*.dll files, and for paths the Umbrapen*.pdb files too. The Debug build is the control
(AGENTS.md, rule 2): each mark must be found there, or a zero hit in the release would mean nothing. It can't see
whether the Debug build is older than the sources of the release, so build both from the same sources, as check.sh does.

What the path search doesn't see in a .pdb: the names of the source files, which are stored in pieces, and anything
compressed. It does see the list that SourceLink writes, which the compiler's PathMap doesn't reach. A Debug build
has that list only in a clone that knows its GitHub address; without it the control fails.
"""

from __future__ import annotations

import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
APP_BIN = ROOT / "agent" / "src" / "App" / "bin"
FRAMEWORK = "net10.0-windows"

# Text in the code is UTF-16 in a .NET assembly, names of types and members are UTF-8.
MARKS = {
    "the /mirror path": "/mirror".encode("utf-16-le"),
    "the start option": "--mirror-test".encode("utf-16-le"),
    "the picture connection": b"MirrorSocket\0",
    "the made-up pictures": b"MadeUpPictures\0",
    "the server's offer": b"EnableMirroring\0",
    # The types. A name may be stored as the tail of a longer one, so nothing is asked of what comes before it.
    # Not "Mirroring" itself: the offer's field of that name is in every build.
    "the mirroring": b"MayMakePicture\0",
    "the picture source": b"IPictureSource\0",
    "mirroring's times": b"MirrorTimings\0",
    "mirroring's stages": b"MirrorStage\0",
    "the option's reader": b"MirrorOption\0",
    "the question's page": b"MirrorQuestionPage\0",
    "the question's state": b"AskToMirror\0",
    "the sign": b"MirrorSign\0",
    "the look at the sign": b"SignWindow\0",
    "what Windows says about the sign": b"SignFacts\0",
    "the look at the monitor": b"MainMonitor\0",
    "the pen's reach": b"PenReach\0",
    "the agreement": b"MirrorScope\0",
    "the monitor's place": b"MonitorPlace\0",
    "the lost picture": b"PictureLoss\0",
    "the whole monitor's picture": b"BackdropNeed\0",
    # The capture of the real screen (step 4).
    "the start option for the screen": "--mirror-screen".encode("utf-16-le"),
    "the screen's pictures": b"ScreenPictures\0",
    "the screen's JPEG": b"PictureJpeg\0",
    "the capture": b"ScreenCapture\0",
    "the calls that capture": b"DuplicatedMonitor\0",
    "the call that starts a capture": b"DuplicateOutput\0",
    "the call that takes a picture": b"AcquireNextFrame\0",
    "the graphics card": b"GraphicsDevice\0",
    "the graphics card's own call": b"D3D11CreateDevice\0",
    "the picture made smaller": b"PictureShrinker\0",
    # The record of lost strokes.
    "the start option for lost strokes": "--log-lost-strokes".encode("utf-16-le"),
    "the lost strokes' file name": "umbrapen-lost-strokes.log".encode("utf-16-le"),
    "the lost strokes' line": b"StrokeLine\0",
    "the lost strokes' queue": b"StrokeLog\0",
    "the lost strokes' file": b"StrokeFile\0",
    # The delay table: a release measures nothing.
    "the delay table's model": b"DelayModel\0",
    "the delay table's files": b"DelayFiles\0",
    "the delay table's notes": b"DelayNotes\0",
    "the delay table's rows": b"DelayRow\0",
    "the delay table's cells": b"DelayCells\0",
    "the delay table": b"DelayTable\0",
    "the delay table's page": b"MeasurementsPage\0",
    # A key in a page's resources, which isn't ended by a zero.
    "the delay table's measures": b"DelayTimeColumn",
}


# Words that no release may say. A page keeps its words as UTF-8 and code as UTF-16, so both are searched.
WORDS = {"the Camera app named": "Camera app"}

# What a release must hold: the DLL that has it, and the mark. In the program's own DLL the name is there only when
# something calls it.
REQUIRED = {
    "the crash report flag": ("Umbrapen.Platform.dll", b"LeaveOutHeap\0"),
    "the call for the crash report flag": ("Umbrapen.dll", b"LeaveOutHeap\0"),
}

# A path of a PC, such as where the compiler says the .pdb lay. Under a user's folder it names the account. With either
# slash, doubled as JSON writes it, or a network share. A drive letter after a letter and before // is a web address.
_PART = rb"[^\x00-\x1f\\/:*?\"<>|]"
_SEP = rb"[\\/]+"
_FILE = rb"\.(?:pdb|cs|xaml|dll|exe|json)"
# In UTF-16 any character beside the ones above, also of a script whose high byte isn't zero.
_WIDE = rb"(?:[^\x00-\x1f\\/:*?\"<>|]\x00|[\x00-\xff][\x01-\xff])"
_WIDE_SEP = rb"(?:[\\/]\x00)+"
_WIDE_FILE = rb"\.\x00(?:p\x00d\x00b|c\x00s|x\x00a\x00m\x00l|d\x00l\x00l|e\x00x\x00e|j\x00s\x00o\x00n)\x00"
_SHARE = rb"[A-Za-z0-9._$-]+"
_WIDE_SHARE = rb"(?:[A-Za-z0-9._$-]\x00)+"
PATHS = (
    re.compile(rb"(?:(?<![A-Za-z])[A-Za-z]:|[A-Za-z]:(?!//))" + _SEP
               + rb"(?:(?:" + _PART + rb"+" + _SEP + rb")+(?:" + _PART + rb"|\*)|" + _PART + rb"+" + _FILE + rb")"),
    re.compile(rb"(?:(?<![A-Za-z]\x00)[A-Za-z]\x00:\x00|[A-Za-z]\x00:\x00(?!/\x00/\x00))" + _WIDE_SEP
               + rb"(?:(?:" + _WIDE + rb"+" + _WIDE_SEP + rb")+(?:" + _WIDE + rb"|\*\x00)|" + _WIDE + rb"+"
               + _WIDE_FILE + rb")"),
    re.compile(rb"(?<![\\A-Za-z0-9._])\\{2,}" + _SHARE + rb"\\+" + _SHARE + rb"\\+" + _PART),
    re.compile(rb"(?<!\\\x00)(?:\\\x00){2,}" + _WIDE_SHARE + rb"(?:\\\x00)+" + _WIDE_SHARE + rb"(?:\\\x00)+" + _WIDE),
)


def contents_of(folder: pathlib.Path, pattern: str = "Umbrapen*.dll") -> dict[str, bytes]:
    return {file.name: file.read_bytes() for file in sorted(folder.glob(pattern))}


def found_in(contents: dict[str, bytes]) -> set[str]:
    sought = {name: (mark,) for name, mark in MARKS.items()}
    sought |= {name: (words.encode("utf-8"), words.encode("utf-16-le")) for name, words in WORDS.items()}
    return {name for name, marks in sought.items() if any(m in c for m in marks for c in contents.values())}


def with_a_path(contents: dict[str, bytes]) -> list[str]:
    return [dll for dll, content in contents.items() if any(path.search(content) for path in PATHS)]


def check(debug: pathlib.Path, release: pathlib.Path) -> list[str]:
    for folder in (debug, release):
        if not (folder / "Umbrapen.dll").is_file():
            return [f"{folder.parent.name} build: no Umbrapen.dll. Build the app first"]
    of_debug, of_release = contents_of(debug), contents_of(release)
    in_debug, in_release = found_in(of_debug), found_in(of_release)
    forbidden = [*MARKS, *WORDS]
    problems = [f"the search misses {name} in the Debug build" for name in forbidden if name not in in_debug]
    problems += [f"the release has no {dll}" for dll in sorted(of_debug.keys() - of_release.keys())]
    # Where the files may hold a path: the DLLs, and the .pdb files, which the compiler writes beside them.
    paths_debug = of_debug | contents_of(debug, "Umbrapen*.pdb")
    paths_release = of_release | contents_of(release, "Umbrapen*.pdb")
    problems += [f"the Debug build has no {file}" for file in sorted(paths_release.keys() - paths_debug.keys())]
    # Each Debug file holds its own path, so a miss in one of them means the search doesn't see that file.
    seen = with_a_path(paths_debug)
    problems += [f"the search misses a path of the building PC in {file} of the Debug build"
                 for file in paths_debug if file not in seen]
    for name, (dll, mark) in REQUIRED.items():
        if mark not in of_debug.get(dll, b""):
            problems.append(f"the search misses {name} in the Debug build")
        if mark not in of_release.get(dll, b""):
            problems.append(f"the release misses {name}")
    problems += [f"the release holds {name}" for name in forbidden if name in in_release]
    # The path itself isn't printed: it can name the account.
    return problems + [f"the release holds a path of the building PC, in {file}"
                       for file in with_a_path(paths_release)]


def main(argv: list[str]) -> int:
    debug, release = map(pathlib.Path, argv) if argv else (APP_BIN / "Debug" / FRAMEWORK,
                                                           APP_BIN / "Release" / FRAMEWORK)
    problems = check(debug, release)
    for problem in problems:
        print(problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
