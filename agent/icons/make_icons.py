"""Draws Umbrapen's icon, "Standing on its shadow", from one description of its shapes: the program's .ico, the icons near
the clock, and the logos of a package. README.md beside this file says what each is for.

Usage: python agent/icons/make_icons.py [--check]
       python agent/icons/make_icons.py --tile FOLDER   writes only the Store listing's app tile

--check writes nothing and fails when a file doesn't show what this script draws, is missing or is one too many;
scripts/check.sh runs it. It compares pixels and not bytes, because another version of zlib packs them differently.
"""

from __future__ import annotations

import functools
import itertools
import math
import pathlib
import struct
import sys
import zlib

AGENT = pathlib.Path(__file__).resolve().parents[1]
ICONS = AGENT / "src" / "App" / "Icons"
LOGOS = AGENT / "packaging" / "logos"

# As in agent/src/App/Tokens.xaml: the field, its shadow, paper, ink, and the pink of a paused pencil's tip.
PLUM = (0x8C, 0x2F, 0x6B)
DEEP = (0x5F, 0x1D, 0x48)
PAPER = (0xFB, 0xFA, 0xF7)
INK = (0x1C, 0x1B, 0x1A)
PINK = (0xE7, 0x9A, 0xC8)

# Every length in a drawing is in hundredths of the picture's side.
CORNER = 18
SMALL_SHADOW = [(41, 88), (62, 68), (100, 50), (100, 76), (68, 87)]
# Up to this size the sturdier drawing is used, and up to the other the pencil's edges lie on whole pixels.
SMALL_UP_TO = 32
SHARP_UP_TO = 24

# Straight pieces in a quarter of a circle, and lines that are measured in each row of pixels.
CURVE_STEPS = 16
LINES_PER_PIXEL = 16

# docs/raw-sources/ms-app-icon-files.md: the target sizes, the scales, and the three forms, which must all be there.
TARGET_SIZES = (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256)
TARGET_FORMS = ("", "_altform-unplated", "_altform-lightunplated")
LOGO_BASES = {"Square44x44Logo": 44, "Square150x150Logo": 150, "StoreLogo": 50}
LOGO_SCALES = (100, 125, 150, 200, 400)
# 28 is a small icon of 16 at Windows' scale of 175 %.
ICO_SIZES = tuple(sorted({*TARGET_SIZES, 28}))
TRAY_SIZES = (16, 20, 24, 28, 32, 36, 40, 48, 56, 64)
# In an .ico, larger pictures than this are PNGs.
LARGEST_PLAIN = 48

PNG_START = b"\x89PNG\r\n\x1a\n"


def whole_pixels(size):
    """Moves a length to the nearest edge between two pixels."""
    return lambda length: int(length * size / 100 + 0.5) * 100 / size


def pencil(left, right, shoulder, tip, cut, snap=lambda length: length):
    """From the top edge down to its tip, which is ink from the cut on."""
    left, right, shoulder, tip, cut = map(snap, (left, right, shoulder, tip, cut))
    middle = (left + right) / 2
    half = (right - left) / 2 * (tip - cut) / (tip - shoulder)
    return [
        (PAPER, [(left, 0), (right, 0), (right, shoulder), (middle, tip), (left, shoulder)]),
        (INK, [(middle - half, cut), (middle + half, cut), (middle, tip)]),
    ]


def app_icon(size):
    if size > SMALL_UP_TO:
        shadow = [(41.4, 80), (56, 67.5), (100, 49.8), (100, 65.4), (60.5, 78.3)]
        return PLUM, [(DEEP, shadow), *pencil(31.8, 51, 60, 80, 71.3)]
    sharp = {"snap": whole_pixels(size)} if size <= SHARP_UP_TO else {}
    return PLUM, [(DEEP, SMALL_SHADOW), *pencil(26, 56, 58, 88, 70, **sharp)]


def connected(size):
    """The tip stands on its shadow. The shadow is bright: in 16 pixels a dark one is hardly seen on plum."""
    return PLUM, [(PINK, SMALL_SHADOW), *pencil(26, 56, 58, 88, 70, whole_pixels(size))]


def waiting(size):
    """The pencil hangs above its shadow."""
    return PLUM, [(DEEP, SMALL_SHADOW), *pencil(26, 56, 20, 50, 32, whole_pixels(size))]


