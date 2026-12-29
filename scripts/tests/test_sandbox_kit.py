"""Tests for the kit in agent/packaging/sandbox. **They never start Windows Sandbox,** and install or remove nothing: the
script for the inside runs here with made-up answers in place of everything that changes or asks Windows.
Run from the repo root: python scripts/tests/test_sandbox_kit.py"""

from __future__ import annotations

import ast
import contextlib
import hashlib
import io
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ElementTree
from unittest import mock

ROOT = pathlib.Path(__file__).resolve().parents[2]
FOLDER = ROOT / "agent" / "packaging" / "sandbox"
sys.path[:0] = [str(ROOT / "scripts" / "guards"), str(FOLDER), str(ROOT / "scripts" / "tests")]
import check_private  # noqa: E402
import kit  # noqa: E402
import test_package  # noqa: E402

RUN, PACKAGE_HASH = "0a" * 16, "1b" * 32
NOTE = {"run": RUN, "package": PACKAGE_HASH}


def right_value(line: kit.Line) -> str:
    return {"{run}": RUN, "{package}": PACKAGE_HASH, kit.SOME: "3", kit.NUMBER: "3", r"\*": "*"}.get(line.wanted, line.wanted)


RIGHT = [f"{line.name}={right_value(line)}" for line in kit.LINES]


def clean_environment() -> dict[str, str]:
    """Without PowerShell 7's folder of commands, which would hide Windows PowerShell's own."""
    return {name: value for name, value in os.environ.items() if name.upper() != "PSMODULEPATH"}


def link(folder: pathlib.Path, target: pathlib.Path) -> None:
    """A junction on Windows, which needs no special rights."""
    if os.name == "nt":
        subprocess.run(["cmd", "/c", "mklink", "/J", str(folder), str(target)], check=True, capture_output=True)
    else:
        folder.symlink_to(target, target_is_directory=True)


class Folder(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)


class JudgeCase(Folder):
    def failed(self, lines: list[str]) -> list[str]:
        return [text for right, text in kit.judged(lines, NOTE) if not right]

    def test_right_results_pass(self):
        self.assertEqual(self.failed(RIGHT), [])

    def test_each_line_alone_can_fail_the_test(self):
        for at, line in enumerate(kit.LINES):
            right = RIGHT[at]
            for new, why in (([], "(missing)"), ([right, right], "(twice)"), ([f"{line.name}=quix"], "(another answer)"),
                             ([f"{line.name}="], "(another answer)"), ([right + "x"], "(another answer)")):
                with self.subTest(line.name, new=new):
                    (told,) = self.failed(RIGHT[:at] + new + RIGHT[at + 1:])
                    self.assertTrue(told.startswith(f"{line.name}: ") and told.endswith(why), told)

    def test_a_count_of_nothing_is_no_control(self):
        for name in ("before.all-rules", "present.names", "control.dumps"):
            lines = [f"{name}=0" if line.startswith(f"{name}=") else line for line in RIGHT]
            self.assertEqual(len(self.failed(lines)), 1, name)

    def test_empty_strange_and_disordered_results_fail(self):
        self.assertEqual(len(self.failed([])), len(kit.LINES))
        self.assertEqual(self.failed([*RIGHT, "quix=1"]), ["1 lines that don't belong there"])
        self.assertEqual(self.failed([*RIGHT, ""]), ["1 lines that don't belong there"])
        self.assertEqual(self.failed([RIGHT[1], RIGHT[0], *RIGHT[2:]]), ["the lines are in another order"])

    def test_every_control_and_every_line_has_a_text(self):
        names = [line.name for line in kit.LINES]
        self.assertEqual(len(names), len(set(names)))
        self.assertTrue(all(re.fullmatch("[a-z0-9.-]+", line.name) and line.means for line in kit.LINES))

    def judge(self, content: bytes | None) -> tuple[bool | str, str]:
        out = self.tmp / "out"
        out.mkdir(exist_ok=True)
        if content is not None:
            (out / "results.txt").write_bytes(content)
        (self.tmp / "kit.json").write_text(json.dumps({"run": RUN, "files": {kit.PACKED: PACKAGE_HASH}}), encoding="utf-8")
        said = io.StringIO()
        try:
            with contextlib.redirect_stdout(said):
                return kit.judge(self.tmp), said.getvalue()
        except kit.Stop as stop:
            return str(stop), said.getvalue()

    def test_the_file_is_read_with_either_line_end(self):
        for end in ("\n", "\r\n"):
            passed, said = self.judge(end.join([*RIGHT, ""]).encode())
            self.assertIs(passed, True)
            self.assertIn("RESULT: PASSED, every line. But 3 files or folders named Umbrapen are left", said)
            self.assertIn(f"begins with {PACKAGE_HASH[:12]}.", said)
            self.assertIn("left.names: files or folders with Umbrapen in their name that are left: 3", said)

    def test_without_names_that_are_left_it_just_passes(self):
        lines = ["left.names=0" if line.startswith("left.names=") else line for line in RIGHT]
        self.assertTrue(self.judge("\n".join(lines).encode())[1].endswith("RESULT: PASSED, every line\n"))

    def test_what_a_program_in_the_sandbox_wrote_is_never_shown(self):
        lines = [line.partition("=")[0] + "=quix" for line in RIGHT] + ["quix-name=1"]
        passed, said = self.judge("\n".join(lines).encode())
        self.assertIs(passed, False)
        self.assertNotIn("quix", said)

    def test_a_file_that_is_no_small_plain_text_isnt_read(self):
        right = "\n".join(RIGHT).encode()
        for content, why in ((right + b"\n" * kit.LARGEST_RESULTS, "too long"), (right + b"\x1b[2J", "signs"),
                             (right + b"\0", "signs"), (right + "é".encode(), "signs"), (right + b"\r", "signs"),
                             (right + b"\t", "signs")):
            with self.subTest(content[-4:]):
                self.assertIn(why, self.judge(content)[0])

    def test_nothing_or_more_than_the_one_file_isnt_read(self):
        self.assertIn("no results", self.judge(None)[0])
        (self.tmp / "out" / "more.exe").write_bytes(b"MZ")
        self.assertIn("more than the one file", self.judge("\n".join(RIGHT).encode())[0])

    def test_a_link_in_the_results_isnt_followed(self):
        elsewhere = self.tmp / "elsewhere"
        elsewhere.mkdir()
        (elsewhere / "results.txt").write_bytes("\n".join(RIGHT).encode())
        link(self.tmp / "out", elsewhere)
        self.assertIn("is a link", self.judge(None)[0])
        (self.tmp / "out").rmdir() if os.name == "nt" else (self.tmp / "out").unlink()
        (self.tmp / "out").mkdir()
        link(self.tmp / "out" / "results.txt", elsewhere)
        self.assertIn("link", self.judge(None)[0])


