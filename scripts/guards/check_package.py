"""Guard for the Windows package: does the finished .msix hold the release that the other guards passed, and nothing else?

Usage: check_package.py PACKAGE LIST CONTROL --test    (the made-up identity, and only that one)
       check_package.py PACKAGE LIST CONTROL --store   (the real identity, for the package that is uploaded)
       check_package.py --tree                         (only what --store asks of the repository, before a long build)

LIST is what check_release.py wrote: the SHA-256 of each file of the release, of the very bytes that it searched. So a
file that changed between that search and the packing is found. This guard reads the package once and checks those bytes. When all is well it prints their SHA-256, to compare with the file that is uploaded.

- **The file itself** (msix_files.py): no data outside the files, no link, no name that leads elsewhere, none twice.
- **The files:** those of release-files.txt and our own, each with its SHA-256 in LIST, three logos of this
  repository, and the three files of the package's format. No signature: the Store makes it. A .pdb and createdump.exe
  are refused even when a list names them.
- **The manifest** must be, element by element and value by value, the one written down below. So what nobody thought of
  is refused too: another capability, a start at login, a wider firewall rule, a start option. The rule can't name the
  local subnet, because a manifest has no field for it (docs/raw-sources/ms-msix-firewall-and-startup.md). Umbrapen
  turns other senders away itself (ADR 0012, "The firewall rule of a Store install").
- **Nothing of the attack test** (rule F6 of docs/own-network-check.md): its program takes a firewall rule for any sender.
  CONTROL is its Umbrapen.Platform.dll, built with the switch from the same sources. The same search must find the switch
  and the identity there, and the identity in its manifest, or finding none in the package would mean nothing.
- **The version, the kind of PC and .NET,** read from the package's own files.
- **--store:** refused altogether while READY_FOR_STORE is off. A made-up identity or a placeholder is refused, the
  worktree must be clean, and a passed full check must be
  recorded for its tree.

**What it can't show.** The tests run on a development build, and the package holds a release build: other DLLs, from the
same sources. So nothing shows that our own packaged DLLs were tested, only that their sources were. For NSec, libsodium
and QRCoder it compares the files with those beside the tests. It believes the record of the full check, which whoever
can write to .git can make up. Files that git ignores don't make a worktree unclean, though a build could read one.

It prints no path, no value of the identity and no text of an error, because a public log may hold its output.
"""

from __future__ import annotations

import base64
import hashlib
import json
import os
import pathlib
import re
import struct
import subprocess
import sys
import typing
import xml.etree.ElementTree

import building_pc
import check_release
import check_self_contained
import msix_files

ROOT = pathlib.Path(__file__).resolve().parents[2]
LOCAL_IDENTITY = ROOT / "agent" / "packaging" / "release" / "identity.local.json"
TESTS = ROOT / "agent" / "tests" / "App.Tests" / "bin" / "Debug" / "net10.0-windows"

# The six conditions of ADR 0012, "The firewall rule of a Store install", are met since 2026-12-30, for the first release: the
# change that accepts the wider rule was reviewed on that day. This stays off all the same. Only the maintainer's yes to
# uploading turns it on, in a commit of its own with a security review.
READY_FOR_STORE = False

PORT = "47810"  # agent/src/App/ConnectionParts.cs. test_package.py compares them.
LOGOS = {"logos/StoreLogo.png": "agent/packaging/logos/StoreLogo.scale-200.png",
         "logos/Square150x150Logo.png": "agent/packaging/logos/Square150x150Logo.scale-200.png",
         "logos/Square44x44Logo.png": "agent/packaging/logos/Square44x44Logo.scale-200.png"}
MANIFEST, BLOCK_MAP, CONTENT_TYPES = "AppxManifest.xml", "AppxBlockMap.xml", msix_files.CONTENT_TYPES
OWN = (*LOGOS, MANIFEST, BLOCK_MAP, CONTENT_TYPES)
# Bytes of the package: the first one had 88,011,211 (2026-12-27), and a tenth more or less is allowed. Its 637 files had
# 209,411,163 when unpacked.
SIZES = (79_200_000, 96_800_000)
LARGEST_UNPACKED = 231_000_000
# The files of others that the tests load too, and where they lie beside the tests.
TESTED = {"NSec.Cryptography.dll": "NSec.Cryptography.dll", "QRCoder.dll": "QRCoder.dll",
          "libsodium.dll": "runtimes/win-x64/native/libsodium.dll"}

