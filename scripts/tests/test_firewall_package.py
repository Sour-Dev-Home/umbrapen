"""Tests for the firewall experiment in agent/packaging/store-test: its manifest, its program and firewall-test.ps1.
Nothing is built or registered, and the firewall is a made-up one.
Run from the repo root: python scripts/tests/test_firewall_package.py"""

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
MANIFEST = FOLDER / "firewall" / "AppxManifest.xml"
SCRIPT = FOLDER / "firewall-test.ps1"
COMMON = FOLDER / "common.ps1"
DOC = ROOT / "docs" / "own-network-check.md"
PROJECT = ROOT / "agent" / "tools" / "PenTest" / "Umbrapen.PenTest.csproj"

SCHEMAS = "{http://schemas.microsoft.com/appx/manifest/"
BASE = SCHEMAS + "foundation/windows10}"
RESTRICTED = SCHEMAS + "foundation/windows10/restrictedcapabilities}"
UAP = SCHEMAS + "uap/windows10}"
DESKTOP2 = SCHEMAS + "desktop/windows10/2}"

NAME = "UmbrapenFirewallTestPackage"
OLD, NEW = "1.0.0.0", "1.1.0.0"
# Whatever can wait for a connection in .NET: rule S8 of docs/own-network-check.md, and what sits below it.
LISTENERS = re.compile(r"\bSocket\b|\.Bind\(|TcpListener|HttpListener|UdpClient|QuicListener|KestrelServer|UseKestrel|"
                       r"WebApplication|SocketTransportFactory|ws2_32|Microsoft\.AspNetCore")


def project_folders(project: pathlib.Path) -> set[pathlib.Path]:
    """The project's folder, and those of every project it uses."""
    found = {project.parent}
    for entry in ElementTree.parse(project).iter("ProjectReference"):
        found |= project_folders((project.parent / entry.get("Include").replace("\\", "/")).resolve())
    return found


def listeners(folders: set[pathlib.Path]) -> list[str]:
    files = [file for folder in folders for kind in ("*.cs", "*.csproj") for file in folder.rglob(kind)]
    return [file.name for file in files if not {"bin", "obj"} & set(file.relative_to(ROOT).parts)
            and LISTENERS.search(file.read_text(encoding="utf-8-sig"))]