class KitCase(Folder):
    def setUp(self) -> None:
        super().setUp()
        self.kit = self.tmp / "sandbox & more"
        self.package = self.tmp / "made.msix"
        self.package.write_bytes(b"PK made up")
        tools = {}
        for name in kit.SIGNING:
            tools[name] = self.tmp / "sdk" / name
            test_package.PackageGuardCase.put(tools[name], name.encode())
        dumper = self.tmp / "createdump.exe"
        dumper.write_bytes(b"MZ dump")
        changes = mock.patch.multiple(kit, signing_tools=lambda: tools, dumper=lambda: dumper, check_test_package=lambda _: None,
                                      PACKAGE=self.package)
        changes.start()
        self.addCleanup(changes.stop)

    def refused(self, why: str) -> None:
        with self.assertRaisesRegex(kit.Stop, why):
            kit.look(self.kit)

    def test_a_new_kit_shows_every_file_and_starts_nothing(self):
        kit.make(self.kit, self.package)
        shown = "\n".join(kit.look(self.kit))
        for name in kit.files_in(self.kit / "in"):
            self.assertIn(f"  {name}\n", shown)
        self.assertIn("Nothing was started", shown)
        # The only other program that kit.py uses is PowerShell, in make_package.is_microsofts.
        names = {node.id for node in ast.walk(ast.parse((FOLDER / "kit.py").read_text(encoding="utf-8"))) if isinstance(node, ast.Name)}
        text = (FOLDER / "kit.py").read_text(encoding="utf-8")
        self.assertEqual(names & {"subprocess", "exec", "eval"}, set())
        self.assertNotRegex(text, r"startfile|os\.system|os\.spawn|os\.exec|popen|WindowsSandbox\.exe|wsb\.exe")

    def test_the_sandbox_gets_two_folders_and_nothing_that_leads_out(self):
        kit.make(self.kit, self.package)
        root = ElementTree.parse(self.kit / "umbrapen-test.wsb").getroot()
        switches = {part.tag: part.text for part in root if len(part) == 0}
        self.assertEqual(switches, {"vGPU": "Disable", "VGpu": "Disable",
"Networking": "Disable", "AudioInput": "Disable", "VideoInput": "Disable",
                                    "ProtectedClient": "Enable", "PrinterRedirection": "Disable",
                                    "ClipboardRedirection": "Disable", "MemoryInMB": "4096"})
        folders = [{part.tag: part.text for part in folder} for folder in root.iterfind("MappedFolders/*")]
        self.assertEqual(folders, [
            {"HostFolder": str((self.kit / "in").resolve()), "SandboxFolder": r"C:\UmbrapenIn", "ReadOnly": "true"},
            {"HostFolder": str((self.kit / "out").resolve()), "SandboxFolder": r"C:\UmbrapenOut", "ReadOnly": "false"}])
        self.assertEqual({part.tag for part in root if len(part)}, {"MappedFolders", "LogonCommand"})
        (command,) = root.iterfind("LogonCommand/*")
        self.assertTrue(command.text.endswith(r" -File C:\UmbrapenIn\inside.ps1"))

    def test_a_folder_name_that_windows_could_read_differently_is_refused(self):
        for name in ("%USERNAME%", "a\nb"):
            with self.subTest(name), self.assertRaisesRegex(kit.Stop, "sign in its name"):
                kit.configuration(pathlib.Path("made-up") / name)

    def test_an_older_kit_is_never_written_over(self):
        kit.make(self.kit, self.package)
        before = (self.kit / "kit.json").read_bytes()
        with self.assertRaisesRegex(kit.Stop, "there already"):
            kit.make(self.kit, self.package)
        self.assertEqual((self.kit / "kit.json").read_bytes(), before)

    def test_look_refuses_whatever_changed_since(self):
        def add(name: str, content: bytes = b"x"):
            return lambda: test_package.PackageGuardCase.put(self.kit / name, content)

        setup = "umbrapen-test.wsb"
        for change, why in ((add("in/more.txt"), "aren't those"), (add("in/tools/more.dll"), "aren't those"),
                            (add("in/signtool.exe"), "aren't those"), (add(f"in/{kit.PACKED}"), "aren't those"),
                            (add("in/parts.ps1"), "aren't those"), ((self.kit / "in/createdump.exe").unlink, "aren't those"),
                            ((self.kit / "in/empty").mkdir, "empty folder"), (add("out/results.txt"), "isn't empty"),
                            (add("more.txt"), "something else"), (add(setup), "own file was changed"),
                            (lambda: link(self.kit / "in" / "linked", self.tmp / "sdk"), "a link")):
            with self.subTest(why):
                kit.make(self.kit, self.package)
                change()
                self.refused(why)
                if (self.kit / "in" / "linked").exists():
                    os.unlink(self.kit / "in" / "linked")
                shutil.rmtree(self.kit)

    def test_a_refused_package_gets_no_kit(self):
        with mock.patch.object(kit, "check_test_package", side_effect=kit.Stop("made up")), self.assertRaisesRegex(kit.Stop, "made up"):
            kit.make(self.kit, self.package)
        self.assertFalse(self.kit.exists())

    def test_look_knows_the_names_itself(self):
        kit.make(self.kit, self.package)
        (self.kit / "in" / "more.txt").write_bytes(b"x")
        note = json.loads((self.kit / "kit.json").read_text(encoding="utf-8"))
        note["files"]["more.txt"] = hashlib.sha256(b"x").hexdigest()
        (self.kit / "kit.json").write_text(json.dumps(note), encoding="utf-8")
        self.refused("aren't those")

    def test_look_refuses_scripts_that_are_older_than_the_repositorys(self):
        kit.make(self.kit, self.package)
        newer = self.tmp / "newer"
        shutil.copytree(FOLDER, newer, ignore=shutil.ignore_patterns("__pycache__"))
        with mock.patch.object(kit, "HERE", newer):
            kit.look(self.kit)
            (newer / "parts.ps1").write_text("# newer", encoding="ascii")
            self.refused("have changed since")

    def test_look_refuses_an_older_package_than_the_last_one_made(self):
        kit.make(self.kit, self.package)
        self.package.write_bytes(b"PK newer")
        self.refused("made again")
        self.package.unlink()
        kit.look(self.kit)

    def test_a_missing_kit_or_package_says_what_to_do(self):
        self.refused("kit.py make")
        with self.assertRaisesRegex(kit.Stop, "check.sh package"):
            kit.make(self.kit, self.tmp / "none.msix")
        self.assertFalse(self.kit.exists())

    def test_an_error_shows_no_path(self):
        for argv, said in ((["look", "x"], "STOPPED: say make, look or judge\n"), (["judge"], "STOPPED on an error: FileNotFoundError\n")):
            out = io.StringIO()
            with mock.patch.object(kit, "KIT", self.kit), contextlib.redirect_stdout(out):
                self.assertEqual(kit.main(argv), 1)
            self.assertEqual(out.getvalue(), said)


