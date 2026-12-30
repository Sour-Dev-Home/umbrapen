"""The test of the package on a clean Windows, in Windows Sandbox. This runs on the PC and never starts the Sandbox.

Usage: kit.py make    puts the files together, in agent/artifacts/sandbox, which git ignores
       kit.py look    right before the start: checks every file again and shows what the Sandbox will see
       kit.py judge   after it: reads the results

**The results are untrusted.** Whatever ran in the Sandbox could write them. So the judge takes one small file with exactly
the lines below, in this order, and prints nothing of it that isn't in the wanted form.
"""

from __future__ import annotations

import ctypes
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
OURS = ("inside.ps1", "parts.ps1", "worker.ps1", "start.ps1","Look.cs", "Hook.cs", "Start.cs")
# In the names of its window, its helper and its virtual machine. All three ran while the Sandbox did, and none afterwards
# (docs/raw-sources/ms-windows-sandbox-first-run.md). Any name with this in it counts, in case Microsoft renames one.
SANDBOX = "windowssandbox"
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
    needs: str = ""  # The lines, with spaces between, without which this one couldn't fail. When one is wrong, this one proves nothing.


NUMBER, SOME = "[0-9]{1,6}", "[1-9][0-9]{0,5}"
# The ways in which inside.ps1 tries to start the installed program, in its order.
WAYS = {
    "limited-file": "the Sandbox's own user with fewer rights, from the program's file",
    "limited-desktop": "the same user, by Windows' command for looking into a package",
    "limited-activated": "the same user, by the app's name as the Start menu does",
    "other-user-file": "a second user, from the program's file",
    "other-user-desktop": "the second user, by Windows' command for looking into a package",
    "other-user-activated": "the second user, by the app's name",
}
WAY_GAVE = ("works|not-tried|not-installed|refused-[0-9A-F]{8}|no-answer|no-worker|no-program|no-window|box|administrator|other-user|unknown-user|"
            "no-identity")