class ManifestCase(unittest.TestCase):
    def setUp(self) -> None:
        self.package = ElementTree.parse(MANIFEST).getroot()

    def test_it_asks_for_one_rule_in_the_wanted_form(self):
        """TCP, our one port, private networks only. Any second rule, range or profile is more than F2 allows."""
        extensions = [entry for entry in self.package.iter() if entry.tag.endswith("}Extension")]
        self.assertEqual([entry.attrib for entry in extensions], [{"Category": "windows.firewallRules"}])
        (rules,) = extensions[0]
        self.assertEqual((rules.tag, rules.attrib), (f"{DESKTOP2}FirewallRules", {"Executable": "PenTest.exe"}))
        self.assertEqual([(entry.tag, entry.attrib) for entry in rules], [(f"{DESKTOP2}Rule", {
            "Direction": "in", "IPProtocol": "TCP", "LocalPortMin": "47810", "LocalPortMax": "47810",
            "Profile": "private"})])

    def test_the_rule_is_about_the_programs_own_port(self):
        port = re.search(r"\[int\] \$Port = (\d+)", (ROOT / "scripts" / "firewall-allow.ps1").read_text(encoding="utf-8"))
        (rule,) = self.package.iter(f"{DESKTOP2}Rule")
        self.assertEqual({rule.get("LocalPortMin"), rule.get("LocalPortMax")}, {port[1]})

    def test_it_cannot_be_taken_for_a_release_or_for_another_test(self):
        identity = self.package.find(f"{BASE}Identity")
        self.assertEqual((identity.get("Name"), identity.get("Publisher"), identity.get("Version")),
                         (NAME, "CN=UmbrapenPackageTest", OLD))
        self.assertEqual(self.package.findtext(f"{BASE}Properties/{BASE}DisplayName"), "Umbrapen firewall test package")
        for other in ("pen", "app"):
            self.assertNotIn(f'"{NAME}"', (FOLDER / other / "AppxManifest.xml").read_text(encoding="utf-8"))

    def test_it_asks_for_full_trust_and_nothing_else(self):
        asked = [(entry.tag, entry.attrib) for entry in self.package.iterfind(f"{BASE}Capabilities/*")]
        self.assertEqual(asked, [(f"{RESTRICTED}Capability", {"Name": "runFullTrust"})])

    def test_its_only_program_is_the_pen_test_and_no_menu_shows_it(self):
        (program,) = self.package.iter(f"{BASE}Application")
        self.assertEqual(program.get("Executable"), "PenTest.exe")
        self.assertEqual(program.get("EntryPoint"), "Windows.FullTrustApplication")
        self.assertEqual(program.find(f"{UAP}VisualElements").get("AppListEntry"), "none")

    def test_the_prefixes_that_old_windows_may_skip_are_all_declared(self):
        declared = set(re.findall(r"xmlns:(\w+)=", MANIFEST.read_text(encoding="utf-8")))
        self.assertEqual(set(self.package.get("IgnorableNamespaces").split()), declared)

    def test_the_program_has_no_code_that_listens(self):
        folders = project_folders(PROJECT)
        self.assertGreater(len(folders), 1)
        self.assertEqual(listeners(folders), [])
        # The control: the same search finds the program that does listen.
        self.assertIn("PageListener.cs", listeners({ROOT / "agent" / "src" / "Network"}))

    def test_nothing_from_outside_the_sources_can_bring_a_listener(self):
        """A new package of the program, or a setting for all projects, has to be looked at here first."""
        lock = json.loads((PROJECT.parent / "packages.lock.json").read_text(encoding="utf-8"))
        packages = {name for target in lock["dependencies"].values() for name, entry in target.items()
                    if entry["type"] != "Project"}
        self.assertEqual(packages, {"NSec.Cryptography", "libsodium"})  # Encryption only.
        shared = sorted((ROOT / "agent").glob("Directory.*"))
        self.assertGreater(len(shared), 1)
        for file in shared:
            self.assertIsNone(LISTENERS.search(file.read_text(encoding="utf-8-sig")), file.name)


# What a script would do, as PowerShell itself reads it, also inside a text such as "$(Get-Date)". The script isn't run.
READER = """
$text = [Console]::In.ReadToEnd()
$tree = [Management.Automation.Language.Parser]::ParseInput($text, [ref] $null, [ref] $null)
foreach ($one in $tree.FindAll({ $true }, $true)) {
    if ($one -is [Management.Automation.Language.FunctionDefinitionAst]) { "$($one.Name)|" }
    $what = switch ($one.GetType().Name) {
        'CommandAst' { $name = $one.GetCommandName(); if ($name) { $name } else { '(chosen while running)' } }
        'InvokeMemberExpressionAst' { ".$($one.Member)()" }
        'AssignmentStatementAst' { if ($one.Left -isnot [Management.Automation.Language.VariableExpressionAst]) { 'sets a field' } }
        'FileRedirectionAst' { 'writes a file' }
    }
    if (-not $what) { continue }
    $parent = $one.Parent
    while ($parent -and $parent -isnot [Management.Automation.Language.FunctionDefinitionAst]) { $parent = $parent.Parent }
    "$(if ($parent) { $parent.Name })|$what"
}
"""
# All that look may use, besides the script's own functions. Everything here only reads, or shows a text.
READS = {"Get-AppxPackage", "Get-ChildItem", "Get-NetFirewallApplicationFilter", "Get-NetFirewallRule", "Test-Path", "Join-Path",
         "New-Object", "Where-Object", "ForEach-Object", "Select-Object", "Write-Host",
         ".IndexOf()", ".StartsWith()", ".ExpandEnvironmentVariables()", ".GetCurrent()", ".IsInRole()", ".ContainsKey()", ".Max()"}


