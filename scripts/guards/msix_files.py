"""Reads the files out of an .msix, which is a zip file, and trusts nothing in it.

Two readers can see two different things in one zip file: the list at its end and the header before each file may
disagree, and there is room for data that neither names. So this doesn't use Python's zipfile, which takes the list and
skips the rest. It accepts only one plain form, in which every byte of the file belongs to a listed file, to its header or
to the list, and both places say the same. A package of another form is refused, never repaired.

The form is that of the zip format with its large numbers (zip64). makeappx of the Windows SDK 10.0.26100.0 writes it so:
seen on the first package, 2026-12-27, with 637 files. Another makeappx may not, and then a good package is refused.

No text of a Refused names a file or a value, because a public log may hold it.
"""

from __future__ import annotations

import re
import struct
import typing
import zlib

HEADER, LISTED, DESCRIBED = b"PK\x03\x04", b"PK\x01\x02", b"PK\x07\x08"
END, END_LARGE, WHERE_LARGE = b"PK\x05\x06", b"PK\x06\x06", b"PK\x06\x07"
SHORT, LONG = 0xFFFF, 0xFFFFFFFF  # In a small field: the number is in the large one.
ENCRYPTED_OR_UNKNOWN = ~(0x0002 | 0x0004 | 0x0008 | 0x0800)  # Left: how hard it was packed, sizes after it, UTF-8.
SIZES_AFTER = 0x0008

# Letters, digits, - and _, with single dots between them. So no "..", no \, no drive, no % that a reader could turn into
# one of these, no name that Windows shortens (a dot or a space at its end), and no letter outside ASCII.
_PART = r"[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*"
_PLAIN = re.compile(rf"{_PART}(?:/{_PART})*")
CONTENT_TYPES = "[Content_Types].xml"  # The one name of the format itself that isn't plain.


class Refused(ValueError):
    """Why the file isn't a package of the one plain form."""


class _Entry(typing.NamedTuple):
    name: bytes
    flags: int
    method: int
    crc: int
    packed: int
    size: int
    at: int


def is_plain(name: str) -> bool:
    return name == CONTENT_TYPES or _PLAIN.fullmatch(name) is not None


def files_of(package: bytes, largest: int, packed: dict[str, int | None] | None = None) -> dict[str, bytes]:
    """The content of each file by its name. `largest` is for all of them together, unpacked. `packed` gets how many bytes
    each has in the package, or None for one that isn't compressed."""
    try:
        return _files_of(package, largest, {} if packed is None else packed)
    except struct.error:
        raise Refused("the package ends in the middle of something") from None


def _files_of(package: bytes, largest: int, packed: dict[str, int | None]) -> dict[str, bytes]:
    count, start, stop = _place_of_list(package)
    entries, place = [], start
    for _ in range(count):
        entry, place = _listed(package, place, stop)
        entries.append(entry)
    if place != stop:
        raise Refused("the list of files has another length than it says")
    files: dict[str, bytes] = {}
    seen: set[str] = set()
    place = 0
    for entry in sorted(entries, key=lambda one: one.at):
        name = entry.name.decode("ascii", "replace")
        if not is_plain(name):
            raise Refused("a file's name isn't plain")
        if name.casefold() in seen:
            raise Refused("two files have the same name, but for capital letters")
        seen.add(name.casefold())
        if entry.at != place:
            raise Refused("there is data between the files that belongs to none, or files share data")
        largest -= entry.size
        if largest < 0:
            raise Refused("the files are too large when unpacked")
        files[name], place = _content(package, entry, start)
        packed[name] = entry.packed if entry.method else None
    if place != start:
        raise Refused("there is data between the files and their list")
    return files