# In the order in which inside.ps1 writes them. A line that is missing is a failure. {run} and {package} come from kit.json.
LINES = [
    Line("run", "{run}", "the results are of this kit, not of an older one"),
    Line("administrator", "yes", "the script may install a certificate in the Sandbox"),
    Line("network", "off", "the Sandbox has no network", "network.control"),
    Line("network.control", "on", "control: a made-up adapter would be noticed"),
    Line("network.adapters", NUMBER, "network adapters without a connection"),
    Line("graphics", "none", "the Sandbox doesn't see the PC's graphics card", "graphics.control"),
    Line("graphics.control", "found", "control: a made-up virtual card would be noticed"),
    Line("in-folder", "read-only", "the Sandbox can't change the PC's files", "in-folder.control"),
    Line("in-folder.control", "writable", "control: the same try works in a folder of its own"),
    Line("package.sha256", "{package}", "it is the package that was put in"),
    Line("uac", "on|off|unknown", "whether this Windows asks before it gives administrator rights"),
    Line("user.way", "limited|other-user", "how programs were started without administrator rights"),
    Line("user.administrator", "no", "what is started that way is no administrator's program", "user.administrator.control"),
    Line("user.administrator.control", "yes", "control: the script itself is one, by the same question"),
    Line("pen", "made", "Windows lets such a program make a pen device here"),
    Line("dotnet", "missing", "this Windows has no .NET of its own", "dotnet.control"),
    Line("dotnet.control", "found", "control: the search finds a made-up one"),
    Line("vcruntime", "missing", "this Windows has no vcruntime140.dll of its own", "vcruntime.control"),
    Line("vcruntime.control", "found", "control: the search finds a made-up one"),
    Line("before.package", "0", "Umbrapen isn't installed yet", "installed.package"),
    Line("before.program", "0", "Umbrapen isn't running yet", "present.program"),
    Line("before.all-rules", SOME, "control: the firewall's list can be read"),
    Line("before.rules", "0", "there is no rule for Umbrapen yet", "rules"),
    Line("before.names", "0", "no file has Umbrapen in its name yet", "present.names"),
    Line("install.unsigned", "refused-no-signature", "control: Windows refuses the package because it has no signature"),
    Line("install.untrusted", "refused-not-trusted", "control: Windows refuses a signature because it doesn't trust it"),
    Line("install.trusted", "done", "the package installs"),
    Line("installed.package", "1", "Windows lists it once"),
    Line("installed.rules", "1", "the first user's installation alone brings exactly one firewall rule"),
    *(Line(f"start.way.{at}", WAY_GAVE, f"what way {at} to start it gave, {words}") for at, words in enumerate(WAYS.values(), 1)),
    Line("start.removed", "not-needed|done", "the package went away again for the user whose installation wasn't used further"),
    Line("start.way", "|".join(WAYS), "an ordinary user can start the installed program, and this is the way for all lines below"),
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
    Line("idle.program", "none", "nothing starts by itself after the installation", "present.program"),
    Line("idle.all-tasks", SOME, "control: the list of Windows' tasks can be read"),
    Line("idle.all-services", SOME, "control: the list of Windows' services can be read"),
    Line("idle.autostart", "0", "nothing is set to start with Windows", "idle.autostart.control"),
    Line("idle.autostart.control", "2", "control: the search finds two made-up entries, in the user's Run key and as a package's start task"),
    Line("start.program", "1", "Umbrapen starts, once"),
    Line("start.kind", "ordinary", "it isn't the second start that Umbrapen makes after a crash"),
    Line("start.same", "yes", "it is still the same running program 5 seconds later"),
    Line("start.window", "shown", "its window opens", "start.window.control"),
    Line("start.window.control", "none", "control: another program doesn't count as that window"),
    Line("start.administrator", "no", "the running program has no administrator's rights", "start.administrator.control"),
    Line("start.administrator.control", "yes", "control: the script has them, by the same question"),
    Line("start.user", "own", "the running program belongs to the user who started it", "start.user.control"),
    Line("start.user.control", "other", "control: the script doesn't count as Windows' own"),
    Line("start.identity", "package", "it runs with the package's identity", "start.identity.control"),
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
    Line("crash.dumps", "0", "the crash left no .NET memory dump", "control.dumps"),
    Line("crash.windows-dumps", "0", "Windows itself left no memory dump of a crash either. There is no control for that"),
    Line("again.pairings", "1", "the made-up iPad was still there after the crash"),
    Line("present.program", "1", "control: it runs just before it is removed"),
    Line("present.folder", "yes", "control: the search finds the installed program"),
    Line("present.package-data", "yes", "control: the search finds the package's data"),
    Line("present.pairings", "yes", "control: the search finds the list of iPads"),
    Line("present.pairings-place", "own", "the list of iPads is in the package's own folder"),
    Line("present.plain-data", "no", "the package made no folder where Umbrapen without a package keeps its files", "control.plain-data start.way"),
    Line("present.names", SOME, "control: the search finds files named Umbrapen"),
    Line("present.autostart", "0", "after its starts, too, nothing is set to start with Windows", "idle.autostart.control start.way"),
    Line("uninstall", "done", "it can be removed, also while it runs", "present.program"),
    Line("left.package", "0", "Windows doesn't list it any more", "installed.package"),
    Line("left.program", "0", "it doesn't run any more", "present.program"),
    Line("left.rules", "0", "the firewall rule is gone", "rules"),
    Line("left.folder", "no", "the program's folder is gone", "present.folder"),
    Line("left.package-data", "no", "the package's data is gone", "present.package-data"),
    Line("left.plain-data", "no", "nothing is left in the folder that Umbrapen uses without a package", "control.plain-data start.way"),
    Line("left.pairings", "no", "the list of iPads is gone", "present.pairings"),
    Line("left.autostart", "0", "nothing is set to start with Windows", "idle.autostart.control start.way"),
    Line("left.names", NUMBER, "files or folders with Umbrapen in their name that are left, without the kit's own", "present.names"),
    Line("left.names.windows", NUMBER, "of these, Windows' own notes about programs that started or crashed"),
    Line("left.names.kit", SOME, "control: the same search finds the kit's own files, which don't count"),
    Line("control.ran", "yes", "control: the copy without a package starts"),
    Line("control.identity", "none", "control: the copy has no identity"),
    Line("control.sodium", "loaded", "control: libsodium loads in the copy"),
    Line("control.dumps.before", "0", "no memory dump was there before the copy's crash, so the package's crash left no late one"),
    Line("control.crash.ended", "yes", "control: the same crash ends the copy"),
    Line("control.dumps", SOME, "control: with the file that writes dumps, the same crash leaves one"),
    Line("control.plain-data", "yes", "control: the copy does use the folder without a package"),
    Line("control.no-vcruntime.ran", "yes", "control: the copy without vcruntime140.dll starts"),
    Line("control.no-vcruntime.sodium", "failed", "control: without vcruntime140.dll, libsodium doesn't load"),
    Line("control.no-dotnet.ran", "no", "no sign of a start without coreclr.dll. The proof of its own .NET is dotnet and start.dotnet",
         "control.ran"),
    Line("end", "complete", "the script came to its end"),
]
# Several answers pass, and the one that came is shown.
TOLD = {"network.adapters", "uac", "user.way", "start.removed", "start.way", *(f"start.way.{at + 1}" for at in range(len(WAYS))),
        "left.names", "left.names.windows", "left.names.kit"}