def uses(text: str) -> dict[str, set[str]]:
    """What each function of a script uses. What is outside of all functions has the name ""."""
    env = {name: value for name, value in os.environ.items() if name != "PSModulePath"}
    done = subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", READER], env=env, input=text,
                          capture_output=True, text=True, timeout=120, check=True)
    found: dict[str, set[str]] = {}
    for line in done.stdout.splitlines():
        function, what = line.split("|", 1)
        found.setdefault(function, set()).update({what} - {""})
    return found


def beyond_reading(text: str, start: str) -> set[str]:
    """What a function uses, itself or through others, that READS doesn't name."""
    parts = uses(text)
    reached, todo, found = set(), [start], set()
    while todo:
        name = todo.pop()
        reached.add(name)
        found |= {what for what in parts.get(name, set()) if what not in parts and what not in READS}
        todo += [what for what in parts.get(name, set()) if what in parts and what not in reached]
    return found


class ScriptTextCase(unittest.TestCase):
    def setUp(self) -> None:
        # Windows PowerShell reads a file without a BOM in the PC's code page.
        self.text = SCRIPT.read_text(encoding="ascii")

    def test_it_never_changes_the_firewall_or_windows_settings(self):
        code = re.sub(r"<#.*?#>", "", self.text, flags=re.DOTALL)
        for command in ("New-NetFirewall", "Set-NetFirewall", "Enable-NetFirewall", "Disable-NetFirewall", "Rename-NetFirewall",
                        "Copy-NetFirewall", ".Rules.Add", ".Rules.Remove", "netsh", "RunAs", "Certificate", "Cert:",
                        "Set-ItemProperty", "New-ItemProperty", "reg add", "Start-Process", "AllowUnsigned", "-AllUsers"):
            self.assertIsNone(re.search(rf"^(?!\s*#).*{re.escape(command)}", code, re.MULTILINE), command)

    @unittest.skipUnless(os.name == "nt", "Windows PowerShell only")
    def test_the_command_that_takes_a_rule_away_is_only_shown(self):
        self.assertIn("Remove-NetFirewallRule", self.text)
        firewall = {what for part in uses(self.text).values() for what in part if "NetFirewall" in what}
        self.assertEqual(firewall, {"Get-NetFirewallRule", "Get-NetFirewallApplicationFilter"})

    @unittest.skipUnless(os.name == "nt", "Windows PowerShell only")
    def test_look_never_writes(self):
        """Neither look nor what it uses, also inside a shown text."""
        text = self.text + COMMON.read_text(encoding="ascii")
        self.assertEqual(beyond_reading(text, "Invoke-Look"), set())
        # The controls: the functions that do write, and three hidden ways to write.
        for name in ("Invoke-Prepare", "Invoke-Remove", "Invoke-Add"):
            self.assertNotEqual(beyond_reading(text, name), set(), name)
        for line, found in (('Write-Host "x $(Remove-NetFirewallRule -Name x)"', "Remove-NetFirewallRule"),
                            ("$rule.Enabled = $false", "sets a field"), ("'x' > note.txt", "writes a file"),
                            ("$policy.Rules.Remove('x')", ".Remove()"), ("& $command", "(chosen while running)")):
            with self.subTest(line):
                changed = text.replace("function Invoke-Look {", f"function Invoke-Look {{\n    {line}")
                self.assertIn(found, beyond_reading(changed, "Invoke-Look"))

    def test_it_uses_the_name_of_the_manifest(self):
        self.assertIn(f"$name = '{NAME}'", self.text)

    def test_no_file_holds_a_local_path(self):
        for path in (MANIFEST, SCRIPT, COMMON, DOC):
            text = path.read_text(encoding="utf-8")
            for pattern, what in check_private.GENERAL:
                self.assertIsNone(re.search(pattern, text, re.IGNORECASE), f"{path.name}: {what}")


