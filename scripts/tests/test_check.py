"""Tests for scripts/check.sh, scripts/fuzz.sh and scripts/guards/check_sources.py.
Run from the repo root: python scripts/tests/test_check.py"""

from __future__ import annotations

import concurrent.futures
import contextlib
import io
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
import zlib
from unittest import mock

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "guards"))
import check_sources  # noqa: E402

sys.path.insert(0, str(ROOT / "agent" / "icons"))
import make_icons  # noqa: E402

ZLIB_COMPRESS = zlib.compress

GOOD = "- URL: https://example.invalid/page\n- Read: 2026-12-21\n- Licence: MIT\n- Commit: n/a\n\nText.\n"

UNCHECKED = "agent/artifacts/package/unchecked.msix"
# Lines of a stub of make_package.py. Like the real one, it refuses a folder that is there already.
MAKES_A_PACKAGE = "made = pathlib.Path(sys.argv[2])\nmade.parent.mkdir(parents=True)\nmade.write_bytes(b'PK')\n"


def find_bash() -> str:
    """Git's bash on Windows: a bare `bash` can resolve to WSL's, which sees other paths."""
    if os.name == "nt":
        exec_path = subprocess.run(["git", "--exec-path"], capture_output=True, text=True, check=True).stdout.strip()
        candidate = pathlib.Path(exec_path).parents[2] / "bin" / "bash.exe"
        if candidate.is_file():
            return str(candidate)
    found = shutil.which("bash")
    if found is None:
        raise unittest.SkipTest("bash not installed")
    return found


def remove_folder(folder: pathlib.Path) -> None:
    """Git's object files are read-only, and Windows doesn't delete those."""
    for parent, _, names in os.walk(folder):
        for path in (pathlib.Path(parent, name) for name in names):
            if not path.is_symlink():
                path.chmod(0o600)
    shutil.rmtree(folder, ignore_errors=True)


