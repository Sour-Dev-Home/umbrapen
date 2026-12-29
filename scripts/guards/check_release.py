"""Release guard: a released Umbrapen starts mirroring from its window and the tray, and only with all that belongs to it:
the question, the sign, the look at the sign, the flag for crash reports and the call that keeps windows out of captures.
What starts it is in the program's own DLL and nowhere else. It has no start option for it. The way that the pictures take,
`/mirror`, is in the listener's DLL and nowhere else, and must be there. The one way to capture the screen is in one DLL,
and every other way whose name is in OTHER_CAPTURES is refused (ADR 0016; docs/release-listener-plan.md, steps 14 to 16, and
part 4, checks 9 and 10). It holds
no file of `--log-lost-strokes`. The event log, which is in a release, uses the watch for lost strokes too. It also holds
no delay table, no page for Safari and no code as a web address, never names Safari, the test page or the Camera app, and
holds no path of the PC that built it. It must ask for the crash report flag, and hold the pen's listener and the code
for the app (docs/release-listener-plan.md, steps 1, 3, 4, 6, 7 and 9).

Usage: check_release.py [DEBUG_DIR RELEASE_DIR [--list FILE]]  (the defaults are the app's build folders)

With --list, a release that passes is written down: each file's name and the SHA-256 of the bytes that were searched. The
package is compared with that list (check_package.py), so a file that changes after this search is noticed.

Searches every file of the release folder, which may be a self-contained one, with .NET and other files of others:
- Ours (Umbrapen*): no mark of the list below, and nothing that looks like a path of any PC. Umbrapen.exe is the SDK's
  apphost with another name, so it may hold the path where Microsoft built that, if an apphost here has the same text.
  A part of mirroring only in the DLLs that ONLY_IN names, and no other way to capture a screen (OTHER_CAPTURES).
  A project of ours with another name is refused, by the program's list of what it was built from (deps.json).
- All files, also of others: no value of this PC (building_pc.py). Theirs hold paths of the PCs that built them.
- No .pdb, by name or by how it starts. One packed into a DLL of others is unpacked and searched, in ours it is refused.
- A link, and a file of a kind that isn't listed as readable, such as an archive, is refused.

The Debug build is the control (AGENTS.md, rule 2): each mark, a path and this repository's folder must be found there,
and a .pdb beside each of our DLLs, or a zero hit in the release would mean nothing. So run it on the PC and in the
folder that built both. It can't see whether the Debug build is older than the sources of the release, so build both
from the same sources, as check.sh does.

OTHER_CAPTURES has no control there, because a development build has none either: the tests have a made-up DLL with each.

What it doesn't see: who calls what, beyond a name in a DLL. So a second place, or a helper with a new name, could open the
monitor for the program. The tests that a Release build runs look into the code for that:
App.Tests/Capture/NobodyCapturesTests.cs for the one place that opens the monitor and makes its pictures, the one that turns
mirroring on and the one that hands the pictures to a connection, and Session.Tests/Sessions/NotTurnedOnTests.cs for the
server's own DLL, which never does. Nor who gets an answer at `/mirror`, and when: Network.Tests/MirrorSocketTests.Path.cs.
Nor a call by its place in a table, as our own are made, when no name or GUID here goes with it; a GUID written as numbers;
an import by its number; a window message such as the one that asks a window to print itself; Print Screen with the
clipboard; a file of ours that is no project in deps.json; something compressed or encrypted inside a DLL other than a .pdb or a bundle, such as the text in a
PNG; a packed .pdb that is damaged where it starts, which looks like the mark alone; source file names in a packed .pdb,
which are stored in pieces; and what building_pc.py names, such as the main repository's folder in a worktree.

It prints no value, no path and no text of an error, because a public log may hold its output. For a name of this PC or
the profile folder in files of others it doesn't say which files or how many: .NET's files are public, and the list of
those that hold a word tells the word. To find them, on your own PC only and never in a log, run in scripts/guards:
    python -c "import check_release as c; print(c.files_with_a_name())"
"""

from __future__ import annotations

import hashlib
import json
import os
import pathlib
import re
import shutil
import sys
import zlib

import building_pc

