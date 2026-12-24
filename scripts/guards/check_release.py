"""Release guard: a released Umbrapen holds no mirroring yet, so no `/mirror` and no capture (ADR 0016, step 4), and no
record of lost strokes.

Usage: check_release.py [DEBUG_DIR RELEASE_DIR]  (the defaults are the app's build folders)

Searches the built Umbrapen*.dll files. The Debug build is the control (AGENTS.md, rule 2): each mark must be found
there, or a zero hit in the release would mean nothing.
"""

from __future__ import annotations

import pathlib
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
    "the crash report flag": b"LeaveOutHeap\0",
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
    "the watch for lost strokes": b"StrokeWatch\0",
    "the reasons of lost strokes": b"StrokeLoss\0",
    "the lost part of a stroke": b"LostPart\0",
    "the lost strokes' line": b"StrokeLine\0",
    "the lost strokes' queue": b"StrokeLog\0",
    "the lost strokes' file": b"StrokeFile\0",
}


def found_in(folder: pathlib.Path) -> set[str]:
    contents = [dll.read_bytes() for dll in sorted(folder.glob("Umbrapen*.dll"))]
    return {name for name, mark in MARKS.items() if any(mark in content for content in contents)}


def check(debug: pathlib.Path, release: pathlib.Path) -> list[str]:
    for folder in (debug, release):
        if not (folder / "Umbrapen.dll").is_file():
            return [f"{folder.parent.name} build: no Umbrapen.dll. Build the app first"]
    in_debug, in_release = found_in(debug), found_in(release)
    problems = [f"the search misses {name} in the Debug build" for name in MARKS if name not in in_debug]
    return problems + [f"the release holds {name}" for name in MARKS if name in in_release]


def main(argv: list[str]) -> int:
    debug, release = map(pathlib.Path, argv) if argv else (APP_BIN / "Debug" / FRAMEWORK,
                                                           APP_BIN / "Release" / FRAMEWORK)
    problems = check(debug, release)
    for problem in problems:
        print(problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