class SourcesCase(test_package.MadeUpPackage):
    """What gets into the kit from elsewhere."""

    def test_only_the_test_package_of_this_version_is_taken(self):
        with mock.patch.object(kit.check_self_contained, "pins", lambda _: (test_package.VERSION, test_package.NET)):
            kit.check_test_package(self.package())
            for identity, version in ((test_package.REAL, test_package.VERSION), (kit.check_package.TEST, "9.9.9")):
                self.manifest = self.filled(identity, version)
                with self.assertRaisesRegex(kit.Stop, "isn't the test package") as raised:
                    kit.check_test_package(self.package())
                self.assertNotIn("Quix", str(raised.exception))
            with self.assertRaisesRegex(kit.Stop, "can't be read"):
                kit.check_test_package(b"PK")

    def test_a_signing_file_without_microsofts_signature_is_refused(self):
        for name in kit.SIGNING:
            self.put(self.tmp / name, b"x")
        with mock.patch.object(kit.make_package, "makeappx", lambda: self.tmp / "makeappx.exe"):
            for bad in ("", "signtool.exe", "wintrust.dll"):
                with mock.patch.object(kit.make_package, "is_microsofts", lambda path: path.name != bad):
                    if not bad:
                        self.assertEqual(kit.signing_tools().keys(), set(kit.SIGNING))
                        continue
                    with self.subTest(bad), self.assertRaisesRegex(kit.Stop, "signature"):
                        kit.signing_tools()
            (self.tmp / "appxsip.dll").unlink()
            with self.assertRaisesRegex(kit.Stop, "isn't installed"):
                kit.signing_tools()

    def test_the_file_that_writes_dumps_comes_from_the_pinned_pack(self):
        pin = kit.check_self_contained.pinned_packages(ROOT)[0][kit.DUMPER_PACK]
        path = self.tmp / kit.DUMPER_PACK.lower() / pin.version / kit.DUMPER
        self.put(path, b"MZ dump")
        good = {kit.DUMPER_PACK: {kit.DUMPER: hashlib.sha256(b"MZ dump").hexdigest()}}
        with mock.patch.dict(os.environ, {"NUGET_PACKAGES": str(self.tmp)}):
            with mock.patch.object(kit.nuget_packages, "read", return_value=(good, [])):
                self.assertEqual(kit.dumper(), path)
                path.write_bytes(b"MZ other")
                with self.assertRaises(kit.Stop):
                    kit.dumper()
            path.write_bytes(b"MZ dump")
            with mock.patch.object(kit.nuget_packages, "read", return_value=(good, ["changed"])), self.assertRaises(kit.Stop):
                kit.dumper()

    def test_the_names_that_the_hook_asks_for_are_in_umbrapen(self):
        """Hook.cs finds the list of iPads by name, so a new name must be noticed here and not in the Sandbox."""
        hook = (FOLDER / "Hook.cs").read_text(encoding="ascii")
        for name, place, text in (("_agent", "App/App.xaml.cs", "private Agent? _agent;"),
                                  ("_store", "App/Agent.cs", "private readonly DeviceStore _store;"),
                                  ("Devices", "Platform/DeviceStore.cs", "public IReadOnlyList<PairedDevice> Devices"),
                                  ("TryAdd", "Platform/DeviceStore.cs", "bool IDeviceKeys.TryAdd(byte[] keyId, byte[] key, string deviceName)")):
            self.assertIn(f'"{name}"', hook)
            self.assertIn(text, (ROOT / "agent" / "src" / place).read_text(encoding="utf-8"))
        self.assertIn('Option = "--after-problem";', (ROOT / "agent/src/App/AfterProblem.cs").read_text(encoding="utf-8"))
        self.assertIn('"DOTNET_DbgMiniDumpName"', hook)
        self.assertIn('Title="Umbrapen"', (ROOT / "agent/src/App/MainWindow.xaml").read_text(encoding="utf-8"))

    def test_the_kits_own_files_are_plain_and_hold_no_local_path(self):
        for path in sorted(FOLDER.glob("*.*")):
            text = path.read_text(encoding="utf-8" if path.suffix in (".md", ".py") else "ascii")
            for pattern, what in check_private.GENERAL:
                self.assertIsNone(re.search(pattern, text, re.IGNORECASE), f"{path.name}: {what}")