def paused(size):
    """The two bars of a pause. In 16 pixels a second lifted pencil differs from the first by its colour only."""
    snap = whole_pixels(size)
    top, bottom = snap(25), snap(75)
    width = snap(19)
    # The right bar mirrors the left one, so that they stand in the middle at every size.
    return DEEP, [
        (PAPER, [(left, top), (left + width, top), (left + width, bottom), (left, bottom)])
        for left in (snap(25), 100 - snap(25) - width)
    ]


def rounded_square():
    near, far = CORNER, 100 - CORNER
    return [
        (x + CORNER * math.cos(angle), y + CORNER * math.sin(angle))
        for quarter, (x, y) in enumerate(((far, far), (near, far), (near, near), (far, near)))
        for angle in ((quarter + step / CURVE_STEPS) * math.pi / 2 for step in range(CURVE_STEPS + 1))
    ]


def coverage(corners, size):
    """
    What a shape without dents covers, for each row from the top: where it covers whole pixels, from and up to, and how
    much, 0 to 1, of each other pixel that it touches. Only those are measured.
    """
    corners = [(x * size / 100, y * size / 100) for x, y in corners]
    edges = [(a, b) for a, b in zip(corners, corners[1:] + corners[:1]) if a[1] != b[1]]
    rows = []
    for row in range(size):
        near = [(a, b) for a, b in edges if min(a[1], b[1]) < row + 1 and max(a[1], b[1]) > row]
        spans = []
        for line in range(LINES_PER_PIXEL):
            y = row + (line + 0.5) / LINES_PER_PIXEL
            crossings = sorted(
                a[0] + (y - a[1]) * (b[0] - a[0]) / (b[1] - a[1]) for a, b in near if (a[1] <= y) != (b[1] <= y))
            if crossings:
                start, end = crossings
                spans.append((start, end))
        whole = range(size, size)
        if len(spans) == LINES_PER_PIXEL:
            first = max(int(start) for start, _ in spans) + 1
            whole = range(first, max(first, min(size, *(int(end) for _, end in spans))))
        parts = {}
        for start, end in spans:
            last = min(int(end) + 1, size)
            for x in (*range(int(start), min(whole.start, last)), *range(whole.stop, last)):
                parts[x] = parts.get(x, 0.0) + max(0.0, min(end, x + 1) - max(start, x))
        rows.append((whole, {x: part / LINES_PER_PIXEL for x, part in parts.items()}))
    return rows


@functools.cache
def draw(size, drawing):
    """The picture as rows of (red, green, blue, alpha)."""
    field, shapes = drawing(size)
    covered = [(colour, coverage(corners, size)) for colour, corners in shapes]
    picture = []
    for y, (opaque, corner) in enumerate(coverage(rounded_square(), size)):
        colours = [field] * size
        mixed = set()
        for colour, rows in covered:
            whole, parts = rows[y]
            colours[whole.start:whole.stop] = [colour] * len(whole)
            for x, part in parts.items():
                colours[x] = tuple(under + part * (over - under) for under, over in zip(colours[x], colour))
            mixed.update(parts)
        for x in mixed:
            colours[x] = tuple(int(value + 0.5) for value in colours[x])
        row = [(0, 0, 0, 0)] * size
        row[opaque.start:opaque.stop] = [(*colour, 255) for colour in colours[opaque.start:opaque.stop]]
        for x, part in corner.items():
            opacity = int(part * 255 + 0.5)
            if opacity:
                row[x] = (*colours[x], opacity)
        picture.append(row)
    return picture


def png_chunk(kind, body):
    return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))


def png(picture):
    size = len(picture)
    rows = b"".join(b"\0" + bytes(itertools.chain.from_iterable(row)) for row in picture)
    return (PNG_START + png_chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
            + png_chunk(b"IDAT", zlib.compress(rows, 9)) + png_chunk(b"IEND", b""))


