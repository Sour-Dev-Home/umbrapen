"""The NuGet packages of a release, read from the packages themselves and checked against their pinned hashes.

NuGet unpacks each package into a folder and keeps the package (.nupkg) beside the files. Its lock file pins the
`contentHash`, but later restores and builds only read that hash from a note in the folder, not from the files. So this
computes it again from the package: whoever changes a file in that folder and leaves the note alone is found.

The hash is the SHA-512 of the package as it was before nuget.org or its owner signed it: without the signature's entry,
its line in the list at the end of the zip file, and with the numbers in that list set right. No source is quoted for
that: it was tried on the seven packages named in docs/raw-sources/dotnet-vcruntime-and-self-contained.md, all signed,
and gave NuGet's own number each time.

**Files are read only from the bytes that were hashed.** Not everything in a signed package is covered by its hash: not
the signature's place, nor the size of the list. Somebody could hide other files and a second list there, which a reader
of the whole package would take. With the hashed bytes alone, a wrong rule here can only refuse a good package.
"""

from __future__ import annotations

import base64
import hashlib
import io
import pathlib
import struct
import typing
import urllib.parse
import zipfile

import check_release

SIGNATURE = b".signature.p7s"
# Of the package's own format: NuGet doesn't unpack them, or under another name.
NOT_UNPACKED = ("_rels/", "package/", "[Content_Types].xml", SIGNATURE.decode())


class Pin(typing.NamedTuple):
    version: str
    content_hash: str


def unsigned(package: bytes) -> bytes:
    """The package as it was before it was signed: what NuGet hashes."""
    end = package.rfind(b"PK\x05\x06")
    if end < 0:
        raise ValueError
    here, total, _, start = struct.unpack_from("<HHII", package, end + 8)
    lines, place = [], start
    for _ in range(total):
        lengths = struct.unpack_from("<HHH", package, place + 28)
        line = package[place:place + 46 + sum(lengths)]
        lines.append((line[46:46 + lengths[0]], struct.unpack_from("<I", line, 42)[0], line))
        place += len(line)
    signatures = [at for name, at, _ in lines if name == SIGNATURE]
    if place != end or len(signatures) > 1:
        raise ValueError
    if not signatures:
        return package
    first = signatures[0]
    after = min([at for _, at, _ in lines if at > first] + [start])
    gone = after - first
    listed = b"".join(line[:42] + struct.pack("<I", at - gone if at > first else at) + line[46:]
                      for name, at, line in lines if name != SIGNATURE)
    numbers = struct.pack("<HHII", here - 1, total - 1, len(listed), start - gone)
    return package[:first] + package[after:start] + listed + package[end:end + 8] + numbers + package[end + 20:]


def hash_of(hashed: bytes) -> str:
    return base64.b64encode(hashlib.sha512(hashed).digest()).decode()


def files_of(package: bytes) -> dict[str, str]:
    """The SHA-256 of each file, by its path in the package. Only for bytes whose hash is the pinned one."""
    with zipfile.ZipFile(io.BytesIO(package)) as archive:
        names = {name: urllib.parse.unquote(name) for name in archive.namelist() if not name.endswith("/")}
        return {file: hashlib.sha256(archive.read(name)).hexdigest() for name, file in names.items()
                if not file.startswith(NOT_UNPACKED) and not file.endswith(".nuspec")}


def read(folders: list[pathlib.Path], pins: dict[str, Pin],
         unpacked: bool = False) -> tuple[dict[str, dict[str, str]], list[str]]:
    """The files of each pinned package, and what is wrong. A package that isn't the pinned one brings no files. With
    `unpacked`, the files that a build takes must be those of the package too. NuGet's own five are allowed by name
    only: a changed .nuspec there isn't noticed."""
    packages: dict[str, dict[str, str]] = {name: {} for name in pins}
    problems = []
    for name, pin in pins.items():
        places = [folder / name.lower() / pin.version for folder in folders]
        found = [place for place in places if (place / f"{name.lower()}.{pin.version}.nupkg").is_file()]
        if not found:
            problems.append(f"the package {name} {pin.version} isn't in NuGet's folder")
        for place in found:
            try:
                hashed = unsigned((place / f"{name.lower()}.{pin.version}.nupkg").read_bytes())
            except (ValueError, struct.error):
                hashed = b""
            if hash_of(hashed) != pin.content_hash:
                problems.append(f"the package {name} {pin.version} in NuGet's folder isn't the pinned one")
                continue
            packages[name] = files_of(hashed)
            if unpacked:
                problems += changed_files(place, f"{name} {pin.version}", packages[name],
                                          {".nupkg.metadata", SIGNATURE.decode(), f"{name.lower()}.nuspec",
                                           f"{name.lower()}.{pin.version}.nupkg",
                                           f"{name.lower()}.{pin.version}.nupkg.sha512"})
    return packages, problems


def changed_files(place: pathlib.Path, told: str, files: dict[str, str], of_nuget: set[str]) -> list[str]:
    """An unpacked package against its own files. An added one counts too: NuGet can run a .targets file in a build."""
    there, links = check_release.files_in(place)
    problems = []
    if any(file not in there or hashlib.sha256(there[file].read_bytes()).hexdigest() != sha
           for file, sha in files.items()):
        problems.append(f"a file of the package {told} was changed after it was unpacked")
    if links or there.keys() - files.keys() - of_nuget:
        problems.append(f"a file was added to the unpacked package {told}")
    return problems