HERE = pathlib.Path(__file__).absolute()
ROOT = HERE.resolve().parents[2]
APP_BIN = ROOT / "agent" / "src" / "App" / "bin"
FRAMEWORK = "net10.0-windows"

# Text in the code is UTF-16 in a .NET assembly, names of types and members are UTF-8.
MARKS = {
    "the start option": "--mirror-test".encode("utf-16-le"),
    "the made-up pictures": b"MadeUpPictures\0",
    # The types. A name may be stored as the tail of a longer one, so nothing is asked of what comes before it.
    # Not "Mirroring" itself: the offer's field of that name is in every build.
    "mirroring's times": b"MirrorTimings\0",
    "mirroring's stages": b"MirrorStage\0",
    "mirroring's figures of a picture": b"PictureFacts\0",
    "the share of changed tiles": b"PictureTiles\0",
    "the figures of changed tiles": b"TileFigures\0",
    "why there was no picture": b"MirrorSkip\0",
    "the option's reader": b"MirrorOption\0",
    "the start option for the screen": "--mirror-screen".encode("utf-16-le"),
    "a picture's size for the figures": b"SentPicture\0",
    "the figures of what was sent": b"SentFigures\0",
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
    # The page for Safari: a release has no code that could serve it (threat 14).
    "the page's files": b"PageFiles\0",
    "the page's answers": b"PageAnswers\0",
    "the page's name": "/index.html".encode("utf-16-le"),
    "the page's kind": "text/html".encode("utf-16-le"),
    # A release shows AppCode, which no camera app can open.
    "the code as a web address": b"PairingLink\0",
}

PROGRAM_DLL = "Umbrapen.dll"
CORE, NETWORK, PLATFORM, SESSION = (f"Umbrapen.{part}.dll" for part in ("Core", "Network", "Platform", "Session"))

# The path of the pictures, whole, as our DLLs hold it: a text in code has its length in bytes before it, and one byte after
# it that counts too; a constant has no such byte. So "/mirror2" is another text. The control is the Debug build.
MIRROR_PATH = "/mirror"
WHOLE_MIRROR_PATH = b"\x0f" + MIRROR_PATH.encode("utf-16-le") + b"\0"
CONSTANT_MIRROR_PATH = b"\x0e" + MIRROR_PATH.encode("utf-16-le")

