"""The test of the package on a clean Windows, in Windows Sandbox. This runs on the PC and never starts the Sandbox.

Usage: kit.py make    puts the files together, in agent/artifacts/sandbox, which git ignores
       kit.py look    right before the start: checks every file again and shows what the Sandbox will see
       kit.py judge   after it: reads the results

**The results are untrusted.** Whatever ran in the Sandbox could write them. So the judge takes one small file with exactly
the lines below, in this order, and prints nothing of it that isn't in the wanted form.
"""

from __future__ import annotations

import hashlib
import json
import os
import pathlib
import re
import secrets
import shutil
import stat
import sys
import typing
import xml.sax.saxutils

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[2]
sys.path[:0] = [str(ROOT / "scripts" / "guards"), str(ROOT / "agent" / "packaging" / "release")]
import check_package  # noqa: E402
import check_self_contained  # noqa: E402
import make_package  # noqa: E402
import msix_files  # noqa: E402
import nuget_packages  # noqa: E402

KIT = ROOT / "agent" / "artifacts" / "sandbox"
PACKAGE = ROOT / "agent" / "artifacts" / "package" / "Umbrapen-test.msix"
PACKED = "Umbrapen-test.msix"
OURS = ("inside.ps1", "parts.ps1", "Look.cs", "Hook.cs")
# signtool.exe and what its .manifest files name. In the Sandbox it signs a copy with a key that is made there.
SIGNING = ("signtool.exe", "signtool.exe.manifest", "appxpackaging.dll", "appxsip.dll", "opcservices.dll", "mssign32.dll",
           "wintrust.dll", "wintrust.dll.ini", "Microsoft.Windows.Build.Appx.AppxPackaging.dll.manifest",
           "Microsoft.Windows.Build.Appx.AppxSip.dll.manifest", "Microsoft.Windows.Build.Appx.OpcServices.dll.manifest",
           "Microsoft.Windows.Build.Signing.mssign32.dll.manifest", "Microsoft.Windows.Build.Signing.wintrust.dll.manifest")
# A release leaves it out (ADR 0020). The control needs it, to show that this crash does write a dump where it can.
DUMPER_PACK, DUMPER = "Microsoft.NETCore.App.Runtime.win-x64", "runtimes/win-x64/native/createdump.exe"
LARGEST_RESULTS = 8192

# Every setting is written out: without a line, the network, the graphics card, the microphone and the clipboard are on, and a
# mapped folder can be written to (docs/raw-sources/ms-windows-sandbox-and-signing.md).
# - The graphics card twice: Microsoft's pages and programs spell it in two ways, and the wrong one may be skipped silently
#   (ms-windows-sandbox-local-findings.md). inside.ps1 looks whether it is really off.
# - ProtectedClient on: the PC's side of the connection then runs in an AppContainer, with fewer rights.
CONFIGURATION = """<Configuration>
  <vGPU>Disable</vGPU>
  <VGpu>Disable</VGpu>
  <Networking>Disable</Networking>
  <AudioInput>Disable</AudioInput>
  <VideoInput>Disable</VideoInput>
  <ProtectedClient>Enable</ProtectedClient>
  <PrinterRedirection>Disable</PrinterRedirection>
  <ClipboardRedirection>Disable</ClipboardRedirection>
  <MemoryInMB>4096</MemoryInMB>
  <MappedFolders>
    <MappedFolder>
      <HostFolder>{into}</HostFolder>
      <SandboxFolder>C:\\UmbrapenIn</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
    <MappedFolder>
      <HostFolder>{out}</HostFolder>
      <SandboxFolder>C:\\UmbrapenOut</SandboxFolder>
      <ReadOnly>false</ReadOnly>
    </MappedFolder>
  </MappedFolders>
  <LogonCommand>
    <Command>cmd.exe /c start "Umbrapen" cmd.exe /k powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\\UmbrapenIn\\inside.ps1</Command>
  </LogonCommand>
</Configuration>
"""


class Line(typing.NamedTuple):
    name: str
    wanted: str  # A pattern for the whole value.
    means: str


