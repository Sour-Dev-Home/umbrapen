"""Guard for the self-contained release: does it hold everything that a clean PC lacks, and only the pinned .NET?

Usage: check_self_contained.py OUTPUT_DIR PROJECT_ASSETS_JSON [--list FILE]
       (with the list of check_release.py, the files must still be exactly those that it read)
       check_self_contained.py --packs PROJECT_ASSETS_JSON   (after the restore, before anything is built)
       check_self_contained.py --names PROJECT_ASSETS_JSON   (at an update: the names added and removed)

check_release.py searches the same folder for what a release must not hold. This one asks what must be there:
- Exactly the files of the pinned packages, of this repository and our own, by name and, but for our own, by content.
  The packages in NuGet's folder are checked against their pinned hashes first (nuget_packages.py), so no list of all
  hashes is needed. But release-files.txt lists the names, and a name that isn't in it is refused: so an update of .NET
  can't bring a new file that nobody read about. agent/AGENTS.md has the steps for one.
  Our own files have no pinned hash. Umbrapen.exe is among them, though most of it is the SDK's program file.
  createdump.exe is left out: a setting for a whole PC could let it write memory with keys into a file (ADR 0020).
- No name beside the program that Windows has too, because Windows would take ours, except the one below.
- .NET inside, in the version of SelfContained.props, which is also the newest .NET 10 on this PC. **That the tests ran
  on that one is an assumption:** they do when they run here, but this guard doesn't see whether they did. The package
  itself (docs/release-listener-plan.md, step 10) must ask for the recorded full check of the same tree.
- Everything for x64.
- Every DLL that a program file asks for, in the same folder or in every Windows. libsodium needs Microsoft's
  VCRUNTIME140.dll, which a clean PC can lack. .NET brings that file as vcruntime140_cor3.dll, and the build puts a
  second copy there under its own name (docs/raw-sources/dotnet-vcruntime-and-self-contained.md).
- The version of Directory.Build.props in our files.

NuGet's lock file doesn't name the runtime packs, so --packs asks whether the restore fetched exactly those of
runtime-packs.lock.json, and whether the unpacked files that the build takes are those of the packages.

It can't see what a program loads by name while it runs. Only a clean PC shows that. It also doesn't know whether a
newer .NET with a fix exists: step 11 of the release plan.
It prints no path and no text of an error, because a public log may hold its output.
"""

from __future__ import annotations

import hashlib
import json
import pathlib
import re
import struct
import subprocess
import sys
import xml.etree.ElementTree

import building_pc
import check_release
import nuget_packages

ROOT = pathlib.Path(__file__).resolve().parents[2]
APP = pathlib.Path("agent", "src", "App")
LISTED = "agent/src/App/release-files.txt"  # Every file of a release that isn't ours, by name.
KIND = "win-x64"
FRAMEWORKS = ("Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App", "Microsoft.AspNetCore.App")

# What .NET's own files ask Windows for: Microsoft builds them to run without anything else installed. A new name here
# needs a look at whether every Windows 11 has it. VCRUNTIME140.dll isn't one of them.
WINDOWS = frozenset(f"{name}.dll" for name in """
advapi32 bcrypt crypt32 dbghelp gdi32 iphlpapi kernel32 mscoree ntdll ole32 oleaut32 rpcrt4 secur32 shell32 sspicli
user32 version windowscodecs winmm ws2_32
""".split())
WINDOWS_SETS = ("api-ms-win-", "ext-ms-win-")
# More names that Windows has, which a program or Windows itself often loads by name. Written here and not read from
# this PC, so the answer is the same everywhere. It isn't every DLL of Windows: that no unknown file is there is the job
# of the comparison with the packages, and this one is for a package that brings such a name itself.
WINDOWS_TOO = WINDOWS | frozenset(f"{name}.dll" for name in """
apphelp bcryptprimitives cfgmgr32 clbcatq combase comctl32 comdlg32 credui cryptbase cryptnet cryptsp cryptui cscapi
d2d1 d3d9 d3d10 d3d10warp d3d11 d3d12 d3dcompiler_47 dbgcore dcomp dhcpcsvc dhcpcsvc6 dnsapi dpapi dsound dwmapi dwrite
dxcore dxgi fwpuclnt gdi32full gdiplus hid httpapi imagehlp imm32 kernelbase linkinfo logoncli mf mfplat mpr msasn1
msctf msftedit msi msimg32 msvcp140 msvcp_win msvcrt mswsock ncrypt ncryptsslp netapi32 netprofm netutils ninput nlaapi
normaliz nsi ntasn1 ntmarta oleacc pdh powrprof profapi propsys psapi rasadhlp rasapi32 riched20 rsaenh rstrtmgr rtutils
samcli schannel sechost setupapi shcore shfolder shlwapi srvcli textinputframework textshaping twinapi.appcore ucrtbase
uiautomationcore umpdc urlmon userenv usp10 uxtheme vcruntime140_1 webio wer win32u windows.storage windowscodecsext
winhttp wininet winnsi winsta wintrust wintypes wkscli wldp wlanapi wtsapi32 xmllite
""".split())