# The parts of mirroring that a release holds: the name, and the DLLs that may have it, where a development build must have
# it as the control. The name of a method is in another DLL than its own only when something there calls it. As the name of
# a type or method, or as a text.
ONLY_IN: dict[str, tuple[str, tuple[str, ...]]] = {
    # What starts it: the server's own DLL has it, and the program calls it. That one place does is NobodyCapturesTests.cs's
    # to say.
    "the call that turns mirroring on": ("EnableMirroring", (SESSION, PROGRAM_DLL)),
    "the call that opens the question": ("AskToMirror", (SESSION, PROGRAM_DLL)),
    "the call that answers the question": ("AnswerMirroring", (SESSION, PROGRAM_DLL)),
    "the wiring that turns it on": ("TurnOnMirroring", (PROGRAM_DLL,)),
    "the wiring that offers the screen": ("OfferTheScreen", (PROGRAM_DLL,)),
    "whether the window and the tray offer it": ("OffersMirroring", (PROGRAM_DLL,)),
    "the question's page": ("MirrorQuestionPage", (PROGRAM_DLL,)),
    "the sign": ("MirrorSign", (PROGRAM_DLL,)),
    "the look at the sign": ("SignWindow", (PROGRAM_DLL,)),
    "what Windows says about the sign": ("SignFacts", (PROGRAM_DLL,)),
    "the sign's place": ("SignPlace", (PROGRAM_DLL,)),
    "the sign's file": ("SignFile", (PROGRAM_DLL,)),
    "the pen's reach": ("PenReach", (PROGRAM_DLL,)),
    # Reading the screen. The program names only what opens the monitor, never the calls behind it.
    "the monitor that is captured": ("DuplicatedMonitor", (PLATFORM, PROGRAM_DLL)),
    "the call that starts a capture": ("DuplicateOutput", (PLATFORM,)),
    # IDXGIOutput1, dxgi1_2.h, line 2312 of the Windows SDK 10.0.26100.0.
    "the interface that starts a capture": ("00cddea8-939b-4b83-a340-a685226666cc", (PLATFORM,)),
    "the call that takes a picture": ("AcquireNextFrame", (PLATFORM,)),
    # Places of changes, without any content. They choose which parts are read, and stay in that DLL.
    "the call that lists what changed": ("GetFrameDirtyRects", (PLATFORM,)),
    "the call that lists what moved": ("GetFrameMoveRects", (PLATFORM,)),
    "an area that changed": ("DesktopRect", (PLATFORM,)),
    "an area that moved": ("DesktopMove", (PLATFORM,)),
    "the call that lists the graphics cards": ("CreateDXGIFactory1", (PLATFORM,)),
    "the graphics card": ("GraphicsDevice", (PLATFORM,)),
    "the graphics card's own call": ("D3D11CreateDevice", (PLATFORM,)),
    "the look at the monitor": ("MainMonitor", (PLATFORM, PROGRAM_DLL)),
    "the capture": ("ScreenCapture", (PLATFORM, PROGRAM_DLL)),
    # The pictures.
    "the screen's pictures": ("ScreenPictures", (PROGRAM_DLL,)),
    "the screen's JPEG": ("PictureJpeg", (PROGRAM_DLL,)),
    "the picture made smaller": ("PictureShrinker", (CORE, PROGRAM_DLL)),
    "which tiles changed": ("ChangedTiles", (CORE, PROGRAM_DLL)),
    "what the client still needs of a view": ("ViewTiles", (CORE, PROGRAM_DLL)),
    "the changed tiles in pieces": ("TilePieces", (CORE,)),
    "the tiles' format": ("TilesCodec", (CORE, SESSION)),
    "the tiles' canvas": ("PictureCanvas", (CORE, SESSION)),
    "the fixed sizes": ("PictureSizes", (CORE, SESSION)),
    "what writes the pictures": ("PictureWriter", (SESSION, NETWORK)),
    # The way to the iPad: the second and last path of the listener, and its connection. Who gets there and when is for the
    # tests of a release to say.
    "the pictures' path": (MIRROR_PATH, (NETWORK,)),
    "the pictures' connection": ("MirrorSocket", (NETWORK,)),
    # The agreement and the ends.
    "the mirroring": ("MayMakePicture", (SESSION, NETWORK)),
    "the picture source": ("IPictureSource", (SESSION, NETWORK, PROGRAM_DLL)),
    "the lost picture": ("PictureLoss", (SESSION, NETWORK, PLATFORM, PROGRAM_DLL)),
    "the whole monitor's picture": ("BackdropNeed", (SESSION, NETWORK, PROGRAM_DLL)),
    "the agreement": ("MirrorScope", (CORE, SESSION, NETWORK, PLATFORM, PROGRAM_DLL)),
    "the monitor's place": ("MonitorPlace", (CORE, PLATFORM, PROGRAM_DLL)),
}

# Every other way to read a screen that we know, forbidden in all our files. Found as a part of a longer name too, with
# small or capital letters. The first four are check_capture.py's. The names are in the headers of the Windows SDK
# 10.0.26100.0, but for the first, which is .NET's, and the last, which is in none of them.
OTHER_CAPTURES = {
    "CopyFromScreen": "System.Drawing.Graphics, which WinForms brings along",
    "BitBlt": "GDI, wingdi.h: copies from the screen's device context, as the next six do",
    "PrintWindow": "WinUser.h: has a window draw itself into a picture",
    "GraphicsCapture": "Windows.Graphics.Capture, with its item, session and the interface IGraphicsCaptureItemInterop",
    "StretchBlt": "GDI",
    "PlgBlt": "GDI",
    "MaskBlt": "GDI",
    "TransparentBlt": "GDI, also as GdiTransparentBlt",
    "AlphaBlend": "GDI, also as GdiAlphaBlend",
    "GetPixel": "GDI: one pixel of the screen",
    "DuplicateOutput1": "dxgi1_5.h: Desktop Duplication by its newer call",
    "80a07424-ab52-42eb-833c-0c42fd282d98": "IDXGIOutput5, dxgi1_5.h: the interface that has it",
    "GetFrontBufferData": "Direct3D 9, d3d9.h",
    "DwmRegisterThumbnail": "dwmapi.h: shows another window live in one of ours",
    "MagInitialize": "magnification.h: the Magnifier's picture of the screen",
    "GetDisplaySurfaceData": "dxgi.h, and dxgi1_2.h with a 1 at the end",
    "D3DKMTOutputDupl": "d3dkmthk.h: how several calls begin that are named after Desktop Duplication",
    # By the namespace: a class in it may be called ScreenCapture, as ours is.
    "Windows.Media.Capture": "the WinRT namespace, windows.media.capture.idl",
    "RDPSRAPI": "rdpencomapi.h: how the interfaces of Windows Desktop Sharing begin",
    "DwmGetDxSharedSurface": "without a source",
}