# Rule F6 of docs/own-network-check.md: what only the attack test's package holds. Its program takes a firewall rule for any
# sender, by a switch in this one DLL and only under this identity.
ATTACK_DLL = "Umbrapen.Platform.dll"
ATTACK_MANIFEST = ROOT / "agent" / "packaging" / "store-test" / "attack" / MANIFEST
SWITCH, IDENTITY = "the attack test's switch", "the attack test's identity"
ATTACK_MARKS = {SWITCH: "AttackTestSwitch", IDENTITY: "UmbrapenPackageTest"}

_SCHEMA = "http://schemas.microsoft.com/appx/manifest/"
NAMESPACES = {"": _SCHEMA + "foundation/windows10", "uap": _SCHEMA + "uap/windows10",
              "uap10": _SCHEMA + "uap/windows10/10", "desktop2": _SCHEMA + "desktop/windows10/2",
              "rescap": _SCHEMA + "foundation/windows10/restrictedcapabilities"}
_BLOCKS = "{http://schemas.microsoft.com/appx/2010/blockmap}"  # BlockMapSchema.xsd of the Windows SDK 10.0.26100.0.
_WHOLE = "{http://schemas.microsoft.com/appx/2021/blockmap}"
_TYPES = "{http://schemas.openxmlformats.org/package/2006/content-types}"
_SHA256 = "http://www.w3.org/2001/04/xmlenc#sha256"
BLOCK = 65536
PACKED_END = 2  # Bytes after the last piece of a compressed file.
# Exactly what makeappx wrote into the first package.
KINDS_OF_FILES = {("Extension", "dll", "application/x-msdownload"), ("Extension", "exe", "application/x-msdownload"),
                  ("Extension", "json", "application/json"), ("Extension", "png", "image/png"),
                  ("Extension", "txt", "text/plain"), ("Extension", "xml", "application/vnd.ms-appx.manifest+xml"),
                  ("PartName", "/" + BLOCK_MAP, "application/vnd.ms-appx.blockmap+xml")}
_XML_START = re.compile(rb"(?:\xef\xbb\xbf)?<\?xml version=\"1\.0\" encoding=\"utf-8\"(?: standalone=\"(?:yes|no)\")?\?>",
                        re.IGNORECASE)


class Identity(typing.NamedTuple):
    name: str
    publisher: str
    shown: str  # The publisher's name that people see.


class Wanted(typing.NamedTuple):
    """What a right package has."""

    identity: Identity
    version: str
    dotnet: str
    listed: typing.AbstractSet[str]  # Of the files that aren't ours.
    logos: dict[str, bytes]
    attack_test: dict[str, bytes]  # The control: ATTACK_DLL and MANIFEST of the attack test's package.


class BadIdentity(ValueError):
    """Its text names no value."""


TEST = Identity("UmbrapenTestOnly", "CN=UmbrapenTestOnly", "Made up, not a release")
# That the Store gives every publisher this form: [NEEDS VERIFICATION: what the maintainer sees in Partner Center].
PUBLISHER = re.compile("CN=[0-9A-Fa-f]{8}(?:-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}")
# "Test" as a word or as a part of a name like PackageTest, but not in "Contest" or "Testarossa". And the sample texts of
# agent/packaging/release/README.md.
_MADE_UP = re.compile(r"\{\{|\}\}|(?i:placeholder|made.?up|example|the publisher's|the package's)|(?:(?<![A-Za-z])test|Test)(?![a-z])|(?<![A-Z])TEST")


def identity_from(path: pathlib.Path) -> Identity:
    """The real identity, from the file that only the maintainer's PC has."""
    try:
        fields = json.loads(path.read_text(encoding="utf-8-sig"))
        identity = Identity(fields.pop("name"), fields.pop("publisher"), fields.pop("publisherDisplayName"))
        known = not fields and all(isinstance(value, str) and value.strip() == value != "" for value in identity)
    except (OSError, ValueError, KeyError, TypeError, AttributeError):
        known = False
    if not known:
        raise BadIdentity("identity.local.json is missing or can't be read: agent/packaging/release/README.md says how to"
                          " make it")
    if any(map(_MADE_UP.search, identity)):
        raise BadIdentity("identity.local.json holds a made-up identity or a placeholder")
    # The SDK's AppxManifestTypes.xsd, ST_PackageName: 3 to 50 signs.
    if not re.fullmatch(r"[A-Za-z0-9.-]{3,50}", identity.name):
        raise BadIdentity("identity.local.json holds a name that no package can have")
    if not PUBLISHER.fullmatch(identity.publisher):
        raise BadIdentity("identity.local.json holds a publisher that isn't CN= and a GUID. If Partner Center really shows"
                          " another form, don't change the value: change PUBLISHER in check_package.py, with a review")
    return identity


