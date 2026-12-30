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

# The two ways to load the real parts.ps1. Only FAKES does it otherwise, and replaces what it needs. As it is, it refuses on a PC. A test
# that needs more gets past the check, and in the same breath loses what could end a real program: on 2026-12-30 a test very probably ended the
# maintainer's own Umbrapen.
REFUSING = f". '{FOLDER / 'parts.ps1'}';"
UNLOCKED = (REFUSING + " function Test-Sandbox { $true }; function Stop-Program { throw 'the real Stop-Program' };"
            " function Stop-Process { throw 'the real Stop-Process' };")
NOTE = {"run": RUN, "package": PACKAGE_HASH}


def right_value(line: kit.Line) -> str:
    return {"{run}": RUN, "{package}": PACKAGE_HASH, kit.SOME: "3", kit.NUMBER: "3", r"\*": "*"}.get(
        line.wanted, line.wanted.partition("|")[0])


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
    def setUp(self) -> None:
        super().setUp()
        self.programs = {os.getpid(): "python.exe", 4: "System"}
        change = mock.patch.object(kit, "running_programs", lambda: self.programs)
        change.start()
        self.addCleanup(change.stop)

    def failed(self, lines: list[str]) -> list[str]:
        return [text for state, text in kit.judged(lines, NOTE) if state == kit.FAIL]

    def unproven(self, lines: list[str]) -> list[str]:
        return [text.partition(":")[0] for state, text in kit.judged(lines, NOTE) if state == kit.NOTHING]

    def test_a_line_whose_control_failed_proves_nothing(self):
        """The first run, on 2026-12-30: Umbrapen refused to start, so it wrote no list that could have been left."""
        wrong = {"start.window": "box", "inside.administrator": "yes", "inside.pairings": "no_list", "again.pairings": "no_list",
                 "present.pairings": "no", "present.pairings-place": "other", "control.plain-data": "no"}
        lines = [f"{name}={wrong[name]}" if (name := line.partition("=")[0]) in wrong else line for line in RIGHT]
        self.assertEqual(len(self.failed(lines)), 7)
        self.assertEqual(self.unproven(lines), ["present.plain-data", "left.plain-data", "left.pairings"])
        passed, said = self.judge("\n".join(lines).encode())
        self.assertIs(passed, False)
        self.assertIn("RESULT: FAILED, 7 of the lines. 3 more prove nothing", said)
        self.assertRegex(said, r"(?m)^proves nothing +left\.pairings: .*because present\.pairings failed")
        self.assertNotIn("Without a pen device", said)

    def test_what_a_line_needs_is_another_line(self):
        names = {line.name for line in kit.LINES}
        needs = {line.name: line.needs.split() for line in kit.LINES if line.needs}
        needed = {name for some in needs.values() for name in some}
        self.assertLess(needed, names)
        self.assertFalse(needed & needs.keys(), "a control with a control of its own isn't followed")
        named = {name.removesuffix(".control") for name in names if name.endswith(".control")}
        self.assertEqual({name for name in named if f"{name}.control" not in needs.get(name, [])}, set())
        self.assertEqual({name for name in names if name.startswith("left.")} - needs.keys(), {"left.names.windows", "left.names.kit"})

    def stopped(self, after: str, step: str = "8", why: str = "order-error", number: str = "00000005") -> list[str]:
        """The right lines up to this one, and then the three that a stop writes."""
        at = next(at for at, line in enumerate(kit.LINES) if line.name == after)
        return [*RIGHT[:at + 1], f"stopped.step={step}", f"stopped.why={why}", f"stopped.number={number}"]

    def test_a_stop_is_told_in_one_line_and_fails(self):
        """The second run, on 2026-12-30, had 51 failed lines and nothing about the stop."""
        lines = self.stopped("idle.autostart.control")
        after = len(kit.LINES) - len(lines) + 3
        (told,) = self.failed(lines)
        self.assertEqual(told, "It stopped at step 8 (Does anything start by itself? (30 seconds)): the program without administrator"
                               f" rights reported an error. Windows' number is 00000005. {after} lines after that are missing")
        passed, said = self.judge("\n".join(lines).encode())
        self.assertIs(passed, False)
        self.assertTrue(said.endswith("RESULT: FAILED. It stopped early\n"), said)
        self.assertNotIn("(missing)", said)
        self.assertIn("idle.program", self.unproven(lines))
        self.assertNotIn("Windows' number", self.failed(self.stopped("pen", "3", "other", "00000000"))[0])

    def test_what_was_wrong_before_a_stop_still_counts(self):
        lines = ["pen=refused-5" if line.startswith("pen=") else line for line in self.stopped("rules") if not line.startswith("uac=")]
        told = self.failed(lines)
        self.assertEqual([text.partition(":")[0] for text in told[:2]], ["uac", "pen"])
        self.assertEqual(len(told), 3)
        self.assertIn("RESULT: FAILED. It stopped early, and 2 lines before that are wrong", self.judge("\n".join(lines).encode())[1])

    def test_a_stop_in_other_words_is_never_shown(self):
        good = self.stopped("rules")
        for bad in (self.stopped("rules", "0"), self.stopped("rules", "16"), self.stopped("rules", "08"), self.stopped("rules", "quix"),
                    self.stopped("rules", why="quix"), self.stopped("rules", why=""), self.stopped("rules", number="quix"),
                    self.stopped("rules", number="0000000a"), good[:-1], [*good, good[-1]], [*RIGHT, *good[-3:]]):
            with self.subTest(bad[-3:]):
                passed, said = self.judge("\n".join(bad).encode())
                self.assertIs(passed, False)
                self.assertRegex(said, r"(?m)^FAIL +\d lines that don't belong there$")
                self.assertNotIn("It stopped", said)
                self.assertNotIn("quix", said)

    def untested(self, way: str, names: set[str]) -> list[str]:
        changed = dict.fromkeys(names, "not-tested") | {"start.way": way}
        return [f"{name}={changed.get(name, value)}" for name, _, value in (line.partition("=") for line in RIGHT)]

    def test_what_could_not_be_tested_is_told_apart_and_never_passes(self):
        for way, names, failed in (("none", kit.NEED_A_START, ["start.way"]), ("limited-activated", kit.NEED_VARIABLES, [])):
            lines = self.untested(way, names)
            self.assertEqual([text.partition(":")[0] for text in self.failed(lines)], failed)
            answers = [text.partition(":")[0] for state, text in kit.judged(lines, NOTE) if state == kit.UNTESTED]
            self.assertEqual(set(answers), names)
            passed, said = self.judge("\n".join(lines).encode())
            self.assertIs(passed, False)
            self.assertIn(f"RESULT: FAILED, {len(failed)} of the lines. {len(names)} were not tested", said)
        # Umbrapen never ran, so it could leave nothing.
        self.assertLessEqual({"left.pairings", "left.plain-data", "left.autostart", "present.plain-data", "present.autostart"},
                             {*self.unproven(self.untested("none", kit.NEED_A_START))})

    def test_a_run_that_was_cut_off_says_at_which_step(self):
        lines = self.stopped("rules", "8", "cut-off", "00000000")
        self.assertIn("It stopped at step 8 (Does anything start by itself? (30 seconds)): the Sandbox was closed, or the step didn't end",
                      self.failed(lines)[0])
        # Closed in the middle of writing: the older file still counts, and half a file never passes.
        (self.tmp / "out").mkdir()
        (self.tmp / "out" / "results.txt.new").write_bytes(b"run=quix")
        passed, said = self.judge("\n".join(lines).encode())
        self.assertIs(passed, False)
        self.assertIn("It stopped at step 8", said)
        (self.tmp / "out" / "results.txt").unlink()
        passed, said = self.judge(None)
        self.assertIs(passed, False)
        self.assertNotIn("quix", said)

    def test_not_tested_counts_only_where_the_way_explains_it(self):
        for way, name in (("limited-file", "inside.ran"), ("limited-activated", "start.window"), ("none", "left.package"),
                          ("quix", "inside.ran")):
            with self.subTest(way):
                self.assertIn(name, [text.partition(":")[0] for text in self.failed(self.untested(way, {name}))])

    def test_what_each_way_gave_is_shown_only_in_fixed_words(self):
        for value, right in (("refused-00000005", True), ("works", True), ("not-tried", True), ("no-identity", True),
                             ("refused-quix", False), ("refused-0000000a", False), ("quix", False)):
            lines = [f"start.way.4={value}" if line.startswith("start.way.4=") else line for line in RIGHT]
            _, said = self.judge("\n".join(lines).encode())
            self.assertEqual(f": {value}\n" in said, right, value)
            self.assertNotIn("quix", said)

    def test_the_judge_knows_the_steps_and_the_reasons_of_the_script(self):
        script = (FOLDER / "inside.ps1").read_text(encoding="ascii")
        self.assertEqual(kit.STEPS, re.findall(r"Show-Step '([^']*)'", script))
        codes = re.findall(r"New-Stop '([^']*)'", script + (FOLDER / "parts.ps1").read_text(encoding="ascii"))
        self.assertIn("'stopped.why=cut-off'", script)
        self.assertEqual({*codes, "other", "cut-off"}, kit.REASONS.keys())
        words = {*re.findall(r"return '([a-z-]+)' # A word", script), "works", "not-tried", "not-installed", "no-window", "box", "no-answer", "no-worker"}
        for word in words:
            self.assertRegex(word, f"^({kit.WAY_GAVE})$")

    def test_a_refused_pen_device_is_explained(self):
        lines = ["pen=refused-5" if line.startswith("pen=") else line for line in RIGHT]
        self.assertIn("show no fault of the package", self.judge("\n".join(lines).encode())[1])

    def test_nothing_is_judged_while_the_sandbox_runs(self):
        right = "\n".join(RIGHT).encode()
        for name in ("WindowsSandboxRemoteSession.exe", "WindowsSandboxServer.exe", "vmmemWindowsSandbox", "newWINDOWSSANDBOXname.exe"):
            self.programs[9] = name
            passed, said = self.judge(right)
            self.assertIn("still runs", str(passed))
            self.assertEqual(said, "")
        self.programs = {4: "System"}
        self.assertIn("can't be read", str(self.judge(right)[0]))

    def test_a_question_with_several_answers_shows_the_one_that_came(self):
        for name, value in (("user.way", "other-user"), ("uac", "off")):
            lines = [f"{name}={value}" if line.startswith(f"{name}=") else line for line in RIGHT]
            self.assertRegex(self.judge("\n".join(lines).encode())[1], rf"(?m)^ok +{re.escape(name)}: .*: {value}$")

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
        self.assertEqual((len(self.failed([])), self.unproven([])), (len(kit.LINES), []))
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
            self.assertIn("left.names: files or folders with Umbrapen in their name that are left, without the kit's own: 3", said)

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
        self.assertIn("a file that doesn't belong there", self.judge("\n".join(RIGHT).encode())[0])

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
            with mock.patch.multiple(kit, KIT=self.kit, running_programs=lambda: {os.getpid(): "python.exe"}), \
                    contextlib.redirect_stdout(out):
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
        self.assertIn('Executable="Umbrapen.exe"', (ROOT / "agent/packaging/release/AppxManifest.template.xml").read_text(encoding="utf-8"))
        # The device that worker.ps1 tries is the one that Umbrapen makes.
        native = (ROOT / "agent/src/Injection/NativeMethods.cs").read_text(encoding="utf-8")
        for text in ("PenPointer = 3;", "NoFeedback = 3;"):
            self.assertIn(text, native)
        self.assertIn('Title="Umbrapen"',(ROOT / "agent/src/App/MainWindow.xaml").read_text(encoding="utf-8"))

    def test_the_kits_own_files_are_plain_and_hold_no_local_path(self):
        for path in sorted(FOLDER.glob("*.*")):
            text = path.read_text(encoding="utf-8" if path.suffix in (".md", ".py") else "ascii")
            for pattern, what in check_private.GENERAL:
                self.assertIsNone(re.search(pattern, text, re.IGNORECASE), f"{path.name}: {what}")