# Functions win over commands of the same name, so the script can only reach these. The firewall is a JSON file: "rules" is
# what Umbrapen's own way of reading gives, "names" what PowerShell's gives. Every change is noted in a file.
FAKES = """
function global:Note($what) { Add-Content -LiteralPath $env:FAKE_LOG -Value $what }
function global:Get-AppxPackage {
    param($Name, $ErrorAction)
    if ((Test-Path -LiteralPath $env:FAKE_PACKAGE) -and $Name -eq 'UmbrapenFirewallTestPackage') {
        $folder = Get-Content -Raw -LiteralPath $env:FAKE_PACKAGE
        $version = Split-Path $folder -Leaf
        [pscustomobject] @{ PackageFullName = "${Name}_${version}_x64__fake"; Version = $version; InstallLocation = $folder }
    }
}
function global:Add-AppxPackage {
    param([switch] $Register, $Path, $ErrorAction)
    $folder = Split-Path $Path
    Note "add:$(Split-Path $folder -Leaf)"
    if ($env:FAKE_REFUSAL) { throw $env:FAKE_REFUSAL }
    Set-Content -NoNewline -LiteralPath $env:FAKE_PACKAGE -Value $folder
}
function global:Remove-AppxPackage {
    param($Package, $ErrorAction)
    Note "remove:$Package"
    if ($env:FAKE_REFUSAL) { throw $env:FAKE_REFUSAL }
    Remove-Item -LiteralPath $env:FAKE_PACKAGE
}
function global:Get-ItemProperty { [pscustomobject] @{ AllowDevelopmentWithoutDevLicense = [int] $env:FAKE_MODE } }
function global:New-Object {
    param($TypeName, $ComObject, $ArgumentList, $ErrorAction)
    if ($TypeName -eq 'Security.Principal.WindowsPrincipal') {
        return [pscustomobject] @{} | Add-Member -PassThru ScriptMethod IsInRole { $env:FAKE_ADMINISTRATOR -eq '1' }
    }
    if ($ComObject -ne 'HNetCfg.FwPolicy2') { throw "Unexpected: $TypeName$ComObject" }
    $firewall = Get-Content -Raw -LiteralPath $env:FAKE_FIREWALL | ConvertFrom-Json
    if ($null -eq $firewall.rules) { throw 'made-up error 0x8000FFFF' }
    [pscustomobject] @{ Rules = $firewall.rules }
}
function global:Get-NetFirewallRule {
    param($PolicyStore, $ErrorAction)
    $firewall = Get-Content -Raw -LiteralPath $env:FAKE_FIREWALL | ConvertFrom-Json
    if ($null -eq $firewall.names) { throw 'made-up error 0x80041001' }
    $firewall.names
}
function global:Get-NetFirewallApplicationFilter {
    param($PolicyStore, $ErrorAction)
    (Get-Content -Raw -LiteralPath $env:FAKE_FIREWALL | ConvertFrom-Json).names |
        ForEach-Object { [pscustomobject] @{ InstanceID = $_.Name; Program = $_.Program } }
}
function global:Remove-NetFirewallRule { Note 'firewall' }
function global:dotnet { Note 'dotnet' }
& $env:FAKE_SCRIPT $env:FAKE_COMMAND
exit $LASTEXITCODE
"""

STRANGER = "SomebodysOwnProgram"
WAY_OUT = 'Do not go on with "update". Clean up now'