def identity_for(switch: str) -> Identity:
    if switch == "--test":
        return TEST
    if switch == "--store":
        return identity_from(LOCAL_IDENTITY)
    raise BadIdentity("say --test or --store")


class Element(typing.NamedTuple):
    tag: str  # As in the manifest, with its prefix.
    attributes: dict[str, str] = {}
    children: tuple["Element", ...] = ()
    text: str = ""


def wanted_manifest(identity: Identity, version: str) -> Element:
    """The whole manifest. A change of the template needs the same change here, on purpose."""
    program = "Umbrapen.exe"
    return Element("Package", {"IgnorableNamespaces": "uap uap10 desktop2 rescap"}, (
        Element("Identity", {"Name": identity.name, "Publisher": identity.publisher, "Version": version + ".0",
                             "ProcessorArchitecture": "x64"}),
        Element("Properties", children=(
            Element("DisplayName", text="Umbrapen"),
            Element("PublisherDisplayName", text=identity.shown),
            Element("Logo", text=r"logos\StoreLogo.png"))),
        Element("Dependencies", children=(
            # Windows 11 (ADR 0011) begins with build 22000 (docs/raw-sources/ms-msix-store-package-rules.md).
            Element("TargetDeviceFamily", {"Name": "Windows.Desktop", "MinVersion": "10.0.22000.0",
                                           "MaxVersionTested": "10.0.26100.0"}),)),
        Element("Resources", children=(Element("Resource", {"Language": "en-us"}),)),
        Element("Applications", children=(
            Element("Application", {"Id": "App", "Executable": program, "uap10:RuntimeBehavior": "packagedClassicApp",
                                    "uap10:TrustLevel": "mediumIL"}, (
                Element("uap:VisualElements", {
                    "DisplayName": "Umbrapen", "Description": "Your iPad as a pen tablet for Windows",
                    "BackgroundColor": "transparent", "Square150x150Logo": r"logos\Square150x150Logo.png",
                    "Square44x44Logo": r"logos\Square44x44Logo.png"}),)),)),
        Element("Extensions", children=(
            Element("desktop2:Extension", {"Category": "windows.firewallRules"}, (
                Element("desktop2:FirewallRules", {"Executable": program}, (
                    Element("desktop2:Rule", {"Direction": "in", "IPProtocol": "TCP", "LocalPortMin": PORT,
                                              "LocalPortMax": PORT, "Profile": "private"}),)),)),)),
        Element("Capabilities", children=(Element("rescap:Capability", {"Name": "runFullTrust"}),))))


def root_of(content: bytes) -> tuple[xml.etree.ElementTree.Element, set[tuple[str, str]]]:
    """The first element, and all prefixes. Fails on what a reader would skip: a comment, a DTD, an instruction."""
    start = _XML_START.match(content)
    if not start or b"<!" in content or content.count(b"<?") != 1:
        raise ValueError
    content.decode("utf-8")
    parser = xml.etree.ElementTree.XMLPullParser(["start-ns", "start"])
    parser.feed(content)
    parser.close()
    prefixes, root = set(), None
    for event, value in parser.read_events():
        if event == "start-ns":
            prefixes.add(value)
        elif root is None:
            root = value
    if root is None:
        raise ValueError
    return root, prefixes


def _full(name: str, of_attribute: bool = False) -> str:
    prefix, _, local = name.rpartition(":")
    return local if of_attribute and not prefix else f"{{{NAMESPACES[prefix]}}}{local}"


def _differences(found: xml.etree.ElementTree.Element, wanted: Element, inside: str = "") -> list[str]:
    place = inside + wanted.tag.rpartition(":")[2]
    attributes = {_full(name, True): value for name, value in wanted.attributes.items()}
    problems = [f"manifest: {place} has no {name}, or another value in it"
                for name in wanted.attributes if found.get(_full(name, True)) != attributes[_full(name, True)]]
    if found.attrib.keys() - attributes.keys():
        problems.append(f"manifest: {place} has an attribute that isn't allowed")
    if (found.text or "").strip() != wanted.text or any((child.tail or "").strip() for child in found):
        problems.append(f"manifest: {place} has another text")
    if [child.tag for child in found] != [_full(child.tag) for child in wanted.children]:
        return [*problems, f"manifest: {place} doesn't hold exactly the elements that are allowed"]
    return problems + [line for child, right in zip(found, wanted.children, strict=True)
                       for line in _differences(child, right, place + "/")]