# What can only be tested when variables reach the installed program, and what needs it to start at all.
NEED_VARIABLES = {line.name for line in LINES if line.name.startswith(("inside.", "crash.", "again.", "present.pairings"))}
NEED_A_START = NEED_VARIABLES | {"present.program"} | {
    line.name for line in LINES if line.name.startswith("start.") and not line.name.startswith(("start.way", "start.removed"))}
# The steps of inside.ps1, in its own words.
STEPS = [
    "The Sandbox itself",
    "A way to start programs without administrator rights",
    "What a clean Windows lacks",
    "Before the installation (this looks through the whole drive)",
    "Installing",
    "Ways to start it as an ordinary user. Umbrapen should open its window at least once",
    "The firewall rule",
    "Does anything start by itself? (30 seconds)",
    "The first start. Umbrapen should open its window",
    "The second start, with a look from inside. It pairs a made-up iPad and then crashes",
    "The third start. The made-up iPad should still be there",
    "Removing it while it runs",
    "The control: the same files without a package, plus the file that writes dumps",
    "The control: the copy without the file from Visual C++",
    "The copy without a main file of its .NET. Windows may show an error",
]
# Why inside.ps1 stopped. The results hold only the short word, and only these words count.
REASONS = {
    "protection": "a setting that protects the PC doesn't work",
    "no-way": "no way to start a program without administrator rights works",
    "package-missing": "Windows doesn't list the package after the installation",
    "order-error": "the program without administrator rights reported an error",
    "order-timeout": "the program without administrator rights didn't answer in time",
    "no-worker": "no fresh program without administrator rights could take the place of one that hung",
    "cut-off": "the Sandbox was closed, or the step didn't end",
    "other": "something else went wrong, and only the black window says what",
}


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
    # inside.ps1 writes a new file and then puts it in the old one's place. Closed at that moment, the new one may be there too, or alone.
    if not files or not files.keys() <= {"results.txt", "results.txt.new"}:
        raise Stop("there are no results, or there is a file that doesn't belong there. Nothing of it was read")
    with files["results.txt" if "results.txt" in files else "results.txt.new"].open("rb") as file:
        content = file.read(LARGEST_RESULTS + 1)
    if len(content) > LARGEST_RESULTS:
        raise Stop("the results are too long. They weren't read")
    text = content.replace(b"\r\n", b"\n")
    if re.search(rb"[^\n -~]", text):
        raise Stop("the results hold signs that don't belong there")
    return text.decode("ascii").splitlines()


OK, FAIL, NOTHING, UNTESTED = "ok", "FAIL", "proves nothing", "not tested"
STOPPED = "It stopped"


def stopped(given: dict[str, list[str]]) -> str:
    """Takes the lines about a stop out and says it in the kit's words. If they aren't exactly as inside.ps1 writes them, they stay."""
    step, why, number = (given.get(f"stopped.{name}", []) for name in ("step", "why", "number"))
    if not len(step) == len(why) == len(number) == 1 or "end" in given:
        return ""
    if step[0] not in map(str, range(1, len(STEPS) + 1)) or why[0] not in REASONS or not re.fullmatch("[0-9A-F]{8}", number[0]):
        return ""
    for name in ("step", "why", "number"):
        del given[f"stopped.{name}"]
    windows = "" if number[0] == "00000000" else f". Windows' number is {number[0]}"
    return f"{STOPPED} at step {step[0]} ({STEPS[int(step[0]) - 1]}): {REASONS[why[0]]}{windows}"