class SourceHeaders(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(remove_folder, self.tmp)

    def check(self, content: str, name: str = "page.md") -> tuple[int, str]:
        p = self.tmp / name
        p.write_text(content, encoding="utf-8")
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = check_sources.main([str(p)])
        return code, out.getvalue()

    def test_complete_header_passes(self):
        self.assertEqual(self.check(GOOD), (0, ""))

    def test_url_continued_on_the_next_line_passes(self):
        self.assertEqual(self.check(GOOD.replace("/page\n", "/page ;\n  https://example.invalid/b\n"))[0], 0)

    def test_each_missing_field_is_named(self):
        for field in ("URL", "Read", "Licence"):
            with self.subTest(field=field):
                lines = [line for line in GOOD.splitlines(True) if not line.startswith(f"- {field}:")]
                code, out = self.check("".join(lines))
                self.assertEqual(code, 1)
                self.assertIn(field, out)

    def test_empty_value_fails(self):
        self.assertEqual(self.check(GOOD.replace("- Licence: MIT", "- Licence:"))[0], 1)

    def test_read_must_be_a_real_iso_date(self):
        for value in ("21/12/2026", "2026-13-40", "today"):
            with self.subTest(value=value):
                self.assertEqual(self.check(GOOD.replace("2026-12-21", value))[0], 1)

    def test_a_dangling_link_is_not_mistaken_for_a_deleted_file(self):
        link = self.tmp / "link.md"
        try:
            link.symlink_to(self.tmp / "nowhere.md")
        except OSError:
            self.skipTest("this account can't create symlinks")
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(check_sources.main([str(link)]), 1)

    def test_a_note_in_brackets_may_follow_the_date(self):
        self.assertEqual(self.check(GOOD.replace("2026-12-21", "2026-12-21 (short quotes)"))[0], 0)
        self.assertEqual(self.check(GOOD.replace("2026-12-21", "2026-12-21 or so"))[0], 1)

    def test_fields_below_the_header_block_do_not_count(self):
        self.assertEqual(self.check("Some prose first.\n\n" + GOOD)[0], 1)

    def test_only_the_folders_own_readme_is_exempt(self):
        with contextlib.chdir(ROOT):
            self.assertEqual(check_sources.main(["docs/raw-sources/README.md"]), 0)
        self.assertEqual(self.check("# Some project\n", name="README.md")[0], 1)


class Icons(unittest.TestCase):
    """What make_icons.py finds in its folders, with two small files instead of all."""

    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        icons, logos = pathlib.Path(folder.name, "Icons"), pathlib.Path(folder.name, "logos")
        pictures = [make_icons.draw(size, make_icons.app_icon) for size in (16, 64)]
        self.ico, self.png = icons / "a.ico", logos / "b.png"
        self.files = {self.ico: make_icons.ico(pictures), self.png: make_icons.png(pictures[0])}
        for path, data in self.files.items():
            path.parent.mkdir()
            path.write_bytes(data)
        everything = mock.patch.multiple(make_icons, ICONS=icons, LOGOS=logos, everything=lambda: self.files)
        everything.start()
        self.addCleanup(everything.stop)

    def check(self) -> tuple[int, str]:
        with contextlib.redirect_stdout(io.StringIO()) as out:
            return make_icons.main(check=True), out.getvalue()

    def test_the_store_tile_is_300_by_300(self):
        path = make_icons.write_tile(self.png.parent)
        data = path.read_bytes()
        self.assertEqual(path.name, "store-tile-300.png")
        self.assertEqual((int.from_bytes(data[16:20], "big"), int.from_bytes(data[20:24], "big")), (300, 300))

    def test_other_packing_of_the_same_pixels_passes(self):
        with mock.patch.object(zlib, "compress", lambda data, _: ZLIB_COMPRESS(data, 0)):
            packed = make_icons.png(make_icons.draw(16, make_icons.app_icon))
        self.assertNotEqual(packed, self.files[self.png])
        self.png.write_bytes(packed)
        self.assertEqual(self.check(), (0, ""))

    def test_another_picture_a_missing_file_and_one_too_many_fail(self):
        ico, png = self.files[self.ico], self.files[self.png]
        # The first picture's place in the file, and then its header of 40 bytes.
        pixel = int.from_bytes(ico[18:22], "little") + 40
        for name, path, data in (
                ("a pixel", self.ico, ico[:pixel] + bytes([ico[pixel] ^ 1]) + ico[pixel + 1:]),
                ("the packed picture", self.ico, ico[:-20] + bytes([ico[-20] ^ 1]) + ico[-19:]),
                ("more than the pictures", self.ico, ico + b"x"),
                ("cut off", self.ico, ico[:-1]),
                ("another size", self.png, make_icons.png(make_icons.draw(20, make_icons.app_icon))),
                ("empty", self.png, b""),
                ("missing", self.png, None),
                ("too many", self.png.with_name("old.png"), b"")):
            with self.subTest(name):
                path.unlink(missing_ok=True) if data is None else path.write_bytes(data)
                code, out = self.check()
                self.assertEqual((code, out.count("\n")), (1, 1), out)
                self.assertTrue(out.startswith(f"{path.name} isn't "), out)
                path.write_bytes(self.files[path]) if path in self.files else path.unlink()
        self.assertEqual(self.check(), (0, ""))


class CheckCommand(unittest.TestCase):
    """Runs a copy of check.sh in a scratch repository, isolated from the caller's GIT_* variables."""

    def setUp(self) -> None:
        self.bash = find_bash()
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(remove_folder, self.tmp)
        self.env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
        subprocess.run(["git", "init", "-q", str(self.tmp)], check=True, env=self.env)
        (self.tmp / "scripts").mkdir()
        shutil.copy(ROOT / "scripts" / "check.sh", self.tmp / "scripts" / "check.sh")

    def run_check(self, *args: str) -> tuple[int, str]:
        done = subprocess.run([self.bash, "scripts/check.sh", *args], cwd=self.tmp, env=self.env,
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        return done.returncode, done.stdout

    def test_missing_hooks_fail_the_local_check(self):
        code, out = self.run_check("fast")
        self.assertEqual(code, 1)
        self.assertIn("pre-commit install", out)

    def test_the_stores_stand_in_for_python3_is_never_started(self):
        # It can hang for good, and then so does every commit.
        self.make_passing_repo()
        stub = self.bin / "WindowsApps" / "python3"
        stub.parent.mkdir()
        stub.write_text('#!/usr/bin/env bash\necho started >> "${0%/*}/started.txt"\n', encoding="utf-8", newline="\n")
        stub.chmod(0o755)
        self.env["PATH"] = str(stub.parent) + os.pathsep + self.env["PATH"]
        self.run_check("public")
        self.assertFalse((stub.parent / "started.txt").exists())

    def test_unknown_or_missing_stage_is_an_error(self):
        for args in (("everything",), ()):
            with self.subTest(args=args):
                self.assertEqual(self.run_check(*args)[0], 2)

    def write(self, name: str, content: str) -> None:
        p = self.tmp / name
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(content, encoding="utf-8", newline="\n")

    def git(self, *args: str) -> str:
        return subprocess.run(["git", "-c", "core.autocrlf=false", *args], cwd=self.tmp, env=self.env,
                              capture_output=True, text=True, check=True).stdout.strip()

    def set_gitleaks(self, code: int) -> None:
        stub = self.bin / "gitleaks"
        stub.write_text('#!/usr/bin/env bash\n'
                        'echo "$*|${GITLEAKS_CONFIG-unset}|${GITLEAKS_CONFIG_TOML-unset}" >> "${0%/*}/calls.txt"\n'
                        f'exit {code}\n', encoding="utf-8", newline="\n")
        stub.chmod(0o755)

    def set_dotnet(self, failing: str = "none", core_tests: int = 19, left_out: str = "Skipped: 0, Not Run: 0") -> None:
        """A stub dotnet that logs its folder and arguments, and fails for one subcommand."""
        stub = self.bin / "dotnet"
        stub.write_text('#!/usr/bin/env bash\n'
                        'echo "${PWD##*/}|$*" >> "${0%/*}/dotnet.txt"\n'
                        '[ -z "${UMBRAPEN_CORE_CLIENT-}" ] || cp "$UMBRAPEN_CORE_CLIENT" "${0%/*}/core.txt"\n'
                        f'[ "$1" != exec ] || echo "   Umbrapen.Network.Tests  Total: {core_tests}, Errors: 0, Failed: 0, {left_out}, Time: 1s"\n'
                        f'[ "$1" != {failing} ]\n', encoding="utf-8", newline="\n")
        stub.chmod(0o755)

    def dotnet_calls(self) -> list[str]:
        log = self.bin / "dotnet.txt"
        return log.read_text(encoding="utf-8").splitlines() if log.is_file() else []

    def set_pnpm(self, failing: str = "none") -> None:
        """A stub pnpm that logs its folder and arguments, and fails for one command."""
        stub = self.bin / "pnpm"
        stub.write_text('#!/usr/bin/env bash\n'
                        'echo "${PWD##*/}|$*" >> "${0%/*}/pnpm.txt"\n'
                        f'[[ " $* " != *" {failing} "* ]]\n', encoding="utf-8", newline="\n")
        stub.chmod(0o755)

    def pnpm_calls(self) -> list[str]:
        log = self.bin / "pnpm.txt"
        return log.read_text(encoding="utf-8").splitlines() if log.is_file() else []

    def set_docker(self, failing: str = "nothing") -> None:
        """A stub docker that logs its arguments and fails when they hold `failing`; `version` asks whether it runs."""
        stub = self.bin / "docker"
        stub.write_text('#!/usr/bin/env bash\n'
                        'line="$*"; echo "${line//$\'\\n\'/ }" >> "${0%/*}/docker.txt"\n'
                        '[[ $line != *" --network bridge "* ]] || printf "%s\\0" "$@" > "${0%/*}/fetch.bin"\n'
                        f'[[ " $line " != *" {failing} "* ]]\n', encoding="utf-8", newline="\n")
        stub.chmod(0o755)

    def docker_calls(self) -> list[str]:
        log = self.bin / "docker.txt"
        return log.read_text(encoding="utf-8").splitlines() if log.is_file() else []

    def python_stub(self, script: str) -> None:
        """Passes, and logs that it ran, outside the repository. An empty file would also pass when bash itself runs it.
        A file for each call: the sides of a full check run beside each other, and on Windows two that append to one file
        at the same time can lose a line."""
        self.write(script, "import pathlib, sys, uuid\n"
                           f"log = pathlib.Path({self.bin.as_posix()!r}, uuid.uuid4().hex + '.call')\n"
                           f"log.write_text(' '.join([{script!r}, *sys.argv[1:]]), encoding='utf-8')\n")

    def python_calls(self) -> list[str]:
        return sorted(log.read_text(encoding="utf-8") for log in self.bin.glob("*.call"))

    def test_every_suite_and_generator_runs_once_in_public_fast_and_full(self):
        suites = [f"scripts/tests/{path.name}" for path in (ROOT / "scripts" / "tests").glob("test_*.py")]
        self.assertGreaterEqual(len(suites), 5)
        wanted = sorted([*suites, "docs/protocol/vectors/make_vectors.py --check",
                         "docs/protocol/vectors/noise/make_session_vectors.py --check", "agent/icons/make_icons.py --check"])
        for stage in ("public", "fast", "full"):
            with self.subTest(stage):
                self.make_passing_repo()
                code, out = self.run_check(stage)
                self.assertEqual(code, 0, out)
                self.assertEqual([call for call in self.python_calls() if not call.startswith("scripts/guards/")], wanted)

    def make_passing_repo(self) -> None:
        """Stub steps that all pass, the hooks, and a stub gitleaks outside the repository; everything staged."""
        self.bin = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.bin, ignore_errors=True)
        for name in ("tests/test_guards", "tests/test_check", "tests/test_package", "tests/test_sandbox_kit",
                     "tests/test_store_package", "tests/test_fixes",
                     "tests/test_firewall_package", "guards/check_sources", "guards/check_private",
                     "guards/check_files", "guards/check_release", "guards/check_self_contained",
                     "guards/check_capture", "guards/check_crypto_import", "guards/check_ports",
                     "guards/check_instructions"):
            self.python_stub(f"scripts/{name}.py")
        for name in ("scripts/guards/swift_pins.py", "Package.resolved"):
            self.write(name, (ROOT / name).read_text(encoding="utf-8"))
        self.write("swift/Sources/Umbrapen/A.swift", "")
        self.write("agent/tests/Core.Tests/Tests.cs", "")
        self.write("docs/raw-sources/a.md", GOOD)
        self.python_stub("docs/protocol/vectors/make_vectors.py")
        self.python_stub("docs/protocol/vectors/noise/make_session_vectors.py")
        self.python_stub("agent/icons/make_icons.py")
        self.write("agent/Umbrapen.slnx", "")
        self.write("agent/src/Core/Core.csproj", "")
        self.write("agent/src/Core/packages.lock.json", "{}")
        for folder in ("web", "site", "site/publish"):
            self.write(f"{folder}/package.json", "{}")
            self.write(f"{folder}/pnpm-lock.yaml", "")
        self.write("Package.swift", "")
        for hook in ("pre-commit", "commit-msg"):
            self.write(f".git/hooks/{hook}", "")
        self.set_gitleaks(0)
        self.set_dotnet()
        self.set_pnpm()
        self.set_docker()
        self.env["PATH"] = str(self.bin) + os.pathsep + self.env["PATH"]
        self.git("add", "-A")

    def records(self) -> list[str]:
        folder = self.tmp / ".git" / "check-full"
        return sorted(p.name for p in folder.iterdir()) if folder.is_dir() else []

    def assert_failed_step(self, stage: str, step: str) -> None:
        code, out = self.run_check(stage)
        self.assertEqual(code, 1, out)
        self.assertIn(f"FAIL  {step}", out)
        self.assertTrue(out.rstrip().endswith(f"check {stage}: FAILED"), out)

    def test_a_passing_full_run_is_recorded_for_the_staged_tree(self):
        self.make_passing_repo()
        code, out = self.run_check("full")
        self.assertEqual(code, 0, out)
        self.assertTrue(out.rstrip().endswith("check full: PASSED"), out)
        self.assertEqual(self.records(), [self.git("write-tree")])

    def test_one_failing_guard_fails_the_run(self):
        self.make_passing_repo()
        self.write("scripts/guards/check_sources.py", "raise SystemExit(1)\n")
        self.assert_failed_step("public", "source headers")

    def test_a_test_that_names_the_capture_fails_the_public_and_agent_stages(self):
        self.make_passing_repo()
        self.write("scripts/guards/check_capture.py",
                   "import sys\nraise SystemExit('agent/tests/Core.Tests/Tests.cs' in sys.argv)\n")
        for stage in ("public", "agent"):
            with self.subTest(stage):
                self.assert_failed_step(stage, "agent: no screen capture in tests")
        # The tests that might capture don't run.
        self.assertEqual(self.dotnet_calls(), [])

    def test_a_second_open_port_fails_the_public_and_agent_stages(self):
        self.make_passing_repo()
        self.write("scripts/guards/check_ports.py",
                   "import sys\nraise SystemExit('agent/src/Core/Core.csproj' in sys.argv)\n")
        for stage in ("public", "agent"):
            with self.subTest(stage):
                self.assert_failed_step(stage, "agent: one open port")

    def test_a_guard_that_sees_no_files_fails(self):
        self.make_passing_repo()
        shutil.rmtree(self.tmp / "docs")
        self.git("add", "-A")
        self.assert_failed_step("public", "source headers")

    def test_a_later_failure_removes_the_record(self):
        self.make_passing_repo()
        self.assertEqual(self.run_check("full")[0], 0)
        self.set_gitleaks(1)
        self.assertEqual(self.run_check("full")[0], 1)
        self.assertEqual(self.records(), [])

    def test_missing_hooks_also_remove_the_record(self):
        self.make_passing_repo()
        self.assertEqual(self.run_check("full")[0], 0)
        (self.tmp / ".git" / "hooks" / "pre-commit").unlink()
        self.assertEqual(self.run_check("full")[0], 1)
        self.assertEqual(self.records(), [])

    def test_unstaged_changes_are_not_recorded_and_the_verdict_says_so(self):
        self.make_passing_repo()
        self.write("new.md", "new\n")
        code, out = self.run_check("full")
        self.assertEqual(code, 0)
        self.assertIn("NOT RECORDED", out.rstrip().splitlines()[-1])
        self.assertEqual(self.records(), [])

    def test_gitleaks_scans_staged_changes_and_history_with_its_default_rules(self):
        self.make_passing_repo()
        self.env.update(GITLEAKS_CONFIG="weak.toml", GITLEAKS_CONFIG_TOML="weak")
        self.assertEqual(self.run_check("full")[0], 0)
        calls = (self.bin / "calls.txt").read_text(encoding="utf-8").splitlines()
        self.assertEqual(len(calls), 2)
        self.assertIn("--staged", calls[0])
        self.assertNotIn("--staged", calls[1])
        for call in calls:
            self.assertIn("--ignore-gitleaks-allow", call)
            self.assertTrue(call.endswith("|unset|unset"), call)

    def test_a_failing_file_listing_fails_the_step(self):
        self.make_passing_repo()
        self.write(".git/index", "not an index")
        self.assert_failed_step("public", "source headers")

    def test_changes_hidden_from_git_are_not_recorded(self):
        self.make_passing_repo()
        self.git("update-index", "--skip-worktree", "docs/raw-sources/a.md")
        self.write("docs/raw-sources/a.md", GOOD + "changed\n")
        self.assertEqual(self.run_check("full")[0], 0)
        self.assertEqual(self.records(), [])

    def test_a_tree_staged_during_the_run_is_not_recorded(self):
        self.make_passing_repo()
        self.write("scripts/guards/check_files.py",
                   "import pathlib, subprocess\npathlib.Path('late.md').write_text('late')\n"
                   "subprocess.run(['git', 'add', 'late.md'], check=True)\n")
        self.git("add", "-A")
        self.assertEqual(self.run_check("full")[0], 0)
        self.assertEqual(self.records(), [])

    def test_gitleaks_config_files_fail_the_full_check(self):
        for name in (".gitleaks.toml", ".gitleaksignore"):
            with self.subTest(name=name):
                self.make_passing_repo()
                self.write(name, "")
                self.assert_failed_step("full", "no gitleaks overrides")
                (self.tmp / name).unlink()

    # Whose tests run against a Release build too.
    OF_A_RELEASE = ("Core", "Session", "Network", "App")

    def test_the_agent_stage_restores_locked_then_checks_format_builds_and_tests(self):
        self.make_passing_repo()
        code, out = self.run_check("agent")
        self.assertEqual(code, 0, out)
        calls = self.dotnet_calls()
        self.assertEqual([c.split("|")[1].split()[0] for c in calls],
                         ["restore", "format", "build", "test", "build", *["build", "test"] * 4])
        self.assertEqual(["-c Release" in c for c in calls], [False] * 4 + [True] * 9)
        # On the code of a release too.
        for project, build, run in zip(self.OF_A_RELEASE, calls[5::2], calls[6::2], strict=True):
            path = f"tests/{project}.Tests/Umbrapen.{project}.Tests.csproj"
            self.assertIn(f"{path} -c Release --no-restore", build)
            self.assertIn(f"--project {path} -c Release --no-build", run)
            # Tests that moved behind `#if DEBUG` must not vanish unseen.
            self.assertRegex(run, r"--minimum-expected-tests [1-9]\d\d\b")
        self.assertTrue(all(c.startswith("agent|") for c in calls), calls)
        self.assertIn("--locked-mode", calls[0])
        self.assertIn("--verify-no-changes", calls[1])

    def test_each_failing_agent_step_fails_the_agent_and_full_stages(self):
        self.make_passing_repo()
        for command, step in (("restore", "agent: locked restore"), ("format", "agent: format"),
                              ("build", "agent: build"), ("test", "agent: tests")):
            self.set_dotnet(failing=command)
            for stage in ("agent", "full"):
                with self.subTest(command=command, stage=stage):
                    self.assert_failed_step(stage, step)

    def test_passing_agent_steps_do_not_hide_an_earlier_failure(self):
        self.make_passing_repo()
        self.write("scripts/guards/check_sources.py", "raise SystemExit(1)\n")
        self.assert_failed_step("full", "source headers")
        self.assertEqual(len(self.dotnet_calls()), 16)

    def test_a_failing_test_of_a_release_fails_the_agent_stage(self):
        self.make_passing_repo()
        self.set_dotnet(failing="test")
        _, out = self.run_check("agent")
        for name in self.OF_A_RELEASE:
            self.assertIn(f"FAIL  agent: a release's tests, {name}", out)

    def test_a_wrong_release_fails_the_agent_stage(self):
        self.make_passing_repo()
        self.write("scripts/guards/check_release.py", "raise SystemExit(1)\n")
        self.assert_failed_step("agent", "agent: what a release holds")

    def make_package_repo(self) -> None:
        self.make_passing_repo()
        self.write("agent/src/App/packages.win-x64.lock.json", "{}")
        self.write("agent/src/App/runtime-packs.lock.json", "{}")
        self.git("add", "-A")
        for script in ("scripts/guards/check_release", "scripts/guards/check_self_contained",
                       "scripts/guards/check_package", "agent/packaging/release/make_package"):
            self.write(f"{script}.py", "import pathlib, sys\n"
                       f"pathlib.Path('{script.rpartition('/')[2]}.log').open('a').write(' '.join(sys.argv[1:]) + '\\n')\n"
                       + (MAKES_A_PACKAGE if script.endswith("make_package") else ""))

    def logged(self, script: str) -> list[str]:
        log = self.tmp / f"{script}.log"
        return log.read_text("utf-8").splitlines() if log.is_file() else []

    def test_the_package_stage_packs_the_searched_folder_and_searches_the_package(self):
        self.make_package_repo()
        self.write("agent/artifacts/package/Umbrapen-store.msix", "old")
        self.write("agent/artifacts/release-list.json", "old")
        code, out = self.run_check("package")
        self.assertEqual(code, 0, out)
        self.assertFalse((self.tmp / "agent/artifacts/release-list.json").exists())
        folder = "agent/artifacts/publish/Umbrapen.App/release_win-x64"
        self.assertEqual(self.logged("make_package"), [f"{folder} {UNCHECKED} --test"])
        control = "agent/artifacts/attack-test/bin/Umbrapen.Platform/release/Umbrapen.Platform.dll"
        self.assertEqual(self.logged("check_package"), [f"{UNCHECKED} agent/artifacts/release-list.json {control} --test"])
        self.assertEqual([path.name for path in (self.tmp / "agent/artifacts/package").iterdir()], ["Umbrapen-test.msix"])

    def test_a_package_for_the_store_asks_for_the_full_check_first(self):
        self.make_package_repo()
        code, out = self.run_check("package", "store")
        self.assertEqual(code, 0, out)
        self.assertEqual(len(self.logged("check_package")), 2)
        self.assertEqual(self.logged("check_package")[0], "--tree")
        self.assertTrue(self.logged("check_package")[1].endswith(" --store"))
        self.assertTrue(self.logged("make_package")[0].endswith(f"{UNCHECKED} --store"))
        self.assertEqual([path.name for path in (self.tmp / "agent/artifacts/package").iterdir()], ["Umbrapen-store.msix"])
        (self.bin / "dotnet.txt").unlink()
        self.write("scripts/guards/check_package.py", "raise SystemExit(1)\n")
        code, out = self.run_check("package", "store")
        self.assertEqual(code, 1, out)
        self.assertIn("FAIL  package: the full check of this tree", out)
        self.assertEqual(self.dotnet_calls(), [])

    def test_a_misspelt_kind_of_package_is_an_error(self):
        self.make_package_repo()
        for args in (("Store",), ("",), ("store", "x")):
            with self.subTest(args):
                self.assertEqual(self.run_check("package", *args)[0], 2)

    def test_nothing_is_packed_after_a_failed_guard(self):
        for guard in ("check_release", "check_self_contained"):
            with self.subTest(guard):
                self.make_package_repo()
                # The restore asks this guard too, about the packs. That must pass here.
                self.write(f"scripts/guards/{guard}.py", "import sys\nsys.exit(sys.argv[1] != '--packs')\n")
                self.assertEqual(self.run_check("package")[0], 1)
                self.assertEqual(self.logged("make_package"), [])

    def test_a_refused_package_is_deleted(self):
        self.make_package_repo()
        self.assertEqual(self.run_check("package")[0], 0)
        self.assertTrue((self.tmp / "agent/artifacts/package/Umbrapen-test.msix").is_file())
        self.write("scripts/guards/check_package.py", "raise SystemExit(1)\n")
        self.assert_failed_step("package", "package: what the .msix holds")
        self.assertFalse((self.tmp / "agent/artifacts/package").exists())
        self.write("agent/packaging/release/make_package.py", f"import pathlib, sys\n{MAKES_A_PACKAGE}raise SystemExit(1)\n")
        self.assert_failed_step("package", "package: the .msix")
        self.assertFalse((self.tmp / "agent/artifacts/package").exists())

    def test_a_stopped_run_leaves_no_package_and_no_identity(self):
        for script, before in (("agent/packaging/release/make_package.py", MAKES_A_PACKAGE),
                               ("scripts/guards/check_package.py", "")):
            with self.subTest(script):
                self.make_package_repo()
                busy = self.bin / "busy.txt"
                # Says what lies in the folder, and then takes long enough to be stopped meanwhile.
                self.write(script, f"import pathlib, sys, time\n{before}"
                           "names = [path.name for path in pathlib.Path('agent/artifacts/package').iterdir()]\n"
                           f"pathlib.Path({busy.as_posix()!r}).write_text(' '.join(names) + '\\n')\ntime.sleep(3)\n")
                done = subprocess.run(
                    [self.bash, "-c", 'bash scripts/check.sh package & check=$!\n'
                     'for _ in {1..600}; do [ ! -s "$1" ] || break; sleep 0.1; done\n'
                     'kill -TERM "$check"; wait "$check"; echo "code $?"', "bash", busy.as_posix()],
                    cwd=self.tmp, env=self.env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
                self.assertIn("check package: FAILED (it ended early)\ncode 143\n", done.stdout)
                self.assertEqual(busy.read_text(encoding="utf-8"), "unchecked.msix\n")
                self.assertFalse((self.tmp / "agent/artifacts/package").exists())

    def test_the_package_stage_builds_locked_and_searches_the_exact_folders(self):
        self.make_package_repo()
        self.write("agent/artifacts/publish/old.dll", "")
        self.write("agent/artifacts/attack-test/bin/old.dll", "")
        code, out = self.run_check("package")
        self.assertEqual(code, 0, out)
        calls = [c.split("|")[1] for c in self.dotnet_calls()]
        # No tests: those of a release are in the agent stage, which every branch runs.
        self.assertEqual([c.split()[0] for c in calls], ["restore", "restore", "restore", "build", "build", "publish"])
        own = "-p:SelfContainedRelease=true"
        self.assertEqual([own in c for c in calls], [False, True, False, False, False, True])
        # The switch is only in the control of the attack test, never in the release or the daily build.
        switch = "src/Platform/Umbrapen.Platform.csproj -p:UmbrapenAttackTest=true"
        self.assertEqual([switch in c for c in calls], [False, False, True, False, True, False])
        self.assertEqual(sum("UmbrapenAttackTest" in c for c in calls), 2)
        self.assertTrue(all("--locked-mode" in c for c in calls[:3]), calls)
        self.assertTrue(all("--no-restore" in c for c in calls[3:]), calls)
        self.assertEqual(["-c Release" in c for c in calls], [False, False, False, False, True, True])
        # A file of an older build would be searched, and shipped, as if it were of this one.
        self.assertFalse((self.tmp / "agent/artifacts/publish/old.dll").exists())
        self.assertFalse((self.tmp / "agent/artifacts/attack-test").exists())
        folder = "agent/artifacts/publish/Umbrapen.App/release_win-x64"
        self.assertEqual((self.tmp / "check_release.log").read_text("utf-8").split(),
                         ["agent/src/App/bin/Debug/net10.0-windows", folder, "--list", "agent/artifacts/release-list.json"])
        self.assertEqual((self.tmp / "check_self_contained.log").read_text("utf-8").split(),
                         ["--packs", "agent/artifacts/obj/Umbrapen.App/project.assets.json",
                          folder, "agent/artifacts/obj/Umbrapen.App/project.assets.json",
                          "--list", "agent/artifacts/release-list.json"])

    def test_a_failing_step_fails_the_package_stage(self):
        self.make_package_repo()
        for command, step in (("restore", "agent: locked restore"), ("build", "package: Debug build, the control"),
                              ("publish", "package: self-contained build")):
            with self.subTest(command):
                self.set_dotnet(failing=command)
                self.assert_failed_step("package", step)
        self.set_dotnet()
        self.write("scripts/guards/check_release.py", "raise SystemExit(1)\n")
        self.assert_failed_step("package", "package: what a release holds")

    def test_nothing_is_built_with_an_unpinned_runtime_pack(self):
        self.make_package_repo()
        self.write("scripts/guards/check_self_contained.py", "raise SystemExit(1)\n")
        self.assert_failed_step("package", "package: the runtime packs are the pinned ones")
        # Also not the Debug build: a package can bring code that runs in a build.
        self.assertEqual([c.split("|")[1].split()[0] for c in self.dotnet_calls()], ["restore"] * 3)

    def test_the_package_stage_needs_its_own_tracked_lock_files(self):
        for name in ("packages.win-x64.lock.json", "runtime-packs.lock.json"):
            with self.subTest(name):
                self.make_package_repo()
                self.git("rm", "-q", "--cached", f"agent/src/App/{name}")
                self.assert_failed_step("package", "package: lock files")
                self.assertNotIn("SelfContainedRelease", " ".join(self.dotnet_calls()))

    def test_the_self_contained_build_is_in_no_other_stage(self):
        self.make_package_repo()
        self.assertEqual(self.run_check("full")[0], 0)
        self.assertNotIn("SelfContainedRelease", " ".join(self.dotnet_calls()))

    def test_old_tests_do_not_run_after_a_failed_build(self):
        self.make_passing_repo()
        self.set_dotnet(failing="build")
        self.assertEqual(self.run_check("agent")[0], 1)
        self.assertEqual(self.dotnet_calls()[-1].split("|")[1].split()[0], "build")

    def test_hand_edited_vectors_fail_the_public_stage(self):
        self.make_passing_repo()
        folder = "docs/protocol/vectors"
        shutil.copy(ROOT / folder / "make_vectors.py", self.tmp / folder / "make_vectors.py")
        files = ("valid.json", "invalid.json", "pictures.json", "tiles.json", "views.json", "pairing-codes.json")
        for name in files:
            shutil.copy(ROOT / folder / name, self.tmp / folder / name)
        self.assertEqual(self.run_check("public")[0], 0)
        for name in files:
            with self.subTest(name):
                path = self.tmp / folder / name
                original = path.read_bytes()
                path.write_bytes(original.replace(b'"name": "', b'"name": "x', 1))
                self.assert_failed_step("public", "protocol vectors")
                path.write_bytes(original)

    def test_hand_edited_session_vectors_fail_the_public_stage(self):
        self.make_passing_repo()
        folder = "docs/protocol/vectors/noise"
        for name in ("make_session_vectors.py", "session.json", "mirroring.json", "cacophony-nnpsk0.json"):
            shutil.copy(ROOT / folder / name, self.tmp / folder / name)
        self.assertEqual(self.run_check("public")[0], 0)
        for file in ("session.json", "mirroring.json"):
            with self.subTest(file):
                path = self.tmp / folder / file
                original = path.read_bytes()
                path.write_bytes(original.replace(b'"name": "', b'"name": "x', 1))
                self.assert_failed_step("public", "session vectors")
                path.write_bytes(original)

    def test_icons_that_the_script_does_not_draw_fail_the_public_stage(self):
        # What the script itself finds: the class Icons.
        self.make_passing_repo()
        self.write("agent/icons/make_icons.py", "import sys\nsys.exit(sys.argv[1:] == ['--check'])\n")
        self.assert_failed_step("public", "icons")

    def test_nothing_from_a_package_runs_after_a_failed_restore(self):
        self.make_passing_repo()
        self.set_dotnet(failing="restore")
        self.assertEqual(self.run_check("agent")[0], 1)
        self.assertEqual(len(self.dotnet_calls()), 1)

    def test_a_project_without_a_tracked_lock_file_fails_before_any_restore(self):
        lock = "agent/src/Core/packages.lock.json"
        for name, break_it in (("deleted", lambda: (self.tmp / lock).unlink()),
                               ("untracked", lambda: self.git("rm", "-q", "--cached", lock)),
                               ("new project", lambda: self.write("agent/src/New/New.csproj", ""))):
            with self.subTest(name):
                self.make_passing_repo()
                break_it()
                self.assert_failed_step("agent", "agent: lock files")
                self.assertEqual(self.dotnet_calls(), [])
                shutil.rmtree(self.tmp / "agent" / "src" / "New", ignore_errors=True)

    def test_the_public_stage_needs_no_dotnet(self):
        self.make_passing_repo()
        self.assertEqual(self.run_check("public")[0], 0)
        self.assertEqual(self.dotnet_calls(), [])

    def test_the_web_and_site_stages_install_frozen_without_scripts_then_check_types_test_and_build(self):
        for folder in ("web", "site"):
            with self.subTest(folder):
                self.make_passing_repo()
                code, out = self.run_check(folder)
                self.assertEqual(code, 0, out)
                self.assertEqual(self.pnpm_calls(), [
                    f"{folder}|install --frozen-lockfile --ignore-scripts", f"{folder}|run typecheck",
                    f"{folder}|run test", f"{folder}|run build",
                    # What publishes the site: only that its lock file fits. Nothing of it runs.
                    *(["publish|install --frozen-lockfile --ignore-scripts"] if folder == "site" else [])])
                self.assertEqual(self.dotnet_calls(), [])

    def test_each_failing_web_and_site_step_fails_its_own_and_the_fast_and_full_stages(self):
        self.make_passing_repo()
        for command, step in (("install", "frozen install"), ("typecheck", "type check"), ("test", "tests"),
                              ("build", "build")):
            self.set_pnpm(failing=command)
            for folder, stages in (("web", ("web", "fast", "full")), ("site", ("site", "fast", "full"))):
                for stage in stages:
                    with self.subTest(folder=folder, command=command, stage=stage):
                        self.assert_failed_step(stage, f"{folder}: {step}")

    def test_nothing_from_a_web_or_site_package_runs_after_a_failed_install(self):
        for folder in ("web", "site"):
            with self.subTest(folder):
                self.make_passing_repo()
                self.set_pnpm(failing="install")
                self.assertEqual(self.run_check(folder)[0], 1)
                self.assertEqual({call.split("|")[1] for call in self.pnpm_calls()},
                                 {"install --frozen-lockfile --ignore-scripts"})
        self.assert_failed_step("site", "site/publish: frozen install")

    def test_what_publishes_the_site_needs_its_tracked_lock_file(self):
        self.make_passing_repo()
        self.git("rm", "-q", "--cached", "site/publish/pnpm-lock.yaml")
        self.assert_failed_step("site", "site/publish: lock file")
        self.assertNotIn("publish|install --frozen-lockfile --ignore-scripts", self.pnpm_calls())

    def test_a_web_or_site_lock_file_that_is_missing_or_untracked_fails_before_any_install(self):
        for folder in ("web", "site"):
            lock = f"{folder}/pnpm-lock.yaml"
            for name, break_it in (("deleted", lambda: (self.tmp / lock).unlink()),
                                   ("untracked", lambda: self.git("rm", "-q", "--cached", lock))):
                with self.subTest(folder=folder, name=name):
                    self.make_passing_repo()
                    break_it()
                    self.assert_failed_step(folder, f"{folder}: lock file")
                    self.assertEqual([call for call in self.pnpm_calls() if call.startswith(f"{folder}|")], [])

    def test_the_public_and_agent_stages_need_no_pnpm(self):
        self.make_passing_repo()
        self.assertEqual(self.run_check("public")[0], 0)
        self.assertEqual(self.run_check("agent")[0], 0)
        self.assertEqual(self.pnpm_calls(), [])

    def test_the_swift_stage_checks_format_builds_and_tests_in_a_closed_container(self):
        self.make_passing_repo()
        code, out = self.run_check("swift")
        self.assertEqual(code, 0, out)
        self.assertTrue(out.rstrip().endswith("check swift: PASSED"), out)
        fetch, *runs = self.container_runs()
        self.assertIn(" --network bridge ", fetch)
        self.assertEqual([c.split(" swift ")[1].split()[0] for c in runs], ["format", "build", "test"])
        for call in runs[1:]:
            self.assertIn(" --force-resolved-versions", call)
        for call in runs:
            for part in ("--rm", "--pull never", "--network none", "--memory 4g", "--memory-swap 4g", "--cpus 4",
                         "--cap-drop ALL", "--security-opt no-new-privileges"):
                self.assertIn(f" {part} ", call)
            self.assertRegex(call, r" --user \d+:\d+ ")
            self.assertRegex(call, r" swift@sha256:[0-9a-f]{64} ")
            for part in ("--privileged", "--mount", "--volume"):
                self.assertNotIn(part, call)
            # Never .git, whose hooks run on this PC. Only the build output can be written.
            mounts = re.findall(r" -v (\S+)", call)
            root = mounts[0].partition("/Package.swift:")[0]
            self.assertEqual(mounts, [f"{root}/Package.swift:/src/Package.swift:ro",
                                      f"{root}/Package.resolved:/src/Package.resolved:ro",
                                      f"{root}/swift:/src/swift:ro",
                                      f"{root}/docs/protocol/vectors:/src/docs/protocol/vectors:ro",
                                      f"{root}/docs/reference/connection-states.md"
                                      ":/src/docs/reference/connection-states.md:ro",
                                      f"{root}/.build:/src/.build",
                                      # After .build, or it would be hidden: what was fetched can't be changed.
                                      f"{root}/.build/packages:/src/.build/packages:ro"])
            self.assertTrue(os.path.samefile(root, self.tmp))
            # By its name alone: how many random walks the tests make.
            self.assertIn(" -e UMBRAPEN_WALKS ", call)
            # Git reads the fetched copies instead of GitHub.
            fetched = re.search(r" GIT_CONFIG_KEY_0=url\./src/(\S+)/\.insteadOf ", call)
            self.assertTrue((self.tmp / fetched[1]).is_dir())
            self.assertIn(" GIT_CONFIG_VALUE_0=https://github.com/apple/ ", call)
        # Docker would make a missing folder itself, and on Linux as root.
        self.assertTrue((self.tmp / ".build").is_dir())
        self.assertEqual(self.pnpm_calls(), [])

    CORE_TESTS = ("exec tests/Network.Tests/bin/{}/net10.0/Umbrapen.Network.Tests.dll -explicit only"
                  " -class Umbrapen.Network.Tests.SwiftCore.SwiftCoreTests")

    def subcommands(self) -> list[str]:
        return [c.split("|")[1].split()[0] for c in self.dotnet_calls()]

    def test_the_swift_stage_runs_the_core_against_an_agent_that_it_built(self):
        self.make_passing_repo()
        code, out = self.run_check("swift")
        self.assertEqual(code, 0, out)
        self.assertIn("ok    swift: the core against the agent", out)
        self.assertIn("ok    swift: the core against a release's agent", out)
        calls = self.dotnet_calls()
        self.assertEqual(self.subcommands(), ["restore", "build", "exec", "build", "exec"])
        self.assertIn("--locked-mode", calls[0])
        self.assertEqual(["-c Release" in call for call in calls[1::2]], [False, True])
        for build, run, kind in zip(calls[1::2], calls[2::2], ("Debug", "Release"), strict=True):
            self.assertIn(" tests/Network.Tests/", build)
            self.assertTrue(run.startswith(f"agent|{self.CORE_TESTS.format(kind)}"), run)

    def test_a_full_run_builds_the_agent_once(self):
        self.make_passing_repo()
        self.assertEqual(self.run_check("full")[0], 0)
        # The last build has nothing left to do, unless the one before it failed.
        self.assertEqual(self.subcommands(), ["restore", "format", "build", "test", "build", *["build", "test"] * 4,
                                              "exec", "build", "exec"])

    def test_the_core_never_meets_an_older_release(self):
        self.make_passing_repo()
        self.first_in("dotnet", '[[ "$*" != build*Release* ]] || { echo "|build" >> "${0%/*}/dotnet.txt"; exit 1; }')
        self.assert_failed_step("swift", "agent: a release's build for the core")
        self.assertEqual(self.subcommands(), ["restore", "build", "exec", "build"])

    def test_the_core_runs_in_a_container_that_can_change_nothing(self):
        self.make_passing_repo()
        self.assertEqual(self.run_check("swift")[0], 0)
        # What the C# test starts, one argument to a line.
        command = (self.bin / "core.txt").read_text(encoding="utf-8").splitlines()
        line = " ".join(command)
        self.assertEqual(command[:3], ["docker", "run", "--rm"])
        for part in ("--interactive", "--pull never", "--network none", "--read-only", "--memory 256m",
                     "--memory-swap 256m", "--cpus 1", "--pids-limit 64", "--cap-drop ALL",
                     "--security-opt no-new-privileges"):
            self.assertIn(f" {part} ", line)
        self.assertRegex(line, r" --user \d+:\d+ ")
        for part in ("--privileged", "--mount", "--volume", "docker.sock"):
            self.assertNotIn(part, line)
        self.assertEqual(command.count("-v"), 1)
        folder, _, rest = command[command.index("-v") + 1].partition("/.build:")
        self.assertEqual(rest, "/build:ro")
        self.assertTrue(os.path.samefile(folder, self.tmp))
        # It ends by itself, also when nobody is left to stop it.
        self.assertRegex(line, r" swift@sha256:[0-9a-f]{64} timeout --signal=KILL \d+ /build/debug/CoreClient$")

    def test_a_failing_core_test_or_agent_build_fails_the_swift_stage(self):
        self.make_passing_repo()
        for command, step in (("exec", "swift: the core against the agent"), ("build", "agent: build for the core"),
                              ("restore", "agent: locked restore")):
            self.set_dotnet(failing=command)
            (self.bin / "dotnet.txt").unlink(missing_ok=True)
            with self.subTest(command=command):
                self.assert_failed_step("swift", step)
                self.assertEqual(self.subcommands()[-1], command)
        self.set_dotnet(failing="exec")
        self.assert_failed_step("full", "swift: the core against the agent")

    def test_a_renamed_core_test_is_not_a_pass(self):
        self.make_passing_repo()
        # None at all, and one fewer than there are.
        for left in (0, 18):
            self.set_dotnet(core_tests=left)
            with self.subTest(left):
                for step in ("swift: the core against the agent", "swift: the core against a release's agent"):
                    self.assert_failed_step("swift", step)
        # xunit's total counts those that didn't run too.
        for left_out in ("Skipped: 1, Not Run: 0", "Skipped: 0, Not Run: 1", "Skipped: 0"):
            self.set_dotnet(left_out=left_out)
            with self.subTest(left_out):
                self.assert_failed_step("swift", "swift: the core against the agent")

    def test_after_a_failed_agent_build_the_core_never_meets_the_old_one(self):
        self.make_passing_repo()
        self.set_dotnet(failing="build")
        code, out = self.run_check("full")
        self.assertEqual(code, 1)
        self.assertIn("skip  swift: the core against the agent", out)
        self.assertNotIn("exec", self.subcommands())

    def test_a_core_test_that_hangs_is_stopped_and_fails(self):
        self.make_passing_repo()
        stub = self.bin / "dotnet"
        stub.write_text('#!/usr/bin/env bash\n[ "$1" != exec ] || sleep 60\n', encoding="utf-8", newline="\n")
        self.env["UMBRAPEN_CORE_SECONDS"] = "1"
        start = time.monotonic()
        self.assert_failed_step("swift", "swift: the core against the agent")
        self.assertLess(time.monotonic() - start, 50)

    def test_a_container_that_is_left_is_removed_and_fails_the_step(self):
        self.make_passing_repo()
        self.assertEqual(self.run_check("swift")[0], 0)
        first = self.core_container()
        self.assertFalse([c for c in self.docker_calls() if c.startswith("rm ")])
        stub = self.bin / "docker"
        stub.write_text(stub.read_text(encoding="utf-8").replace("line=", '[ "$1" != ps ] || echo 1234\nline='),
                        encoding="utf-8", newline="\n")
        self.assert_failed_step("swift", "swift: the core against the agent")
        name = self.core_container()
        # One for each kind of the agent's build, the last one for a release's.
        removed = [c for c in self.docker_calls() if c.startswith("rm ")]
        self.assertEqual((len(set(removed)), removed[1:]), (2, [f"rm --force {name}"]))
        # By chance and not by the shell's number, which another shell on the same Docker can have too.
        for each in (first, name):
            self.assertRegex(each, r"^umbrapen-core-client-[0-9a-f]{32}$")
        self.assertNotEqual(first, name)

    def core_container(self) -> str:
        return re.search(r"--name\n(\S+)", (self.bin / "core.txt").read_text(encoding="utf-8"))[1]

    def container_runs(self) -> list[str]:
        return [c for c in self.docker_calls() if c.startswith("run ")]

    def test_only_git_has_the_network_and_it_sees_no_file_of_the_project(self):
        self.make_passing_repo()
        self.assertEqual(self.run_check("swift")[0], 0)
        fetch = self.container_runs()[0]
        for part in ("--rm", "--pull never", "--network bridge", "--memory 1g", "--memory-swap 1g", "--cpus 2",
                     "--cap-drop ALL", "--security-opt no-new-privileges"):
            self.assertIn(f" {part} ", fetch)
        self.assertRegex(fetch, r" --user \d+:\d+ ")
        self.assertRegex(fetch, r" swift@sha256:[0-9a-f]{64} sh -euc ")
        for part in ("--privileged", "--mount", "--volume", "docker.sock"):
            self.assertNotIn(part, fetch)
        mounts = re.findall(r" -v (\S+)", fetch)
        self.assertEqual(len(mounts), 1)
        root = mounts[0].partition("/.build/")[0]
        self.assertEqual(mounts[0], f"{root}/.build/packages/new:/packages")
        self.assertTrue(os.path.samefile(root, self.tmp))
        # No Swift command: it would run the manifests.
        self.assertNotRegex(fetch, r"[ /]swift ")
        self.assertTrue(fetch.endswith(
            " https://github.com/apple/swift-asn1.git 1.8.1 298eca20ac3bff311aea140d21ee221f1cc04460"
            " https://github.com/apple/swift-crypto.git 5.4.0 df01f95c89b1e93435419ed15ffd51c9d98293db"), fetch)

    def test_the_packages_are_fetched_once_and_again_after_a_new_pin(self):
        self.make_passing_repo()
        networks = []
        for _ in range(2):
            self.assertEqual(self.run_check("swift")[0], 0)
            networks.append(sum(" --network bridge " in c for c in self.container_runs()))
        self.assertEqual(networks, [1, 1])
        # SwiftPM's clones of the old pins: with them it doesn't find the new commits.
        self.write(".build/repositories/old/HEAD", "")
        self.write(".build/checkouts/old/a.swift", "")
        self.write(".build/workspace-state.json", "")
        lock = self.tmp / "Package.resolved"
        lock.write_text(lock.read_text(encoding="utf-8").replace("1.8.1", "1.8.2"), encoding="utf-8", newline="\n")
        self.assertEqual(self.run_check("swift")[0], 0)
        self.assertEqual(sum(" --network bridge " in c for c in self.container_runs()), 2)
        self.assertEqual([p.name for p in (self.tmp / ".build").iterdir()], ["packages"])
        self.assertEqual(len(list((self.tmp / ".build" / "packages").iterdir())), 1)

    def test_after_a_failed_fetch_nothing_runs_and_the_next_run_fetches_again(self):
        self.make_passing_repo()
        self.set_docker(failing="--network bridge")
        for _ in range(2):
            (self.bin / "docker.txt").unlink(missing_ok=True)
            self.assert_failed_step("swift", "swift: packages")
            self.assertEqual(len(self.container_runs()), 1)

    def test_a_swift_lock_file_that_is_missing_or_untracked_fails_before_any_container(self):
        self.make_passing_repo()
        self.git("rm", "-q", "--cached", "Package.resolved")
        self.assert_failed_step("swift", "swift: lock file")
        (self.tmp / "Package.resolved").unlink()
        self.assert_failed_step("swift", "swift: lock file")
        self.assertEqual(self.container_runs(), [])

    def test_a_pin_to_another_host_or_without_a_commit_is_never_fetched(self):
        self.make_passing_repo()
        lock = self.tmp / "Package.resolved"
        good = lock.read_text(encoding="utf-8")
        for old, new in (("https://github.com/apple/swift-asn1", "https://github.com/someone/swift-asn1"),
                         ("https://github.com/apple/swift-asn1", "https://github.com/apple/../someone/swift-asn1"),
                         ("https://github.com/apple/swift-asn1", "--upload-pack=x"),
                         ('"1.8.1"', '"main"'), ('"1.8.1"', '"1.8.1 x"'), ("298eca20", "298"),
                         ('"version" : "1.8.1"', '"branch" : "main"'), ("remoteSourceControl", "registry"),
                         ('"pins"', '"pin"')):
            with self.subTest(new=new):
                lock.write_text(good.replace(old, new), encoding="utf-8", newline="\n")
                self.assert_failed_step("swift", "swift: packages")
        self.assertEqual(self.container_runs(), [])

    def link(self, name: str, target: pathlib.Path) -> None:
        """A link to a folder. On Windows a junction, which needs no special right."""
        if os.name == "nt":
            import _winapi
            _winapi.CreateJunction(str(target), str(self.tmp / name))
        else:
            (self.tmp / name).symlink_to(target, target_is_directory=True)

    def test_a_build_folder_that_is_a_link_is_refused_before_any_container(self):
        self.make_passing_repo()
        elsewhere = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, elsewhere, ignore_errors=True)
        self.link(".build", elsewhere)
        self.addCleanup(os.rmdir if os.name == "nt" else os.unlink, self.tmp / ".build")
        self.assert_failed_step("swift", "swift: build folder")
        self.assertEqual(self.container_runs(), [])
        self.assertEqual(list(elsewhere.iterdir()), [])

    def test_a_link_left_where_the_packages_go_is_not_followed(self):
        # Code in the closed container can write to .build, and the fetch mounts a folder in it.
        self.make_passing_repo()
        elsewhere = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, elsewhere, ignore_errors=True)
        # Named after the pins, as if they were fetched.
        planted = self.git("hash-object", "Package.resolved")
        (elsewhere / planted).mkdir()
        (self.tmp / ".build").mkdir()
        self.link(".build/packages", elsewhere)
        self.assertEqual(self.run_check("swift")[0], 0)
        self.assertEqual([p.name for p in elsewhere.iterdir()], [planted])
        self.assertIn(" --network bridge ", self.container_runs()[0])
        self.assertFalse(os.path.samefile(self.tmp / ".build" / "packages", elsewhere))

    def test_a_tag_that_moved_to_another_commit_is_refused(self):
        self.make_passing_repo()
        self.assertEqual(self.run_check("swift")[0], 0)
        args = (self.bin / "fetch.bin").read_text(encoding="utf-8").split("\0")
        script = args[args.index("-euc") + 1]
        # A repository of its own in place of GitHub's, and an empty folder in place of the container's.
        source = self.tmp / "some-package.git"
        subprocess.run(["git", "init", "-q", str(source)], check=True, env=self.env)
        git = ["git", "-C", str(source), "-c", "user.name=t", "-c", "user.email=t@example.invalid",
               "-c", "commit.gpgsign=false", "-c", "tag.gpgsign=false"]
        subprocess.run([*git, "commit", "-q", "--allow-empty", "-m", "a"], check=True, env=self.env)
        subprocess.run([*git, "tag", "1.0.0"], check=True, env=self.env)
        commit = subprocess.run([*git, "rev-parse", "HEAD"], check=True, env=self.env, capture_output=True,
                                text=True).stdout.strip()
        for pinned, code in ((commit, 0), ("0" * 40, 1)):
            with self.subTest(pinned=pinned):
                packages = pathlib.Path(tempfile.mkdtemp())
                self.addCleanup(shutil.rmtree, packages, ignore_errors=True)
                done = subprocess.run([self.bash, "-euc", script, "sh", source.as_uri(), "1.0.0", pinned],
                                      cwd=packages, env=self.env, capture_output=True, text=True)
                self.assertEqual(done.returncode, code, done.stdout + done.stderr)
                self.assertTrue((packages / "some-package.git" / "HEAD").is_file())
        self.assertIn("isn't the pinned commit", done.stdout)

    def test_each_failing_swift_step_fails_the_swift_and_full_stages(self):
        self.make_passing_repo()
        for command, step in (("format", "swift: format"), ("build", "swift: build"), ("test", "swift: tests")):
            self.set_docker(failing=command)
            for stage in ("swift", "full"):
                with self.subTest(command=command, stage=stage):
                    self.assert_failed_step(stage, step)

    def test_a_missing_swift_image_is_fetched_once_and_nothing_runs_without_it(self):
        self.make_passing_repo()
        self.set_docker(failing="inspect")
        self.assertEqual(self.run_check("swift")[0], 0)
        self.assertEqual(len([c for c in self.docker_calls() if c.startswith("pull ")]), 1)
        (self.bin / "docker.txt").unlink()
        # Fails for `image inspect` and for `pull`.
        stub = self.bin / "docker"
        stub.write_text('#!/usr/bin/env bash\necho "$*" >> "${0%/*}/docker.txt"\n[ "$1" = version ]\n',
                        encoding="utf-8", newline="\n")
        self.assert_failed_step("swift", "swift: image")
        self.assertEqual(self.container_runs(), [])

    def test_a_second_file_that_imports_the_crypto_library_fails_the_public_and_swift_stages(self):
        self.make_passing_repo()
        # The stub sees the files it is given.
        self.write("Package@swift-6.3.swift", "")
        self.write("package@SWIFT-6.swift", "")
        self.write("scripts/guards/check_crypto_import.py",
                   "import sys\nsys.exit(sorted(sys.argv[1:]) == ['Package.swift', 'Package@swift-6.3.swift',\n"
                   "    'package@SWIFT-6.swift', 'swift/Sources/Umbrapen/A.swift'])\n")
        for stage in ("public", "swift", "full"):
            with self.subTest(stage=stage):
                self.assert_failed_step(stage, "swift: one file imports the crypto library")

    def test_without_docker_the_swift_stage_fails_and_says_that_nothing_ran(self):
        self.make_passing_repo()
        self.set_docker(failing="version")
        code, out = self.run_check("swift")
        self.assertEqual(code, 1, out)
        self.assertIn("Docker didn't answer", out)
        self.assertIn("NOT CHECKED", out.rstrip().splitlines()[-1])
        self.assertNotIn("PASSED", out)
        self.assertEqual(len(self.docker_calls()), 1)

    def test_a_full_run_without_docker_is_not_recorded_and_its_verdict_says_so(self):
        self.make_passing_repo()
        self.set_docker(failing="version")
        code, out = self.run_check("full")
        self.assertEqual(code, 0, out)
        self.assertIn("skip  swift", out)
        last = out.rstrip().splitlines()[-1]
        self.assertIn("NOT RECORDED", last)
        self.assertIn("swift was skipped: Docker didn't answer", last)
        self.assertNotIn("PASSED", out)
        self.assertEqual(self.records(), [])

    def test_only_the_swift_and_full_stages_need_docker(self):
        self.make_passing_repo()
        for stage in ("public", "agent", "web", "site", "fast"):
            self.assertEqual(self.run_check(stage)[0], 0)
        self.assertEqual(self.docker_calls(), [])

    # A full check runs two sides at once: agent, web and site; and the script tests, then swift.

    def first_in(self, stub: str, line: str) -> None:
        """Makes a stub do this before anything else it does."""
        path = self.bin / stub
        path.write_text(path.read_text(encoding="utf-8").replace("\n", f"\n{line}\n", 1), encoding="utf-8",
                        newline="\n")

    def assert_full_fails(self, *reasons: str) -> str:
        """Not recorded, not even when the same tree passed before, and the last lines say why."""
        record = self.tmp / ".git" / "check-full" / self.git("write-tree")
        record.parent.mkdir(exist_ok=True)
        record.write_text("check full: PASSED\n", encoding="utf-8")
        code, out = self.run_check("full")
        self.assertEqual(code, 1, out)
        lines = out.rstrip().splitlines()
        self.assertEqual(lines[-1], "check full: FAILED", out)
        self.assertEqual(sorted(line for line in lines if line.startswith("failed: ")),
                         sorted(f"failed: {reason}" for reason in reasons), out)
        self.assertEqual(self.records(), [])
        return out

    def test_the_two_sides_run_beside_each_other(self):
        self.make_passing_repo()
        # The first script test waits for the agent's side, which one after another would come later.
        log = (self.bin / "dotnet.txt").as_posix()
        self.write("scripts/tests/test_guards.py",
                   f"import os, time\nend = time.monotonic() + 30\nwhile not os.path.exists('{log}'):\n"
                   "    assert time.monotonic() < end\n    time.sleep(0.05)\n")
        self.git("add", "-A")
        code, out = self.run_check("full")
        self.assertEqual(code, 0, out)
        self.assertEqual(self.records(), [self.git("write-tree")])

    def test_a_failure_on_either_side_or_on_both_fails_the_full_check_and_is_named_at_the_end(self):
        self.make_passing_repo()
        self.set_dotnet(failing="test")
        of_the_agent = ("agent: tests", *(f"agent: a release's tests, {name}" for name in self.OF_A_RELEASE))
        self.assert_full_fails(*of_the_agent)
        self.set_docker(failing="test")
        self.assert_full_fails(*of_the_agent, "swift: tests")
        self.set_dotnet()
        self.assert_full_fails("swift: tests")

    def test_a_side_that_is_killed_fails_the_full_check_and_the_other_one_ends(self):
        # A side is a process group of its own, so its stub can kill all of it and nothing else.
        self.make_passing_repo()
        self.first_in("dotnet", '[ "$1" != format ] || kill -KILL 0')
        out = self.assert_full_fails("the agent, web and site side ended early (code 137), in: agent: format")
        self.assertIn("ok    swift: tests", out)
        self.assertNotIn("exec", self.subcommands())
        self.set_dotnet()
        self.first_in("docker", '[[ " $* " != *" build "* ]] || kill -KILL 0')
        (self.bin / "dotnet.txt").unlink()
        out = self.assert_full_fails("the scripts and swift side ended early (code 137), in: swift: build")
        self.assertIn("ok    site: build", out)
        self.assertNotIn("exec", self.subcommands())

    def test_a_side_that_stops_quietly_or_says_nothing_fails_the_full_check(self):
        script = (ROOT / "scripts" / "check.sh").read_text(encoding="utf-8")
        for side, function in (("agent, web and site", "pc_side"), ("scripts and swift", "scripts_and_swift_side")):
            with self.subTest(side):
                self.make_passing_repo()
                self.assertEqual(script.count(f"\n{function}() {{\n"), 1)
                self.write("scripts/check.sh", script.replace(f"\n{function}() {{\n", f"\n{function}() {{\n  exit 0\n"))
                self.git("add", "-A")
                self.assert_full_fails(f"the {side} side ended early (code 0), in: no step")

    def test_the_core_meets_the_agent_only_after_both_sides(self):
        self.make_passing_repo()
        self.first_in("docker", '[[ " $* " != *" test "* ]] || { sleep 2; echo "|swift-tested" >> "${0%/*}/dotnet.txt"; }')
        self.first_in("pnpm", 'sleep 0.3; echo "|site-done" >> "${0%/*}/dotnet.txt"')
        self.assertEqual(self.run_check("full")[0], 0)
        calls = self.subcommands()
        self.assertIn("swift-tested", calls)
        self.assertEqual((calls[-3:], calls.count("exec")), (["exec", "build", "exec"], 2))

    def test_no_test_of_the_agent_runs_in_a_full_check_when_one_names_the_capture(self):
        self.make_passing_repo()
        self.write("scripts/guards/check_capture.py", "raise SystemExit(1)\n")
        self.git("add", "-A")
        self.assert_full_fails("agent: no screen capture in tests")
        self.assertEqual(self.dotnet_calls(), [])

    def test_the_sides_are_shown_one_after_the_other_with_the_seconds_of_each_step(self):
        self.make_passing_repo()
        self.first_in("pnpm", "sleep 0.3")
        out = self.run_check("full")[1]
        steps = re.findall(r"^ok    (.+) \(\d+ s\)$", out, re.MULTILINE)
        self.assertEqual(len(steps), len(re.findall(r"^ok ", out, re.MULTILINE)), out)
        first = steps.index("site/publish: frozen install")
        self.assertEqual({name.split(":")[0] for name in steps[:first + 1]}, {"agent", "web", "site", "site/publish"})
        self.assertEqual(steps[first + 1], "guard tests")
        self.assertLess(steps.index("swift: tests"), steps.index("swift: the core against the agent"))

    def stop_during(self, signal: str, stub: str, command: str, seconds: int = 20) -> tuple[str, bool]:
        """Sends the signal to a full check while the stub runs this command. Gives the output, and whether the stub was
        still there afterwards."""
        self.first_in(stub, f'[[ " $* " != *" {command} "* ]] || {{ echo "$*" > "${{0%/*}}/during"; echo $$ > "${{0%/*}}/busy"; sleep {seconds}; }}')
        done = subprocess.run(
            [self.bash, "-c",
             'set -m\n'  # Otherwise bash starts it deaf to INT.
             'bash scripts/check.sh full & check=$!\n'
             'exec 2>/dev/null\n'  # For this shell only: on Linux it would say "[1]+ Exit 143" between the last two lines.
             'for _ in {1..600}; do [ ! -s "$1" ] || break; sleep 0.1; done\n'
             f'kill -{signal} "$check"; wait "$check"; echo "code $?"\n'
             'if kill -0 "$(cat "$1")" 2>/dev/null; then echo "still there"; fi',
             "bash", (self.bin / "busy").as_posix()],
            cwd=self.tmp, env=self.env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        return done.stdout, "still there" in done.stdout

    def test_a_stopped_check_takes_its_programs_and_containers_along(self):
        self.make_passing_repo()
        out, is_left = self.stop_during("TERM", "docker", "build")
        self.assertIn("check full: FAILED (it ended early)\ncode 143\n", out)
        self.assertFalse(is_left)
        self.assertEqual(self.records(), [])
        # The container of that build by its name, and no other.
        removed = [c for c in self.docker_calls() if c.startswith("rm ")]
        name = re.search(r" --name (umbrapen-check-[0-9a-f]{32}) ", (self.bin / "during").read_text(encoding="utf-8"))
        self.assertEqual(removed, [f"rm --force {name[1]}"])

        (self.bin / "busy").unlink()
        self.set_docker()
        out, is_left = self.stop_during("TERM", "dotnet", "build")
        self.assertIn("check full: FAILED (it ended early)\ncode 143\n", out)
        self.assertFalse(is_left)

    def test_ctrl_c_and_a_closed_terminal_stop_a_check_too(self):
        for signal, code in (("INT", 130), ("HUP", 129)):
            with self.subTest(signal):
                self.make_passing_repo()
                out, is_left = self.stop_during(signal, "dotnet", "build")
                self.assertIn(f"check full: FAILED (it ended early)\ncode {code}\n", out)
                self.assertFalse(is_left)
                self.assertEqual(self.records(), [])

    def test_a_clean_up_that_fails_changes_neither_the_exit_code_nor_the_last_line(self):
        self.make_passing_repo()
        # It removes the folder, so that the test leaves none behind, and then says that it couldn't.
        # An exported function, because Git Bash puts its own programs before the stubs.
        log = self.bin / "rm.txt"
        self.env["BASH_FUNC_rm%%"] = (
            f'() {{ command rm "$@"; [ "${{FUNCNAME[1]-}}" != clean_up ] || {{ echo "rm: busy" | tee -a "{log.as_posix()}" >&2; return 1; }}; }}')
        code, out = self.run_check("full")
        self.assertEqual((code, out.rstrip().splitlines()[-1]), (0, "check full: PASSED"), out)
        self.assertEqual(self.records(), [self.git("write-tree")])
        out = self.stop_during("TERM", "dotnet", "build")[0]
        self.assertIn("check full: FAILED (it ended early)\ncode 143\n", out)
        self.assertEqual(log.read_text(encoding="utf-8"), "rm: busy\n" * 2)

    def test_a_failed_or_stopped_check_removes_a_record_that_another_run_wrote_meanwhile(self):
        self.make_passing_repo()
        record = self.tmp / ".git" / "check-full" / self.git("write-tree")
        write = f'mkdir -p "{record.parent.as_posix()}"; echo "check full: PASSED" | tee "{record.as_posix()}" > "${{0%/*}}/wrote"'
        self.set_gitleaks(1)
        self.first_in("gitleaks", write)
        code, out = self.run_check("full")
        self.assertEqual((code, out.rstrip().splitlines()[-1]), (1, "check full: FAILED"), out)
        self.assertTrue((self.bin / "wrote").exists())
        self.assertEqual(self.records(), [])

        (self.bin / "wrote").unlink()
        self.first_in("dotnet", write)
        self.assertIn("code 143\n", self.stop_during("TERM", "dotnet", "build")[0])
        self.assertTrue((self.bin / "wrote").exists())
        self.assertEqual(self.records(), [])

    def test_after_the_main_script_is_killed_outright_a_side_starts_nothing_more(self):
        self.make_passing_repo()
        self.stop_during("KILL", "dotnet", "format", seconds=3)  # Returns when nobody can write its output any more.
        self.assertEqual(self.subcommands(), ["restore", "format"])
        self.assertEqual(self.records(), [])


class SendBranch(unittest.TestCase):
    """Runs a copy of send-branch.sh whose project is a scratch repository. Nothing leaves this PC."""

    PROJECT = "https://github.com/Sour-Dev-Home/umbrapen.git"

    def setUp(self) -> None:
        self.bash = find_bash()
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(remove_folder, self.tmp)
        self.env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
        self.env |= {"GIT_CONFIG_GLOBAL": os.devnull, "GIT_CONFIG_NOSYSTEM": "1"}
        for who in ("AUTHOR", "COMMITTER"):
            self.env |= {f"GIT_{who}_NAME": "Test", f"GIT_{who}_EMAIL": "test@example.invalid"}
        self.remote = (self.tmp / "remote.git").as_posix()
        self.work = self.tmp / "work"
        self.git("init", "-q", "--bare", self.remote, folder=self.tmp)
        self.git("init", "-q", "-b", "feat/new-thing", str(self.work), folder=self.tmp)
        self.git("remote", "add", "origin", self.remote)
        script = (ROOT / "scripts" / "dev" / "send-branch.sh").read_text(encoding="utf-8")
        self.assertEqual(script.count(self.PROJECT), 1)
        self.script = self.work / "send-branch.sh"
        self.script.write_text(script.replace(self.PROJECT, self.remote), encoding="utf-8", newline="\n")
        self.git("add", "-A")
        self.commit("one")

    def git(self, *args: str, folder: pathlib.Path | None = None) -> str:
        return subprocess.run(["git", *args], cwd=folder or self.work, env=self.env,
                              capture_output=True, text=True, check=True).stdout.strip()

    def commit(self, name: str, checked: bool = True) -> str:
        self.git("commit", "-q", "--allow-empty", "-m", name)
        if checked:
            self.record("check full: PASSED\n")
        return self.git("rev-parse", "HEAD")

    def record(self, text: str) -> None:
        folder = self.work / ".git" / "check-full"
        folder.mkdir(exist_ok=True)
        (folder / self.git("rev-parse", "HEAD^{tree}")).write_text(text, encoding="utf-8", newline="\n")

    def push(self, *args: str) -> tuple[int, str]:
        done = subprocess.run([self.bash, "send-branch.sh", *args], cwd=self.work, env=self.env,
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        return done.returncode, done.stdout

    def on_remote(self) -> dict[str, str]:
        # From outside the repository, whose settings may redirect the address.
        lines = self.git("ls-remote", self.remote, folder=self.tmp).splitlines()
        return {name: commit for commit, name in (line.split("\t") for line in lines) if name != "HEAD"}

    def assert_refused(self, reason: str, *args: str) -> None:
        code, out = self.push(*args)
        self.assertEqual((code, self.on_remote()), (1, {}), out)
        self.assertIn(reason, out)

    def test_it_pushes_the_current_branch_alone(self):
        commit = self.git("rev-parse", "HEAD")
        self.git("tag", "-a", "v1", "-m", "v1")
        self.git("branch", "feat/other")
        self.git("config", "push.followTags", "true")
        self.git("config", "remote.origin.push", "+refs/heads/*:refs/heads/*")
        code, out = self.push()
        self.assertEqual((code, self.on_remote()), (0, {"refs/heads/feat/new-thing": commit}), out)

    def test_it_refuses_every_argument(self):
        for arg in ("--force", "-uf", "feat/new-thing", ""):
            with self.subTest(arg=arg):
                self.assert_refused("no arguments", arg)

    def test_it_refuses_other_branches_and_none(self):
        for name in ("main", "worktree-agent-1", "feature/x", "docs/x/y", "fix/-f", "chore/X"):
            with self.subTest(name=name):
                self.git("symbolic-ref", "HEAD", f"refs/heads/{name}")
                self.git("update-ref", f"refs/heads/{name}", self.git("rev-parse", "feat/new-thing"))
                self.assert_refused("isn't a feature branch")
        self.git("checkout", "-q", "--detach", "feat/new-thing")
        self.assert_refused("no branch")

    def test_it_refuses_a_tree_without_a_passed_full_check(self):
        for text in (None, "", "check full: FAILED\n", "not check full: PASSED\n"):
            with self.subTest(text=text):
                (self.work / "file.txt").write_text(f"{text}", encoding="utf-8")
                self.git("add", "-A")
                self.commit("two", checked=False)
                if text is not None:
                    self.record(text)
                self.assert_refused("no passed full check")

    def test_it_refuses_another_remote(self):
        self.git("remote", "set-url", "--push", "origin", (self.tmp / "elsewhere.git").as_posix())
        self.assert_refused("origin isn't this project")
        self.git("remote", "set-url", "--push", "origin", self.remote)
        self.git("remote", "set-url", "--add", "--push", "origin", (self.tmp / "elsewhere.git").as_posix())
        self.assert_refused("origin isn't this project")

    def test_it_refuses_settings_that_redirect_the_address(self):
        elsewhere = (self.tmp / "elsewhere.git").as_posix()
        self.git("remote", "set-url", "--push", "origin", self.remote)
        for key, value in ((f"remote.{self.remote}.url", elsewhere),
                           (f"url.{elsewhere}.pushInsteadOf", self.remote)):
            with self.subTest(key=key):
                self.git("config", key, value)
                self.assert_refused("can redirect")
                self.git("config", "--unset", key)

    def test_a_replaced_commit_doesnt_borrow_another_ones_check(self):
        checked = self.git("rev-parse", "HEAD")
        (self.work / "file.txt").write_text("unchecked", encoding="utf-8")
        self.git("add", "-A")
        self.git("replace", self.commit("two", checked=False), checked)
        self.assert_refused("no passed full check")

    def test_it_never_overwrites_what_the_remote_has(self):
        self.assertEqual(self.push()[0], 0)
        before = self.on_remote()
        self.git("commit", "-q", "--amend", "--allow-empty", "-m", "another one")
        self.assertNotEqual(self.push()[0], 0)
        self.assertEqual(self.on_remote(), before)


class Fuzzer(unittest.TestCase):
    """scripts/fuzz.sh with a stub docker, and what its container runs with a stub fuzzer: when does a run pass?"""

    FOR_THE_IMAGE = ("agent/.editorconfig", "agent/global.json", "agent/nuget.config", "agent/Directory.Build.props",
                     "agent/src/Core/a.cs", "agent/src/Session/a.cs", "agent/tests/Fuzz/Dockerfile",
                     "agent/tests/Session.Tests/Rough/RoughAgent.cs",
                     "agent/tests/Session.Tests/Sessions/CountingKeyboard.cs",
                     "agent/tests/Session.Tests/Sessions/TestClient.cs", "docs/protocol/vectors/a.json")
    NOT_FOR_IT = ("LOCAL.md", ".build/debug", "agent/src/Core/bin/a.dll", "agent/src/Session/obj/a.json",
                  "agent/src/App/a.cs", "agent/tests/Session.Tests/a.cs", "docs/LOCAL.md")

    def setUp(self) -> None:
        self.bash = find_bash()
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(remove_folder, self.tmp)
        self.env = dict(os.environ)

    def stub(self, name: str, lines: str) -> None:
        path = self.tmp / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(f"#!/usr/bin/env bash\n{lines}\n", encoding="utf-8", newline="\n")
        path.chmod(0o755)

    def run_script(self, script: str, *args: str, folder: str = ".") -> tuple[int, str]:
        done = subprocess.run([self.bash, (self.tmp / script).as_posix(), *args], cwd=self.tmp / folder, env=self.env,
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        return done.returncode, done.stdout

    def judge(self, before: int = 10, first: int = 29, last: int = 39, own: int = 9, code: int = 0,
              app_code: int = 0) -> tuple[int, str]:
        """One run of the target `message` in its own output folder, as in the container."""
        remove_folder(self.tmp)
        self.stub("run.sh", "")
        shutil.copy(ROOT / "agent" / "tests" / "Fuzz" / "run.sh", self.tmp / "run.sh")
        (self.tmp / "seeds" / "message").mkdir(parents=True)
        (self.tmp / "seeds" / "message" / "one").write_bytes(b"1")
        (self.tmp / "out").mkdir()
        self.stub("app/Umbrapen.Fuzz", f"echo {before}; exit {app_code}")
        self.stub("libfuzzer-dotnet",
                  f"echo '#7\tINITED cov: 9 ft: {first} corp: 1/1b exec/s: 0 rss: 30Mb'\n"
                  f"echo '#99\tNEW    cov: 9 ft: 999 corp: 2/2b lim: 4 exec/s: 0 rss: 30Mb L: 1/1 MS: 1 CopyPart-'\n"
                  f"echo '#100\tDONE   cov: {own} ft: {last} corp: 2/2b lim: 4 exec/s: 0 rss: 30Mb'\n"
                  f"echo 'stat::number_of_executed_units: 100'\nexit {code}")
        return self.run_script("run.sh", "fuzz", "message", "5", folder="out")

    def test_a_run_that_found_nothing_and_reached_more_passes_with_its_figures(self):
        code, out = self.judge()
        self.assertEqual(code, 0, out)
        self.assertIn("message: 100 runs in 5 s, edges 10 to 10, features 20 to 30", out)

    def test_a_run_that_proves_nothing_fails(self):
        for reason, how in (("a finding", {"code": 77}), ("nothing was instrumented", {"before": 0}),
                            ("the coverage didn't grow", {"last": 29}),
                            # One more place of the driver itself, none of ours.
                            ("the coverage didn't grow", {"last": 30, "own": 10}), ("a starting input fails", {"app_code": 134})):
            with self.subTest(reason=reason):
                code, out = self.judge(**how)
                self.assertEqual(code, 1, out)
                self.assertIn(reason, out)

    def make_project(self, failing: str = "nothing") -> None:
        """A stub docker writes the image's id, logs its calls and what the build gets, and fails when a call holds
        `failing`."""
        (self.tmp / "scripts").mkdir()
        shutil.copy(ROOT / "scripts" / "fuzz.sh", self.tmp / "scripts" / "fuzz.sh")
        for path in (*self.FOR_THE_IMAGE, *self.NOT_FOR_IT):
            (self.tmp / path).parent.mkdir(parents=True, exist_ok=True)
            (self.tmp / path).write_text("x", encoding="utf-8")
        self.stub("bin/docker", 'line="$*"; echo "$line" >> "${0%/*}/docker.txt"\n'
                                '[ "$1" != build ] || tar --list > "${0%/*}/files.txt"\n'
                                'while [ "$1" = build ] && [ $# -gt 1 ]; do\n'
                                '  [ "$2" != --iidfile ] || echo sha256:abc > "$3"; shift; set -- build "${@:2}"\n'
                                'done\n'
                                f'[[ " $line " != *" {failing} "* ]]')
        self.env["PATH"] = str(self.tmp / "bin") + os.pathsep + self.env["PATH"]

    def docker_calls(self) -> list[str]:
        log = self.tmp / "bin" / "docker.txt"
        return log.read_text(encoding="utf-8").splitlines() if log.is_file() else []

    def test_docker_gets_the_listed_files_and_no_other(self):
        self.make_project()
        code, out = self.run_script("scripts/fuzz.sh", "message")
        self.assertEqual(code, 0, out)
        names = (self.tmp / "bin" / "files.txt").read_text(encoding="utf-8").splitlines()
        self.assertEqual(sorted(name for name in names if not name.endswith("/")), sorted(self.FOR_THE_IMAGE))

    def test_every_target_runs_in_a_closed_container(self):
        self.make_project()
        code, out = self.run_script("scripts/fuzz.sh", "--seconds", "7")
        self.assertEqual(code, 0, out)
        runs = [call for call in self.docker_calls() if call.startswith("run ")]
        self.assertEqual([re.search(r"run\.sh fuzz (\w+) 7$", run)[1] for run in runs],
                         ["message", "envelope", "picture", "handshake", "pairing", "session", "tiles"])
        for run in runs:
            for part in ("--rm", "--pull never", "--network none", "--read-only", "--memory 2g", "--memory-swap 2g",
                         "--cpus 2", "--cap-drop ALL", "--security-opt no-new-privileges", "sha256:abc"):
                self.assertIn(f" {part} ", run)
            self.assertRegex(run, r" --user [1-9]\d*:\d+ ")
            mounts = re.findall(r" -v (\S+)", run)
            self.assertEqual(len(mounts), 1)
            self.assertRegex(mounts[0], r"/\.build/fuzz/[0-9-]+/\w+:/out$")

    def test_a_release_runs_the_same_targets(self):
        self.make_project()
        code, out = self.run_script("scripts/fuzz.sh", "--release")
        self.assertEqual(code, 0, out)
        runs = [call for call in self.docker_calls() if call.startswith("run ")]
        self.assertEqual([re.search(r"run\.sh fuzz (\w+) ", run)[1] for run in runs],
                         ["message", "envelope", "picture", "handshake", "pairing", "session", "tiles"])

    def test_one_failing_target_fails_the_run_and_the_others_still_run(self):
        self.make_project(failing="fuzz envelope 60")
        code, out = self.run_script("scripts/fuzz.sh")
        self.assertEqual(code, 1, out)
        self.assertIn("fuzz: FAILED", out)
        self.assertEqual(sum(call.startswith("run ") for call in self.docker_calls()), 7)

    def test_after_a_failed_build_nothing_runs(self):
        self.make_project(failing="umbrapen-fuzz")
        self.assertNotEqual(self.run_script("scripts/fuzz.sh")[0], 0)
        self.assertFalse([call for call in self.docker_calls() if call.startswith("run ")])

    def test_a_wrong_argument_builds_nothing(self):
        self.make_project()
        for args in (("everything",), ("--seconds", "0"), ("--seconds",), ("--replay", "message"),
                     ("--reduce", "message", "missing"), ("--fast",)):
            with self.subTest(args=args):
                self.assertEqual(self.run_script("scripts/fuzz.sh", *args)[0], 2)
        self.assertEqual(self.docker_calls(), [])


class AttackTest(unittest.TestCase):
    """The options of scripts/dev/attack-test.sh, with a stub docker that logs its calls and has no image. So nothing
    is ever built or started."""

    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(remove_folder, self.tmp)
        (self.tmp / "scripts/dev").mkdir(parents=True)
        (self.tmp / "bin").mkdir()
        self.script = self.tmp / "scripts/dev/attack-test.sh"
        shutil.copy(ROOT / "scripts/dev/attack-test.sh", self.script)
        docker = self.tmp / "bin/docker"
        docker.write_text('#!/usr/bin/env bash\necho "$*" >> "${0%/*}/docker.txt"\nexit 1\n', encoding="utf-8", newline="\n")
        docker.chmod(0o755)

    def run_with(self, *args: str) -> tuple[int, bool]:
        """The exit code, and whether it got as far as Docker."""
        log = self.tmp / "bin/docker.txt"
        log.unlink(missing_ok=True)
        env = dict(os.environ, PATH=str(self.tmp / "bin") + os.pathsep + os.environ["PATH"])
        done = subprocess.run([find_bash(), self.script.as_posix(), *args], cwd=self.tmp, env=env,
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        return done.returncode, log.is_file()

    def test_only_a_known_break_is_taken(self):
        for name in ("../elsewhere", "", "no-reset no-look-needed", "no-rese", "*"):
            with self.subTest(name=name):
                self.assertEqual(self.run_with("--break", name), (2, False))
        self.assertEqual(self.run_with("--break", "no-reset", "--break", "unknown"), (2, False))
        self.assertEqual(self.run_with("--break", "no-reset", "--break", "no-look-needed"), (1, True))

    def test_the_script_knows_every_break_of_the_program(self):
        source = (ROOT / "agent/tests/Attack/Break.cs").read_text(encoding="utf-8")
        names = re.findall(r'new\(\s*"([a-z-]+)"', source)
        script = self.script.read_text(encoding="utf-8")
        listed = [re.search(rf"^{name}=\(([^)]+)\)", script, re.M) for name in ("all_breaks", "mirror_breaks")]
        self.assertGreater(len(names), 1)
        self.assertEqual(all(listed) and sorted(" ".join(one[1] for one in listed).split()), sorted(names))
        # Those run with the rows about /mirror alone, which nothing else can miss.
        self.assertEqual(listed[1][1].split(), [name for name in names if name.startswith("mirror-")])

    def test_the_rows_about_mirror_can_run_alone_with_each_kind_of_round(self):
        for options in ([], ["--no-floods"], ["--short"], ["--breaks"], ["--break", "mirror-no-key"]):
            with self.subTest(options=options):
                self.assertEqual(self.run_with("--only-mirror", *options), (1, True))
        self.assertEqual(self.run_with("--only-mirrors"), (2, False))


def run_in_parallel() -> int:
    """Each test of a command waits on its own bash processes in its own folder, so four run at once. The others
    redirect stdout, which threads share, so they run one by one first."""
    # Every test in this file is collected, so a new class can't be left out by mistake.
    classes = unittest.defaultTestLoader.loadTestsFromModule(sys.modules[__name__])
    tests = [test for one_class in classes for test in one_class]
    commands = (CheckCommand, SendBranch, Fuzzer, AttackTest)
    alone = [test for test in tests if not isinstance(test, commands)]
    parallel = [test for test in tests if isinstance(test, commands)]

    def run(test: unittest.TestCase) -> unittest.TestResult:
        result = unittest.TestResult()
        test.run(result)
        return result

    results = [run(test) for test in alone]
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        results += pool.map(run, parallel)
    for result in results:
        for test, trace in result.failures + result.errors:
            print(f"FAIL: {test}\n{trace}")
        for test, reason in result.skipped:
            print(f"skipped: {test} ({reason})")
    ran = sum(result.testsRun for result in results)
    ok = ran > 0 and all(result.wasSuccessful() for result in results)
    print(f"Ran {ran} tests: {'OK' if ok else 'FAILED'}")
    return 0 if ok else 1


if __name__ == "__main__":
    if len(sys.argv) > 1:
        unittest.main()  # named tests or options: the standard runner
    sys.exit(run_in_parallel())