def problems_of_manifest(content: bytes, identity: Identity, version: str) -> list[str]:
    try:
        root, prefixes = root_of(content)
    except (ValueError, SyntaxError):  # Also UnicodeDecodeError and ParseError.
        return ["manifest: it isn't plain XML in UTF-8, or it has a comment"]
    problems = [] if prefixes == set(NAMESPACES.items()) else ["manifest: it names other namespaces than those allowed"]
    if root.tag != _full("Package"):
        return [*problems, "manifest: it doesn't begin with Package"]
    return problems + _differences(root, wanted_manifest(identity, version))


def is_block_map(content: bytes, files: dict[str, bytes], packed: dict[str, int | None]) -> bool:
    """Whether it is exactly the list of these files, with the right hash of each piece. As the first package showed, a
    file of more than one piece also has the hash of the whole, which the SDK's BlockMapSchema.xsd doesn't name. The
    packed sizes of the pieces add up to the file's, but for 2 bytes that end it, and stand only beside a packed file."""
    try:
        root, prefixes = root_of(content)
    except (ValueError, SyntaxError):
        return False
    right = root.tag == _BLOCKS + "BlockMap" and root.attrib == {"HashMethod": _SHA256, "IgnorableNamespaces": "b4"}
    right = right and prefixes == {("", _BLOCKS[1:-1]), ("b4", _WHOLE[1:-1])}
    names = [(file.get("Name") or "").replace("\\", "/") for file in root]
    right = right and sorted(names) == sorted(files.keys() - {BLOCK_MAP, CONTENT_TYPES})
    right = right and not any((some.text or "").strip() or (some.tail or "").strip() for some in root.iter())
    if not right:
        return False
    for name, file in zip(names, root, strict=True):
        content = files[name]
        pieces = [(_BLOCKS + "Block", content[at:at + BLOCK]) for at in range(0, len(content), BLOCK)]
        if len(pieces) > 1:
            pieces.append((_WHOLE + "FileHash", content))
        hashes = [(tag, base64.b64encode(hashlib.sha256(piece).digest()).decode()) for tag, piece in pieces]
        # LfhSize is the length of the header before the file: 30 bytes and the name.
        if (file.tag != _BLOCKS + "File"
                or file.attrib != {"Name": file.get("Name"), "Size": str(len(content)), "LfhSize": str(30 + len(name))}
                or [(piece.tag, piece.get("Hash")) for piece in file] != hashes or any(len(piece) for piece in file)):
            return False
        with_size = {"Hash"} if packed[name] is None else {"Hash", "Size"}
        if any(piece.attrib.keys() != (with_size if piece.tag == _BLOCKS + "Block" else {"Hash"}) for piece in file):
            return False
        sizes = [piece.attrib["Size"] for piece in file if "Size" in piece.attrib]
        if not all(re.fullmatch("[1-9][0-9]{0,5}", size) for size in sizes):
            return False
        if packed[name] is not None and sum(map(int, sizes)) + PACKED_END != packed[name]:
            return False
    return True


def is_content_types(content: bytes) -> bool:
    """Whether it says exactly KINDS_OF_FILES, each once, in any order."""
    try:
        root, prefixes = root_of(content)
    except (ValueError, SyntaxError):
        return False
    if root.tag != _TYPES + "Types" or root.attrib or prefixes != {("", _TYPES[1:-1])}:
        return False
    if any((some.text or "").strip() or (some.tail or "").strip() for some in root.iter()) or any(map(len, root)):
        return False
    of_tag = {"Extension": _TYPES + "Default", "PartName": _TYPES + "Override"}
    wanted = [(of_tag[which], {which: name, "ContentType": kind}) for which, name, kind in KINDS_OF_FILES]
    found = [(some.tag, some.attrib) for some in root]
    return len(found) == len(wanted) and all(one in found for one in wanted)