def judged(lines: list[str], note: dict[str, str]) -> list[tuple[str, str]]:
    """Each wanted line, whether it is right, and what to tell. Nothing from the results is shown but a wanted value, and after a
    stop its step, its reason and its number."""
    given: dict[str, list[str]] = {}
    for line in lines:
        name, _, value = line.partition("=")
        given.setdefault(name, []).append(value)
    stop = stopped(given)
    # "not-tested" counts only for lines that the way to start it explains.
    match given.get("start.way"):
        case ["none"]:
            excused = NEED_A_START
        case ["limited-activated" | "other-user-activated"]:
            excused = NEED_VARIABLES
        case _:
            excused = set()
    # After a stop, everything behind the last line that came is one failure and not many.
    until = max((at + 1 for at, line in enumerate(LINES) if line.name in given), default=0) if stop else len(LINES)
    answers = []
    wrong = {line.name for line in LINES[until:]}
    for line in LINES[:until]:
        values = given.pop(line.name, [])
        if values == ["not-tested"] and line.name in excused:
            answers.append((UNTESTED, f"{line.name}: {line.means}"))
            wrong.add(line.name)
            continue
        wanted = line.wanted.format(**note) if line.wanted in ("{run}", "{package}") else line.wanted
        right = len(values) == 1 and re.fullmatch(wanted, values[0]) is not None
        why = "" if right else " (missing)" if not values else " (twice)" if len(values) > 1 else " (another answer)"
        shown = f": {values[0]}" if right and line.name in TOLD else ""
        answers.append((OK if right else FAIL, f"{line.name}: {line.means}{shown}{why}"))
        if not right:
            wrong.add(line.name)
    for at, line in enumerate(LINES):
        lacking = [name for name in line.needs.split() if name in wrong]
        if lacking and line.name not in wrong:
            answers[at] = (NOTHING, f"{line.name}: {line.means} (unproven, because {lacking[0]} failed, is missing or wasn't tested)")
    if stop:
        answers.append((FAIL, f"{stop}. {len(LINES) - until} lines after that are missing"))
    if given:
        answers.append((FAIL, f"{len(given)} lines that don't belong there"))
    elif not wrong and [line.partition("=")[0] for line in lines] != [line.name for line in LINES]:
        answers.append((FAIL, "the lines are in another order"))
    return answers


def running_programs() -> dict[int, str]:
    """The name of every running program, by its number. Windows only."""
    class Entry(ctypes.Structure):  # PROCESSENTRY32W
        _fields_ = [("size", ctypes.c_uint32), ("usage", ctypes.c_uint32), ("process", ctypes.c_uint32), ("heap", ctypes.c_size_t),
                    ("module", ctypes.c_uint32), ("threads", ctypes.c_uint32), ("parent", ctypes.c_uint32),
                    ("priority", ctypes.c_int32), ("flags", ctypes.c_uint32), ("name", ctypes.c_wchar * 260)]

    kernel = ctypes.WinDLL("kernel32")
    kernel.CreateToolhelp32Snapshot.restype = ctypes.c_void_p
    for ask in (kernel.Process32FirstW, kernel.Process32NextW):
        ask.argtypes = (ctypes.c_void_p, ctypes.POINTER(Entry))
    kernel.CloseHandle.argtypes = (ctypes.c_void_p,)
    snapshot = kernel.CreateToolhelp32Snapshot(2, 0)  # TH32CS_SNAPPROCESS
    entry, found = Entry(size=ctypes.sizeof(Entry)), {}
    more = kernel.Process32FirstW(snapshot, ctypes.byref(entry))
    while more:
        found[entry.process] = entry.name
        more = kernel.Process32NextW(snapshot, ctypes.byref(entry))
    kernel.CloseHandle(snapshot)
    return found


def refuse_while_it_runs() -> None:
    """A Sandbox that still runs could change the results while they are read."""
    programs = running_programs()
    if os.getpid() not in programs:  # The control: a list without this very program shows nothing.
        raise Stop("the list of running programs can't be read, so nobody knows whether the Sandbox still runs")
    if any(SANDBOX in name.lower() for name in programs.values()):
        raise Stop("the Sandbox still runs. Close its window, wait a minute, and say judge again")


def judge(kit: pathlib.Path) -> bool:
    refuse_while_it_runs()
    note = json.loads((kit / "kit.json").read_text(encoding="utf-8"))
    lines = read_results(kit / "out")
    answers = judged(lines, {"run": note["run"], "package": note["files"][PACKED]})
    for state, text in answers:
        print(f"{state:<{len(NOTHING)}}  {text}")
    print(f"The package's SHA-256 begins with {note['files'][PACKED][:12]}.")  # The PC's own value, not the Sandbox's.
    failed = [text for state, text in answers if state == FAIL]
    untested = sum(state == UNTESTED for state, _ in answers)
    if failed or untested:
        unproven =sum(state == NOTHING for state, _ in answers)
        if any(text.startswith("pen: ") for text in failed):
            print("Without a pen device Umbrapen can't start. Then failed lines about its starts show no fault of the package.")
        if any(text.startswith(STOPPED) for text in failed):
            print(f"RESULT: FAILED. {STOPPED} early" + (f", and {len(failed) - 1} lines before that are wrong" if len(failed) > 1 else ""))
            return False
        print(f"RESULT: FAILED, {len(failed)} of the lines" + (f". {untested} were not tested" if untested else "")
              + (f". {unproven} more prove nothing" if unproven else ""))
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