# Words that no release may say. A page keeps its words as UTF-8 and code as UTF-16, so both are searched.
WORDS = {
    "the Camera app named": "Camera app",
    "Safari named": "Safari",
    "the test page named": "test page",
}

# Texts that only look like a mark: the addresses that WPF makes for the two pages, and the name of a message that every
# build has. Exactly these, as texts in the code, are passed over.
LOOK_ALIKES = tuple(text.encode("utf-16-le") for text in (
    "/Umbrapen;component/mirrorquestionpage.xaml", "/Umbrapen;component/mirrorsign.xaml", "MirrorSignal"))

# What a release must hold: the DLL that has it, and the mark. In the program's own DLL the name is there only when
# something calls it.
REQUIRED = {
    "the crash report flag": ("Umbrapen.Platform.dll", b"LeaveOutHeap\0"),
    "the call for the crash report flag": ("Umbrapen.dll", b"LeaveOutHeap\0"),
    # The listener, for the pen alone, and the code that lets the app in. When it listens is for the tests of a release
    # to say (check.sh), not for a name in a file.
    "the listener": ("Umbrapen.Network.dll", b"PenListener\0"),
    "the pen's path": ("Umbrapen.Network.dll", "/pen".encode("utf-16-le")),
    "the call for the listener": ("Umbrapen.dll", b"PenListener\0"),
    "the call for the app's code": ("Umbrapen.dll", b"AppCode\0"),
    # Mirroring, and all without which it may not be offered (the plan, part 4, check 9). The flag is above.
    "the call that turns mirroring on": ("Umbrapen.dll", b"EnableMirroring\0"),
    "the pictures' path": ("Umbrapen.Network.dll", WHOLE_MIRROR_PATH),
    "the pictures' connection": ("Umbrapen.Network.dll", b"MirrorSocket\0"),
    "the window's button for mirroring": ("Umbrapen.dll", "Show my screen on it".encode("utf-16-le")),
    "the tray's entry for mirroring": ("Umbrapen.dll", "Show my screen on the iPad".encode("utf-16-le")),
    "the question's page": ("Umbrapen.dll", b"MirrorQuestionPage\0"),
    "the sign": ("Umbrapen.dll", b"MirrorSign\0"),
    "the look at the sign": ("Umbrapen.dll", b"SignWindow\0"),
    "the call that keeps windows out of captures": ("Umbrapen.dll", b"SetWindowDisplayAffinity\0"),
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
# From the start of a text to the control sign after it. PATHS are UTF-8 and UTF-16 in turn.
_END = re.compile(rb"[^\x00-\x1f]*[\x00-\x1f]")
_WIDE_END = re.compile(rb"(?:[^\x00-\x1f]\x00|[\x00-\xff][\x01-\xff])*[\x00-\x1f]\x00", re.DOTALL)


# Kinds of files whose bytes can be searched as they are, and how each starts. Anything else is refused, also what is
# compressed as a whole: look at what a new kind may hold before you add it.
_APPLE = (b"!<arch>\n", b"\xca\xfe\xba\xbe", b"\xcf\xfa\xed\xfe")
READABLE = {".dll": (b"MZ",), ".exe": (b"MZ",), ".so": (b"\x7fELF",), ".a": _APPLE, ".dylib": _APPLE}
TEXTS = (".json", ".txt")  # In UTF-8.
UNREADABLE = "a compressed or unknown kind of file"

# How a .pdb starts, whatever its name: .NET's own kind, and Windows' older one.
PDB_STARTS = (b"BSJB", b"Microsoft C/C++ ")
# A .pdb packed into a DLL: this mark, the size as 4 bytes, and the .pdb, compressed.
PACKED_PDB = b"MPDB"
# In every apphost. The 8 bytes before it are zero, or say where the files start that are packed into the program.
BUNDLE = bytes.fromhex("8b1202b96a612038727b930214d7a03213f5b9e6efae3318ee3b2dce24b36aae")

PROGRAM = "Umbrapen.exe"
HIDDEN = "(a name that isn't shown)"
# Our files, the same on every PC, so their names tell nothing about this one.
OUR_FILES = frozenset(["Umbrapen.dll", PROGRAM, "Umbrapen.deps.json", "Umbrapen.runtimeconfig.json",
                       *(f"Umbrapen.{part}.dll" for part in ("Core", "Injection", "Network", "Platform", "Session"))])
# In files of others, all of these are one finding: the profile folder ends with the account's name.
TELLING = frozenset([building_pc.PROFILE, *building_pc.NAMES])


class Once:
    """A file that is read from the disk one time, so that every rule, and the list for the package, sees the same."""

    def __init__(self, path: pathlib.Path) -> None:
        self._path = path
        self._content: bytes | None = None

    def read_bytes(self) -> bytes:
        if self._content is None:
            self._content = self._path.read_bytes()
        return self._content


def list_of(files: dict[str, Once]) -> dict[str, str]:
    """The SHA-256 of what was read, by the file's name."""
    return {file: hashlib.sha256(once.read_bytes()).hexdigest() for file, once in files.items()}


def files_in(folder: pathlib.Path) -> tuple[dict[str, pathlib.Path], list[str]]:
    """The files by their path in the folder, and the links, which nothing follows. Fails on a folder it can't read."""
    def stop(error: OSError) -> None:
        raise error

    files, links = {}, []
    is_junction = getattr(os.path, "isjunction", os.path.islink)  # Python 3.12 has it.
    for place, folders, names in os.walk(folder, onerror=stop):
        for name in sorted([*folders, *names]):
            path = pathlib.Path(place, name)
            relative = path.relative_to(folder).as_posix()
            if path.is_symlink() or is_junction(path):
                links.append(relative)
            elif name in names:
                files[relative] = path
        folders[:] = [name for name in folders if pathlib.Path(place, name).relative_to(folder).as_posix() not in links]
    return dict(sorted(files.items())), links


def is_ours(file: str) -> bool:
    return file.rpartition("/")[2].lower().startswith("umbrapen")


def is_pdb(file: str, content: bytes = b"") -> bool:
    return file.lower().endswith(".pdb") or content.startswith(PDB_STARTS)


def why_unreadable(file: str, content: bytes) -> str | None:
    kind = pathlib.PurePosixPath(file).suffix.lower()
    if kind in TEXTS:
        try:
            content.decode("utf-8")
        except UnicodeDecodeError:
            return UNREADABLE
        return UNREADABLE if b"\0" in content else None
    if not content.startswith(READABLE.get(kind, ())):
        return UNREADABLE
    place = content.find(BUNDLE)
    if place >= 0 and any(content[max(place - 8, 0):place]):
        return "other files are packed into it"
    return None


def packed_pdbs(content: bytes) -> list[bytes | None]:
    """The .pdb files packed into a DLL, and None for one that can't be unpacked."""
    found: list[bytes | None] = []
    for mark in re.finditer(PACKED_PDB, content):
        start = mark.end() + 4
        size = int.from_bytes(content[mark.end():start], "little")
        try:
            # The first bytes tell a real one from a program that only names the mark, as .NET's own reader does. The
            # table before the first byte can take about 300 bytes.
            if zlib.decompressobj(-15).decompress(content[start:start + 1024], 4) != PDB_STARTS[0]:
                continue
        except zlib.error:
            continue
        try:
            unpacked = zlib.decompressobj(-15).decompress(content[start:], size + 1)
        except zlib.error:
            unpacked = b""
        found.append(unpacked if len(unpacked) == size else None)
    return found


def sdk_apphosts() -> list[pathlib.Path]:
    """The program files of the SDK, one of which became Umbrapen.exe: of the SDK itself, its packs and NuGet's."""
    dotnet = [pathlib.Path(root) for root in [os.environ.get("DOTNET_ROOT")] if root]
    dotnet += [pathlib.Path(program).resolve().parent for program in [shutil.which("dotnet")] if program]
    packages = pathlib.Path(os.environ.get("NUGET_PACKAGES") or pathlib.Path.home() / ".nuget" / "packages")
    found = [host for root in dotnet for host in root.glob("sdk/*/AppHostTemplate/apphost.exe")]
    in_a_pack = "*/runtimes/*/native/apphost.exe"
    found += [host for root in dotnet for host in root.glob(f"packs/Microsoft.NETCore.App.Host.*/{in_a_pack}")]
    return found + list(packages.glob(f"microsoft.netcore.app.host.*/{in_a_pack}"))


def texts_with_a_path(content: bytes) -> list[bytes]:
    """Each path, up to the end of its text and with the sign that ends it."""
    found = []
    for index, path in enumerate(PATHS):
        end = _WIDE_END if index % 2 else _END
        for match in path.finditer(content):
            stop = end.match(content, match.start())
            found.append(content[match.start():stop.end() if stop else len(content)])
    return found


def without_look_alikes(content: bytes) -> bytes:
    for text in LOOK_ALIKES:
        # As long as before, so that what stood around it doesn't become a new text.
        content = content.replace(text, bytes(len(text)))
    return content


def found_in(contents: dict[str, bytes]) -> set[str]:
    contents = {file: without_look_alikes(content) for file, content in contents.items()}
    sought = {name: (mark,) for name, mark in MARKS.items()}
    sought |= {name: (words.encode("utf-8"), words.encode("utf-16-le")) for name, words in WORDS.items()}
    return {name for name, marks in sought.items() if any(m in c for m in marks for c in contents.values())}


def holds_part(content: bytes, name: str) -> bool:
    """The name of a type or method, which a zero ends, or a text, which nothing here has to end."""
    return name.encode("utf-8") + b"\0" in content or name.encode("utf-16-le") in content


def parts_problems(of_debug: dict[str, bytes], of_release: dict[str, bytes],
                   search: building_pc.Search) -> list[str]:
    """Mirroring's parts in the wrong place, or without a control, and other ways to capture."""
    problems = []
    of_debug, of_release = ({file: without_look_alikes(content) for file, content in build.items()}
                            for build in (of_debug, of_release))
    for name, (mark, allowed) in ONLY_IN.items():
        problems += [f"the search misses {name} in {dll} of the Debug build" for dll in allowed
                     if not holds_part(of_debug.get(dll, b""), mark)]
        problems += [f"the release holds {name} in {shown(file, search)}, where it doesn't belong"
                     for file, content in of_release.items() if file not in allowed and holds_part(content, mark)]
    # Any other text with the path in it, where the path itself is allowed.
    rest = of_release.get(NETWORK, b"").replace(WHOLE_MIRROR_PATH, b"\0").replace(CONSTANT_MIRROR_PATH, b"\0")
    if MIRROR_PATH.encode("utf-16-le") in rest:
        problems.append(f"the release holds more than the pictures' path in {NETWORK}")
    for file, content in of_release.items():
        content = content.lower()
        problems += [f"the release holds another way to capture a screen, in {shown(file, search)}: {way}"
                     for way in OTHER_CAPTURES
                     if any(way.lower().encode(coding) in content for coding in ("utf-8", "utf-16-le"))]
    return problems


def projects_with_another_name(deps: bytes, search: building_pc.Search) -> list[str]:
    """What was built from our sources and would be searched as a file of others."""
    names = [library.split("/")[0] for library, about in json.loads(deps).get("libraries", {}).items()
             if about.get("type") == "project"]
    return [f"the release holds a project of ours that isn't named Umbrapen: {shown(name, search)}"
            for name in names if not is_ours(name)]


def with_a_path(contents: dict[str, bytes]) -> list[str]:
    return [dll for dll, content in contents.items() if any(path.search(content) for path in PATHS)]


def problems_of_each_file(files: dict[str, Once], search: building_pc.Search) -> list[str]:
    """What no file of a release may be or hold, ours or of others."""
    problems = []
    others_hold_a_name = False
    for file, path in files.items():
        content = path.read_bytes()
        name = shown(file, search)
        packed = packed_pdbs(content)
        if is_pdb(file, content):
            problems.append(f"the release holds a .pdb: {name}")
        elif why := why_unreadable(file, content):
            problems.append(f"the guard can't read {name}: {why}")
        # One of ours would show our sources. One of others can't be taken out, so it is unpacked and searched.
        if packed and is_ours(file):
            problems.append(f"the release holds a .pdb: packed into {name}")
        if None in packed:
            problems.append(f"the guard can't read the .pdb packed into {name}")
        in_it = kinds_of(file, content, packed, search)
        if not is_ours(file) and in_it & TELLING:
            others_hold_a_name = True
            in_it -= TELLING
        problems += [f"{name} holds {kind} of the building PC" for kind in building_pc.KINDS if kind in in_it]
    # Once for all of them: which files, or how many, would tell the name.
    return problems + (["a file of others holds a name of the building PC"] if others_hold_a_name else [])


def kinds_of(file: str, content: bytes, packed: list[bytes | None], search: building_pc.Search) -> set[str]:
    return {kind for some in (file.encode("utf-8", "surrogatepass"), content, *filter(None, packed))
            for kind in search.kinds_in(some)}


def files_with_a_name(release: pathlib.Path | None = None, search: building_pc.Search | None = None) -> list[str]:
    """For a look on one's own PC, never for a log: the files of others that hold the account's or the PC's name, or the
    profile folder. Fails when the search can't be trusted, because an empty list would then look like a good one."""
    search = search or building_pc.Search(building_pc.values(HERE.parents[2]))
    if search.problems:
        raise ValueError("; ".join(search.problems))
    files, _ = files_in(release or APP_BIN / "Release" / FRAMEWORK)
    contents = ((file, path.read_bytes()) for file, path in files.items() if not is_ours(file))
    return [file for file, content in contents
            if kinds_of(file, content, packed_pdbs(content), search) & TELLING]


def shown(file: str, search: building_pc.Search) -> str:
    """The file's name for a public log: not one that tells a value, and no signs that a log would act on."""
    return ascii(file)[1:-1] if file in OUR_FILES or search.may_show(file) else HIDDEN


def missing_files(missing: set[str], fault: str, whose: str, search: building_pc.Search) -> list[str]:
    """Each file by its name, but one line for a folder: an older build for one kind of PC leaves one, as win-x64."""
    folders = sorted({file.rpartition("/")[0] for file in missing if "/" in file})
    return [f"{fault} no {shown(file, search)}" for file in sorted(missing) if "/" not in file] + [
        f"the release {whose.replace('FOLDER', shown(folder, search) + '/')}. If an older build left them, delete that"
        " folder and build again" for folder in folders]


def paths_in_the_program(content: bytes, apphosts: list[pathlib.Path]) -> list[str]:
    """The SDK's apphost, which becomes Umbrapen.exe, holds the path where Microsoft built it. Only the same text, up to
    its end, is allowed, and only in that file."""
    texts = texts_with_a_path(content)
    hosts = [host.read_bytes() for host in apphosts if host.is_file()]
    if all(any(text in host for host in hosts) for text in texts):
        return []
    return [f"the release holds a path of the building PC, in {PROGRAM}"] + (
        [] if hosts else [f"no apphost of the SDK found to compare {PROGRAM} with"])


def check(debug: pathlib.Path, release: pathlib.Path, search: building_pc.Search,
          apphosts: list[pathlib.Path], read: dict[str, str] | None = None) -> list[str]:
    """What is wrong. `read` gets the SHA-256 of each file of the release, of the bytes that were searched."""
    for build, folder in (("Debug", debug), ("Release", release)):
        if not (folder / "Umbrapen.dll").is_file():
            return [f"{build} build: no Umbrapen.dll. Build the app first"]
    debug_files, _ = files_in(debug)
    release_paths, links = files_in(release)
    release_files = {file: Once(path) for file, path in release_paths.items()}
    if read is not None:
        read.update(list_of(release_files))
    of_debug, of_release = ({file: path.read_bytes() for file, path in files.items()
                             if is_ours(file) and not is_pdb(file)} for files in (debug_files, release_files))
    # The control looks only at the folder itself. All our DLLs with code are there, also in a build for one kind of PC,
    # whose folder is given as a whole. A folder in it can be of an older build, with marks that today's DLLs lack.
    in_debug = found_in({file: content for file, content in of_debug.items() if "/" not in file})
    in_release = found_in(of_release)
    forbidden = [*MARKS, *WORDS]
    problems = search.problems + [f"the search misses {name} in the Debug build"
                                  for name in forbidden if name not in in_debug]
    problems += missing_files((of_debug.keys() | {PROGRAM}) - of_release.keys(), "the release has",
                              "misses files of ours in FOLDER that the Debug build has", search)
    problems += missing_files(of_release.keys() - of_debug.keys(), "the Debug build has",
                              "holds files of ours in FOLDER that the Debug build has not", search)
    # The controls. Each Debug DLL says where its .pdb lay, so a miss in one of them means the search doesn't see that
    # file. And its .pdb must be there, or finding none in the release would mean nothing.
    dlls = [file for file in of_debug if file.lower().endswith(".dll")]
    seen = with_a_path(of_debug)
    problems += [f"the search misses a path of the building PC in {shown(file, search)} of the Debug build"
                 for file in dlls if file not in seen]
    problems += [f"the search misses {building_pc.REPOSITORY} in {shown(file, search)} of the Debug build"
                 for file in dlls if building_pc.REPOSITORY not in search.kinds_in(of_debug[file])]
    problems += [f"the Debug build has no .pdb for {shown(file, search)}"
                 for file in dlls if file[:-len(".dll")] + ".pdb" not in debug_files]
    for name, (dll, mark) in REQUIRED.items():
        if mark not in of_debug.get(dll, b""):
            problems.append(f"the search misses {name} in the Debug build")
        if mark not in of_release.get(dll, b""):
            problems.append(f"the release misses {name}")
    problems += [f"the release holds {name}" for name in forbidden if name in in_release]
    problems += parts_problems(of_debug, of_release, search)
    # A missing one is told above.
    problems += projects_with_another_name(of_release.get("Umbrapen.deps.json", b"{}"), search)
    # The path itself isn't printed: it can name the account.
    problems += [f"the release holds a path of the building PC, in {shown(file, search)}"
                 for file in with_a_path(of_release) if file != PROGRAM]
    problems += paths_in_the_program(of_release.get(PROGRAM, b""), apphosts)
    problems += [f"the guard can't read {shown(link, search)}: a link to somewhere else" for link in links]
    problems += problems_of_each_file(release_files, search)
    # The hidden ones last: among files in the order of the alphabet, their place would tell how the name begins.
    return sorted(problems, key=lambda problem: HIDDEN in problem)


def main(argv: list[str]) -> int:
    try:
        wanted_list = pathlib.Path(argv[3]) if len(argv) == 4 and argv[2] == "--list" else None
        folders = argv[:2] if wanted_list else argv
        debug, release = map(pathlib.Path, folders) if argv else (APP_BIN / "Debug" / FRAMEWORK,
                                                                  APP_BIN / "Release" / FRAMEWORK)
        search = building_pc.Search(building_pc.values(HERE.parents[2]))
        read: dict[str, str] = {}
        problems = check(debug, release, search, sdk_apphosts(), read)
        if wanted_list and not problems:
            with wanted_list.open("x", encoding="utf-8") as file:  # Never over an older list.
                json.dump(read, file, indent=0)
    except Exception as error:  # Any error: its text and its traceback can hold a path, and a log may be public.
        print(f"the guard stopped on an error: {type(error).__name__}")
        return 1
    for note in search.notes:
        print(f"note: {note}")
    for problem in problems:
        print(problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