def plain(picture):
    """As an .ico holds small pictures: a BITMAPINFOHEADER, the pixels from below, and a bit for each clear pixel."""
    size = len(picture)
    header = struct.pack("<IiiHHIIiiII", 40, size, 2 * size, 1, 32, 0, 0, 0, 0, 0, 0)
    pixels = b"".join(bytes((b, g, r, a)) for row in reversed(picture) for r, g, b, a in row)
    # Each row of bits fills whole 32-bit numbers.
    width = (size + 31) // 32 * 32
    clear = b"".join(
        int("".join("0" if a else "1" for *_, a in row).ljust(width, "0"), 2).to_bytes(width // 8, "big")
        for row in reversed(picture))
    return header + pixels + clear


def ico(pictures):
    parts = [plain(picture) if len(picture) <= LARGEST_PLAIN else png(picture) for picture in pictures]
    head = struct.pack("<HHH", 0, 1, len(parts))
    at = len(head) + 16 * len(parts)
    for picture, part in zip(pictures, parts):
        side = len(picture) % 256  # 0 stands for 256.
        head += struct.pack("<BBBBHHII", side, side, 0, 0, 1, 32, len(part), at)
        at += len(part)
    return head + b"".join(parts)


def unpacked_png(data):
    chunks, at = [], len(PNG_START)
    while at < len(data):
        length, kind = struct.unpack_from(">I4s", data, at)
        body = data[at + 8:at + 8 + length]
        end = at + 12 + length
        if data[at:end] != png_chunk(kind, body):
            raise ValueError("a damaged chunk")
        chunks.append((kind, zlib.decompress(body) if kind == b"IDAT" else body))
        at = end
    return chunks


def unpacked(data):
    """What a .png or .ico shows, however it was packed."""
    if data.startswith(PNG_START):
        return unpacked_png(data)
    _, _, count = head = struct.unpack_from("<HHH", data)
    pictures, end = [head], 6 + 16 * count
    for i in range(count):
        *about, length, at = struct.unpack_from("<BBBBHHII", data, 6 + 16 * i)
        if at != end:
            raise ValueError("the pictures don't follow each other")
        end += length
        part = data[at:end]
        pictures.append((about, unpacked_png(part) if part.startswith(PNG_START) else part))
    if end != len(data):
        raise ValueError("more than the pictures")
    return pictures


def shows(path, wanted):
    try:
        return unpacked(path.read_bytes()) == unpacked(wanted)
    except (OSError, ValueError, struct.error, zlib.error):
        return False


def everything():
    """Each file and what belongs in it."""
    files = {ICONS / "umbrapen.ico": ico([draw(size, app_icon) for size in ICO_SIZES])}
    for drawing in (connected, waiting, paused):
        files[ICONS / f"tray-{drawing.__name__}.ico"] = ico([draw(size, drawing) for size in TRAY_SIZES])
    for name, base in LOGO_BASES.items():
        for scale in LOGO_SCALES:
            # Half a pixel goes up, as in Microsoft's table.
            files[LOGOS / f"{name}.scale-{scale}.png"] = png(draw((base * scale + 50) // 100, app_icon))
    for size in TARGET_SIZES:
        picture = png(draw(size, app_icon))
        for form in TARGET_FORMS:
            files[LOGOS / f"Square44x44Logo.targetsize-{size}{form}.png"] = picture
    return files


def problems(files):
    """The files on the disk that show something else than these, are missing or are too many."""
    stale = [path for path, data in files.items() if not shows(path, data)]
    extra = [path for folder in (ICONS, LOGOS) if folder.is_dir() for path in folder.iterdir() if path not in files]
    return [
        *(f"{path.name} isn't what make_icons.py draws. Change the script, then run it" for path in stale),
        *(f"{path.name} isn't made by make_icons.py. Delete it" for path in extra),
    ]


def write_tile(folder):
    """The app tile of the Store listing (docs/store-submission.md). It is uploaded by hand and never committed."""
    path = folder / "store-tile-300.png"
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(png(draw(300, app_icon)))
    return path


def main(check: bool) -> int:
    files = everything()
    if not check:
        for path, data in files.items():
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        print(f"{len(files)} files")
    found = problems(files)
    print("\n".join(found), end="\n" if found else "")
    return 1 if found else 0


if __name__ == "__main__":
    if sys.argv[1:2] == ["--tile"]:
        print(write_tile(pathlib.Path(sys.argv[2])))
    else:
        sys.exit(main(check="--check" in sys.argv[1:]))