SODIUM, VC, VC_OF_NET = "libsodium.dll", "vcruntime140.dll", "vcruntime140_cor3.dll"
X64, X86 = 0x8664, 0x14C  # What only .NET runs says x86, whatever it is for.
ONLY_NET, ONLY_32_BIT = 1, 2

# From the runtime packs, everything in these folders is in the release, but for .NET's own lists and what is left out.
CORE, DESKTOP, WEB = (f"{name}.Runtime.{KIND}" for name in FRAMEWORKS)
NATIVE = f"runtimes/{KIND}/native/"
PACK_FOLDERS = (f"runtimes/{KIND}/lib/net10.0/", NATIVE)
LEFT_OUT = ("createdump.exe",)
# What else comes from the packages: the name in the release, and the one in the package.
FROM_PACKAGES = {
    CORE: {"notices/dotnet-mit.txt": "LICENSE.TXT",
           "notices/dotnet-runtime-third-party.txt": "THIRD-PARTY-NOTICES.TXT"},
    DESKTOP: {VC: NATIVE + VC_OF_NET, VC_OF_NET: NATIVE + VC_OF_NET},
    WEB: {"notices/aspnetcore-third-party.txt": "THIRD-PARTY-NOTICES.TXT"},
    "libsodium": {SODIUM: NATIVE + SODIUM, "notices/libsodium.txt": "LICENSE"},
    "NSec.Cryptography": {"NSec.Cryptography.dll": "lib/net9.0/NSec.Cryptography.dll",
                          "notices/nsec-license.txt": "LICENSE", "notices/nsec-notice.txt": "NOTICE"},
    "QRCoder": {"QRCoder.dll": "lib/net8.0/QRCoder.dll", "notices/qrcoder.txt": "LICENSE.txt"},
}
FROM_REPOSITORY = {
    "Fonts/Gabarito-OFL.txt": "agent/src/App/Fonts/Gabarito-OFL.txt",
    # Not "umbrapen…": by such a name check_release.py knows our program files.
    "notices/program-license.txt": "LICENSE",
    **{f"notices/{name}.txt": f"agent/src/App/Notices/{name}.txt"
       for name in ("overview", "dotnet-library-license", "dotnet-third-party")},
}


class Program:
    """What a Windows program file says of itself."""

    def __init__(self, content: bytes) -> None:
        self._content = content
        head = self._number("I", 0x3C)
        if content[head:head + 4] != b"PE\0\0":
            raise ValueError
        self.machine, sections = struct.unpack_from("<HH", content, head + 4)
        optional = head + 24
        self.linker = (content[optional + 2], content[optional + 3])
        table = optional + self._number("H", head + 20)
        # Of each section: size in memory, place in memory, size in the file, place in the file.
        self._sections = [struct.unpack_from("<IIII", content, table + 40 * n + 8) for n in range(sections)]
        self._folders = optional + (112 if self._number("H", optional) == 0x20B else 96)
        net = self._number("I", self._folders + 14 * 8)
        self.net = self._number("I", self._place(net) + 16) if net else None
        # What Windows loads with it, and what it loads when first needed.
        self.needs = self._names(1, 20, 12) | self._names(13, 32, 4)

    def _number(self, form: str, place: int) -> int:
        return struct.unpack_from("<" + form, self._content, place)[0]

    def _place(self, address: int) -> int:
        for memory_size, memory, file_size, file in self._sections:
            if memory <= address < memory + max(memory_size, file_size):
                return address - memory + file
        raise ValueError

    def _names(self, folder: int, size: int, at: int) -> set[str]:
        start, found = self._number("I", self._folders + folder * 8), set()
        entry = self._place(start) if start else 0
        while start and (address := self._number("I", entry + at)):
            place = self._place(address)
            found.add(self._content[place:self._content.index(b"\0", place)].decode("ascii").lower())
            entry += size
        return found

    @property
    def is_for_x64(self) -> bool:
        any_kind = self.machine == X86 and self.net is not None and self.net & ONLY_NET and not self.net & ONLY_32_BIT
        return self.machine == X64 or bool(any_kind)


