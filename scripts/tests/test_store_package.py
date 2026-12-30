"""Tests for agent/packaging/store-test: the two manifests, and the script's questions. Nothing is built or registered.
Run from the repo root: python scripts/tests/test_store_package.py"""

from __future__ import annotations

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

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "guards"))
import check_private  # noqa: E402

FOLDER = ROOT / "agent" / "packaging" / "store-test"
PEN = FOLDER / "pen" / "AppxManifest.xml"
APP = FOLDER / "app" / "AppxManifest.xml"
ATTACK = FOLDER / "attack" / "AppxManifest.xml"
RELEASE = ROOT / "agent" / "packaging" / "release" / "AppxManifest.template.xml"
SCRIPT = FOLDER / "package-test.ps1"
COMMON = FOLDER / "common.ps1"
DOC = ROOT / "docs" / "store-package-test.md"

SCHEMAS = "{http://schemas.microsoft.com/appx/manifest/"
BASE = SCHEMAS + "foundation/windows10}"
RESTRICTED = SCHEMAS + "foundation/windows10/restrictedcapabilities}"
UAP = SCHEMAS + "uap/windows10}"
UAP5 = SCHEMAS + "uap/windows10/5}"
UAP10 = SCHEMAS + "uap/windows10/10}"
DESKTOP4 = SCHEMAS + "desktop/windows10/4}"


def read(manifest: pathlib.Path) -> ElementTree.Element:
    return ElementTree.parse(manifest).getroot()


def only_program(package: ElementTree.Element) -> ElementTree.Element:
    (program,) = package.findall(f"{BASE}Applications/{BASE}Application")
    return program


class ManifestCase(unittest.TestCase):
    def test_they_ask_for_full_trust_and_nothing_else(self):
        for manifest in (PEN, APP, ATTACK):
            with self.subTest(manifest.parent.name):
                asked = [(entry.tag, entry.attrib) for entry in read(manifest).iterfind(f"{BASE}Capabilities/*")]
                self.assertEqual(asked, [(f"{RESTRICTED}Capability", {"Name": "runFullTrust"})])

    def test_they_change_nothing_else_in_windows(self):
        """An extension could add a firewall rule or a start at login. The pen test has one: its command. The attack test
        has the firewall rule, which is what it is for."""
        for manifest, expected in ((PEN, ["windows.appExecutionAlias"]), (APP, []), (ATTACK, ["windows.firewallRules"])):
            with self.subTest(manifest.parent.name):
                found = [entry.get("Category") for entry in read(manifest).iter() if entry.tag.endswith("}Extension")]
                self.assertEqual(found, expected)

    def test_they_cannot_be_taken_for_a_release_or_for_each_other(self):
        for manifest, name, shown in ((PEN, "UmbrapenPenTestPackage", "Umbrapen pen test package"),
                                      (APP, "UmbrapenPackageTest", "Umbrapen package test"),
                                      (ATTACK, "UmbrapenPackageTest", "Umbrapen attack test")):
            with self.subTest(manifest.parent.name):
                package = read(manifest)
                identity = package.find(f"{BASE}Identity")
                self.assertEqual(identity.get("Name"), name)
                self.assertEqual(identity.get("Publisher"), "CN=UmbrapenPackageTest")
                self.assertEqual(package.findtext(f"{BASE}Properties/{BASE}DisplayName"), shown)
                self.assertEqual(package.findtext(f"{BASE}Properties/{BASE}PublisherDisplayName"), "Made up for a test")

    def test_the_attack_test_asks_for_the_releases_rule_and_no_other(self):
        """Otherwise the attack test would say nothing about the rule of a release."""
        def rules(manifest: pathlib.Path) -> list[bytes]:
            return [ElementTree.canonicalize(ElementTree.tostring(entry), strip_text=True)
                    for entry in read(manifest).iter() if entry.tag.endswith("}FirewallRules")]

        self.assertEqual(len(rules(RELEASE)), 1)
        self.assertEqual(rules(ATTACK), rules(RELEASE))

    def test_the_app_runs_as_an_ordinary_program(self):
        for manifest in (APP, ATTACK):
            with self.subTest(manifest.parent.name):
                program = only_program(read(manifest))
                self.assertEqual(program.get("Executable"), "Umbrapen.exe")
                self.assertEqual(program.get(f"{UAP10}TrustLevel"), "mediumIL")
                self.assertEqual(program.get(f"{UAP10}RuntimeBehavior"), "packagedClassicApp")
        self.assertIsNone(only_program(read(ATTACK)).get(f"{UAP10}Parameters"))

    def test_the_pen_test_is_an_ordinary_program_with_a_command_for_the_terminal(self):
        program = only_program(read(PEN))
        extension = program.find(f"{BASE}Extensions/{UAP5}Extension")
        for entry in (program, extension):
            self.assertEqual(entry.get("Executable"), "PenTest.exe")
            self.assertEqual(entry.get("EntryPoint"), "Windows.FullTrustApplication")
        alias = extension.find(f"{UAP5}AppExecutionAlias")
        self.assertEqual(alias.get(f"{DESKTOP4}Subsystem"), "console")
        # Without it Windows refuses to register the package (0x80080204).
        self.assertEqual(program.get(f"{DESKTOP4}SupportsMultipleInstances"), "true")
        self.assertEqual([entry.get("Alias") for entry in alias], ["umbrapen-pen-test.exe"])
        self.assertEqual(program.find(f"{UAP}VisualElements").get("AppListEntry"), "none")

    def test_the_prefixes_that_old_windows_may_skip_are_all_declared(self):
        """Windows refuses a manifest that lists a prefix it doesn't declare."""
        for manifest in (PEN, APP, ATTACK):
            with self.subTest(manifest.parent.name):
                declared = set(re.findall(r"xmlns:(\w+)=", manifest.read_text(encoding="utf-8")))
                self.assertEqual(set(read(manifest).get("IgnorableNamespaces").split()), declared)

    def test_no_file_holds_a_local_path(self):
        for path in (PEN, APP, ATTACK, SCRIPT, COMMON, DOC):
            text = path.read_text(encoding="utf-8")
            for pattern, what in check_private.GENERAL:
                self.assertIsNone(re.search(pattern, text, re.IGNORECASE), f"{path.name}: {what}")