def problems_of_files(files: dict[str, bytes], released: dict[str, str], wanted: Wanted,
                      search: building_pc.Search) -> list[str]:
    names = wanted.listed | check_release.OUR_FILES
    problems = ["the release that was searched didn't hold exactly the listed files"] if released.keys() != names else []
    problems += [f"{check_release.shown(file, search)} isn't in the package"
                 for file in sorted((names | set(OWN)) - files.keys())]
    for file, content in files.items():
        name = check_release.shown(file, search)
        if file in wanted.logos:
            if content != wanted.logos[file]:
                problems.append(f"{name} isn't the picture of this repository")
        elif file in names:
            if released.get(file) != hashlib.sha256(content).hexdigest():
                problems.append(f"{name} isn't the file that the release's guards read")
        elif file not in OWN:
            problems.append(f"{name} is in the package, and no list names it")
        if check_release.is_pdb(file, content):
            problems.append(f"the package holds a .pdb: {name}")
        if file.rpartition("/")[2].lower() == "createdump.exe":
            problems.append(f"the package holds createdump: {name}")
    return problems


def problems_of_programs(files: dict[str, bytes], wanted: Wanted) -> list[str]:
    problems = []
    try:
        options = json.loads(files["Umbrapen.runtimeconfig.json"])["runtimeOptions"]
        brought = {some["name"]: some["version"] for some in options["includedFrameworks"]}
    except (KeyError, TypeError, ValueError):
        brought = {}
    if brought != dict.fromkeys(check_self_contained.FRAMEWORKS, wanted.dotnet):
        problems.append(f"the package doesn't bring exactly .NET {wanted.dotnet}")
    for file in sorted(check_release.OUR_FILES & files.keys()):
        if not file.endswith((".dll", ".exe")):
            continue
        try:
            is_for_x64 = check_self_contained.Program(files[file]).is_for_x64
        except (ValueError, struct.error):
            problems.append(f"{file} can't be read as a Windows program file")
            continue
        if not is_for_x64:
            problems.append(f"{file} isn't for x64")
        if not check_self_contained.says_version(files[file], wanted.version):
            problems.append(f"{file} doesn't say version {wanted.version}")
    return problems


def problems_of_own(files: dict[str, bytes], identity: Identity, search: building_pc.Search) -> list[str]:
    """What the package adds to the release, which check_release.py has searched already. The publisher's name may be the
    account's name, so the identity is taken out first, but only where it belongs."""
    texts = [files.get(name, b"") for name in (MANIFEST, BLOCK_MAP, CONTENT_TYPES)]
    for value in identity:
        for around in ('"%s"', ">%s<"):
            texts[0] = texts[0].replace((around % escaped(value)).encode(), b"", 1)
    texts.append("\n".join(files).encode())
    problems = [f"the package's own files hold {kind} of the building PC" for kind in building_pc.KINDS
                if any(kind in search.kinds_in(text) for text in texts)]
    if any(path.search(text) for path in check_release.PATHS for text in texts):
        problems.append("the package's own files hold a path of a PC")
    return problems


def attack_marks_in(content: bytes) -> list[str]:
    """In UTF-8 or UTF-16, as a DLL keeps names and texts, and in any capitals, as Windows compares identities."""
    lowered = content.lower()
    return [kind for kind, mark in ATTACK_MARKS.items()
            if any(mark.lower().encode(encoding) in lowered for encoding in ("utf-8", "utf-16-le"))]


def problems_of_attack_test(files: dict[str, bytes], attack_test: dict[str, bytes], search: building_pc.Search) -> list[str]:
    """Rule F6: nothing of the attack test is in the package, and the same search finds it in the attack test's own."""
    must_hold = ((ATTACK_DLL, SWITCH), (ATTACK_DLL, IDENTITY), (MANIFEST, IDENTITY))
    problems = [f"the search misses {kind} in {file} of the attack test's package" for file, kind in must_hold
                if kind not in attack_marks_in(attack_test[file])]
    return problems + [f"the package holds {kind}, in {check_release.shown(file, search)}"
                       for file, content in files.items() for kind in attack_marks_in(content)]


def escaped(value: str) -> str:
    return value.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace('"', "&quot;")


