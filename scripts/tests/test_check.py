"""Tests for scripts/check.sh and scripts/guards/check_sources.py.
Run from the repo root: python scripts/tests/test_check.py"""

from __future__ import annotations

import contextlib
import io
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "guards"))
import check_sources  # noqa: E402

GOOD = "- URL: https://example.invalid/page\n- Read: 2026-12-21\n- Licence: MIT\n- Commit: n/a\n\nText.\n"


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


class SourceHeaders(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)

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


class CheckCommand(unittest.TestCase):
    """Runs a copy of check.sh in a scratch repository, isolated from the caller's GIT_* variables."""

    def setUp(self) -> None:
        self.bash = find_bash()
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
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

    def make_passing_repo(self) -> None:
        """Stub steps that all pass, the hooks, and a stub gitleaks outside the repository; everything staged."""
        for name in ("tests/test_guards", "tests/test_check", "guards/check_sources", "guards/check_private",
                     "guards/check_files"):
            self.write(f"scripts/{name}.py", "")
        self.write("docs/raw-sources/a.md", GOOD)
        for hook in ("pre-commit", "commit-msg"):
            self.write(f".git/hooks/{hook}", "")
        self.bin = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.bin, ignore_errors=True)
        self.set_gitleaks(0)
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


if __name__ == "__main__":
    unittest.main()