# In place of parts.ps1. First the real functions, then a made-up one for each that asks or changes Windows. A real one that is
# forgotten here fails test_every_part_is_made_up. $state holds what the made-up Windows is doing.
FAKES = r"""
. $env:FAKE_PARTS
function Note($what) { [IO.File]::AppendAllText($env:FAKE_LOG, "$what`n") } # Add-Content failed at times when two came at once.
$fault = $env:FAKE_FAULT
$state = @{ installed = $false; running = $false; trusted = $false; pairings = 0; auto = 0; id = 7; identity = 'none'; dumped = $false; plain = $false; asked = 0; removed = $false; users = @{}; stuck = @{}; tried = $false; asked_ = 0; owners = 0 }
$kitIn = $env:FAKE_IN; $kitOut = $env:FAKE_OUT; $kitWork = $env:FAKE_WORK
$madeFolder = Join-Path $env:FAKE_ROOT 'app'
if (-not $env:FAKE_REAL_PLACE) { function Get-Place { 'WDAGUtilityAccount|WDAGUtilityAccount|C:\UmbrapenIn' } }
function Test-Administrator { $true }
function Test-Network { $state.asked++; $fault -eq 'network' -or ($fault -eq 'network-late' -and $state.asked -gt 1) }
function Read-Adapters { if ($fault -like 'adapter-*') { [pscustomobject] @{ Description = 'made up'; OperationalStatus = $fault.Substring(8) } } }
function Get-Uac { 'off' }
function Test-Elevated { $true }
function Enable-Inspection { }
function Add-UsersRights { }
function Test-ProgramElevated($process) { $process -eq $PID -or $fault -eq 'elevated-program' }
function Start-LimitedWorker { throw 'not here' }
function Start-OtherUserWorker { throw 'not here' }
function Add-Package($path) { Add-MadeUpPackage $path 'limited' }
function Remove-Package($name) { Remove-MadeUpPackage $name 'limited' }
function New-Worker($way, $from, $folder) {
    Note "way:$way"
    if ($way -eq 'limited' -and $fault -eq 'way-breaks') { throw 'made-up reason' }
    if ($state.stuck.Count -and $fault -eq 'hangs-for-good:limited' -and $way -eq 'limited') { throw 'made-up reason' }
    @{ way = $way; from = $from; folder = $folder; first = $folder; turn = 0; count = 1; process = 0; hung = $false; variables = @{}; app = ''; family = ''; start = 'file' }
}
function Stop-Worker($worker) { Note "stop-worker:$($worker.way)" }
function Get-ProgramUser($process) {
    if ($process -ne $PID -and ($fault -eq 'owner-unreadable' -or ($fault -eq 'owner-later' -and $state.owners++))) { throw 'made-up refusal' }
    if ($fault -eq 'other-owner' -and $process -ne $PID) { 'S-1-other' } else { 'S-1-made-up' } }
function Read-Cards {
    [pscustomobject] @{ Name = 'Microsoft Remote Display Adapter'; PNPDeviceID = 'SWD\MADE-UP' }
    if ($fault -eq 'graphics') { [pscustomobject] @{ Name = 'Microsoft Virtual Render Driver'; PNPDeviceID = 'PCI\VEN_1414&DEV_008E\1' } }
}
function Test-Writable($folder) { $folder -ne $kitIn -or $fault -eq 'in-folder' }
function Find-DotNet($roots) { if ("$roots" -like '*made-up*') { 'found' } else { 'missing' } }
function Find-VcRuntime($folders) { if ("$folders" -like '*made-up*') { 'found' } else { 'missing' } }
function Find-Package {
    if ($state.installed -and $fault -ne 'not-listed') { @([pscustomobject] @{ InstallLocation = $madeFolder; PackageFamilyName = 'UmbrapenTestOnly_made'; PackageFullName = 'UmbrapenTestOnly_1_made' }) }
    else { @() }
}
function Find-Program { if ($state.running) { @([pscustomobject] @{ Id = $state.id }) } else { @() } }
function Get-ProgramName { 'MadeUpByTheTests' }
function Stop-Program { Note 'stop'; $state.running = $false }
# Only the script itself, as when somebody closes the window.
function Stop-Process($Id, [switch] $Force) { if ($Id -ne $PID) { throw 'the real Stop-Process' }; Microsoft.PowerShell.Management\Stop-Process -Id $PID -Force }
function Get-CommandLine($process) {
    if ($fault -eq 'after-problem') { '"C:\made up\Umbrapen.exe" --after-problem 1' } else { '"C:\made up\Umbrapen.exe"' }
}
function Wait-For($what, $seconds) { [bool] (& $what) }
function Start-Sleep { if (-not $state.running) { } elseif ($fault -eq 'started-again') { $state.id = 8 } elseif ($fault -eq 'ended') { $state.running = $false } }
function Find-Names($patterns, [switch] $ofTheKit) {
    if ($ofTheKit) { @('C:\UmbrapenIn') }
    elseif ($fault -eq 'names-left' -and $state.removed -and "$patterns" -ne 'devices.dat') { @('C:\Windows\Prefetch\UMBRAPEN.EXE-1.pf', 'C:\some\umbrapen.txt') }
    elseif ("$patterns" -eq 'devices.dat') { if ($state.pairings) { @('one') } else { @() } }
    elseif ($state.installed) { @('one', 'two') } else { @() }
}
function Find-Dumps { if ($fault -eq 'windows-dump' -and $state.pairings) { 'one' } }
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
    if ($state.auto) { 'made-up'; if ($fault -ne 'half-control') { 'made-up start task' } }
    if ($fault -eq 'autostart' -and $state.pairings) { 'its own' }
}
function Add-MadeUpAutostart { $state.auto = 1 }
function Remove-MadeUpAutostart { if ($fault -eq 'closed') { Stop-Process -Id $PID -Force }; if ($fault -eq 'breaks') { throw 'made-up error in C:\some\folder' }; $state.auto = 0 }
function Add-MadeUpStartTask { }
function Remove-MadeUpStartTask { }
function Get-RunKey { throw 'the real registry' }
function Stop-Hanging($worker) { $state.stuck[$worker.folder] = 1; $worker.hung = $true; throw (New-Stop 'order-timeout' 'made up') }
# In place of the worker. Send-Order, Install-Package, Start-AsUser and Uninstall-Package are the real ones.
function Send-Once($worker, $order, $seconds) {
    if ($state.stuck.Contains($worker.folder)) { Stop-Hanging $worker }
    switch ($order[0]) {
        'who' {
            $isAdministrator = $fault -eq 'always-administrator' -or ($worker.way -eq 'limited' -and $fault -eq 'not-limited')
            $(if ($isAdministrator) { 'yes' } else { 'no' }); 'S-1-made-up'; $env:LOCALAPPDATA; 'C:\made up\Startup'; '99'
        }
        'pen' { if ($fault -eq 'no-pen') { 'refused-5' } elseif ($fault -eq 'pen-breaks') { throw 'made up' } else { 'made' } }
        'install' { Add-MadeUpPackage $order[1] $worker.way }
        'remove' { Remove-MadeUpPackage $order[1] $worker.way }
        'start' {
            $isInstalled = (Split-Path $order[2]) -eq $madeFolder
            if (-not $isInstalled -and $order[1] -ne 'file') { throw 'the copy has no package' }
            if ($isInstalled) { Note "try:$($worker.way)-$($order[1])-$($order[3])" }
            if ($isInstalled -and $fault -like 'only:*' -and $fault -ne "only:$($worker.way)-$($order[1])") {
                throw (New-Stop 'order-error' 'made up' '00000005')
            }
            if ($isInstalled -and ($fault -eq "hangs:$($worker.way)-$($order[1])" -or $fault -eq 'hangs:all' -or ($fault -eq 'hangs-later' -and $state.asked_++) -or
                    ($fault -eq 'hangs-for-good:limited' -and $worker.way -eq 'limited'))) { Stop-Hanging $worker }
            $given = @{}
            if ($order[1] -ne 'activated') {
                $order | Select-Object -Skip 4 | ForEach-Object { $name, $value = $_.Split('=', 2); $given[$name] = $value }
            }
            $state.place = if ($fault -eq 'dump-place') { '' } else { $given['DOTNET_DbgMiniDumpName'] }
            $state.kit = $given['UMBRAPEN_KIT']
            Start-MadeUpProgram $order[2]
        }
        'end' { Note "end:$($worker.way)" }
        default { throw "made-up worker: $($order[0])" }
    }
}
function Add-MadeUpPackage($path, $user) {
    if ($user -ne 'limited') {
        Note "for:$user"
        if ($fault -eq 'only:nothing') { throw 'made up 0x80073CF0' }
    }
    Note "install:$(Split-Path $path -Leaf)"
    $isSigned = $path -like '*\signed.msix'
    if ($isSigned -and $state.trusted) { $state.installed = $true; $state.users[$user] = 1
        [void] (New-Item -Force -ItemType Directory $madeFolder, (Join-Path $env:LOCALAPPDATA 'Packages\UmbrapenTestOnly_made')) }
    elseif ($fault -eq 'other-refusal') { throw 'made up 0x80073CF0' }
    elseif ($isSigned) { throw 'made up 0x800B0109' } else { throw 'made up 0x800b0100: more' }
}
function New-Signer { Note 'signer'; 'made up' }
function Add-Signature { Note 'sign' }
function Add-Trust { Note 'trust'; $state.trusted = $true }
function Start-MadeUpProgram($target) {
    Note 'start'
    if ($fault -eq 'no-start') { throw (New-Stop 'order-error' 'made-up error in C:\some\folder' '00000005') }
    $isPackage = (Split-Path $target) -eq $madeFolder
    # The packaged crash's dump, long after it was counted. The copy's own crash leaves none then.
    if (-not $isPackage -and $fault -eq 'late-dump') { Set-Content (Join-Path $kitWork 'dumps\7.dmp') 'x' }
    if ($isPackage) {
        $place = if ($fault -eq 'other-place') { 'LocalCache\Local\Umbrapen' } else { 'LocalCache\Umbrapen' }
        [void] (New-Item -Force -ItemType File (Join-Path $env:LOCALAPPDATA "Packages\UmbrapenTestOnly_made\$place\devices.dat"))
        if ($fault -eq 'plain-too') { [void] (New-Item -Force -ItemType Directory (Join-Path $env:LOCALAPPDATA 'Umbrapen')) }
    }
    $home_ = if ($isPackage) { $madeFolder } else { Split-Path $target }
    $state.running = $true
    $state.identity = if ($isPackage) { 'UmbrapenTestOnly_1_made' } else { 'none' }
    if ($fault -eq 'no-identity-first' -and $isPackage -and -not $state.tried) {
        $state.tried = $true; $state.identity = 'none'
        [void] (New-Item -Force -ItemType File (Join-Path $env:LOCALAPPDATA 'Umbrapen\devices.dat'))
    }
    if (-not $state.kit) { return } # As the hook does without its variable.
    if (-not $isPackage -and -not (Test-Path (Join-Path $home_ 'coreclr.dll'))) { return }
    $ask = Get-Content (Join-Path $kitWork 'ask.txt')
    # The hook runs before Umbrapen does. Only a hook that waits for the list lets Umbrapen make its folder before the crash.
    if (-not $isPackage -and $ask -ne 'nothing') { [void] (New-Item -Force -ItemType Directory (Join-Path $env:LOCALAPPDATA 'Umbrapen')) }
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
        if ($state.running -and $fault -eq 'dump' -and -not $isCopy) { Set-Content (Join-Path $kitWork 'dumps\7.dmp') 'x' }
        if ($state.running -and $fault -ne 'late-dump' -and $isCopy) { Set-Content (Join-Path $kitWork 'dumps\8.dmp') 'x' }
        $state.running = $false
    }
    & $realWait $what $seconds
}
function Remove-MadeUpPackage($name, $user) {
    Note "uninstall:$name"
    if (-not $state.users.Contains($user)) { throw "not installed for $user" }
    $state.users.Remove($user)
    if ($state.users.Count) { return }
    $state.installed = $false; $state.running = $false; $state.pairings = 0; $state.removed = $true
    Remove-Item $madeFolder
    if ($fault -ne 'data-left') { Remove-Item -Recurse (Join-Path $env:LOCALAPPDATA 'Packages\UmbrapenTestOnly_made') -ErrorAction Ignore }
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
REAL_PARTS = {"Select-OwnRules", "Get-Word", "Get-RuleAnswers", "Get-GraphicsAnswer", "Get-StartKind", "Get-RefusalReason",
              "Read-Place", "Find-StartTasks", "Get-StartTasksKey","Get-NetworkAnswer","Select-WindowsNotes", "Get-WorkerArguments", "Install-Package", "Start-AsUser", "Uninstall-Package",
              "New-Stop", "Get-StopAnswers", "Send-Order", "Restart-Worker", "Invoke-Within", "Clear-PlainData", "Test-Sandbox", "Assert-Sandbox"}
# These only ask or work something out. Every other part of parts.ps1 must begin with the check.
ASKING = {"Get-Place", "Test-Sandbox", "Assert-Sandbox", "Get-ProgramName", "Test-Administrator", "Test-Network", "Read-Adapters", "Get-NetworkAnswer",
          "Get-Uac", "Test-Elevated", "Test-ProgramElevated", "Get-ProgramUser", "Read-Cards", "Get-GraphicsAnswer", "Find-DotNet", "Find-VcRuntime",
          "Find-Package", "Find-Program", "Get-CommandLine", "Get-StartKind", "Wait-For", "Find-Names", "Select-WindowsNotes", "Find-Dumps", "Read-Rules",
          "Select-OwnRules", "Get-Word", "Get-RuleAnswers", "Read-Tasks", "Read-Services", "Read-Place", "Get-StartTasksKey", "Find-StartTasks",
          "Find-Autostart", "Get-RefusalReason", "Get-WorkerArguments", "New-Stop", "Get-StopAnswers", "Get-Window", "Get-PackageOf", "Get-ModulePath"}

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
        self.assertNotIn("GetFolderPath", text)  # That would be this PC's real folder. The made-up worker names another.
        (script / "inside.ps1").write_text(text, encoding="ascii")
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
        self.told = dict(line.split("=", 1) for line in kit.read_results(self.out))
        return [text.partition(":")[0] for state, text in kit.judged(kit.read_results(self.out), note) if state == kit.FAIL]

    def test_a_good_run_writes_exactly_the_lines_that_the_judge_wants(self):
        code, said = self.run_it()
        self.assertEqual((code, self.failed()), (0, []), said)
        log = self.log.read_text(encoding="utf-8").split()
        self.assertEqual([what for what in log if what.startswith(("install", "sign", "trust", "uninstall"))],
                         ["install:unsigned.msix", "signer", "sign", "install:signed.msix", "trust", "install:signed.msix",
                          "uninstall:UmbrapenTestOnly_1_made"])
        steps = re.findall(r"Step (\d+) of (\d+): ", said)
        self.assertEqual(steps, [(str(at), str(len(steps))) for at in range(1, len(steps) + 1)])
        self.assertIn("about 16 minutes", said.splitlines()[0])

    def test_the_ways_to_start_it_are_tried_until_one_works(self):
        tried = ["limited-file", "limited-desktop", "limited-activated", "other-user-file", "other-user-desktop", "other-user-activated"]
        for at, way in enumerate(tried):
            with self.subTest(way):
                code, said = self.run_it(f"only:{way}")
                self.assertEqual((code, self.failed()), (0, []), said)
                self.assertEqual([self.told[f"start.way.{n}"] for n in range(1, 7)],
                                 ["refused-00000005"] * at + ["works"] + ["not-tried"] * (5 - at))
                self.assertEqual(self.told["start.way"], way)
                noted = self.log.read_text(encoding="utf-8").split()
                asked = [what[4:] for what in noted if what.startswith("try:")]
                self.assertEqual(asked[:at + 1], [f"{one}-UmbrapenTestOnly_made" for one in tried[:at + 1]])
                self.assertEqual({*asked[at:]}, {f"{way}-UmbrapenTestOnly_made"})
                self.assertEqual(self.told["inside.ran"], "not-tested" if way.endswith("activated") else "yes")
                self.assertEqual(noted.count("uninstall:UmbrapenTestOnly_1_made"), 2 if at > 2 else 1)
                self.log.unlink()
                self.clean_up()

    def test_a_worker_that_hangs_is_replaced(self):
        for fault, words, restarted in (("hangs:limited-file", ["no-answer", "works"] + ["not-tried"] * 4, ["limited"]),
                                        ("hangs-for-good:limited", ["no-answer", "no-worker", "no-worker", "works", "not-tried", "not-tried"], [])):
            with self.subTest(fault):
                code, said = self.run_it(fault)
                self.assertEqual((code, self.failed()), (0, []), said)
                self.assertEqual([self.told[f"start.way.{n}"] for n in range(1, 7)], words)
                noted = self.log.read_text(encoding="utf-8").split()
                self.assertIn("stop-worker:limited", noted)
                if restarted:
                    self.assertEqual([what for what in noted if what.startswith("way:")], ["way:limited", "way:limited"])
                self.log.unlink()
                self.clean_up()

    def test_what_an_attempt_leaves_is_no_fault_of_the_next(self):
        code, said = self.run_it("no-identity-first")
        self.assertEqual((code, self.failed()), (0, []), said)
        self.assertEqual([self.told["start.way.1"], self.told["start.way.2"]], ["no-identity", "works"])

    def test_the_removal_for_the_user_who_isnt_used_is_written_down(self):
        for fault, word in (("", "not-needed"), ("only:other-user-file", "done"), ("only:none", "done")):
            self.assertEqual(self.run_it(fault)[0], 0)
            self.failed()
            self.assertEqual(self.told["start.removed"], word)
            self.clean_up()

    def test_a_start_that_fails_later_costs_only_its_own_lines(self):
        """Nothing starts at all, or the way that worked hangs from the second time on. The rest is still tested."""
        for fault, line, fine in (("no-start", "control.ran", "left.package"), ("hangs-later", "start.program", "control.ran")):
            with self.subTest(fault):
                code, said = self.run_it(fault)
                self.assertEqual(code, 0, said)
                failed = self.failed()
                self.assertIn(line, failed)
                self.assertNotIn(fine, failed)
                self.assertEqual(self.told["end"], "complete")
                self.assertNotIn(b"some", (self.out / "results.txt").read_bytes())
                self.clean_up()

    def test_what_is_known_is_written_after_each_step(self):
        """Somebody closes the Sandbox in step 8."""
        code, said = self.run_it("closed")
        self.assertNotEqual(code, 0)
        self.assertNotIn("STOPPED EARLY", said)
        failed = self.failed()
        self.assertEqual([self.told[f"stopped.{name}"] for name in ("step", "why", "number")], ["8", "cut-off", "00000000"])
        self.assertEqual([*self.told][-4], [line.name for line in kit.LINES if line.name.startswith("rule")][-1])
        self.assertEqual(len(failed), 1)

    def test_without_a_way_to_start_it_the_rest_is_still_tested(self):
        for fault, words in (("hangs:all", ["no-answer"] * 6), ("other-owner", ["other-user"] * 6), ("owner-unreadable", ["unknown-user"] * 6),("only:none", ["refused-00000005"] * 6), ("only:nothing", ["refused-00000005"] * 3 + ["not-installed"] * 3),
                             ("box", ["box"] * 6), ("elevated-program", ["administrator"] * 6)):
            with self.subTest(fault):
                code, said = self.run_it(fault)
                self.assertEqual((code, self.failed()), (0, ["start.way"]), said)
                self.assertEqual([self.told[f"start.way.{n}"] for n in range(1, 7)], words)
                self.assertEqual([*self.told], [line.name for line in kit.LINES])
                self.assertEqual({name for name, value in self.told.items() if value == "not-tested"}, kit.NEED_A_START)
                self.assertEqual([self.told[name] for name in ("uninstall", "left.package", "control.ran", "end")],
                                 ["done", "0", "yes", "complete"])
                self.clean_up()

    def test_the_first_way_without_administrator_rights_is_taken_and_written_down(self):
        for fault, way, log in (("", "limited", ["way:limited"]), ("not-limited", "other-user", ["way:limited", "end:limited", "way:other-user", "for:other-user"]),
                                ("way-breaks", "other-user", ["way:limited", "way:other-user", "for:other-user"])):
            with self.subTest(fault):
                code, said = self.run_it(fault)
                self.assertEqual((code, self.failed(), self.told["user.way"]), (0, [], way), said)
                noted = self.log.read_text(encoding="utf-8").split()
                self.assertEqual(noted[:len(log) + 1], [*log, "install:unsigned.msix"])
                self.log.unlink()
                self.clean_up()

    def test_nothing_is_installed_when_every_way_is_an_administrators(self):
        code, said = self.run_it("always-administrator")
        self.assertEqual(code, 1)
        self.assertIn("The reason: no way to start a program without administrator rights works here", said)
        self.assertEqual((self.failed()[0], self.told["user.way"]), ("user.way", "none"))
        self.assertEqual((self.told["stopped.step"], self.told["stopped.why"]), ("2", "no-way"))
        self.assertNotIn("install", self.log.read_text(encoding="utf-8"))

    def test_names_that_are_left_are_shown_at_the_very_end(self):
        code, said = self.run_it("names-left")
        self.assertEqual((code, self.failed()), (0, []), said)
        self.assertEqual([self.told[f"left.names{more}"] for more in ("", ".windows", ".kit")], ["2", "1", "1"])
        shown, finished = said.index(r"still there: C:\some\umbrapen.txt"), said.index("Finished.")
        self.assertEqual(said.count("still there:"), 2)
        self.assertTrue(said.index("end=complete") < shown < finished)
        self.assertNotIn(b"some", (self.out / "results.txt").read_bytes())

    def test_a_fault_reaches_the_judge(self):
        gone = ["start.same", "start.window", "start.window.control", "start.administrator", "start.administrator.control",
                "start.user", "start.user.control", "start.identity", "start.identity.control", "start.dotnet"]
        for fault, lines in (("after-problem", ["start.kind"]), ("started-again", gone), ("ended", gone), ("autostart", ["present.autostart"]),
                             ("other-refusal", ["install.unsigned", "install.untrusted"]), ("dump-place", ["crash.place"]), ("public", ["rule.networks"]), ("dump", ["crash.dumps", "control.dumps.before"]),
                             ("late-dump", ["control.dumps.before", "control.dumps"]), ("half-control", ["idle.autostart.control"]), ("owner-later", ["start.user"]),
                             ("windows-dump", ["crash.windows-dumps"]), ("no-pen", ["pen"]), ("pen-breaks", ["pen"]),("adapter-Down", []),
                             ("data-left", ["left.package-data"]), ("other-place", ["present.pairings-place"]),
                             ("plain-too", ["present.plain-data", "left.plain-data"]),
                             ("no-rule", ["installed.rules", "rules", *(line.name for line in kit.LINES if line.name.startswith("rule."))])):
            with self.subTest(fault):
                code, said = self.run_it(fault)
                self.assertEqual((code, self.failed()), (0, lines), said)
                self.clean_up()

    def clean_up(self) -> None:
        for folder in (self.out / "results.txt", self.work, self.tmp / "local"):
            shutil.rmtree(folder) if folder.is_dir() else folder.unlink()
        (self.tmp / "local").mkdir()

    def test_a_protection_that_fails_stops_it_before_anything_is_installed(self):
        for fault, line in (("network", "network"), ("network-late", "network"), ("adapter-Up", "network"), ("adapter-Unknown", "network"),
                            ("graphics", "graphics"), ("in-folder", "in-folder")):
            with self.subTest(fault):
                code, said = self.run_it(fault)
                self.assertEqual(code, 1, said)
                self.assertIn("a setting that protects the PC does not work", said)
                failed = self.failed()
                self.assertEqual((len(failed), failed[0]), (2, line))
                self.assertEqual((self.told["stopped.step"], self.told["stopped.why"]), ("1", "protection"))
                self.assertFalse(self.log.exists(), "it went on")
                self.clean_up()

    def powershell(self, commands: str, parts: str = UNLOCKED, **more: str) -> list[str]:
        shell = f"Set-StrictMode -Version Latest; $ErrorActionPreference = 'Stop'; {parts} {commands}"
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
        for fault, last, stop in (("breaks", "idle.autostart.control", ("8", "other", "80131501")),
                                  ("not-listed", "installed.package", ("5", "package-missing", "00000000"))):
            with self.subTest(fault):
                code, said = self.run_it(fault)
                self.assertEqual(code, 1)
                failed = self.failed()
                self.assertEqual(tuple(self.told[f"stopped.{name}"] for name in ("step", "why", "number")), stop)
                self.assertEqual([*self.told][-4], last)
                self.assertTrue(failed[-1].startswith(f"It stopped at step {stop[0]} ("), failed)
                self.assertNotIn("Finished", said)
                end = said[said.index("THE TEST STOPPED EARLY"):]
                self.assertIn(f"at step {stop[0]} of 15 ({kit.STEPS[int(stop[0]) - 1]})", end)
                # Also straight away, in case the results can't be written afterwards.
                self.assertIn("It stopped: ", said[:said.index("stopped.step=")])
                self.assertRegex(end, r"The reason: (made-up error in C:\\some\\folder|the package is not there)\s")
                self.assertRegex(end, r"take a photo of this window before you close")
                self.assertNotIn(b"some", (self.out / "results.txt").read_bytes())
                self.clean_up()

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
        shell = (f"$ErrorActionPreference = 'Stop'; {UNLOCKED} Add-Helpers '{FOLDER}' '{self.tmp}';"
                 " foreach ($one in '*umbrapen*', '*quix*') { \"$(@(Find-Names $one $env:ROOT).Count)\" };"
                 " \"$(@(Find-Names @('*.dmp', '*.pf') $env:ROOT).Count)\"")
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell],
                              env=clean_environment() | {"ROOT": str(self.work)}, capture_output=True, text=True, timeout=120)
        self.assertEqual(done.stdout.split(), ["1", "0", "1"], done.stderr)

    def test_the_search_for_names_counts_a_place_behind_a_link_once(self):
        """As in the fourth run, where one report was found under two folders. Folders count, and so does what only a link leads to."""
        self.work.mkdir(exist_ok=True)
        root, outside = self.work.resolve() / "root", self.work / "outside" # Resolved: a short name for the user's folder is another spelling.
        (root / "real" / "Local" / "Umbrapen").mkdir(parents=True)
        (root / "real" / "umbrapen.txt").write_bytes(b"x")
        outside.mkdir()
        (outside / "umbrapen-outside.txt").write_bytes(b"x")
        link(root / "a link before it", root / "real")
        link(root / "real" / "round", root / "real")
        link(root / "to outside", outside)
        link(root / "umbrapen link", root / "real" / "Local")
        shell = (f"Set-StrictMode -Version Latest; $ErrorActionPreference = 'Stop'; {UNLOCKED} Add-Helpers '{FOLDER}' '{self.tmp}';"
                 " Find-Names '*umbrapen*' $env:ROOT | ForEach-Object { $_.Substring($env:ROOT.Length + 1) } | Sort-Object;"
                 # The link of the fourth run, which every Windows has, and which PowerShell itself can't follow.
                 " [UmbrapenLook]::RealFolder(\"$env:SystemDrive\\Users\\All Users\\\") -eq $env:ProgramData")
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell],
                              env=clean_environment() | {"ROOT": str(root)}, capture_output=True, text=True, timeout=120)
        self.assertEqual((done.stdout.splitlines(), done.stderr),
                         ([r"real\Local\Umbrapen", r"real\umbrapen.txt", r"to outside\umbrapen-outside.txt", "umbrapen link",
                           "True"], ""))

    def test_the_parts_that_only_read_work_on_a_real_windows(self):
        """As strict as inside.ps1, and with the check as it is. What they find depends on the PC, so only that they end."""
        shell = (f"Set-StrictMode -Version Latest; $ErrorActionPreference = 'Stop'; {REFUSING}"
                 " [void] (Test-Administrator); [void] (Test-Network); [void] (Get-GraphicsAnswer @(Read-Cards)); if (@(Read-Tasks).Count -and @(Read-Services).Count) { 'lists' }; $me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value;"
                 " [void] @(Find-Package $me).Count; [void] @(Find-Program).Count; [void] (Get-NetworkAnswer (Test-Network) @(Read-Adapters)); [void] (Get-Uac);"
                 " [void] @(Find-Autostart @{ sid = $me; startup = [Environment]::GetFolderPath('Startup') }).Count; [void] (Find-DotNet @($env:ProgramFiles)); $rules = @(Read-Rules);"
                 " [void] @(Select-OwnRules $rules).Count; Find-VcRuntime @($env:TEMP);"
                 " (Get-RuleAnswers $rules[0] $env:TEMP).Count; if (Wait-For { $false } 1) { 'came' } else { 'waited' }")
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell],
                              env=clean_environment(), capture_output=True, text=True, timeout=120)
        self.assertEqual((done.stdout.split(), done.stderr), (["lists", "missing", "9", "waited"], ""))

    def test_the_helpers_compile_and_see_this_process(self):
        shell = (f"{UNLOCKED} Add-Helpers '{FOLDER}' '{self.tmp}'; Get-PackageOf $PID; Get-Window $PID;"
                 " Split-Path -Leaf (Get-ModulePath (Get-Process -Id $PID) 'kernel32.dll');"
                 " Get-ModulePath (Get-Process -Id $PID) 'made-up.dll'; @(Read-Rules).Count -gt 0")
        env = clean_environment()
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell], env=env,
                              capture_output=True, text=True, timeout=120)
        self.assertEqual([line.lower() for line in done.stdout.split()], ["none", "none", "kernel32.dll", "none", "true"], done.stderr)
        self.assertTrue((self.tmp / "hook.dll").is_file())

    def test_the_list_of_running_programs_holds_this_one(self):
        self.assertIn("python", kit.running_programs()[os.getpid()].lower())

    def test_a_place_that_cant_be_read_counts_as_a_find_and_a_missing_one_doesnt(self):
        """Two places that Windows closes to administrators too. They are only asked, and nothing is changed."""
        said = self.powershell(
            "function Read-Tasks { }; function Read-Services { }; $me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value;"
            " $few = @(Find-Autostart @{ sid = $me; startup = 'C:\\made-up\\none' }).Count;"
            " $more = @(Find-Autostart @{ sid = $me; startup = \"$env:SystemDrive\\System Volume Information\" } 6>$null).Count; $more - $few;"
            " @(Read-Place 'x' { Get-ItemProperty -LiteralPath 'HKLM:\\SECURITY' -ErrorAction Stop } 6>$null).Count;"
            " @(Read-Place 'x' { Get-ItemProperty -LiteralPath 'HKLM:\\SOFTWARE\\MadeUpNone' -ErrorAction Stop }).Count")
        self.assertEqual(said, ["1", "1", "0"])

    def test_a_packages_start_task_is_found(self):
        """In a registry file of the test's own, which only this process sees. The PC's registry isn't touched."""
        said = self.powershell(
            "$native = Add-Type -PassThru -Namespace Kit -Name Hive -MemberDefinition '[DllImport(\"advapi32.dll\", CharSet = CharSet.Unicode)]"
            " public static extern int RegLoadAppKey(string file, out Microsoft.Win32.SafeHandles.SafeRegistryHandle key, int rights, int options, int zero);';"
            f" $handle = $null; $native::RegLoadAppKey('{self.tmp / 'made-up.hiv'}', [ref] $handle, 0xF003F, 0, 0);"
            " $root = [Microsoft.Win32.RegistryKey]::FromHandle($handle); @(Find-StartTasks 'S-1' $root).Count;"
            " Add-MadeUpStartTask 'S-1' $root; Find-StartTasks 'S-1' $root;"
            " Remove-MadeUpStartTask 'S-1' $root; @(Find-StartTasks 'S-1' $root).Count; $root.Close()")
        self.assertEqual(said, ["0", "0", "MadeUp", "0"])

    def test_only_what_the_kit_made_counts_as_the_kits(self):
        self.assertEqual(self.powershell(r"Select-WindowsNotes 'C:\Windows\Prefetch\UMBRAPEN.EXE-1.pf',"
                                         r" 'C:\ProgramData\Microsoft\Windows\WER\ReportArchive\AppCrash_Umbrapen.exe_1', 'C:\some\umbrapen.txt'"
                                         " | ForEach-Object { Split-Path -Leaf $_ }"),
                         ["UMBRAPEN.EXE-1.pf", "AppCrash_Umbrapen.exe_1"])

    def test_an_order_that_hangs_ends_umbrapen_and_the_test_goes_on(self):
        """As a message box over an uninstallation could. The made-up worker answers only once Umbrapen is gone."""
        for answers, said in (("ok", "'remove' only came to an end without Umbrapen"), ("", "no answer to 'remove'")):
            folder = self.tmp / f"worker-{answers}"
            folder.mkdir()
            answer = f"Set-Content -LiteralPath '{folder}\\answer-1.txt' 'ok'" if answers else ""
            lines = self.powershell(f"function Stop-Program {{ Write-Host 'ended'; {answer} }};"
                                    f" $worker = @{{ folder = '{folder}'; turn = 0; hung = $false }};"
                                    " try { Send-Order $worker @('remove', 'x') 1 } catch { $_.Exception.Message; Get-StopAnswers $_.Exception }; $worker.hung")
            self.assertEqual(lines[-5:], ["ended", said, "order-timeout", "00000000", str(not answers)])

    def test_after_a_hang_a_fresh_worker_takes_the_order(self):
        old, new = self.tmp / "limited", self.tmp / "limited-2"
        old.mkdir()
        worker = (f"$worker = @{{ way = 'limited'; from = 'x'; folder = '{old}'; first = '{old}'; turn = 5; count = 1; process = 77; hung = $true;"
                  " sid = 'S'; localData = 'L'; startup = 'U'; variables = @{}; app = 'A'; family = 'F'; start = 'desktop' };")
        made = ("function Stop-Worker($worker) { \"ended $($worker.process)\" | Out-Host }; function New-Worker($way, $from, $folder) {"
                " if ($env:BROKEN) { throw 'made up' }; [void] (New-Item -ItemType Directory $folder);"
                " Set-Content (Join-Path $folder 'answer-1.txt') 'ok', 'no', 'S', 'L', 'U', '78'; Set-Content (Join-Path $folder 'answer-2.txt') 'ok', 'fine';"
                " @{ way = $way; folder = $folder; turn = 0; process = 0; hung = $false } };")
        said = self.powershell(f"{worker} {made} Send-Order $worker @('pen') 5; $worker.process; $worker.hung; $worker.start; Split-Path -Leaf $worker.folder;"
                               " (Get-Content (Join-Path $worker.folder 'order-1.txt')); (Get-Content (Join-Path $worker.folder 'order-2.txt'))")
        self.assertEqual(said[1:], ["ended 77", "fine", "78", "False", "desktop", new.name, "who", "pen"])
        said = self.powershell(f"{worker} {made} try {{ Send-Order $worker @('pen') 5 }} catch {{ (Get-StopAnswers $_.Exception)[0] }}; $worker.hung", BROKEN="1")
        self.assertEqual(said[-2:], ["no-worker", "True"])

    def test_the_scripts_own_long_calls_have_a_limit(self):
        said = self.powershell("Invoke-Within { param($what) \"got $what\" } 'one' 20;"
                               " try { Invoke-Within { param($what) throw \"$what 0x800B0100\" } 'made up' 20 } catch { $_.Exception.Message };"
                               " try { Invoke-Within { param($what) Start-Sleep 60 } 'x' 1 } catch { $_.Exception.Message; Get-StopAnswers $_.Exception }")
        self.assertEqual(said, ["got one", "made up 0x800B0100", "no end after 1 seconds", "order-timeout", "00000000"])

    def test_only_the_folder_without_a_package_is_cleared_and_only_in_the_sandbox(self):
        for name in ("Umbrapen", "Umbrapen2"):
            (self.tmp / name).mkdir()
            (self.tmp / name / "devices.dat").write_bytes(b"x")
        worker = f"@{{ localData = '{self.tmp}' }}"
        self.assertEqual(self.powershell(f"try {{ Clear-PlainData {worker} }} catch {{ $_.Exception.Message }}", REFUSING), ["only in the Sandbox"])
        self.assertTrue((self.tmp / "Umbrapen" / "devices.dat").exists())
        self.powershell(f"Clear-PlainData {worker}; Clear-PlainData {worker}")
        self.assertEqual(sorted(path.name for path in self.tmp.iterdir() if path.name.startswith("Umbrapen")), ["Umbrapen2"])

    def test_the_check_wants_all_three_signs(self):
        good = "WDAGUtilityAccount|WDAGUtilityAccount|C:\\UmbrapenIn"
        cases = [good, "me|WDAGUtilityAccount|C:\\UmbrapenIn", "WDAGUtilityAccount|me|C:\\UmbrapenIn", "WDAGUtilityAccount|WDAGUtilityAccount|C:\\other", ""]
        said = self.powershell("Test-Sandbox; foreach ($place in " + ", ".join(f"'{case}'" for case in cases)
                               + ") { function Get-Place { $place }; Test-Sandbox }", REFUSING, USERNAME="WDAGUtilityAccount")
        self.assertEqual(said, ["False", "True", "False", "False", "False", "False"])

    def test_every_part_that_changes_something_refuses_on_this_pc(self):
        """First by reading alone, so that nothing is called whose first line isn't the check. Only then is each one called."""
        reader = ("$tree = [Management.Automation.Language.Parser]::ParseInput([Console]::In.ReadToEnd(), [ref] $null, [ref] $null);"
                  " foreach ($one in $tree.EndBlock.Statements) { \"$($one.Name)|$($one.Body.EndBlock.Statements[0].Extent.Text -ceq 'Assert-Sandbox')\" }")
        done = subprocess.run(["powershell", "-NoProfile", "-Command", reader], env=clean_environment(), capture_output=True, text=True, check=True,
                              input=(FOLDER / "parts.ps1").read_text(encoding="ascii"), timeout=120)
        first = dict(line.split("|") for line in done.stdout.split())
        self.assertEqual({name for name, is_check in first.items() if is_check != "True"}, ASKING)
        changing = sorted(first.keys() - ASKING)
        self.assertLessEqual({"Stop-Program", "Stop-Worker", "Clear-PlainData", "Add-Package", "New-Signer", "Start-OtherUserWorker"}, set(changing))
        # What they would use is out of reach too, and none is given anything to work with.
        used = ("Stop-Process", "Start-Process", "New-LocalUser", "Add-LocalGroupMember", "New-SelfSignedCertificate", "Export-Certificate", "Import-Certificate",
                "Add-AppxPackage", "Remove-AppxPackage", "Set-ItemProperty", "Remove-ItemProperty", "New-Item", "Remove-Item", "Copy-Item", "Add-Type")
        said = self.powershell("".join(f"function {name} {{ throw 'reached' }}; " for name in used)
                               + "foreach ($name in " + ", ".join(f"'{name}'" for name in changing)
                               + ") { try { [void] (& $name); \"$name ran\" } catch { \"$name $($_.Exception.Message)\" } };"
                               # The control: with the check replaced, the same call gets to its work.
                               " function Test-Sandbox { $true }; try { New-Worker } catch { $_.Exception.Message }", REFUSING)
        self.assertEqual(said, [f"{name} only in the Sandbox" for name in changing] + ["reached"])

    def test_no_program_is_ended_on_this_pc(self):
        """With a harmless program of the test's own, under a made-up name. Never with the name Umbrapen: a real one may be running."""
        name = f"KitStandIn{os.getpid()}"
        file = self.tmp / f"{name}.exe"
        subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command",
                        "Add-Type -TypeDefinition 'public static class Waits { public static void Main() { System.Threading.Thread.Sleep(90000); } }'"
                        f" -OutputAssembly '{file}' -OutputType ConsoleApplication"], env=clean_environment(), check=True, capture_output=True, timeout=120)
        waits = subprocess.Popen([str(file)], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        self.addCleanup(waits.wait)
        self.addCleanup(waits.kill)
        said = self.powershell(
            f"function Get-ProgramName {{ '{name}' }};"
            # Even with a fault in parts.ps1 this can only end the one with the made-up name.
            " function Stop-Process { [CmdletBinding()] param([Parameter(ValueFromPipeline = $true)] $one, [switch] $Force)"
            f" process {{ if ($one.ProcessName -ceq '{name}') {{ $one.Kill() }} else {{ 'a real program' | Out-Host }} }} }};"
            " @(Find-Program).Count; try { Stop-Program; 'ended' } catch { $_.Exception.Message }; @(Find-Program).Count;"
            # The control: only the check kept it alive.
            " function Test-Sandbox { $true }; Stop-Program; @(Find-Program).Count", REFUSING)
        self.assertEqual(said, ["1", "only in the Sandbox", "1", "0"])

    def test_the_real_parts_are_loaded_in_two_ways_only(self):
        """So that no test gets past the check and forgets what could end a real program."""
        text = pathlib.Path(__file__).read_text(encoding="utf-8")
        self.assertEqual(len(re.findall(r"\. '\{FOLDER / 'parts\.ps1'\}'", text)), 1)
        self.assertEqual(self.powershell("foreach ($what in { Stop-Program }, { Stop-Process -Id 0 }) { try { & $what } catch { $_.Exception.Message } }"),
                         ["the real Stop-Program", "the real Stop-Process"])


@unittest.skipUnless(os.name == "nt", "Windows PowerShell only")
class WorkerCase(Folder):
    """worker.ps1 for real, as the user who runs the tests, with parts.ps1 giving the orders. It installs nothing."""

    @staticmethod
    def here(folder: pathlib.Path) -> tuple[tuple[str, str], ...]:
        """The check of worker.ps1 and start.ps1, replaced so that it holds in this folder and nowhere else."""
        return (("@('WDAGUtilityAccount', 'KitUser') -cnotcontains $account", "$false"),
                (r"-cnotlike 'C:\UmbrapenWork\*'", f"-cne '{folder}'"))

    def begin(self, folder: pathlib.Path, change: bool = True) -> subprocess.Popen:
        text = (FOLDER / "worker.ps1").read_text(encoding="ascii")
        if change:
            for old, new in (*self.here(folder),
                             # In place of the commands that would change this PC, or that need an installed package.
                             ("# Only these six.", "function Add-AppxPackage { throw \"made up`n 0x800B0100\" }\n"
                                                   "function Remove-AppxPackage { }\n"
                                                   "function Invoke-CommandInDesktopPackage($PackageFamilyName, $AppId, $Command, $Args_, [switch] $PreventBreakaway) {\n"
                                                   " if ($PackageFamilyName -ne 'Made.Up_1') { throw 'made up (Exception from HRESULT: 0x80073CF1)' }\n"
                                                   " Start-Process -FilePath $Command -ArgumentList $Args_ -WindowStyle Hidden }\n"
                                                   "# Only these six."),
                             ("-Args (", "-Args_ (")):  # $Args means something else in a function.
                self.assertEqual(text.count(old), 1, old)
                text = text.replace(old, new)
        (folder / "worker.ps1").write_text(text, encoding="ascii")
        shutil.copyfile(FOLDER / "Start.cs", folder / "Start.cs")
        text = (FOLDER / "start.ps1").read_text(encoding="ascii")
        for old, new in self.here(folder) if change else ():
            self.assertEqual(text.count(old), 1, old)
            text = text.replace(old, new)
        (folder / "start.ps1").write_text(text, encoding="ascii")
        worker = subprocess.Popen(
            ["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", str(folder / "worker.ps1")],
            env=clean_environment(), stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        self.addCleanup(worker.stdout.close)
        self.addCleanup(worker.wait)
        self.addCleanup(worker.kill)
        return worker

    def test_outside_the_sandbox_it_does_nothing(self):
        worker = self.begin(self.tmp, change=False)
        self.assertEqual(worker.communicate(timeout=120)[0].strip(), "This script is only for Windows Sandbox. Nothing was changed.")
        self.assertEqual(worker.returncode, 1)

    def test_the_script_that_starts_programs_refuses_by_itself_too(self):
        """The program doesn't exist, so nothing would start without the check either. But there would be an answer."""
        order, answer = self.tmp / "order.txt", self.tmp / "answer.txt"
        order.write_text(f"start\nfile\n{self.tmp / 'none.exe'}\nMade.Up_1\n", encoding="ascii")
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", str(FOLDER / "start.ps1"),
                               "-OrderFile", str(order), "-AnswerFile", str(answer)], env=clean_environment(), capture_output=True, text=True, timeout=120)
        self.assertEqual((done.returncode, done.stdout.strip()), (1, "This script is only for Windows Sandbox. Nothing was changed."))
        self.assertFalse(answer.exists())

    def test_it_carries_out_orders_and_hands_the_variables_on(self):
        folder = self.tmp.resolve()
        worker = self.begin(folder)
        shown = folder / "shown.cmd"
        shown.write_text(f'@echo %KIT_ONE%/%KIT_TWO%> "{folder}\\shown.new"\n@move "{folder}\\shown.new" "{folder}\\shown.txt" > nul\n', encoding="ascii")
        shell = (f"$ErrorActionPreference = 'Stop'; Set-StrictMode -Version Latest; {UNLOCKED}"
                 f" $worker = @{{ way = 'other-user'; folder = '{folder}'; turn = 0; hung = $false; app = ''; family = 'Made.Up_1'; start = 'file';"
                 " variables = @{ KIT_ONE = 'a=b'; KIT_TWO = 'two words' } };"
                 " (Send-Order $worker @('who') 60) -join '|'; Install-Package $worker 'x.msix'; Uninstall-Package $worker 'x';"
                 f" Start-AsUser $worker '{shown}'; [void] (Wait-For {{ Test-Path '{folder}\\shown.txt' }} 30); Get-Content '{folder}\\shown.txt';"
                 " try { Send-Order $worker @('quix') 30 } catch { $_.Exception.Message };"
                 # Windows' own number for a file that isn't there is 2, and not the number of PowerShell's wrapping.
                 f" try {{ Start-AsUser $worker '{folder}\\none.exe' }} catch {{ $_.Exception.Message; (Get-StopAnswers $_.Exception) -join '|' }};"
                 " Send-Order $worker @('end') 30")
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell],
                              env=clean_environment(), capture_output=True, text=True, timeout=180)
        lines = done.stdout.splitlines()
        self.assertRegex(lines[0], r"^(yes|no)\|S-1-[0-9-]+\|.+\\Local\|.+\\Startup\|\d+$", done.stderr)
        self.assertRegex(lines[1], "Windows says: made up 0x800B0100 0x")
        self.assertEqual(lines[2:5], ["refused-no-signature", "done", "a=b/two words"])
        self.assertTrue(lines[5].startswith("an order that it does not know"), lines)
        self.assertRegex(lines[6], "[^\"] 0x00000002$")
        self.assertNotIn("Exception calling", lines[6])
        self.assertEqual(lines[7], "order-error|00000002")
        self.assertEqual(worker.wait(60), 0)

    def test_the_other_ways_to_start_an_installed_program(self):
        """With the real script inside, and a made-up command in place of the one that needs a package."""
        folder = self.tmp.resolve()
        self.begin(folder)
        shown = folder / "one two.cmd"
        shown.write_text(f'@echo %KIT_ONE%/%KIT_TWO%> "{folder}\\shown.new"\n@move "{folder}\\shown.new" "{folder}\\shown.txt" > nul\n@exit\n',
                         encoding="ascii")
        said = self.shell(
            f"{UNLOCKED}"
            f" $worker = @{{ way = 'other-user'; folder = '{folder}'; turn = 0; hung = $false; app = '{shown}'; family = 'Made.Up_1'; start = 'desktop';"
            " variables = @{ KIT_ONE = 'a=b'; KIT_TWO = 'C:\\x\\%p.dmp' } };"
            f" Start-AsUser $worker '{shown}'; [void] (Wait-For {{ Test-Path '{folder}\\shown.txt' }} 30); Get-Content '{folder}\\shown.txt';"
            " $worker.family = 'Made.Up_2'; foreach ($kind in 'desktop', 'activated', 'quix') { $worker.start = $kind;"
            f" try {{ Start-AsUser $worker '{shown}'; 'no error' }} catch {{ (Get-StopAnswers $_.Exception) -join '|' }} }};"
            # A program that can't be started from inside the package: the worker has to hear of it.
            f" $worker.family = 'Made.Up_1'; $worker.start = 'desktop'; $worker.app = '{folder}\\none.exe';"
            f" try {{ Start-AsUser $worker '{folder}\\none.exe'; 'no error' }} catch {{ (Get-StopAnswers $_.Exception) -join '|' }};"
            " Send-Order $worker @('end') 30;"
            f" @(Get-CimInstance Win32_Process | Where-Object {{ $_.ProcessId -ne $PID -and $_.CommandLine -like '*{folder.name}*start.ps1*' }}).Count")
        self.assertEqual(said[4:], ["order-error|00000002", "0"])
        self.assertEqual(said[:2], ["a=b/C:\\x\\%p.dmp", "order-error|80073CF1"])
        self.assertRegex(said[2], r"^order-error\|8[0-9A-F]{7}$")
        self.assertRegex(said[3], r"^order-error\|")

    def shell(self, commands: str) -> list[str]:
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
                               f"Set-StrictMode -Version Latest; $ErrorActionPreference = 'Stop'; {commands}"],
                              env=clean_environment(), capture_output=True, text=True, timeout=120)
        self.assertEqual(done.stderr, "")
        return done.stdout.splitlines()

    def test_the_same_user_can_be_made_an_ordinary_one(self):
        """The rights are only asked about. Windows gives an administrator's here just to look at, and nothing runs with them."""
        said = self.shell(
            f"Add-Type -TypeDefinition ([IO.File]::ReadAllText('{FOLDER / 'Start.cs'}'));"
            " $native = Add-Type -PassThru -Namespace Kit -Name Token -MemberDefinition '[DllImport(\"advapi32.dll\")]"
            " public static extern bool GetTokenInformation(IntPtr token, int kind, out IntPtr value, int size, out int needed);';"
            " $me = [Security.Principal.WindowsIdentity]::GetCurrent(); $linked = [IntPtr]::Zero; $needed = 0;"
            " if ([UmbrapenStart]::IsElevated()) { $linked = $me.Token }"
            " else { [void] $native::GetTokenInformation($me.Token, 19, [ref] $linked, [IntPtr]::Size, [ref] $needed) };"
            " if ($linked -eq [IntPtr]::Zero -or -not [UmbrapenStart]::IsElevated($linked)) { 'none' }"
            " else { [UmbrapenStart]::IsElevated([UmbrapenStart]::Limit($linked, $me.User.Value)) };"
            " [UmbrapenStart]::IsProgramElevated($PID) -eq [UmbrapenStart]::IsElevated()")
        self.assertEqual(said[1], "True")
        if said[0] == "none":
            self.skipTest("this user has no administrator's rights to take away")
        self.assertEqual(said[0], "False")

    def test_a_program_is_asked_with_the_smallest_rights(self):
        """As with another user's program: this test's own one lets nobody do more than ask. The last line is the control."""
        said = self.shell(
            f"Add-Type -TypeDefinition ([IO.File]::ReadAllText('{FOLDER / 'Start.cs'}'));"
            f" Add-Type -TypeDefinition ([IO.File]::ReadAllText('{FOLDER / 'Look.cs'}'));"
            " $native = Add-Type -PassThru -Namespace Kit -Name Rights -MemberDefinition '[DllImport(\"kernel32.dll\")] public static extern IntPtr GetCurrentProcess();"
            " [DllImport(\"advapi32.dll\")] public static extern bool OpenProcessToken(IntPtr process, int rights, out IntPtr token);"
            " [DllImport(\"advapi32.dll\")] public static extern bool SetKernelObjectSecurity(IntPtr handle, int kind, byte[] descriptor);';"
            " $me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value; $own = $native::GetCurrentProcess(); $token = [IntPtr]::Zero;"
            " function Limit($handle, $rights) { $list = New-Object Security.AccessControl.RawSecurityDescriptor \"D:P(A;;$rights;;;$me)\";"
            " $bytes = New-Object byte[] $list.BinaryLength; $list.GetBinaryForm($bytes, 0);"
            " if (-not $native::SetKernelObjectSecurity($handle, 4, $bytes)) { throw 'not limited' } };"
            " if (-not $native::OpenProcessToken($own, 0x40008, [ref] $token)) { throw 'no token' };"
            " $before = [UmbrapenStart]::IsElevated(); Limit $token '0x8'; Limit $own '0x1000';"
            " [UmbrapenStart]::UserOf($PID) -eq $me; [UmbrapenStart]::IsProgramElevated($PID) -eq $before;"
            " [UmbrapenLook]::PackageOf($PID); $native::OpenProcessToken($own, 0xA, [ref] $token)")
        self.assertEqual(said, ["True", "True", "none", "False"])

    def test_a_program_started_as_an_ordinary_one_gets_the_variables(self):
        file = self.tmp / "said.txt"
        script = self.tmp / "say.ps1"
        script.write_text(f"[IO.File]::WriteAllText('{file}.new', \"$env:KIT_ONE $(@((& $env:SystemRoot\\System32\\whoami.exe /groups /fo csv) -match 'S-1-16-8192').Count -eq 1)\");"
                          f" [IO.File]::Move('{file}.new', '{file}')", encoding="ascii")
        said = self.shell(
            f"{REFUSING} Add-Type -TypeDefinition ([IO.File]::ReadAllText('{FOLDER / 'Start.cs'}')); $env:KIT_ONE = 'arrived';"
            " [UmbrapenStart]::StartLimited(\"$env:SystemRoot\\System32\\WindowsPowerShell\\v1.0\\powershell.exe\","
            f" '-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{script}\"', '{self.tmp}');"
            f" [void] (Wait-For {{ Test-Path -LiteralPath '{file}' }} 60); Get-Content -LiteralPath '{file}'")
        self.assertEqual(said, ["arrived True"])

    def test_the_helper_asks_as_dotnet_does_and_changes_only_the_desktop_it_is_given(self):
        """With a desktop of the test's own, which nobody sees and which ends with it. And a kind of device that doesn't exist."""
        shell = (f"$ErrorActionPreference = 'Stop'; {REFUSING} Add-Type -TypeDefinition ([IO.File]::ReadAllText('{FOLDER / 'Start.cs'}'));"
                 " $user = Add-Type -PassThru -Namespace Kit -Name User -MemberDefinition '[DllImport(\"user32.dll\", CharSet = CharSet.Unicode)]"
                 " public static extern IntPtr CreateDesktop(string name, IntPtr a, IntPtr b, int flags, int rights, IntPtr c);"
                 " [DllImport(\"user32.dll\")] public static extern bool GetUserObjectSecurity(IntPtr h, ref int kind, byte[] d, int size, out int needed);';"
                 " $desktop = $user::CreateDesktop(\"KitTest$PID\", 0, 0, 0, 0xF01FF, 0);"
                 " function Get-Rights { $kind = 4; $needed = 0; $bytes = New-Object byte[] 4096;"
                 " [void] $user::GetUserObjectSecurity($desktop, [ref] $kind, $bytes, 4096, [ref] $needed);"
                 " $list = (New-Object Security.AccessControl.RawSecurityDescriptor $bytes, 0).DiscretionaryAcl;"
                 " @($list | Where-Object { $_.SecurityIdentifier.Value -eq 'S-1-5-21-1-2-3-4' -and $_.AccessMask -eq 0xF01FF }).Count };"
                 " Get-Rights; [UmbrapenStart]::Allow($desktop, 'S-1-5-21-1-2-3-4', 0xF01FF); Get-Rights;"
                 " [UmbrapenStart]::TryDevice(99); Test-Elevated;"
                 # Windows' own words for the same: the elevated kind of rights has the high label.
                 # By its whole path, as Git's bash has another whoami.
                 " \"$(& $env:SystemRoot\\System32\\whoami.exe /groups /fo csv)\" -match 'S-1-16-12288'")
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell],
                              env=clean_environment(), capture_output=True, text=True, timeout=120)
        lines = done.stdout.split()
        self.assertEqual(lines[:2], ["0", "1"], done.stderr)
        self.assertRegex(lines[2], r"^refused-\d+$")
        self.assertEqual(lines[3], lines[4])

    def test_ordinary_users_get_rights_in_a_folder(self):
        (self.tmp / "work").mkdir()
        shell = (f"$ErrorActionPreference = 'Stop'; {UNLOCKED} Add-UsersRights '{self.tmp / 'work'}' 6>$null | Out-Null;"
                 f" New-Item -ItemType Directory '{self.tmp / 'work' / 'more'}' | Out-Null;"
                 f" (Get-Acl '{self.tmp / 'work' / 'more'}').GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) |"
                 " Where-Object { $_.IdentityReference.Value -eq 'S-1-5-32-545' } | ForEach-Object { \"$($_.FileSystemRights)\" }")
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", shell],
                              env=clean_environment(), capture_output=True, text=True, timeout=120)
        self.assertEqual(done.stdout.splitlines()[-1:], ["Modify, Synchronize"], done.stderr)


if __name__ == "__main__":
    unittest.main()