# In place of parts.ps1. First the real functions, then a made-up one for each that asks or changes Windows. A real one that is
# forgotten here fails test_every_part_is_made_up. $state holds what the made-up Windows is doing.
FAKES = r"""
. $env:FAKE_PARTS
function Note($what) { Add-Content -LiteralPath $env:FAKE_LOG -Value $what }
$fault = $env:FAKE_FAULT
$state = @{ installed = $false; running = $false; trusted = $false; pairings = 0; auto = 0; id = 7; identity = 'none'; dumped = $false; plain = $false }
$kitIn = $env:FAKE_IN; $kitOut = $env:FAKE_OUT; $kitWork = $env:FAKE_WORK
$madeFolder = Join-Path $env:FAKE_ROOT 'app'
if (-not $env:FAKE_REAL_PLACE) { function Get-Place { 'WDAGUtilityAccount|WDAGUtilityAccount|C:\UmbrapenIn' } }
function Test-Administrator { $true }
function Test-Network { $fault -eq 'network' }
function Read-Cards {
    [pscustomobject] @{ Name = 'Microsoft Remote Display Adapter'; PNPDeviceID = 'SWD\MADE-UP' }
    if ($fault -eq 'graphics') { [pscustomobject] @{ Name = 'Microsoft Virtual Render Driver'; PNPDeviceID = 'PCI\VEN_1414&DEV_008E\1' } }
}
function Test-Writable($folder) { $folder -ne $kitIn -or $fault -eq 'in-folder' }
function Find-DotNet($roots) { if ("$roots" -like '*made-up*') { 'found' } else { 'missing' } }
function Find-VcRuntime($folders) { if ("$folders" -like '*made-up*') { 'found' } else { 'missing' } }
function Find-Package {
    if ($state.installed) { @([pscustomobject] @{ InstallLocation = $madeFolder; PackageFamilyName = 'UmbrapenTestOnly_made'; PackageFullName = 'UmbrapenTestOnly_1_made' }) }
    else { @() }
}
function Find-Program { if ($state.running) { @([pscustomobject] @{ Id = $state.id }) } else { @() } }
function Stop-Program { Note 'stop'; $state.running = $false }
function Get-CommandLine($process) {
    if ($fault -eq 'after-problem') { '"C:\made up\Umbrapen.exe" --after-problem 1' } else { '"C:\made up\Umbrapen.exe"' }
}
function Wait-For($what, $seconds) { [bool] (& $what) }
function Start-Sleep { if ($fault -eq 'started-again') { $state.id = 8 } elseif ($fault -eq 'ended') { $state.running = $false } }
function Find-Names($patterns) {
    if ("$patterns" -eq 'devices.dat') { if ($state.pairings) { @('one') } else { @() } }
    elseif ($state.installed) { @('one', 'two') } else { @() }
}
function Find-Dumps { @() }
function Read-Rules {
    [pscustomobject] @{ Name = 'other'; Description = ''; Grouping = ''; ApplicationName = ''; LocalAppPackageId = '' }
    if ($state.installed -and $fault -ne 'no-rule') {
        [pscustomobject] @{ Name = 'Umbrapen'; Description = ''; Grouping = ''; ApplicationName = (Join-Path $madeFolder 'Umbrapen.exe'); LocalAppPackageId = ''
            Enabled = $true; Direction = 1; Action = 1; Protocol = 6; LocalPorts = '47810'; RemoteAddresses = '*'
            Profiles = $(if ($fault -eq 'public') { 6 } else { 2 }); EdgeTraversalOptions = 0 }
    }
}
function Read-Tasks { 'one' }
function Read-Services { 'one'; 'two' }
function Find-Autostart {
    if ($state.auto) { 'made-up' }
    if ($fault -eq 'autostart' -and $state.pairings) { 'its own' }
}
function Add-MadeUpAutostart { $state.auto = 1 }
function Remove-MadeUpAutostart { $state.auto = 0 }
function Get-RunKey { throw 'the real registry' }
function Install-Package($path) {
    Note "install:$(Split-Path $path -Leaf)"
    if ($path -like '*signed*' -and $state.trusted) { $state.installed = $true; [void] (New-Item -ItemType Directory $madeFolder); 'done' }
    elseif ($fault -eq 'other-refusal') { Get-RefusalReason 'made up 0x80073CF0' }
    elseif ($path -like '*signed*') { Get-RefusalReason 'made up 0x800B0109' } else { Get-RefusalReason 'made up 0x800b0100: more' }
}
function New-Signer { Note 'signer'; 'made up' }
function Add-Signature { Note 'sign' }
function Add-Trust { Note 'trust'; $state.trusted = $true }
function Set-KitVariables($values) { Note 'variables'; $state.place = $(if ($fault -eq 'dump-place') { '' } else { $values['DOTNET_DbgMiniDumpName'] }) }
function Start-AsUser($target) {
    Note 'start'
    if ($fault -eq 'no-start') { throw 'made-up error in C:\some\folder' }
    $isPackage = $target -like 'shell:*'
    if (-not $isPackage) { [void] (New-Item -Force -ItemType Directory (Join-Path $env:LOCALAPPDATA 'Umbrapen')) }
    else {
        $place = if ($fault -eq 'other-place') { 'LocalCache\Local\Umbrapen' } else { 'LocalCache\Umbrapen' }
        [void] (New-Item -Force -ItemType File (Join-Path $env:LOCALAPPDATA "Packages\UmbrapenTestOnly_made\$place\devices.dat"))
        if ($fault -eq 'plain-too') { [void] (New-Item -Force -ItemType Directory (Join-Path $env:LOCALAPPDATA 'Umbrapen')) }
    }
    $home_ = if ($isPackage) { $madeFolder } else { Split-Path $target }
    $state.running = $true
    $state.identity = if ($isPackage) { 'UmbrapenTestOnly_1_made' } else { 'none' }
    if (-not (Test-Path (Join-Path $kitWork 'ask.txt'))) { return }
    if (-not $isPackage -and -not (Test-Path (Join-Path $home_ 'coreclr.dll'))) { return }
    $ask = Get-Content (Join-Path $kitWork 'ask.txt')
    if ($ask -eq 'pair') { $state.pairings = 1 }
    $sodium = if ($isPackage -or (Test-Path (Join-Path $home_ 'vcruntime140.dll'))) { 'loaded' } else { 'error DllNotFoundException' }
    @('ran=yes', 'privileged=no', "identity=$($state.identity)", 'dump-variable=1', "dump-name=$($state.place)", "sodium=$sodium",
        "sodium-file=$home_\libsodium.dll", "vcruntime-file=$home_\vcruntime140.dll", "pairings=$($state.pairings)") |
        Set-Content (Join-Path $kitWork 'hook.txt')
}
$realWait = ${function:Wait-For}
function Wait-For($what, $seconds) {
    # The program ends when it is told to crash.
    if (Test-Path (Join-Path $kitWork 'crash.now')) {
        $isCopy = $state.identity -eq 'none'
        if ($state.running -and ($isCopy -or $fault -eq 'dump')) { Set-Content (Join-Path $kitWork 'dumps\7.dmp') 'x' }
        $state.running = $false
    }
    & $realWait $what $seconds
}
function Uninstall-Package($name) {
    Note "uninstall:$name"
    $state.installed = $false; $state.running = $false; $state.pairings = 0
    Remove-Item $madeFolder
    if ($fault -ne 'data-left') { Remove-Item -Recurse (Join-Path $env:LOCALAPPDATA 'Packages\UmbrapenTestOnly_made') }
    'done'
}
function Expand-Package($package, $folder) {
    [void] (New-Item -ItemType Directory $folder)
    foreach ($name in 'Umbrapen.exe', 'coreclr.dll', 'vcruntime140.dll') { Set-Content (Join-Path $folder $name) 'x' }
}
function Add-Helpers { }
function Get-Window($process) { if ($process -eq 7) { if ($fault -eq 'box') { 'box' } else { 'shown' } } else { 'none' } }
function Get-PackageOf($process) { if ($process -eq 7) { $state.identity } else { 'none' } }
function Get-ModulePath($process, $name) { Join-Path $madeFolder $name }
"""
# These only work with what they are given.
REAL_PARTS = {"Select-OwnRules", "Get-Word", "Get-RuleAnswers", "Get-GraphicsAnswer", "Get-StartKind", "Get-RefusalReason"}