def check(package: bytes, released: dict[str, str], wanted: Wanted, search: building_pc.Search) -> list[str]:
    """`released` is the SHA-256 of each file, as check_release.py read it."""
    packed: dict[str, int | None] = {}
    try:
        files = msix_files.files_of(package, LARGEST_UNPACKED, packed)
    except msix_files.Refused as refused:
        return [str(refused)]
    problems = list(search.problems)
    # The first part can't be 0, and the fourth is the Store's (docs/raw-sources/ms-msix-store-package-rules.md).
    if not re.fullmatch(r"[1-9][0-9]{0,4}(\.[0-9]{1,5}){2}", wanted.version):
        problems.append("the version isn't three numbers, the first of them not 0")
    if not SIZES[0] <= len(package) <= SIZES[1]:
        problems.append(f"the package is {len(package)} bytes in size, and {SIZES[0]} to {SIZES[1]} are expected")
    problems += problems_of_files(files, released, wanted, search)
    problems += problems_of_programs(files, wanted)
    problems += problems_of_manifest(files.get(MANIFEST, b""), wanted.identity, wanted.version)
    if not is_block_map(files.get(BLOCK_MAP, b""), files, packed):
        problems.append(f"{BLOCK_MAP} isn't exactly a list of the package's files")
    if not is_content_types(files.get(CONTENT_TYPES, b"")):
        problems.append(f"{CONTENT_TYPES} isn't the one that makeappx writes for these kinds of files")
    problems += problems_of_own(files, wanted.identity, search)
    problems += problems_of_attack_test(files, wanted.attack_test, search)
    # As in check_release.py: the place of a hidden name would tell how it begins.
    return sorted(problems, key=lambda problem: check_release.HIDDEN in problem)


def problems_of_switch() -> list[str]:
    """make_package.py asks this too."""
    return [] if READY_FOR_STORE else ["no package may go to the Store yet: READY_FOR_STORE in check_package.py says why"]


def problems_of_store(root: pathlib.Path) -> list[str]:
    """What must be right in the repository before a package may go to the Store."""
    return problems_of_switch() + problems_of_tree(root)


def problems_of_tree(root: pathlib.Path) -> list[str]:
    """Is what is on disk exactly a commit, and did the full check of it pass? check.sh writes the record."""
    env = {name: value for name, value in os.environ.items() if not name.startswith("GIT_")}

    def git(*args: str) -> str:
        return subprocess.run(["git", *args], cwd=root, env=env, capture_output=True, text=True, check=True).stdout

    # A file whose changes git was told to hide has another mark than H.
    hidden = any(not line.startswith("H ") for line in git("ls-files", "-v").splitlines())
    if hidden or git("status", "--porcelain", "--untracked-files=all").strip():
        return ["the worktree isn't clean: commit everything first"]
    folder = root / git("rev-parse", "--git-path", "check-full").strip()
    record = folder / git("rev-parse", "HEAD^{tree}").strip()
    if not record.is_file() or record.read_text(encoding="utf-8").strip() != "check full: PASSED":
        return ["no passed full check of this tree is recorded: run bash scripts/check.sh full"]
    return []


def problems_of_tested(files: dict[str, bytes], tests: pathlib.Path) -> list[str]:
    return [f"{name} isn't the one that the tests ran with" for name, place in TESTED.items()
            if not (tests / place).is_file() or (tests / place).read_bytes() != files.get(name)]


def main(argv: list[str]) -> int:
    try:
        if argv == ["--tree"]:
            problems = problems_of_store(ROOT)
        else:
            path, release_list, attack_dll, switch = argv
            identity = identity_for(switch)
            package = pathlib.Path(path).read_bytes()
            version, dotnet = check_self_contained.pins(ROOT)
            logos = {name: (ROOT / source).read_bytes() for name, source in LOGOS.items()}
            control = {ATTACK_DLL: pathlib.Path(attack_dll).read_bytes(), MANIFEST: ATTACK_MANIFEST.read_bytes()}
            wanted = Wanted(identity, version, dotnet, check_self_contained.listed_names(ROOT), logos, control)
            released = check_self_contained.json_of(pathlib.Path(release_list))
            problems = check(package, released, wanted, building_pc.Search(building_pc.values(ROOT)))
            if switch == "--store":
                problems += problems_of_store(ROOT)
                if not problems:  # Only a package that can be read has files to compare.
                    problems = problems_of_tested(msix_files.files_of(package, LARGEST_UNPACKED), TESTS)
            if not problems:
                print(f"SHA-256 of the checked package: {hashlib.sha256(package).hexdigest()}, {len(package)} bytes")
                print("note: the tests ran on a development build of these sources, not on the packaged Umbrapen DLLs"
                      if switch == "--store" else "note: a test identity. This package can't be uploaded")
    except BadIdentity as bad:
        problems = [str(bad)]
    except Exception as error:  # Any error: its text and its traceback can hold a path, and a log may be public.
        print(f"the guard stopped on an error: {type(error).__name__}")
        return 1
    for problem in problems:
        print(problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