class ScriptTextCase(unittest.TestCase):
    def test_it_has_no_command_that_changes_the_pc_in_another_way(self):
        # Windows PowerShell reads a file without a BOM in the PC's code page.
        text = SCRIPT.read_text(encoding="ascii") + COMMON.read_text(encoding="ascii")
        for command in ("RunAs", "NetFirewallRule -", "New-NetFirewallRule", "netsh", "certutil", "Certificate", "Cert:",
                        "Set-ItemProperty", "New-ItemProperty", "reg add", "Start-Process", "Stop-Process", "AllowUnsigned"):
            pattern = rf"^(?!\s*#).*{re.escape(command)}"
            self.assertIsNone(re.search(pattern, text, re.MULTILINE), command)

    def test_it_uses_the_names_of_the_manifests(self):
        text = SCRIPT.read_text(encoding="ascii")
        for manifest in (PEN, APP):
            self.assertIn(f"$name = '{read(manifest).find(f'{BASE}Identity').get('Name')}'", text)


# Functions win over commands of the same name, so the script can only reach these. What it asked for goes into a file.
# A file named after a package stands for its registration. The firewall's rules are a JSON file.
FAKES = """
function global:Note($what) { Add-Content -LiteralPath $env:FAKE_LOG -Value $what }
function global:Get-AppxPackage {
    param($Name, $ErrorAction)
    if (Test-Path -LiteralPath "$env:FAKE_WINDOWS\\$Name") {
        [pscustomobject] @{
            PackageFullName = "${Name}_1.0.0.0_x64__fake"
            InstallLocation = (Get-Content -Raw -LiteralPath "$env:FAKE_WINDOWS\\$Name")
        }
    }
}
function global:Add-AppxPackage {
    param([switch] $Register, $Path, $ErrorAction)
    $kind = Split-Path (Split-Path $Path) -Leaf
    Note "add:$kind"
    # The attack test has a folder for each version.
    $name = if ($kind -eq 'pen') { 'UmbrapenPenTestPackage' } else { 'UmbrapenPackageTest' }
    Set-Content -NoNewline -LiteralPath "$env:FAKE_WINDOWS\\$name" -Value (Split-Path $Path)
}
function global:Remove-AppxPackage {
    param($Package, $ErrorAction)
    Note "remove:$Package"
    Remove-Item -LiteralPath "$env:FAKE_WINDOWS\\$($Package.Split('_')[0])"
}
function global:Get-Process {
    param($Name, $ErrorAction)
    if ($env:FAKE_RUNNING -eq $Name) { [pscustomobject] @{ Path = $env:FAKE_RUNNING_PATH } }
}
function global:New-Object {
    param($TypeName, $ArgumentList, $ComObject, $ErrorAction)
    if (-not $ComObject) { return Microsoft.PowerShell.Utility\\New-Object $TypeName $ArgumentList }
    if ($ComObject -ne 'HNetCfg.FwPolicy2') { throw "Unexpected: $ComObject" }
    [pscustomobject] @{ Rules = (Get-Content -Raw -LiteralPath $env:FAKE_FIREWALL | ConvertFrom-Json).rules }
}
function global:Get-NetTCPConnection {
    param($State, $ErrorAction)
    foreach ($port in $env:FAKE_PORTS.Split(' ')) { if ($port) { [pscustomobject] @{ LocalPort = $port } } }
}
function global:Get-ItemProperty {
    param($LiteralPath, $ErrorAction)
    if ($LiteralPath -eq 'HKLM:\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\AppModelUnlock') {
        [pscustomobject] @{ AllowDevelopmentWithoutDevLicense = [int] $env:FAKE_MODE }
    }
}
function global:git {
    $global:LASTEXITCODE = [int] ($env:FAKE_GIT -eq 'broken')
    if ($env:FAKE_GIT -eq 'broken') { return }
    if ($args -contains 'rev-parse') { 'c0ffee' } elseif ($args -contains 'status') { $env:FAKE_GIT }
}
function global:dotnet {
    $words = @($args | ForEach-Object { $_ })
    Note "dotnet $words"
    $global:LASTEXITCODE = 1
    if (-not $env:FAKE_BUILD) { return }
    $folder = $words[[array]::IndexOf($words, '-o') + 1]
    foreach ($file in $env:FAKE_BUILD.Split(' ')) { New-Item -Force -Path (Join-Path $folder $file) -Value 'made up' | Out-Null }
    $global:LASTEXITCODE = 0
}
$words = @($env:FAKE_WORDS.Split(' '))
& $env:FAKE_SCRIPT @words
exit $LASTEXITCODE
"""