NUMBER, SOME = "[0-9]{1,6}", "[1-9][0-9]{0,5}"
# In the order in which inside.ps1 writes them. A line that is missing is a failure. {run} and {package} come from kit.json.
LINES = [
    Line("run", "{run}", "the results are of this kit, not of an older one"),
    Line("administrator", "yes", "the script may install a certificate in the Sandbox"),
    Line("network", "off", "the Sandbox has no network"),
    Line("graphics", "none", "the Sandbox doesn't see the PC's graphics card"),
    Line("graphics.control", "found", "control: a made-up virtual card would be noticed"),
    Line("in-folder", "read-only", "the Sandbox can't change the PC's files"),
    Line("in-folder.control", "writable", "control: the same try works in a folder of its own"),
    Line("package.sha256", "{package}", "it is the package that was put in"),
    Line("dotnet", "missing", "this Windows has no .NET of its own"),
    Line("dotnet.control", "found", "control: the search finds a made-up one"),
    Line("vcruntime", "missing", "this Windows has no vcruntime140.dll of its own"),
    Line("vcruntime.control", "found", "control: the search finds a made-up one"),
    Line("before.package", "0", "Umbrapen isn't installed yet"),
    Line("before.program", "0", "Umbrapen isn't running yet"),
    Line("before.all-rules", SOME, "control: the firewall's list can be read"),
    Line("before.rules", "0", "there is no rule for Umbrapen yet"),
    Line("before.names", "0", "no file has Umbrapen in its name yet"),
    Line("install.unsigned", "refused-no-signature", "control: Windows refuses the package because it has no signature"),
    Line("install.untrusted", "refused-not-trusted", "control: Windows refuses a signature because it doesn't trust it"),
    Line("install.trusted", "done", "the package installs"),
    Line("installed.package", "1", "Windows lists it once"),
    Line("rules", "1", "there is exactly one firewall rule"),
    Line("rule.program", "package", "the rule is for the installed program"),
    Line("rule.enabled", "yes", "the rule is switched on"),
    Line("rule.direction", "in", "the rule is for incoming connections"),
    Line("rule.action", "allow", "the rule allows"),
    Line("rule.protocol", "TCP", "the rule is for TCP"),
    Line("rule.port", check_package.PORT, "the rule is for Umbrapen's port only"),
    # The wide form, as the manifest can't limit it. ADR 0012 decides what Umbrapen does about that.
    Line("rule.senders", r"\*", "the rule names no senders, as expected from the manifest"),
    Line("rule.networks", "private", "the rule is for private networks only"),
    Line("rule.edge", "deny", "the rule lets nothing in through a router's tunnel"),
    Line("idle.program", "none", "nothing starts by itself after the installation"),
    Line("idle.all-tasks", SOME, "control: the list of Windows' tasks can be read"),
    Line("idle.all-services", SOME, "control: the list of Windows' services can be read"),
    Line("idle.autostart", "0", "nothing is set to start with Windows"),
    Line("idle.autostart.control", "1", "control: the search finds a made-up entry"),
    Line("start.program", "1", "Umbrapen starts, once"),
    Line("start.kind", "ordinary", "it isn't the second start that Umbrapen makes after a crash"),
    Line("start.same", "yes", "it is still the same running program 5 seconds later"),
    Line("start.window", "shown", "its window opens"),
    Line("start.window.control", "none", "control: another program doesn't count as that window"),
    Line("start.identity", "package", "it runs with the package's identity"),
    Line("start.identity.control", "none", "control: another program has no identity"),
    Line("start.dotnet", "own", "it uses the .NET from the package"),
    Line("inside.ran", "yes", "the look from inside worked"),
    Line("inside.administrator", "no", "it runs without administrator rights"),
    Line("inside.identity", "package", "it has the package's identity from inside too"),
    Line("inside.sodium", "loaded", "libsodium loads"),
    Line("inside.sodium-file", "own", "it is the package's libsodium"),
    Line("inside.vcruntime-file", "own", "it is the package's vcruntime140.dll"),
    Line("inside.pairings", "1", "a made-up iPad could be paired"),
    Line("crash.variable", "1", "the setting that asks for memory dumps reached Umbrapen"),
    Line("crash.place", "right", "the setting for the dump's place reached it too"),
    Line("crash.ended", "yes", "the forced crash ended it"),
    Line("crash.dumps", "0", "the crash left no .NET memory dump"),
    Line("again.pairings", "1", "the made-up iPad was still there after the crash"),
    Line("present.program", "1", "control: it runs just before it is removed"),
    Line("present.folder", "yes", "control: the search finds the installed program"),
    Line("present.package-data", "yes", "control: the search finds the package's data"),
    Line("present.pairings", "yes", "control: the search finds the list of iPads"),
    Line("present.pairings-place", "own", "the list of iPads is in the package's own folder"),
    Line("present.plain-data", "no", "the package made no folder where Umbrapen without a package keeps its files"),
    Line("present.names", SOME, "control: the search finds files named Umbrapen"),
    Line("present.autostart", "0", "after its starts, too, nothing is set to start with Windows"),
    Line("uninstall", "done", "it can be removed, also while it runs"),
    Line("left.package", "0", "Windows doesn't list it any more"),
    Line("left.program", "0", "it doesn't run any more"),
    Line("left.rules", "0", "the firewall rule is gone"),
    Line("left.folder", "no", "the program's folder is gone"),
    Line("left.package-data", "no", "the package's data is gone"),
    Line("left.plain-data", "no", "nothing is left in the folder that Umbrapen uses without a package"),
    Line("left.pairings", "no", "the list of iPads is gone"),
    Line("left.autostart", "0", "nothing is set to start with Windows"),
    Line("left.names", NUMBER, "files or folders with Umbrapen in their name that are left"),
    Line("control.ran", "yes", "control: the copy without a package starts"),
    Line("control.identity", "none", "control: the copy has no identity"),
    Line("control.sodium", "loaded", "control: libsodium loads in the copy"),
    Line("control.crash.ended", "yes", "control: the same crash ends the copy"),
    Line("control.dumps", SOME, "control: with the file that writes dumps, the same crash leaves one"),
    Line("control.plain-data", "yes", "control: the copy does use the folder without a package"),
    Line("control.no-vcruntime.ran", "yes", "control: the copy without vcruntime140.dll starts"),
    Line("control.no-vcruntime.sodium", "failed", "control: without vcruntime140.dll, libsodium doesn't load"),
    Line("control.no-dotnet.ran", "no", "no sign of a start without coreclr.dll. The proof of its own .NET is dotnet and start.dotnet"),
    Line("end", "complete", "the script came to its end"),
]
TOLD = {"left.names"}  # Any number passes, and it is shown. The first run will show which upper limit is right.