@unittest.skipUnless(os.name == "nt", "Windows PowerShell only")
class InsideCase(Folder):
    """inside.ps1 from its first line to its last, in a made-up Windows."""

    def setUp(self) -> None:
        super().setUp()
        self.into, self.out, self.work = self.tmp / "in", self.tmp / "out", self.tmp / "work"
        script = self.tmp / "script"
        for folder in (self.into / "tools", self.out, self.tmp / "local", script):
            folder.mkdir(parents=True)
        for name, content in ((kit.PACKED, b"PK made up"), ("run-id.txt", RUN.encode() + b"\n"), ("createdump.exe", b"MZ"),
                              ("tools/signtool.exe", b"MZ")):
            (self.into / name).write_bytes(content)
        text = (FOLDER / "inside.ps1").read_text(encoding="ascii")
        # Windows' own answer would be this PC's real folder, whatever the variable says.
        folder = "[Environment]::GetFolderPath('LocalApplicationData')"
        self.assertEqual(text.count(folder), 1)
        (script / "inside.ps1").write_text(text.replace(folder, "$env:LOCALAPPDATA"), encoding="ascii")
        (script / "parts.ps1").write_text(FAKES, encoding="ascii")
        self.script, self.log = script / "inside.ps1", self.tmp / "log.txt"

    def run_it(self, fault: str = "", real_place: str = "") -> tuple[int, str]:
        env = dict(clean_environment(), FAKE_PARTS=str(FOLDER / "parts.ps1"), FAKE_LOG=str(self.log), FAKE_FAULT=fault, FAKE_IN=str(self.into),
                   FAKE_OUT=str(self.out), FAKE_WORK=str(self.work), FAKE_ROOT=str(self.tmp), FAKE_REAL_PLACE=real_place,
                   LOCALAPPDATA=str(self.tmp / "local"))
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", str(self.script)],
                              env=env, stdin=subprocess.DEVNULL, capture_output=True, text=True, timeout=120)
        return done.returncode, done.stdout + done.stderr

    def failed(self) -> list[str]:
        note = {"run": RUN, "package": hashlib.sha256(b"PK made up").hexdigest()}
        return [text.partition(":")[0] for right, text in kit.judged(kit.read_results(self.out), note) if not right]

    def test_a_good_run_writes_exactly_the_lines_that_the_judge_wants(self):
        code, said = self.run_it()
        self.assertEqual((code, self.failed()), (0, []), said)
        log = self.log.read_text(encoding="utf-8").split()
        self.assertEqual([what for what in log if what.startswith(("install", "sign", "trust", "uninstall"))],
                         [f"install:{kit.PACKED}", "signer", "sign", "install:signed.msix", "trust", "install:signed.msix",
                          "uninstall:UmbrapenTestOnly_1_made"])

    def test_a_fault_reaches_the_judge(self):
        gone = ["start.same", "start.window", "start.window.control", "start.identity", "start.identity.control", "start.dotnet"]
        for fault, lines in (("after-problem", ["start.kind"]), ("started-again", gone), ("ended", gone), ("autostart", ["present.autostart"]),
                             ("other-refusal", ["install.unsigned", "install.untrusted"]), ("dump-place", ["crash.place"]), ("public", ["rule.networks"]), ("box", ["start.window"]), ("dump", ["crash.dumps"]),
                             ("data-left", ["left.package-data"]), ("other-place", ["present.pairings-place"]),
                             ("plain-too", ["present.plain-data", "left.plain-data"]),
                             ("no-rule", ["rules", *(line.name for line in kit.LINES if line.name.startswith("rule."))])):
            with self.subTest(fault):
                code, said = self.run_it(fault)
                self.assertEqual((code, self.failed()), (0, lines), said)
                self.clean_up()

    def clean_up(self) -> None:
        for folder in (self.out / "results.txt", self.work, self.tmp / "local"):
            shutil.rmtree(folder) if folder.is_dir() else folder.unlink()
        (self.tmp / "local").mkdir()

    def test_a_protection_that_fails_stops_it_before_anything_is_installed(self):
        for fault in ("network", "graphics", "in-folder"):
            with self.subTest(fault):
                code, said = self.run_it(fault)
                self.assertEqual(code, 1, said)
                self.assertIn("a setting that protects the PC does not work", said)
                self.assertEqual(self.failed()[:2], [fault, "package.sha256"])
                self.assertFalse(self.log.exists(), "it went on")
                self.clean_up()

    def powershell(self, commands: str, **more: str) -> list[str]:
        shell = f"Set-StrictMode -Version Latest; $ErrorActionPreference = 'Stop'; . '{FOLDER / 'parts.ps1'}'; {commands}"
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell],
                              env=clean_environment() | more, capture_output=True, text=True, timeout=120)
        self.assertEqual(done.stderr, "")
        return done.stdout.splitlines()

    def test_only_three_harmless_adapters_pass_as_no_graphics_card(self):
        basic, remote = ("Microsoft Basic Display Adapter", "ROOT\\1"), ("Microsoft Remote Display Adapter", "SWD\\1")
        video, virtual = ("Microsoft Hyper-V Video", "VMBUS\\1"), ("Microsoft Virtual Render Driver", "PCI\\VEN_1414&DEV_008E\\1")
        cases = (([basic], "none"), ([remote, video], "none"), ([virtual], "found"), ([basic, virtual], "found"), ([virtual, basic], "found"),
                 ([(basic[0], virtual[1])], "found"), ([("Microsoft Virtual Render Driver", "SWD\\1")], "found"),
                 ([("Microsoft Quix Adapter", "SWD\\1")], "found"), ([("", "")], "found"), ([], "unknown"))
        commands = "; ".join("Get-GraphicsAnswer @(" + ", ".join(
            f"[pscustomobject] @{{ Name = '{name}'; PNPDeviceID = '{device}' }}" for name, device in cards) + ")" for cards, _ in cases)
        self.assertEqual(self.powershell(commands), [answer for _, answer in cases])

    def test_a_command_line_that_cant_be_read_is_no_ordinary_start(self):
        self.assertEqual(self.powershell("Get-StartKind ''; Get-StartKind 'U.exe --after-problem-pen-down'; Get-StartKind 'U.exe';"
                                         " Get-StartKind (Get-CommandLine $PID); Get-StartKind (Get-CommandLine 1)"),
                         # The fourth is this very command, which holds the word: so it is really read.
                         ["unknown", "after-problem", "ordinary", "after-problem", "unknown"])

    def test_a_variable_doesnt_change_the_account(self):
        (said,) = self.powershell("Get-Place", USERNAME="WDAGUtilityAccount")
        name, account, folder = said.split("|")
        self.assertEqual((name, folder.lower()), ("WDAGUtilityAccount", str(FOLDER).lower()))
        self.assertNotIn(account, ("", "WDAGUtilityAccount"))

    def test_a_run_that_stops_halfway_keeps_its_lines_and_fails(self):
        code, said = self.run_it("no-start")
        self.assertEqual(code, 1)
        self.assertIn("The test stopped", said)
        self.assertEqual(self.failed()[0], "start.program")
        self.assertIn("end", self.failed())
        self.assertNotIn(b"made-up error", (self.out / "results.txt").read_bytes())

    def test_outside_the_sandbox_it_does_nothing(self):
        code, said = self.run_it(real_place="1")
        self.assertEqual((code, said.strip()), (1, "This script is only for Windows Sandbox. Nothing was changed."))
        self.assertFalse(self.log.exists() or self.work.exists() or any(self.out.iterdir()))

    def functions(self, text: str) -> list[str]:
        """The names, and what a file does besides naming functions."""
        reader = ("$tree = [Management.Automation.Language.Parser]::ParseInput([Console]::In.ReadToEnd(), [ref] $null, [ref] $null);"
                  "foreach ($one in $tree.EndBlock.Statements) { if ($one -is [Management.Automation.Language.FunctionDefinitionAst])"
                  " { $one.Name } else { 'more' } }")
        env = clean_environment()
        done = subprocess.run(["powershell", "-NoProfile", "-Command", reader], env=env, input=text, capture_output=True, text=True,
                              check=True, timeout=120)
        return done.stdout.split()

    def test_every_part_is_made_up_here_and_reading_the_real_ones_does_nothing(self):
        real = self.functions((FOLDER / "parts.ps1").read_text(encoding="ascii"))
        self.assertNotIn("more", real)
        self.assertGreater(len(real), 25)
        made_up = set(re.findall(r"function ([A-Za-z-]+)", FAKES))
        self.assertEqual(set(real) - made_up, REAL_PARTS)

    def test_the_search_for_names_finds_some_and_survives_none(self):
        (self.work / "deep").mkdir(parents=True)
        (self.work / "deep" / "UMBRAPEN.EXE-1.pf").write_bytes(b"x")
        shell = (f"$ErrorActionPreference = 'Stop'; . '{FOLDER / 'parts.ps1'}';"
                 " foreach ($one in '*umbrapen*', '*quix*') { \"$(@(Find-Names $one $env:ROOT).Count)\" };"
                 " \"$(@(Find-Names @('*.dmp', '*.pf') $env:ROOT).Count)\"")
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell],
                              env=clean_environment() | {"ROOT": str(self.work)}, capture_output=True, text=True, timeout=120)
        self.assertEqual(done.stdout.split(), ["1", "0", "1"], done.stderr)

    def test_the_parts_that_only_read_work_on_a_real_windows(self):
        """As strict as inside.ps1. What they find depends on the PC, so only that they end."""
        shell = (f"Set-StrictMode -Version Latest; $ErrorActionPreference = 'Stop'; . '{FOLDER / 'parts.ps1'}';"
                 " [void] (Test-Administrator); [void] (Test-Network); [void] (Get-GraphicsAnswer @(Read-Cards)); if (@(Read-Tasks).Count -and @(Read-Services).Count) { 'lists' }; [void] @(Find-Package).Count; [void] @(Find-Program).Count;"
                 " [void] @(Find-Autostart).Count; [void] (Find-DotNet @($env:ProgramFiles)); $rules = @(Read-Rules);"
                 " [void] @(Select-OwnRules $rules).Count; Find-VcRuntime @($env:TEMP);"
                 " (Get-RuleAnswers $rules[0] $env:TEMP).Count; if (Wait-For { $false } 1) { 'came' } else { 'waited' }")
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell],
                              env=clean_environment(), capture_output=True, text=True, timeout=120)
        self.assertEqual((done.stdout.split(), done.stderr), (["lists", "missing", "9", "waited"], ""))

    def test_the_helpers_compile_and_see_this_process(self):
        shell = (f". '{FOLDER / 'parts.ps1'}'; Add-Helpers '{FOLDER}' '{self.tmp}'; Get-PackageOf $PID; Get-Window $PID;"
                 " Split-Path -Leaf (Get-ModulePath (Get-Process -Id $PID) 'kernel32.dll');"
                 " Get-ModulePath (Get-Process -Id $PID) 'made-up.dll'; @(Read-Rules).Count -gt 0")
        env = clean_environment()
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell], env=env,
                              capture_output=True, text=True, timeout=120)
        self.assertEqual([line.lower() for line in done.stdout.split()], ["none", "none", "kernel32.dll", "none", "true"], done.stderr)
        self.assertTrue((self.tmp / "hook.dll").is_file())


if __name__ == "__main__":
    unittest.main()