NAMES = {"pen": "UmbrapenPenTestPackage", "app": "UmbrapenPackageTest", "attack": "UmbrapenPackageTest"}
PROGRAMS = {"pen": "PenTest", "app": "Umbrapen", "attack": "Umbrapen"}
OLD, NEW = "1.0.0.0", "1.1.0.0"  # The two versions of the attack test.


@unittest.skipUnless(os.name == "nt", "Windows PowerShell only")
class ScriptCase(unittest.TestCase):
    """A copy of the script in a scratch folder, with made-up Windows commands and a made-up data folder."""

    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.script = self.tmp / "a" / "b" / "c" / SCRIPT.name  # As deep as in the repository.
        self.script.parent.mkdir(parents=True)
        shutil.copy(SCRIPT, self.script)
        shutil.copy(COMMON, self.script.parent)
        for kind in NAMES:
            (self.script.parent / kind).mkdir()
            (self.script.parent / kind / "AppxManifest.xml").write_text(self.manifest(OLD), encoding="utf-8")
        self.firewall = self.tmp / "firewall.json"
        self.set_rules()
        self.local = self.tmp / "local"
        self.other = self.local / "Packages" / "SomebodyElse_fake"
        self.other.mkdir(parents=True)
        self.windows = self.tmp / "windows"
        self.windows.mkdir()
        self.log = self.tmp / "log.txt"

    def package(self, kind: str) -> pathlib.Path:
        return self.script.parent / "bin" / kind

    def data(self, kind: str) -> pathlib.Path:
        return self.local / "Packages" / f"{NAMES[kind]}_fake"

    def registered(self, kind: str) -> pathlib.Path:
        return self.windows / NAMES[kind]

    def folder(self, kind: str, version: str = OLD) -> pathlib.Path:
        return self.package(kind) / version if kind == "attack" else self.package(kind)

    @staticmethod
    def manifest(version: str) -> str:
        """Not a manifest, so that the real command would refuse it too."""
        return f'made up Version="{version}"'

    def prepare(self, kind: str) -> None:
        for version in (OLD, NEW) if kind == "attack" else (OLD,):
            for name in ("AppxManifest.xml", "logos/tile.png", f"{PROGRAMS[kind]}.exe",
                         "coreclr.dll" if kind == "attack" else "page/index.html"):
                path = self.folder(kind, version) / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(self.manifest(version), encoding="utf-8")

    def register(self, kind: str, version: str = OLD) -> None:
        self.prepare(kind)
        self.registered(kind).write_text(str(self.folder(kind, version)), encoding="ascii")
        (self.data(kind) / "LocalCache" / "Local" / "Umbrapen").mkdir(parents=True, exist_ok=True)

    def rule(self, version: str = OLD, **changes) -> dict:
        """A rule as Windows' list gives it, in the wanted form."""
        return {"Name": "Umbrapen attack test", "Description": "", "Grouping": "", "LocalAppPackageId": "",
                "ApplicationName": str(self.folder("attack", version) / "Umbrapen.exe"), "Enabled": True, "Direction": 1,
                "Action": 1, "Protocol": 6, "LocalPorts": "47810", "RemoteAddresses": "*", "Profiles": 2,
                "EdgeTraversalOptions": 0, **changes}

    def set_rules(self, *rules: dict) -> None:
        own = self.rule(Name="Umbrapen (iPad connection)", ApplicationName="X:\\own\\Umbrapen.exe", RemoteAddresses="LocalSubnet")
        self.firewall.write_text(json.dumps({"rules": [own, *rules]}), encoding="ascii")

    def look(self, code: int = 0, ports: str = "135", **options) -> str:
        """Every look in these tests also shows that it changes nothing and names no folder."""
        before = {path: path.read_bytes() for path in self.tmp.rglob("*") if path.is_file()}
        found, out = self.run_script("look attack", ports=ports, **options)
        self.assertEqual(found, code, out)
        self.assertEqual({path: path.read_bytes() for path in self.tmp.rglob("*") if path.is_file()}, before)
        self.assertNotIn(self.tmp.name, out)
        self.assertNotIn("iPad connection", out)
        return out

    def run_script(self, words: str, answer: str = "", mode: int = 1, running: str = "", running_path: str = "",
                   ports: str = "", build: str = "", changes: str = "") -> tuple[int, str]:
        env = dict(os.environ, LOCALAPPDATA=str(self.local), FAKE_LOG=str(self.log), FAKE_MODE=str(mode),
                   FAKE_WINDOWS=str(self.windows), FAKE_RUNNING=running, FAKE_SCRIPT=str(self.script), FAKE_WORDS=words,
                   FAKE_RUNNING_PATH=running_path, FAKE_PORTS=ports, FAKE_BUILD=build, FAKE_FIREWALL=str(self.firewall),
                   FAKE_GIT=changes)
        env.pop("PSModulePath", None)  # PowerShell 7's own would hide Windows PowerShell's modules.
        done = subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", FAKES], env=env,
                              input=answer + "\n", capture_output=True, text=True, timeout=120)
        return done.returncode, done.stdout + done.stderr

    def calls(self) -> list[str]:
        return self.log.read_text(encoding="utf-8").split() if self.log.is_file() else []

    def assert_refused(self, result: tuple[int, str], why: str) -> None:
        code, out = result
        self.assertEqual(code, 1, out)
        self.assertIn(why, out)
        self.assertIn("Nothing was changed.", out)
        self.assertEqual(self.calls(), [])

    def test_register_does_nothing_without_a_typed_yes(self):
        for kind in NAMES:
            self.prepare(kind)
            for answer in ("", "y", "no", "yes please"):
                with self.subTest(kind=kind, answer=answer):
                    self.assert_refused(self.run_script(f"register {kind}", answer), "That was not a yes.")

    def test_the_small_test_is_what_you_get_without_a_second_word(self):
        self.prepare("pen")
        self.prepare("app")
        code, out = self.run_script("register", "yes")
        self.assertEqual(code, 0, out)
        self.assertEqual(self.calls(), ["add:pen"])
        self.assertIn("umbrapen-pen-test self", out)

    def test_the_app_is_registered_only_when_it_is_named(self):
        self.prepare("app")
        self.assert_refused(self.run_script("register", "yes"), "no complete package")
        code, out = self.run_script("register app", "yes")
        self.assertEqual(code, 0, out)
        self.assertEqual(self.calls(), ["add:app"])

    def test_only_the_attack_test_is_built_with_the_switch(self):
        """Rule F6 of docs/own-network-check.md."""
        page = self.tmp / "web" / "dist" / "index.html"
        page.parent.mkdir(parents=True)
        page.write_text("made up", encoding="utf-8")
        (self.tmp / "agent").mkdir()
        for kind in NAMES:
            with self.subTest(kind):
                self.log.unlink(missing_ok=True)
                code, out = self.run_script(f"prepare {kind}")
                self.assertEqual(code, 1, out)  # The made-up build fails, so the script stops there.
                self.assertIn("The build failed", out)
                self.assertEqual(self.calls()[:2], ["dotnet", "publish"])
                # Always said: MSBuild would take a variable of this name from the window as well.
                self.assertEqual([word for word in self.calls() if "UmbrapenAttackTest" in word],
                                 [f"-p:UmbrapenAttackTest={'true' if kind == 'attack' else 'false'}"])

    def test_the_attack_test_says_what_its_rule_lets_in(self):
        self.prepare("attack")
        code, out = self.run_script("register attack", "yes")
        self.assertEqual(code, 0, out)
        self.assertEqual(self.calls(), [f"add:{OLD}"])
        self.assertIn("from any sender", out)
        self.assertIn('Start "Umbrapen attack test"', out)
        code, out = self.run_script("remove attack", "yes")
        self.assertEqual(code, 0, out)
        self.assertFalse(self.registered("attack").exists())
        self.assertIn("the firewall rule should be gone with it", out)
        self.assertNotIn("firewall-remove.ps1", out)

    def test_the_attack_test_is_built_as_a_release_with_its_own_net(self):
        """Condition 5 of ADR 0012 asks for the release. The other two stay development builds."""
        (self.tmp / "agent").mkdir()
        page = self.tmp / "web" / "dist" / "index.html"
        page.parent.mkdir(parents=True)
        page.write_text("made up", encoding="utf-8")
        for kind in NAMES:
            with self.subTest(kind):
                self.log.unlink(missing_ok=True)
                self.run_script(f"prepare {kind}")
                words = self.calls()
                self.assertEqual(words[words.index("-c") + 1], "Release" if kind == "attack" else "Debug")
                self.assertEqual("-p:SelfContainedRelease=true" in words, kind == "attack")

    def test_prepare_makes_two_versions_of_the_attack_test_that_differ_in_the_version_alone(self):
        (self.tmp / "agent").mkdir()  # No page of web: a release has none.
        shutil.copy(ATTACK, self.script.parent / "attack")
        code, out = self.run_script("prepare attack", build="Umbrapen.exe coreclr.dll")
        self.assertEqual(code, 0, out)
        self.assertEqual(self.calls().count("dotnet"), 1)  # One program for both.
        files = [{path.relative_to(folder).as_posix(): path.read_bytes() for path in folder.rglob("*") if path.is_file()}
                 for folder in (self.folder("attack", OLD), self.folder("attack", NEW))]
        first, second = (entry.pop("AppxManifest.xml") for entry in files)
        self.assertEqual(files[0], files[1])
        self.assertIn("logos/tile.png", files[0])
        self.assertEqual(first.replace(b'\r\n', b'\n'), ATTACK.read_bytes().replace(b'\r\n', b'\n'))
        self.assertEqual(second, first.replace(f' Version="{OLD}"'.encode(), f' Version="{NEW}"'.encode()))
        self.assertNotEqual(second, first)

    def test_prepare_says_which_commit_the_attack_test_is_and_refuses_one_with_changes(self):
        """Otherwise nobody knows later which code the result is about."""
        (self.tmp / "agent").mkdir()
        self.prepare("attack")
        for changes, why in ((" M agent/x.cs", "not exactly a commit"), ("?? new.cs", "not exactly a commit"),
                             ("broken", "Git could not say")):
            with self.subTest(changes):
                result = self.run_script("prepare attack", build="Umbrapen.exe coreclr.dll", changes=changes)
                self.assert_refused(result, why)
                self.assertNotIn(".cs", result[1])
                self.assertTrue(self.folder("attack").is_dir())
        code, out = self.run_script("prepare attack", build="Umbrapen.exe coreclr.dll")
        self.assertEqual(code, 0, out)
        self.assertIn("Built from commit c0ffee\n", out)
        self.log.unlink()
        self.run_script("prepare pen", changes=" M agent/x.cs")  # The small test may have changes.
        self.assertIn("dotnet", self.calls())

    def test_prepare_refuses_an_attack_test_without_its_own_net(self):
        (self.tmp / "agent").mkdir()
        code, out = self.run_script("prepare attack", build="Umbrapen.exe")
        self.assertEqual(code, 1, out)
        self.assertIn("coreclr.dll is missing", out)

    def test_update_puts_the_second_version_over_the_first_and_leaves_the_data(self):
        self.register("attack")
        self.assert_refused(self.run_script("update attack", "no"), "That was not a yes.")
        code, out = self.run_script("update attack", "yes")
        self.assertEqual((code, self.calls()), (0, [f"add:{NEW}"]), out)
        self.assertTrue((self.data("attack") / "LocalCache" / "Local" / "Umbrapen").is_dir())
        self.log.unlink()
        self.assert_refused(self.run_script("update attack", "yes"), "first version of the attack test is not registered")

    def test_update_refuses_what_would_spoil_the_test_or_touch_the_users_own_files(self):
        self.prepare("attack")
        self.assert_refused(self.run_script("update attack", "yes"), "is not registered")
        self.register("app")  # It has the same name.
        self.assert_refused(self.run_script("update attack", "yes"), "is not registered")
        self.register("attack")
        self.assert_refused(self.run_script("update attack", "yes", running="Umbrapen"), "Umbrapen is running")
        self.assert_refused(self.run_script("update attack", "yes", mode=0), "Developer mode is off")
        (self.local / "Umbrapen").mkdir()
        self.assert_refused(self.run_script("update attack", "yes"), "Umbrapen-before-test")
        (self.local / "Umbrapen").rmdir()
        (self.folder("attack", NEW) / "AppxManifest.xml").write_text(self.manifest(OLD), encoding="utf-8")
        self.assert_refused(self.run_script("update attack", "yes"), "isn't the one in this repository")

    def test_only_the_attack_test_has_look_and_update(self):
        for words in ("look", "update", "look app", "update app"):
            with self.subTest(words):
                self.assert_refused(self.run_script(words, "yes"), "Only the attack test has this.")

    def test_look_says_which_version_is_installed_and_runs_and_whether_the_port_is_open(self):
        for version in (OLD, NEW):
            with self.subTest(version):
                self.register("attack", version)
                self.set_rules(self.rule(version))
                out = self.look(ports="135 47810", running="Umbrapen",
                                running_path=str(self.folder("attack", version) / "Umbrapen.exe"))
                self.assertIn(f"Installed: the test's, version {version}", out)
                self.assertIn(f"Running: the test's, version {version}", out)
                self.assertIn("Port 47810: open", out)
                self.assertIn("RESULT: exactly one rule, in the wanted form, for the installed version.", out)
        out = self.look(running="Umbrapen", running_path="X:\\own\\Umbrapen.exe")
        self.assertIn("Running: another one", out)
        self.assertIn("Port 47810: closed", out)
        self.assertIn("Running: none", self.look())

    def test_look_refuses_every_rule_but_the_one_of_the_installed_version(self):
        self.register("attack", NEW)
        for rules, line in (([], "Firewall rules of this test: 0"),
                            ([self.rule(OLD)], f"wanted the test's, version {NEW}, found the test's, version {OLD}"),
                            ([self.rule(OLD), self.rule(NEW)], "Firewall rules of this test: 2"),
                            ([self.rule(NEW), self.rule(NEW)], "Firewall rules of this test: 2"),
                            ([self.rule(NEW, Profiles=6)], "networks: wanted private, found private and public"),
                            ([self.rule(NEW, ApplicationName=None)], "found none")):
            with self.subTest(line):
                self.set_rules(*rules)
                out = self.look()
                self.assertIn(line, out)
                self.assertIn("RESULT: not as wanted.", out)
        self.register("app")  # The same name, from another folder.
        for rule in (self.rule(NEW), self.rule(ApplicationName="X:\\elsewhere\\Umbrapen.exe")):
            self.set_rules(rule)
            self.assertIn("RESULT: not as wanted.", self.look())

    def test_look_gives_no_good_result_for_an_attack_test_that_is_not_one_of_the_two_versions_here(self):
        """From another copy of the repository, or from before there were two versions. Both programs are then "another one"."""
        for place in ("X:\\elsewhere\\bin\\attack\\1.0.0.0", str(self.package("attack"))):
            with self.subTest(place):
                self.registered("attack").write_text(place, encoding="ascii")
                self.set_rules(self.rule(ApplicationName=f"{place}\\Umbrapen.exe"))
                self.assertIn("RESULT: not as wanted.", self.look())

    def test_look_after_removal_says_whether_the_rule_is_gone(self):
        self.assertIn("RESULT: the test is not installed, and it has no firewall rule.", self.look())
        self.set_rules(self.rule())
        out = self.look()
        self.assertIn("RESULT: a firewall rule stayed", out)
        self.assertIn('choose "Disable Rule"', out)
        self.assertNotIn("before-test", out)
        (self.local / "Umbrapen-before-test").mkdir()
        self.assertIn("still in Umbrapen-before-test", self.look())

    def test_look_is_never_a_result_when_windows_cannot_be_asked(self):
        self.register("attack")
        self.set_rules(self.rule())
        self.assertNotIn("RESULT", self.look(code=1, ports=""))
        self.firewall.write_text('{"rules": []}', encoding="ascii")
        self.assertNotIn("RESULT", self.look(code=1))

    def test_removing_the_attack_test_takes_both_versions_and_leaves_the_users_own_folder(self):
        for version in (OLD, NEW):
            with self.subTest(version):
                self.register("attack", version)
                kept = self.local / "Umbrapen-before-test" / "devices.dat"
                kept.parent.mkdir(exist_ok=True)
                kept.write_text("the user's", encoding="utf-8")
                code, out = self.run_script("remove attack", "yes")
                self.assertEqual(code, 0, out)
                self.assertNotIn("another folder", out)
                self.assertFalse(self.registered("attack").exists())
                self.assertFalse(self.package("attack").exists())
                self.assertFalse(self.data("attack").exists())
                self.assertEqual(kept.read_text(encoding="utf-8"), "the user's")
                self.assertIn("name Umbrapen-before-test Umbrapen again", out)

    def test_remove_names_its_package_and_warns_of_another_one_that_stays(self):
        self.register("pen")
        self.register("attack")
        code, out = self.run_script("remove", "yes")
        self.assertEqual(code, 0, out)
        self.assertIn("The program is gone: UmbrapenPenTestPackage.", out)
        self.assertIn('STILL REGISTERED: UmbrapenPackageTest. Remove it too, with "remove attack".', out)
        self.assertTrue(self.registered("attack").is_file())
        self.register("pen")
        code, out = self.run_script("remove attack", "yes")
        self.assertEqual(code, 0, out)
        self.assertIn("The program is gone: UmbrapenPackageTest.", out)
        self.assertIn('STILL REGISTERED: UmbrapenPenTestPackage. Remove it too, with "remove".', out)
        code, out = self.run_script("remove", "yes")
        self.assertEqual(code, 0, out)
        self.assertNotIn("STILL REGISTERED", out)

    def test_remove_app_says_when_the_package_was_the_attack_tests(self):
        """The two have one name, so Windows takes away whichever is there."""
        self.register("attack")
        code, out = self.run_script("remove app", "yes")
        self.assertEqual(code, 0, out)
        self.assertFalse(self.registered("attack").exists())
        self.assertIn("the firewall rule should be gone with it", out)
        self.assertTrue(self.package("attack").is_dir())

    def test_only_removing_the_attack_test_deletes_the_build_with_the_switch(self):
        artifacts = self.tmp / "agent" / "artifacts"
        for name in ("attack-test/bin/a.dll", "publish/b.dll"):
            (artifacts / name).parent.mkdir(parents=True)
            (artifacts / name).write_text("made up", encoding="utf-8")
        for kind in ("pen", "app"):
            code, out = self.run_script(f"remove {kind}", "yes")
            self.assertEqual(code, 0, out)
            self.assertTrue((artifacts / "attack-test/bin/a.dll").is_file())
        self.assert_refused(self.run_script("remove attack", "no"), "That was not a yes.")
        self.assertTrue((artifacts / "attack-test/bin/a.dll").is_file())
        code, out = self.run_script("remove attack", "yes")
        self.assertEqual(code, 0, out)
        self.assertFalse((artifacts / "attack-test").exists())
        self.assertTrue((artifacts / "publish/b.dll").is_file())

    def test_the_build_with_the_switch_is_not_deleted_through_a_link(self):
        kept = self.tmp / "away" / "attack-test" / "file.txt"
        kept.parent.mkdir(parents=True)
        kept.write_text("somebody's", encoding="utf-8")
        artifacts = self.tmp / "agent" / "artifacts"
        for link, target in ((artifacts, self.tmp / "away"), (artifacts / "attack-test", kept.parent)):
            with self.subTest(link.name):
                link.parent.mkdir(parents=True, exist_ok=True)
                subprocess.run(["cmd", "/c", "mklink", "/J", str(link), str(target)], check=True, capture_output=True)
                self.assert_refused(self.run_script("remove attack", "yes"), "is a link to another place")
                self.assertTrue(kept.is_file())
                link.rmdir()  # The link alone.

    def test_the_app_and_the_attack_test_cannot_be_registered_together(self):
        for kind, other in (("app", "attack"), ("attack", "app")):
            with self.subTest(kind):
                self.register(kind)
                self.prepare(other)
                self.assert_refused(self.run_script(f"register {other}", "yes"), "registered already")

    def test_register_says_that_developer_mode_is_off(self):
        self.prepare("pen")
        self.assert_refused(self.run_script("register", "yes", mode=0), "Developer mode is off")

    def test_only_the_app_needs_the_real_list_of_ipads_out_of_the_way(self):
        (self.local / "Umbrapen").mkdir()
        self.prepare("app")
        self.assert_refused(self.run_script("register app", "yes"), "Umbrapen-before-test")
        self.prepare("pen")
        code, out = self.run_script("register", "yes")
        self.assertEqual(code, 0, out)

    def test_register_stops_when_an_earlier_test_was_not_undone(self):
        self.prepare("app")
        (self.local / "Umbrapen").mkdir()
        (self.local / "Umbrapen-before-test").mkdir()
        code, out = self.run_script("register app", "yes")
        self.assert_refused((code, out), "an earlier test wasn't undone")
        self.assertNotIn("Rename that folder", out)

    def test_register_with_the_folder_out_of_the_way_says_to_leave_it_so(self):
        self.prepare("app")
        (self.local / "Umbrapen-before-test").mkdir()
        code, out = self.run_script("register app", "yes")
        self.assertEqual(code, 0, out)
        self.assertIn('its old name back before you ran "remove app"', out)

    def test_register_refuses_a_manifest_that_is_not_the_committed_one(self):
        self.prepare("pen")
        (self.package("pen") / "AppxManifest.xml").write_text("Made up", encoding="utf-8")
        self.assert_refused(self.run_script("register", "yes"), "isn't the one in this repository")

    def test_nothing_is_deleted_through_a_link(self):
        """bin as a junction, and then only the package's own folder."""
        away = self.tmp / "away"
        kept = away / "pen" / "file.txt"
        kept.parent.mkdir(parents=True)
        kept.write_text("somebody's", encoding="utf-8")
        page = self.tmp / "a" / "web" / "dist"  # So that only the link can stop prepare.
        page.mkdir(parents=True)
        for link, target in ((self.package("pen").parent, away), (self.package("pen"), away / "pen")):
            link.parent.mkdir(exist_ok=True)
            subprocess.run(["cmd", "/c", "mklink", "/J", str(link), str(target)], check=True, capture_output=True)
            for words in ("prepare", "remove"):
                with self.subTest(link=link.name, words=words):
                    self.assert_refused(self.run_script(words, "yes"), "is a link to another place")
                    self.assertTrue(kept.is_file())
            link.rmdir()  # The link alone.

    def test_remove_names_the_other_folder_that_a_package_came_from(self):
        self.register("pen")
        code, out = self.run_script("remove", "no")
        self.assertNotIn("another folder", out)
        self.registered("pen").write_text("X:\\elsewhere\\pen", encoding="ascii")
        code, out = self.run_script("remove", "yes")
        self.assertEqual(code, 0, out)
        self.assertIn("registered from another folder, which stays: X:\\elsewhere\\pen", out)

    def test_nothing_happens_while_the_program_runs(self):
        for kind, why in (("pen", "The pen test is running"), ("app", "Umbrapen is running")):
            with self.subTest(kind):
                self.register(kind)
                running = PROGRAMS[kind]
                self.assert_refused(self.run_script(f"remove {kind}", "yes", running=running), why)
                self.registered(kind).unlink()
                self.assert_refused(self.run_script(f"register {kind}", "yes", running=running), why)

    def test_prepare_leaves_a_registered_package_alone(self):
        for kind, again in (("pen", '"remove" first'), ("app", '"remove app" first')):
            with self.subTest(kind):
                self.register(kind)
                self.assert_refused(self.run_script(f"prepare {kind}"), again)
                self.assertTrue(self.package(kind).is_dir())

    def test_remove_does_nothing_without_a_typed_yes(self):
        self.register("pen")
        self.assert_refused(self.run_script("remove", "no"), "That was not a yes.")
        self.assertTrue(self.package("pen").is_dir())
        self.assertTrue(self.data("pen").is_dir())

    def test_remove_takes_away_one_package_and_nothing_else(self):
        for kind, other in (("pen", "app"), ("app", "pen")):
            with self.subTest(kind):
                self.register(kind)
                self.register(other)
                self.log.unlink(missing_ok=True)
                code, out = self.run_script(f"remove {kind}", "yes")
                self.assertEqual(code, 0, out)
                self.assertEqual(self.calls(), [f"remove:{NAMES[kind]}_1.0.0.0_x64__fake"])
                self.assertFalse(self.package(kind).exists())
                self.assertFalse(self.data(kind).exists())
                self.assertTrue(self.package(other).is_dir())
                self.assertTrue(self.data(other).is_dir())
                self.assertTrue(self.registered(other).is_file())
                self.assertTrue(self.other.is_dir())
                # The firewall is no part of the small test.
                self.assertEqual("firewall" in out, kind == "app")

    def test_removing_the_app_says_what_to_put_back_and_deletes_no_folder_of_the_user(self):
        self.register("app")
        own, kept = self.local / "Umbrapen", self.local / "Umbrapen-before-test"
        own.mkdir()
        kept.mkdir()
        code, out = self.run_script("remove app", "yes")
        self.assertEqual(code, 0, out)
        self.assertIn("in the package's own folder: yes", out)
        self.assertIn("name Umbrapen-before-test Umbrapen again", out)
        self.assertIn("Umbrapen-from-test", out)
        self.assertNotIn("delete it", out)
        self.assertTrue(own.is_dir())
        self.assertTrue(kept.is_dir())

    def test_removing_the_app_says_whether_its_files_were_where_umbrapen_puts_them(self):
        """OwnFolder.cs: LocalCache/Umbrapen. Windows would redirect files to LocalCache/Local/Umbrapen."""
        for made, own, chosen in (("LocalCache/other.txt", "no", "no"), ("LocalCache/Local/Umbrapen/devices.dat", "yes", "no"),
                                  ("LocalCache/Umbrapen/events.log", "yes", "yes"), ("LocalCache/Umbrapen/devices.dat", "yes", "yes")):
            with self.subTest(made):
                self.prepare("app")
                file = self.data("app") / made
                file.parent.mkdir(parents=True, exist_ok=True)
                file.write_text("made up", encoding="utf-8")
                code, out = self.run_script("remove app", "yes")
                self.assertEqual(code, 0, out)
                self.assertIn(f"in the package's own folder: {own}", out)
                self.assertIn(f"exactly where Umbrapen puts them, in LocalCache\\Umbrapen: {chosen}", out)


if __name__ == "__main__":
    unittest.main()