@unittest.skipUnless(os.name == "nt", "Windows PowerShell only")
class ScriptCase(unittest.TestCase):
    """A copy of the script in a scratch folder, with made-up Windows commands and a made-up firewall."""

    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.home = self.tmp / "home"
        self.repository = self.tmp / "repo"
        self.script = self.repository / "a" / "b" / "c" / SCRIPT.name  # As deep as in the repository.
        (self.script.parent / "firewall").mkdir(parents=True)
        for file in (SCRIPT, COMMON):
            shutil.copy(file, self.script.parent)
        shutil.copy(MANIFEST, self.script.parent / "firewall")
        self.root = self.script.parent / "bin" / "firewall"
        self.local = self.tmp / "local"
        self.data = self.local / "Packages" / f"{NAME}_fake"
        self.other_data = self.local / "Packages" / "UmbrapenPackageTest_fake"
        self.other_data.mkdir(parents=True)
        self.registered = self.tmp / "registered.txt"
        self.firewall = self.tmp / "firewall.json"
        self.log = self.tmp / "log.txt"
        self.set_rules([])

    def prepare(self) -> None:
        for version in (OLD, NEW):
            folder = self.root / version
            (folder / "logos").mkdir(parents=True)
            text = MANIFEST.read_text(encoding="utf-8").replace(f'Version="{OLD}"', f'Version="{version}"')
            (folder / "AppxManifest.xml").write_text(text, encoding="utf-8", newline="\n")
            (folder / "logos" / "tile.png").write_text("made up", encoding="utf-8")
            (folder / "PenTest.exe").write_text("made up", encoding="utf-8")

    def register(self, version: str = OLD) -> None:
        if not self.root.is_dir():
            self.prepare()
        self.registered.write_text(str(self.root / version), encoding="ascii")

    def rule(self, version: str = OLD, **changes) -> dict:
        """A rule as Windows' list gives it, in the wanted form."""
        return {"Name": "Umbrapen firewall test package", "Description": "", "Grouping": "", "LocalAppPackageId": "",
                "ApplicationName": str(self.root / version / "PenTest.exe"), "Enabled": True, "Direction": 1, "Action": 1,
                "Protocol": 6, "LocalPorts": "47810", "RemotePorts": "*", "LocalAddresses": "*", "RemoteAddresses": "*",
                "Profiles": 2, "EdgeTraversalOptions": 0, "InterfaceTypes": "All", "LocalUserOwner": "", **changes}

    def set_rules(self, rules: list[dict] | None, names: list[str] | None = None) -> None:
        others = [self.rule(Name=STRANGER, ApplicationName=f"X:\\{STRANGER}\\PenTest.exe", RemoteAddresses="192.0.2.7"),
                  self.rule(Name=STRANGER, ApplicationName=None, Protocol=256, LocalPorts=None)]
        named = [{"Name": f"{{A-RULE-{number}}}", "Program": rule["ApplicationName"], "DisplayName": rule["Name"],
                  "Description": "", "Group": ""} for number, rule in enumerate(rules or [])]
        for entry, name in zip(named, names or []):
            entry["Name"] = name
        named.append({"Name": STRANGER, "Program": f"X:\\{STRANGER}\\PenTest.exe", "DisplayName": STRANGER, "Description": "",
                      "Group": ""})
        text = json.dumps({"rules": None if rules is None else others + rules, "names": named})
        self.firewall.write_text(text, encoding="ascii")

    def run_script(self, command: str, answer: str = "", mode: int = 1, refusal: str = "", is_administrator: bool = False,
                   ) -> tuple[int, str]:
        env = dict(os.environ, LOCALAPPDATA=str(self.local), USERPROFILE=str(self.home), FAKE_LOG=str(self.log),
                   FAKE_MODE=str(mode), FAKE_ADMINISTRATOR=str(int(is_administrator)), FAKE_PACKAGE=str(self.registered), FAKE_FIREWALL=str(self.firewall),
                   FAKE_SCRIPT=str(self.script), FAKE_COMMAND=command, FAKE_REFUSAL=refusal)
        env.pop("PSModulePath", None)  # PowerShell 7's own would hide Windows PowerShell's modules.
        done = subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", FAKES], env=env,
                              input=answer + "\n", capture_output=True, text=True, timeout=120)
        return done.returncode, done.stdout + done.stderr

    def calls(self) -> list[str]:
        return self.log.read_text(encoding="utf-8").split() if self.log.is_file() else []

    def files(self) -> dict[str, tuple[int, bytes]]:
        return {str(file.relative_to(self.tmp)): (file.stat().st_mtime_ns, file.read_bytes())
                for file in self.tmp.rglob("*") if file.is_file()}

    def look(self) -> str:
        """Every look in these tests also shows that it changes nothing, and names nobody else."""
        before = self.files()
        code, out = self.run_script("look")
        self.assertEqual(code, 0, out)
        self.assertEqual(self.calls(), [])
        self.assertEqual(self.files(), before)
        for private in (STRANGER, "192.0.2.7", str(self.tmp), self.tmp.name):
            self.assertNotIn(private, out)
        return out

    def assert_refused(self, result: tuple[int, str], why: str) -> None:
        code, out = result
        self.assertEqual(code, 1, out)
        self.assertIn(why, out)
        self.assertIn("Nothing was changed.", out)
        self.assertEqual(self.calls(), [])

    # look

    def test_look_finds_the_one_wanted_rule(self):
        self.register()
        self.set_rules([self.rule()])
        out = self.look()
        self.assertIn("The test package: version 1.0.0.0", out)
        self.assertIn("Firewall rules on this PC: 3", out)
        self.assertIn("Rules of this test: 1", out)
        self.assertIn("RESULT: exactly one rule, in the wanted form.", out)
        self.assertNotIn("Remove-NetFirewallRule", out)
        self.assertNotIn(WAY_OUT, out)

    def test_look_names_each_field_that_differs(self):
        self.register()
        for change, line in (({"Enabled": False}, "switched on: wanted yes, found no"),
                             ({"Direction": 2}, "direction: wanted in, found out"),
                             ({"Action": 0}, "action: wanted allow, found block"),
                             ({"Protocol": 17}, "protocol: wanted TCP, found UDP"),
                             ({"LocalPorts": "47810-47811"}, "port: wanted 47810, found 47810-47811"),
                             ({"LocalPorts": "*"}, "port: wanted 47810, found *"),
                             ({"RemoteAddresses": "LocalSubnet"}, "who may connect: wanted *, found LocalSubnet"),
                             ({"Profiles": 6}, "networks: wanted private, found private and public"),
                             ({"Profiles": 3}, "networks: wanted private, found domain and private"),
                             ({"Profiles": 0x7FFFFFFF}, "networks: wanted private, found all"),
                             ({"EdgeTraversalOptions": 2}, "edge traversal: wanted deny, found the program decides"),
                             ({"ApplicationName": f"X:\\{NAME}\\Other.exe"}, "program: wanted the test program, version 1.0.0.0, "
                                                                             "found another one"),
                             ({"ApplicationName": None}, "program: wanted the test program, version 1.0.0.0, found none")):
            with self.subTest(line):
                self.set_rules([self.rule(**change)])
                out = self.look()
                self.assertEqual([entry.strip() for entry in out.splitlines() if "wanted " in entry and ", found" in entry],
                                 [line])
                self.assertIn("RESULT: not as wanted.", out)
                self.assertIn(WAY_OUT, out)

    def test_look_says_what_a_rule_limits_beyond_the_wanted_form(self):
        self.register()
        self.set_rules([self.rule(LocalUserOwner="S-1-5-21-1")])
        out = self.look()
        self.assertIn("It also has: an owner (one account)", out)
        self.assertNotIn("S-1-5", out)

    def test_look_after_an_update_finds_a_rule_for_the_old_version(self):
        self.register(NEW)
        self.set_rules([self.rule(OLD)])
        self.assertIn("program: wanted the test program, version 1.1.0.0, found the test program, version 1.0.0.0", self.look())
        self.set_rules([self.rule(OLD), self.rule(NEW)])
        out = self.look()
        self.assertIn("Rules of this test: 2", out)
        self.assertIn("RESULT: not as wanted.", out)
        self.set_rules([self.rule(NEW), self.rule(NEW)])  # Each one is right, but there are two.
        self.assertIn("RESULT: not as wanted.", self.look())

    def test_look_says_when_windows_made_no_rule(self):
        self.register()
        out = self.look()
        self.assertIn("RESULT: Windows made no rule", out)
        self.assertIn(WAY_OUT, out)

    def test_look_says_when_powershells_own_list_disagrees(self):
        self.register()
        self.set_rules([self.rule()])
        text = json.loads(self.firewall.read_text(encoding="ascii"))
        text["names"] = [entry for entry in text["names"] if entry["Name"] == STRANGER]
        self.firewall.write_text(json.dumps(text), encoding="ascii")
        self.assertIn("PowerShell's own list has 0", self.look())

    def test_look_gives_the_command_for_a_rule_that_stayed(self):
        self.set_rules([self.rule()], ["{1B-2C}"])
        out = self.look()
        self.assertIn("The test package: not registered", out)
        self.assertIn("RESULT: 1 rule stayed", out)
        self.assertEqual([line.strip() for line in out.splitlines() if "Remove-NetFirewallRule" in line],
                         ["Remove-NetFirewallRule -PolicyStore PersistentStore -Name '{1B-2C}'"])

    def test_look_gives_no_command_for_a_name_that_could_mean_more_than_one_rule(self):
        for name in ("*", "a'; b", "X:\\folder", "a?"):
            with self.subTest(name):
                self.set_rules([self.rule()], [name])
                out = self.look()
                self.assertNotIn("Remove-NetFirewallRule", out)
                self.assertIn("no safe command", out)
                self.assertIn('choose "Disable Rule"', out)

    def test_look_after_removal_says_that_nothing_names_the_test_and_to_compare(self):
        out = self.look()
        self.assertIn("RESULT: nothing that names this test is in the firewall.", out)
        self.assertIn("Compare the number", out)
        self.assertNotIn(WAY_OUT, out)

    def test_a_firewall_that_cannot_be_read_is_never_a_result(self):
        self.register()
        for missing in ("rules", "names"):
            with self.subTest(missing):
                self.set_rules([self.rule()])
                text = json.loads(self.firewall.read_text(encoding="ascii"))
                self.firewall.write_text(json.dumps({**text, missing: None}), encoding="ascii")
                code, out = self.run_script("look")
                self.assertEqual(code, 1, out)
                self.assertIn("could not be read", out)
                self.assertIn(WAY_OUT, out)
                for unwanted in ("RESULT", "made-up error", "At line", str(self.tmp)):
                    self.assertNotIn(unwanted, out)

    # register and update

    def test_register_and_update_need_a_typed_yes(self):
        self.prepare()
        self.assert_refused(self.run_script("register", "y"), "That was not a yes.")
        self.register()
        self.assert_refused(self.run_script("update", "y"), "That was not a yes.")

    def test_register_takes_the_first_version_and_update_the_second(self):
        self.prepare()
        code, out = self.run_script("register", "yes")
        self.assertEqual((code, self.calls()), (0, [f"add:{OLD}"]), out)
        self.assertIn("Done.", out)
        code, out = self.run_script("update", "yes")
        self.assertEqual((code, self.calls()), (0, [f"add:{OLD}", f"add:{NEW}"]), out)

    def test_register_says_that_developer_mode_is_off(self):
        self.prepare()
        self.assert_refused(self.run_script("register", "yes", mode=0), "Developer mode is off")

    def test_register_refuses_what_would_spoil_the_result(self):
        self.assert_refused(self.run_script("register", "yes"), "no complete package")
        self.prepare()
        self.set_rules([self.rule()])
        self.assert_refused(self.run_script("register", "yes"), "earlier test")
        self.set_rules([])
        manifest = self.root / OLD / "AppxManifest.xml"
        manifest.write_text(manifest.read_text(encoding="utf-8").replace('"private"', '"all"'), encoding="utf-8")
        self.assert_refused(self.run_script("register", "yes"), "isn't the one in this repository")
        self.register()
        self.assert_refused(self.run_script("register", "yes"), "registered already")

    def test_update_needs_the_first_version(self):
        self.prepare()
        self.assert_refused(self.run_script("update", "yes"), "The first version isn't registered")
        self.register(NEW)
        self.assert_refused(self.run_script("update", "yes"), "The first version isn't registered")

    def test_a_refusal_by_windows_is_a_result_and_shows_no_folder_of_the_user(self):
        self.prepare()
        url = str(self.repository).replace("\\", "/").upper()
        refusal = f"Access is denied: {self.home}\\x and {self.script.parent}\\y and file:///{url}/z"
        for command, registered in (("register", None), ("update", OLD), ("remove", OLD)):
            with self.subTest(command):
                if registered:
                    self.register(registered)
                code, out = self.run_script(command, "yes", refusal=refusal)
                self.assertEqual(code, 1, out)
                self.assertIn("Windows did not", out)
                self.assertIn("Access is denied", out)
                self.assertIn(WAY_OUT if command != "remove" else "run \"remove\" again", out)
                self.assertNotIn(str(self.tmp).lower(), out.lower().replace("/", "\\"))
                self.assertNotIn("At line", out)

    def test_prepare_never_runs_as_administrator(self):
        self.assert_refused(self.run_script("prepare", is_administrator=True), "not as administrator")
        self.assertFalse(self.root.exists())

    def test_look_says_whether_the_window_is_an_administrators(self):
        self.assertIn("This window runs as administrator: no", self.look())
        self.assertIn("This window runs as administrator: yes", self.run_script("look", is_administrator=True)[1])

    def test_prepare_leaves_a_registered_package_alone(self):
        self.register()
        self.assert_refused(self.run_script("prepare"), '"remove" first')
        self.assertTrue((self.root / OLD / "PenTest.exe").is_file())

    # remove

    def test_remove_takes_away_its_own_package_and_nothing_else(self):
        self.register(NEW)
        self.data.mkdir()
        neighbour = self.root.parent / "pen" / "file.txt"
        neighbour.parent.mkdir()
        neighbour.write_text("the other test's", encoding="utf-8")
        code, out = self.run_script("remove", "yes")
        self.assertEqual((code, self.calls()), (0, [f"remove:{NAME}_{NEW}_x64__fake"]), out)
        self.assertIn(f"{NAME}_{NEW}", out)
        self.assertIn("developer mode", out)
        self.assertFalse(self.root.exists())
        self.assertFalse(self.data.exists())
        self.assertTrue(neighbour.is_file())
        self.assertTrue(self.other_data.is_dir())

        code, out = self.run_script("remove")  # Once more, without an answer.
        self.assertEqual((code, len(self.calls())), (0, 1), out)
        self.assertIn("There is nothing to remove.", out)

    def test_remove_does_nothing_without_a_typed_yes(self):
        self.register()
        self.assert_refused(self.run_script("remove", "no"), "That was not a yes.")
        self.assertTrue(self.root.is_dir())

    def test_nothing_is_deleted_through_a_link(self):
        kept = self.tmp / "away" / "file.txt"
        kept.parent.mkdir()
        kept.write_text("somebody's", encoding="utf-8")
        for link in (self.root.parent, self.root):
            link.parent.mkdir(exist_ok=True)
            subprocess.run(["cmd", "/c", "mklink", "/J", str(link), str(kept.parent)], check=True, capture_output=True)
            for command in ("prepare", "remove"):
                with self.subTest(link=link.name, command=command):
                    self.assert_refused(self.run_script(command, "yes"), "is a link to another place")
                    self.assertTrue(kept.is_file())
            link.rmdir()  # The link alone.


if __name__ == "__main__":
    unittest.main()