def file_version(content: bytes) -> tuple[int, int]:
    """The first two parts of a file's version."""
    place = content.index(struct.pack("<I", 0xFEEF04BD))
    second, first = struct.unpack_from("<HH", content, place + 8)
    return first, second


def says_version(content: bytes, version: str) -> bool:
    found = re.findall("FileVersion".encode("utf-16-le") + rb"(?:\0\0)+((?:[0-9.]\0)+)\0\0", content)
    return bool(found) and all(some.decode("utf-16-le") == version + ".0" for some in found)


def json_of(path: pathlib.Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def of_net(files: dict[str, check_release.Once], dotnet: str, tested: dict[str, str]) -> list[str]:
    options = json.loads(files["Umbrapen.runtimeconfig.json"].read_bytes().decode("utf-8-sig"))["runtimeOptions"]
    if "framework" in options or "frameworks" in options:
        return ["the output asks for an installed .NET, so it isn't self-contained"]
    included = {some["name"]: some["version"] for some in options.get("includedFrameworks", [])}
    problems = []
    for name in FRAMEWORKS:
        if name not in included:
            problems.append(f"runtimeconfig.json doesn't include {name}")
        elif included[name] != dotnet:
            problems.append(f"runtimeconfig.json names {name} {ascii(included[name])[1:-1]}, not {dotnet}")
        if tested.get(name) != dotnet:
            problems.append(f"the newest .NET 10 here is {name} {tested.get(name, '(none)')}, the release holds"
                            f" {dotnet}")
    if included.keys() - set(FRAMEWORKS):
        problems.append("runtimeconfig.json includes a framework that isn't expected")
    return problems


def of_deps(files: dict[str, check_release.Once], version: str, dotnet: str, search: building_pc.Search) -> list[str]:
    deps = json.loads(files["Umbrapen.deps.json"].read_bytes().decode("utf-8-sig"))
    problems = [] if deps["runtimeTarget"]["name"].endswith(f"/{KIND}") else [f"deps.json isn't for {KIND}"]
    packs = {name for name, library in deps["libraries"].items() if library["type"] == "runtimepack"}
    if packs != {f"runtimepack.{name}.Runtime.{KIND}/{dotnet}" for name in FRAMEWORKS}:
        problems.append(f"deps.json doesn't name exactly the three runtime packs of .NET {dotnet}")
    if f"Umbrapen/{version}" not in deps["libraries"]:
        problems.append(f"deps.json doesn't name Umbrapen {version}")
    # Where .NET is told to look for its files. Each lies beside the program, a translation in its language's
    # folder, whatever its folder in the package.
    named = [(asset.rpartition("/")[2], about.get("locale")) for library in
             deps.get("targets", {}).get(deps["runtimeTarget"]["name"], {}).values()
             for kind in ("runtime", "native", "resources") for asset, about in library.get(kind, {}).items()]
    placed = {f"{locale}/{name}" if locale else name for name, locale in named}
    return problems + [f"deps.json names a file that isn't there: {check_release.shown(file, search)}"
                       for file in sorted(placed - files.keys())]


def expected_files(packages: dict[str, dict[str, str]], root: pathlib.Path) -> dict[str, set[str]]:
    """Each file of a release that isn't our own code, with the SHA-256 it may have. Two packs of .NET can bring the
    same name, and the build takes one of them. A file that its package lacks may have none."""
    expected: dict[str, set[str]] = {}
    for package in (CORE, DESKTOP, WEB):
        for entry, sha in packages[package].items():
            for folder in PACK_FOLDERS:
                file = entry.removeprefix(folder)
                if file != entry and file not in LEFT_OUT and not file.endswith((".deps.json", ".runtimeconfig.json")):
                    expected.setdefault(file, set()).add(sha)
    for package, files in FROM_PACKAGES.items():
        expected |= {file: {packages[package][entry]} if entry in packages[package] else set()
                     for file, entry in files.items()}
    return expected | {file: {hashlib.sha256((root / source).read_bytes()).hexdigest()}
                       for file, source in FROM_REPOSITORY.items()}


def listed_names(root: pathlib.Path) -> set[str]:
    return set((root / LISTED).read_text(encoding="utf-8").splitlines())


def of_list(expected: dict[str, set[str]], listed: set[str]) -> list[str]:
    return [f"{ascii(file)[1:-1]} is new in the packages, and {LISTED} doesn't name it"
            for file in sorted(expected.keys() - listed)] + [
        f"{LISTED} names {ascii(file)[1:-1]}, which the packages don't bring any more"
        for file in sorted(listed - expected.keys())]


def names_changed(expected: dict[str, set[str]], listed: set[str]) -> list[str]:
    return [f"{'-' if file in listed else '+'} {ascii(file)[1:-1]}" for file in sorted(expected.keys() ^ listed)]


def of_files(files: dict[str, check_release.Once], expected: dict[str, set[str]], search: building_pc.Search) -> list[str]:
    problems = [f"{check_release.shown(file, search)} isn't there"
                for file in sorted((expected.keys() | check_release.OUR_FILES) - files.keys())]
    for file, path in files.items():
        name = check_release.shown(file, search)
        if file in expected:
            if hashlib.sha256(path.read_bytes()).hexdigest() not in expected[file]:
                problems.append(f"{name} isn't the file of the pinned package or of this repository")
        elif file not in check_release.OUR_FILES:
            problems.append(f"{name} is there, and no pinned package or list names it")
        if (file.lower() in WINDOWS_TOO or file.lower().startswith(WINDOWS_SETS)) and file != VC:
            problems.append(f"{name} has the name of a DLL of Windows and would be loaded instead")
    return problems


def of_program_files(files: dict[str, check_release.Once], version: str, search: building_pc.Search) -> list[str]:
    problems = []
    names = {file.lower() for file in files}
    contents = {}
    for file, path in files.items():
        if not file.lower().endswith((".dll", ".exe")):
            continue
        name, content = check_release.shown(file, search), path.read_bytes()
        try:
            program = Program(content)
        except (ValueError, struct.error):
            problems.append(f"{name} can't be read as a Windows program file")
            continue
        contents[file.lower()] = (program, content)
        if not program.is_for_x64:
            problems.append(f"{name} isn't for x64")
        folder = file.lower().rpartition("/")[0]
        beside = {other.rpartition("/")[2] for other in names if other.rpartition("/")[0] == folder}
        problems += [f"{name} needs {check_release.shown(need, search)}, which neither the output nor every Windows has"
                     for need in sorted(program.needs - beside - WINDOWS) if not need.startswith(WINDOWS_SETS)]
        if file in check_release.OUR_FILES and not says_version(content, version):
            problems.append(f"{name} doesn't say version {version}")
    if SODIUM not in contents or VC not in contents:
        return problems  # of_files says that it's missing.
    # Microsoft's rule: the file must be at least as new as the compiler of what uses it.
    built, has = contents[SODIUM][0].linker, file_version(contents[VC][1])
    if built > has:
        problems.append(f"{SODIUM} was built with a newer compiler ({built[0]}.{built[1]}) than {VC}"
                        f" ({has[0]}.{has[1]})")
    return problems


def check(output: pathlib.Path, version: str, dotnet: str, tested: dict[str, str], expected: dict[str, set[str]],
          search: building_pc.Search, listed: dict[str, str] | None = None) -> list[str]:
    paths, _ = check_release.files_in(output)  # A link is check_release.py's finding.
    files = {file: check_release.Once(path) for file, path in paths.items()}
    problems = [*search.problems, *of_net(files, dotnet, tested), *of_deps(files, version, dotnet, search),
                *of_files(files, expected, search), *of_program_files(files, version, search)]
    if listed is not None and listed != check_release.list_of(files):
        problems.append("the output isn't the one that check_release.py read and listed")
    # As in check_release.py: the place of a hidden name would tell how it begins.
    return sorted(problems, key=lambda problem: check_release.HIDDEN in problem)


def newest_of(said: str, dotnet: str) -> dict[str, str]:
    """Of `dotnet --list-runtimes`, the newest patch of each framework: the one that the tests run on."""
    line = rf"^(\S+) ({re.escape(dotnet.rpartition('.')[0])})\.(\d+) \["
    newest: dict[str, tuple[int, str]] = {}
    for name, series, patch in re.findall(line, said, re.MULTILINE):
        if name in FRAMEWORKS:
            newest[name] = max(newest.get(name, (-1, "")), (int(patch), f"{series}.{patch}"))
    return {name: version for name, (_, version) in newest.items()}


def pins(root: pathlib.Path) -> tuple[str, str]:
    """The program's one version number, and the .NET that a release brings."""
    def value(path: pathlib.Path, name: str) -> str:
        found = [some.text or "" for some in xml.etree.ElementTree.parse(path).iter(name)]
        if len(found) != 1:
            raise ValueError
        return found[0].strip()

    return (value(root / "agent" / "Directory.Build.props", "Version"),
            value(root / APP / "SelfContained.props", "RuntimeFrameworkVersion"))


def pinned_packages(root: pathlib.Path) -> tuple[dict[str, nuget_packages.Pin], dict[str, nuget_packages.Pin]]:
    """The runtime packs, and the other packages in a release."""
    packs = {name: nuget_packages.Pin(pin["version"], pin["contentHash"])
             for name, pin in json_of(root / APP / "runtime-packs.lock.json").items()}
    locked = [libraries for target, libraries in
              json_of(root / APP / "packages.win-x64.lock.json")["dependencies"].items() if "/" not in target]
    others = {name: nuget_packages.Pin(libraries[name]["resolved"], libraries[name]["contentHash"])
              for libraries in locked for name in FROM_PACKAGES.keys() - packs.keys()}
    return packs, others


def check_packs(assets: dict, pinned: dict[str, nuget_packages.Pin]) -> list[str]:
    """Did the restore fetch exactly the pinned runtime packs?"""
    problems, fetched = [], set()
    for framework in assets["project"]["frameworks"].values():
        for pack in framework.get("downloadDependencies", []):
            name, version = pack["name"], pack["version"].strip("[]").split(",")[0]
            if name in pinned and pinned[name].version == version:
                fetched.add(name)
            else:
                problems.append(f"the runtime pack {ascii(name)[1:-1]} {ascii(version)[1:-1]} isn't pinned")
    return problems + [f"the pinned runtime pack {name} {pin.version} wasn't fetched"
                       for name, pin in pinned.items() if name not in fetched]


def main(argv: list[str]) -> int:
    try:
        first, assets = argv[0], json_of(pathlib.Path(argv[1]))
        packs, others = pinned_packages(ROOT)
        folders = [pathlib.Path(folder) for folder in assets["packageFolders"]]
        packages, problems = nuget_packages.read(folders, packs | others, unpacked=first == "--packs")
        expected = {} if problems else expected_files(packages, ROOT)
        if first == "--names" and not problems:
            print("\n".join(names_changed(expected, listed_names(ROOT)) or ["no name was added or removed"]))
            return 0
        if not problems:  # Without the right packages there is nothing to compare with.
            problems = of_list(expected, listed_names(ROOT))
        if first == "--packs":
            problems = check_packs(assets, packs) + problems
        elif not problems:
            version, dotnet = pins(ROOT)
            said = subprocess.run(["dotnet", "--list-runtimes"], cwd=ROOT / "agent", capture_output=True, text=True,
                                  check=True).stdout
            search = building_pc.Search(building_pc.values(ROOT))
            listed = None
            if argv[2:]:
                switch, file = argv[2:]
                if switch != "--list":
                    raise ValueError
                # Without one, check_release.py found something. The rest is still worth knowing.
                listed = json_of(pathlib.Path(file)) if pathlib.Path(file).is_file() else {}
            problems = check(pathlib.Path(first), version, dotnet, newest_of(said, dotnet), expected, search, listed)
    except Exception as error:  # Any error: its text and its traceback can hold a path, and a log may be public.
        print(f"the guard stopped on an error: {type(error).__name__}")
        return 1
    for problem in problems:
        print(problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