def _place_of_list(package: bytes) -> tuple[int, int, int]:
    """How many files the list has, where it starts and where it stops."""
    end = len(package) - 22
    if end < 0 or package[end:end + 4] != END:
        raise Refused("the file doesn't end as a package does")
    disks = struct.unpack_from("<HH", package, end + 4)
    here, total, length, start, comment = struct.unpack_from("<HHIIH", package, end + 8)
    stop, numbers = end, (here, total, length, start)
    if end >= 76 and package[end - 20:end - 16] == WHERE_LARGE:
        stop = end - 76
        disk, where, all_disks = struct.unpack_from("<IQI", package, end - 16)
        size, _, _, *large_disks = struct.unpack_from("<QHHII", package, stop + 4)
        large = struct.unpack_from("<QQQQ", package, stop + 24)
        if package[stop:stop + 4] != END_LARGE or (disk, where, all_disks, size) != (0, stop, 1, 44) or any(large_disks):
            raise Refused("the end of the package isn't in the expected form")
        for small, big, instead in zip(numbers, large, (SHORT, SHORT, LONG, LONG), strict=True):
            if small not in (big, instead):
                raise Refused("the end of the package says two different things")
        numbers = large
        disks = tuple(0 if number == SHORT else number for number in disks)
    here, total, length, start = numbers
    if comment or any(disks) or here != total or start + length != stop:
        raise Refused("the end of the package isn't in the expected form")
    return total, start, stop


def _large_numbers(extra: bytes, numbers: list[int]) -> list[int]:
    """The numbers of a header, each from the extra field when the header has no room for it. Nothing else may be there."""
    absent = numbers.count(LONG)
    if not extra and not absent:
        return numbers
    if len(extra) != 4 + 8 * absent or not absent or struct.unpack_from("<HH", extra) != (1, 8 * absent):
        raise Refused("a file has an extra field that isn't expected")
    large = iter(struct.unpack_from(f"<{absent}Q", extra, 4))
    return [next(large) if number == LONG else number for number in numbers]


def _listed(package: bytes, place: int, stop: int) -> tuple[_Entry, int]:
    if place + 46 > stop or package[place:place + 4] != LISTED:
        raise Refused("the list of files is shorter than it says")
    flags, method, crc, packed, size, *lengths, disk, inner, outer, at = struct.unpack_from("<HH4xIIIHHHHHII", package,
                                                                                       place + 8)
    after = place + 46 + sum(lengths)
    if after > stop:
        raise Refused("the list of files is shorter than it says")
    if flags & ENCRYPTED_OR_UNKNOWN or method not in (0, 8):
        raise Refused("a file is packed in an unknown way")
    # Attributes: a link, a folder, a device, or a kind of file that Windows treats in its own way. makeappx writes none.
    if inner or outer or disk:
        raise Refused("an entry isn't an ordinary file")
    if lengths[2]:
        raise Refused("a file has a comment")
    name = package[place + 46:place + 46 + lengths[0]]
    size, packed, at = _large_numbers(package[place + 46 + lengths[0]:after], [size, packed, at])
    return _Entry(name, flags, method, crc, packed, size, at), after


def _content(package: bytes, entry: _Entry, stop: int) -> tuple[bytes, int]:
    """A file's content, and where what belongs to it ends."""
    if package[entry.at:entry.at + 4] != HEADER:
        raise Refused("a file has no header where the list says")
    flags, method, crc, packed, size, name, extra = struct.unpack_from("<HH4xIIIHH", package, entry.at + 6)
    place = entry.at + 30 + name
    if (flags, method, package[entry.at + 30:place]) != (entry.flags, entry.method, entry.name):
        raise Refused("a file's header differs from the list")
    size, packed = _large_numbers(package[place:place + extra], [size, packed])
    told = (crc, packed, size)
    right = (entry.crc, entry.packed, entry.size)
    if told != right and not (flags & SIZES_AFTER and told == (0, 0, 0)):
        raise Refused("a file's header differs from the list")
    data = place + extra
    place = data + entry.packed
    if place > stop:
        raise Refused("a file is longer than the package")
    content = _unpacked(package[data:place], entry)
    if len(content) != entry.size or zlib.crc32(content) != entry.crc:
        raise Refused("a file isn't what the list says")
    if flags & SIZES_AFTER:
        for form in ("<4sIQQ", "<4sIII"):
            after = place + struct.calcsize(form)
            if after <= stop and struct.unpack_from(form, package, place) == (DESCRIBED, *right):
                return content, after
        raise Refused("a file's size and checksum aren't behind it")
    return content, place


def _unpacked(data: bytes, entry: _Entry) -> bytes:
    if entry.method == 0:
        return data
    unpacker = zlib.decompressobj(-15)
    try:
        # One byte more than it says is enough to notice more, and never fills the memory.
        content = unpacker.decompress(data, entry.size + 1)
    except zlib.error:
        raise Refused("a file can't be unpacked") from None
    if not unpacker.eof or unpacker.unused_data:
        raise Refused("a file can't be unpacked to exactly what the list says")
    return content