class Stop(ValueError):
    """Why it doesn't go on. Its text holds no path."""


def sha256(path: pathlib.Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def is_plain(path: pathlib.Path, kind: typing.Callable[[int], bool]) -> bool:
    """A real file or folder, not a link, a junction or another pointer to somewhere else."""
    found = path.lstat()
    pointer = getattr(found, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
    return kind(found.st_mode) and not pointer


def files_in(folder: pathlib.Path) -> dict[str, pathlib.Path]:
    """Each file by its path in the folder. Refuses anything that isn't a plain file or folder."""
    if not folder.exists() or not is_plain(folder, stat.S_ISDIR):
        raise Stop(f"the folder {folder.name} isn't there, or is a link")
    found = {}
    for path in sorted(folder.iterdir()):
        if is_plain(path, stat.S_ISDIR):
            inner = files_in(path)
            if not inner:
                raise Stop("there is an empty folder that doesn't belong there")
            found |= {f"{path.name}/{name}": file for name, file in inner.items()}
        elif is_plain(path, stat.S_ISREG):
            found[path.name] = path
        else:
            raise Stop("there is a link in a folder that the Sandbox would see")
    return found


def configuration(kit: pathlib.Path) -> str:
    folders = {name: str((kit / name).resolve()) for name in ("in", "out")}
    if any(re.search(r'[\x00-\x1f"%]', folder) for folder in folders.values()):
        raise Stop("the repository's folder has a sign in its name that the Sandbox's file can't hold safely")
    return CONFIGURATION.format(into=xml.sax.saxutils.escape(folders["in"]), out=xml.sax.saxutils.escape(folders["out"]))


def check_test_package(content: bytes) -> None:
    """Only the package with the made-up identity. The one for the Store holds the publisher's name."""
    try:
        files = msix_files.files_of(content, check_package.LARGEST_UNPACKED)
    except msix_files.Refused:
        raise Stop("the package can't be read. Make it again: bash scripts/check.sh package") from None
    version, _ = check_self_contained.pins(ROOT)
    if check_package.problems_of_manifest(files.get(check_package.MANIFEST, b""), check_package.TEST, version):
        raise Stop("this isn't the test package of this version. Make it with: bash scripts/check.sh package")


def signing_tools() -> dict[str, pathlib.Path]:
    folder = make_package.makeappx().parent
    tools = {name: folder / name for name in SIGNING}
    if not all(path.is_file() for path in tools.values()):
        raise Stop(f"the Windows SDK {make_package.SDK} isn't installed, or lacks a file that signtool needs")
    if not all(make_package.is_microsofts(path) for name, path in tools.items() if name.endswith((".exe", ".dll"))):
        raise Stop("a file of signtool doesn't have Microsoft's valid signature")
    return tools


def dumper() -> pathlib.Path:
    """createdump.exe from the runtime pack that the release was made with. The pack is compared with its pinned hash."""
    pin = check_self_contained.pinned_packages(ROOT)[0][DUMPER_PACK]
    folder = pathlib.Path(os.environ.get("NUGET_PACKAGES") or pathlib.Path.home() / ".nuget" / "packages")
    packages, problems = nuget_packages.read([folder], {DUMPER_PACK: pin})
    path = folder / DUMPER_PACK.lower() / pin.version / DUMPER
    if problems or not path.is_file() or packages[DUMPER_PACK].get(DUMPER) != sha256(path):
        raise Stop("the pinned .NET package isn't in NuGet's folder. Run: bash scripts/check.sh package")
    return path


def make(kit: pathlib.Path, package: pathlib.Path) -> None:
    if os.path.lexists(kit):
        raise Stop("agent/artifacts/sandbox is there already. Look at its results if you still need them, then delete it")
    if not package.is_file():
        raise Stop("there is no test package yet. Make it with: bash scripts/check.sh package")
    content = package.read_bytes()
    check_test_package(content)
    sources = {f"tools/{name}": path for name, path in signing_tools().items()} | {"createdump.exe": dumper()}
    sources |= {name: HERE / name for name in OURS}
    into = kit / "in"
    (into / "tools").mkdir(parents=True)
    (kit / "out").mkdir()
    (into / PACKED).write_bytes(content)
    for name, source in sources.items():
        shutil.copyfile(source, into / name)
    run = secrets.token_hex(16)
    (into / "run-id.txt").write_text(run + "\n", encoding="ascii", newline="\n")
    (kit / "umbrapen-test.wsb").write_text(configuration(kit), encoding="utf-8", newline="\n")
    note = {"run": run, "files": {name: sha256(path) for name, path in files_in(into).items()}}
    (kit / "kit.json").write_text(json.dumps(note, indent=1), encoding="utf-8", newline="\n")


def look(kit: pathlib.Path) -> list[str]:
    """What the Sandbox will see. Raises when anything differs from what `make` wrote."""
    if not kit.exists() or not is_plain(kit, stat.S_ISDIR):
        raise Stop("there is no kit yet. Make it with: python agent/packaging/sandbox/kit.py make")
    note = json.loads((kit / "kit.json").read_text(encoding="utf-8"))
    if {path.name for path in kit.iterdir()} != {"in", "out", "kit.json", "umbrapen-test.wsb"}:
        raise Stop("there is something else in agent/artifacts/sandbox. Delete the folder and make the kit again")
    files = files_in(kit / "in")
    names = {PACKED, "run-id.txt", "createdump.exe", *OURS, *(f"tools/{name}" for name in SIGNING)}
    if files.keys() != names or {name: sha256(path) for name, path in files.items()} != note["files"]:
        raise Stop("the files for the Sandbox aren't those that were put in. Delete the folder and make the kit again")
    if any(sha256(files[name]) != sha256(HERE / name) for name in OURS):
        raise Stop("the scripts have changed since the kit was made. Delete the folder and make the kit again")
    if PACKAGE.is_file() and sha256(PACKAGE) != sha256(files[PACKED]):
        raise Stop("the test package has been made again since. Delete the folder and make the kit again")
    if files_in(kit / "out"):
        raise Stop("the folder for the results isn't empty. It holds an older run: delete the folder and make the kit again")
    setup = kit / "umbrapen-test.wsb"
    if not is_plain(setup, stat.S_ISREG) or setup.read_text(encoding="utf-8") != configuration(kit):
        raise Stop("the Sandbox's own file was changed. Delete the folder and make the kit again")
    return [f"The Sandbox can read, and not change: {(kit / 'in').resolve()}",
            *(f"  {name}" for name in sorted(files)),
            f"The Sandbox can write to: {(kit / 'out').resolve()}", "  (empty)",
            "Nothing else of this PC. Network, clipboard, printer, microphone, camera and graphics card are switched off in",
            "the Sandbox's file.", "",
            "Nothing was started. To start it by hand, double-click this file:", f"  {setup.resolve()}"]


def read_results(folder: pathlib.Path) -> list[str]:
    files = files_in(folder)
    if files.keys() != {"results.txt"}:
        raise Stop("there are no results, or there is more than the one file. Nothing of it was read")
    with files["results.txt"].open("rb") as file:
        content = file.read(LARGEST_RESULTS + 1)
    if len(content) > LARGEST_RESULTS:
        raise Stop("the results are too long. They weren't read")
    text = content.replace(b"\r\n", b"\n")
    if re.search(rb"[^\n -~]", text):
        raise Stop("the results hold signs that don't belong there")
    return text.decode("ascii").splitlines()


def judged(lines: list[str], note: dict[str, str]) -> list[tuple[bool, str]]:
    """Each wanted line, whether it is right, and what to tell. Nothing from the results is shown but a wanted value."""
    given: dict[str, list[str]] = {}
    for line in lines:
        name, _, value = line.partition("=")
        given.setdefault(name, []).append(value)
    answers = []
    for line in LINES:
        values = given.pop(line.name, [])
        wanted = line.wanted.format(**note) if line.wanted in ("{run}", "{package}") else line.wanted
        right = len(values) == 1 and re.fullmatch(wanted, values[0]) is not None
        why = "" if right else " (missing)" if not values else " (twice)" if len(values) > 1 else " (another answer)"
        shown = f": {values[0]}" if right and line.name in TOLD else ""
        answers.append((right, f"{line.name}: {line.means}{shown}{why}"))
    if given:
        answers.append((False, f"{len(given)} lines that don't belong there"))
    elif [line.partition("=")[0] for line in lines] != [line.name for line in LINES] and all(right for right, _ in answers):
        answers.append((False, "the lines are in another order"))
    return answers


def judge(kit: pathlib.Path) -> bool:
    note = json.loads((kit / "kit.json").read_text(encoding="utf-8"))
    lines = read_results(kit / "out")
    answers = judged(lines, {"run": note["run"], "package": note["files"][PACKED]})
    for right, text in answers:
        print(f"{'ok   ' if right else 'FAIL '} {text}")
    print(f"The package's SHA-256 begins with {note['files'][PACKED][:12]}.")  # The PC's own value, not the Sandbox's.
    failed = [text for right, text in answers if not right]
    if failed:
        print(f"RESULT: FAILED, {len(failed)} of the lines")
        return False
    left = int(dict(line.split("=", 1) for line in lines)["left.names"])
    print("RESULT: PASSED, every line" + (f". But {left} files or folders named Umbrapen are left, and somebody must look at their names"
                                          if left else ""))
    return True


def main(argv: list[str]) -> int:
    try:
        match argv:
            case ["make"]:
                make(KIT, PACKAGE)
                print("The kit is ready, and nothing was started. Next: python agent/packaging/sandbox/kit.py look")
            case ["look"]:
                print("\n".join(look(KIT)))
            case ["judge"]:
                return 0 if judge(KIT) else 1
            case _:
                raise Stop("say make, look or judge")
    except Stop as stop:
        print(f"STOPPED: {stop}")
        return 1
    except Exception as error:  # Its text can hold a path or something from the results.
        print(f"STOPPED on an error: {type(error).__name__}")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
