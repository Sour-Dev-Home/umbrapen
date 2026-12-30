"""Tests for scripts/guards. Run from the repo root: python scripts/tests/test_guards.py"""

from __future__ import annotations

import base64
import contextlib
import hashlib
import io
import json
import os
import pathlib
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import time
import unittest
import warnings
import zipfile
import zlib
from unittest import mock

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "guards"))
import building_pc  # noqa: E402
import check_capture  # noqa: E402
import check_crypto_import  # noqa: E402
import check_files  # noqa: E402
import check_instructions  # noqa: E402
import check_ports  # noqa: E402
import check_private  # noqa: E402
import check_release  # noqa: E402
import check_self_contained  # noqa: E402
import nuget_packages  # noqa: E402

# Invented values only: never real personal data in tests.
FAKE_NAME = "zebulon quixfeather"
FAKE_EMAIL = r"zq\.example@example\.invalid"


def make_worktree(tmp: pathlib.Path) -> pathlib.Path:
    """A scratch repo with one commit and a linked worktree, isolated from any GIT_* variables of the caller."""
    if shutil.which("git") is None:
        raise unittest.SkipTest("git not installed")
    env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
    repo = tmp / "repo"
    repo.mkdir()
    git = ["git", "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false"]
    subprocess.run(git + ["init", "-q", str(repo)], check=True, env=env)
    (repo / "a.md").write_text("a\n", encoding="utf-8")
    subprocess.run(git + ["-C", str(repo), "add", "a.md"], check=True, env=env)
    subprocess.run(git + ["-C", str(repo), "commit", "-qm", "a"], check=True, env=env)
    wt = tmp / "wt"
    subprocess.run(git + ["-C", str(repo), "worktree", "add", "-q", str(wt)], check=True, env=env)
    return wt


class CaptureCase(unittest.TestCase):
    """The guard that keeps the calls that read the screen out of the tests, on made-up files."""

    NAMES = ("DuplicatedMonitor", "DuplicateOutput", "AcquireNextFrame")

    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)

    def run_on(self, content: bytes, name: str = "Tests.cs") -> tuple[int, str]:
        path = self.tmp / name
        path.write_bytes(content)
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = check_capture.main([str(path)])
        return code, out.getvalue()

    def test_a_test_with_a_fake_passes(self):
        self.assertEqual(self.run_on(b"new ScreenCapture(agreed, _ => new FakeDesktop(64, 48));\n"), (0, ""))

    def test_each_name_fails_and_is_told_with_its_line(self):
        for name in self.NAMES:
            with self.subTest(name):
                code, out = self.run_on(f"// one\nnew ScreenCapture(agreed, {name}.Open);\n".encode())
                self.assertEqual(code, 1)
                self.assertIn(f"Tests.cs:2: {name}", out)

    def test_the_other_ways_to_the_screen_fail_too(self):
        for text in ("g.CopyFromScreen(0, 0, 0, 0, size)", "BitBlt(to, 0, 0)", "PrintWindow(window, to, 0)",
                     "new GraphicsCaptureItem()", "app.StartAgent()", "using var agent = new Agent(options);",
                     # The wiring takes what opens the monitor, so the real one has to be named.
                     "AgentWiring.OfferTheScreen(answer, server, DuplicatedMonitor.Open, view, place, post, window);",
                     # The whole program without its name after "new".
                     "using Agent agent = new(options);", "Agent? agent = new (options);",
                     "private readonly Agent _agent = new(options);", "Agent Make() => new(options);",
                     "Activator.CreateInstance<Agent>()", "Activator.CreateInstance(typeof(Agent), options)"):
            with self.subTest(text):
                self.assertEqual(self.run_on(text.encode())[0], 1)

    def test_a_word_about_the_agent_passes(self):
        self.assertEqual(self.run_on(b"Assert.False(model.HasAgent); // a new agent\n"), (0, ""))

    def test_the_agent_on_one_line_and_something_new_on_the_next_pass(self):
        self.assertEqual(check_capture.names_in("/// What Agent does.\npublic Wiring Make() => new(1);\n"), [])

    def test_a_longer_name_or_other_letters_fail_too(self):
        for text in ("IDXGIOutput5::DuplicateOutput1", "acquirenextframe"):
            with self.subTest(text):
                self.assertEqual(self.run_on(text.encode())[0], 1)

    def test_a_file_in_utf_16_fails_too(self):
        for encoding in ("utf-16", "utf-16-be"):
            with self.subTest(encoding):
                self.assertEqual(self.run_on("DuplicateOutput".encode(encoding))[0], 1)

    def test_a_file_named_after_one_fails(self):
        self.assertEqual(self.run_on(b"", "DuplicatedMonitorTests.cs")[0], 1)

    def test_a_link_fails_and_a_deleted_file_does_not(self):
        with mock.patch.object(pathlib.Path, "is_symlink", return_value=True):
            self.assertEqual(self.run_on(b"")[0], 1)
        self.assertEqual(check_capture.main([str(self.tmp / "gone.cs")]), 0)

    def test_the_names_are_those_of_the_real_calls(self):
        # The control: a renamed class would leave the guard looking for nothing.
        source = ROOT / "agent" / "src" / "Platform" / "Capture" / "DuplicatedMonitor.cs"
        with contextlib.redirect_stdout(io.StringIO()) as out:
            self.assertEqual(check_capture.main([str(source)]), 1)
        for name in self.NAMES:
            self.assertRegex(out.getvalue(), rf"\.cs:\d+: {name}")

    def test_the_capture_calls_the_card_only_where_the_tests_see_the_thread(self):
        # The fake notes the thread of each call that goes through IDesktopFrames. One made on its device goes unseen, so
        # the device may only create textures there, which any thread may do.
        source = ROOT / "agent" / "src" / "Platform" / "Capture" / "ScreenCapture.cs"
        code = re.sub(r"//.*", "", source.read_text(encoding="utf-8"))
        calls = re.findall(r"\bDevice\b\s*(\??\.\s*\w+)?", code)
        self.assertEqual(calls, [".CreateReadable", ".CreateOnCard"])


class PortCase(unittest.TestCase):
    """The guard that lets one file open a port, on made-up files and on that one."""

    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)

    def run_on(self, content: bytes, name: str = "One.cs") -> tuple[int, str]:
        path = self.tmp / name
        path.write_bytes(content)
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = check_ports.main([str(path)])
        return code, out.getvalue()

    def test_every_way_to_open_a_port_fails_and_is_told_with_its_line(self):
        for name, text in (
                ("Socket(", "var one = new Socket(family, kind, protocol);"), ("Socket(", "new System.Net.Sockets.Socket (h)"),
                (".Bind(", "one.Bind(endPoint);"), ("TcpListener", "new TcpListener(address, 1)"),
                ("HttpListener", "HttpListener one = new();"), ("UdpClient", "new UdpClient(1)"),
                ("QuicListener", "await QuicListener.ListenAsync(options)"), ("KestrelServer(", "new KestrelServer(a, b, c)"),
                ("UseKestrel", "builder.UseKestrel();"), ("WebApplication", "WebApplication.CreateBuilder()"),
                ("WebApplication", "new WebApplicationBuilder()"),
                ("SocketTransportFactory", "new SocketTransportFactory(a, b)"),
                ("ConfigureWebHost", "host.ConfigureWebHostDefaults(web => { });"),
                ("WebHost", "WebHost.CreateDefaultBuilder(args)"),
                ("CreateDefaultBoundListenSocket", "SocketTransportOptions.CreateDefaultBoundListenSocket(endPoint)"),
                ("ListeningSocket.Open", "using var port = ListeningSocket.Open(endPoint);"),
                ("NamedPipeServerStream", 'new NamedPipeServerStream("umbrapen")'),
                ("NamedPipeServerStream", "NamedPipeServerStreamAcl.Create(name)"),
                ("SocketType", "Socket one = new(family, SocketType.Dgram, protocol);"),
                ("ws2_32", '[LibraryImport("WS2_32.dll")]'),
                ("loopbackForTests: true", "new SenderCheck(own, subnet, pc, loopbackForTests: true)")):
            with self.subTest(text):
                code, out = self.run_on(f"// one\n{text}\n".encode())
                self.assertEqual(code, 1)
                self.assertIn(f"One.cs:2: {name} ", out)

    def test_other_sockets_and_a_file_in_another_folder_with_the_right_name(self):
        self.assertEqual(self.run_on(b"new MirrorSocket(a); new ClientWebSocket(); TryOpenSocket(b); // a socket (one)\n"),
                         (0, ""))
        self.assertEqual(self.run_on(b"new Socket(a)", "ListeningSocket.cs")[0], 1)
        self.assertEqual(self.run_on(b"ListeningSocket.Open(a)", "PenListener.cs")[0], 1)

    def test_a_file_in_utf_16_fails_too(self):
        self.assertEqual(self.run_on("new UdpClient(1)".encode("utf-16"))[0], 1)

    def test_the_one_place_is_found_and_is_the_only_one(self):
        # The control: without what is allowed, the guard finds our own port and the server behind it.
        files = {name: names for name, names in check_ports.ALLOWED.items()}
        self.assertEqual({pathlib.Path(name).name for name in files}, {"ListeningSocket.cs", "PenListener.cs"})
        with contextlib.chdir(ROOT):
            for file, names in files.items():
                with mock.patch.object(check_ports, "ALLOWED", {}), contextlib.redirect_stdout(io.StringIO()) as out:
                    self.assertEqual(check_ports.main([file]), 1)
                for name in names:
                    self.assertIn(f": {name} can open a port", out.getvalue())
            # Tracked and new files, as check.sh lists them. A walk could meet a folder that a build beside it removes.
            sources = subprocess.run(
                ["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--deduplicate", "--", "agent/src"],
                capture_output=True, encoding="utf-8", check=True).stdout.split("\0")
            self.assertLessEqual(set(files), set(sources))
            with contextlib.redirect_stdout(io.StringIO()) as out:
                self.assertEqual(check_ports.main([s for s in sources if s]), 0, out.getvalue())


class CryptoImportCase(unittest.TestCase):
    """The guard that keeps the crypto library in one Swift file, on made-up files."""

    ALLOWED = check_crypto_import.CRYPTO_FILE

    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        # The guard asks git, which must not look at the caller's repository.
        env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
        patched = mock.patch.dict(os.environ, env, clear=True)
        patched.start()
        self.addCleanup(patched.stop)
        subprocess.run(["git", "init", "-q", str(self.tmp)], check=True)

    def test_a_manifest_for_one_swift_version_is_refused(self):
        # SwiftPM would take it in place of Package.swift.
        for name in ("Package@swift-6.swift", "Package@swift-6.3.swift", "package@Swift-6.3.3.swift"):
            with self.subTest(name):
                code, out = self.with_other("import PackageDescription\n", name)
                self.assertEqual(code, 1)
                self.assertIn(f"{name}: SwiftPM would take it in place of Package.swift", out)

    def test_a_link_of_any_name_fails_also_when_only_git_knows_that_it_is_one(self):
        # Git on Windows writes a link as a small text file.
        for name in ("swift/Sources/Umbrapen/More", "swift/Sources/Umbrapen/More.swift"):
            with self.subTest(name):
                self.run_on({self.ALLOWED: "import Crypto\n", name: "../elsewhere"})
                git = ["git", "-C", str(self.tmp)]
                blob = subprocess.run([*git, "hash-object", "-w", name], check=True, capture_output=True,
                                      text=True).stdout.strip()
                subprocess.run([*git, "update-index", "--add", "--cacheinfo", f"120000,{blob},{name}"], check=True)
                with contextlib.chdir(self.tmp), contextlib.redirect_stdout(io.StringIO()) as out:
                    self.assertEqual(check_crypto_import.main([self.ALLOWED, name]), 1)
                self.assertIn(f"{name}: must be a file, not a link", out.getvalue())

    def test_without_an_answer_from_git_the_guard_fails(self):
        self.run_on({self.ALLOWED: "import Crypto\n"})
        shutil.rmtree(self.tmp / ".git", ignore_errors=True)
        with mock.patch.dict(os.environ, {"GIT_DIR": str(self.tmp / "none")}):
            self.assertEqual(self.run_on({self.ALLOWED: "import Crypto\n"})[0], 1)

    def run_on(self, files: dict[str, str]) -> tuple[int, str]:
        for name, text in files.items():
            path = self.tmp / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8", newline="\n")
        with contextlib.chdir(self.tmp), contextlib.redirect_stdout(io.StringIO()) as out:
            code = check_crypto_import.main(list(files))
        return code, out.getvalue()

    def with_other(self, text: str, name: str = "swift/Sources/Umbrapen/Other.swift") -> tuple[int, str]:
        return self.run_on({self.ALLOWED: "private import Crypto\n", name: text})

    def test_the_one_file_and_files_without_an_import_pass(self):
        self.assertEqual(self.with_other("/// Crypto is elsewhere.\nlet important = 1\nlet imports = 2\n"), (0, ""))
        self.assertEqual(self.with_other("import Foundation\nimport Testing\n@testable import Umbrapen\n",
                                         "swift/Tests/UmbrapenTests/A.swift"), (0, ""))

    def test_every_way_to_import_it_elsewhere_fails_and_is_told_with_its_line(self):
        for text in ("import Crypto", "import CryptoKit", "private import Crypto", "@preconcurrency import Crypto",
                     "@_exported import Crypto", "import struct Crypto.SHA256", "import `Crypto`", "import\n  Crypto",
                     "let a = 1; import Crypto", "import /* here */ Crypto", "import // here\nCrypto",
                     "#if canImport(CryptoKit)\nimport CryptoKit\n#endif"):
            with self.subTest(text):
                code, out = self.with_other(f"// one\n{text}\n")
                self.assertEqual(code, 1)
                self.assertRegex(out, r"Other\.swift:[23]: imports Crypto")

    def test_other_crypto_libraries_and_modules_fail_too(self):
        for module in ("_CryptoExtras", "CryptoExtras", "CCryptoBoringSSL", "CommonCrypto", "Security", "Foundation"):
            with self.subTest(module):
                self.assertEqual(self.with_other(f"import {module}\n")[0], 1)
        self.assertEqual(self.with_other("import Crypto\n", "swift/Tests/UmbrapenTests/A.swift")[0], 1)
        self.assertEqual(self.with_other("import Crypto\n", "Package.swift")[0], 1)

    def test_without_the_import_in_its_file_the_guard_fails(self):
        self.assertEqual(self.run_on({self.ALLOWED: "let a = 1\n"})[0], 1)
        self.assertEqual(self.run_on({"swift/Sources/Umbrapen/Other.swift": ""})[0], 1)

    def test_a_link_fails_and_a_deleted_file_does_not(self):
        self.run_on({self.ALLOWED: "import Crypto\n"})
        with contextlib.chdir(self.tmp), contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(check_crypto_import.main([self.ALLOWED, "swift/Sources/Gone.swift"]), 0)
            with mock.patch.object(pathlib.Path, "is_symlink", autospec=True,
                                   side_effect=lambda path: path.name == "More"):
                self.assertEqual(check_crypto_import.main([self.ALLOWED, "swift/Sources/Umbrapen/More"]), 1)


class PackageCase(unittest.TestCase):
    """What the iPad app gets from Package.swift: the library alone, never the program that stands in for a client."""

    def test_the_app_is_offered_the_library_alone(self):
        manifest = re.sub(r"\s+", " ", (ROOT / "Package.swift").read_text(encoding="utf-8"))
        self.assertIn('products: [.library(name: "Umbrapen", targets: ["Umbrapen"])],', manifest)
        library = re.search(r'\.target\( name: "Umbrapen",(.*?)swiftSettings', manifest)[1]
        self.assertIn('path: "swift/Sources/Umbrapen"', library)
        self.assertNotIn("CoreClient", library)
        # The control: the program is there, beside the tests.
        self.assertIn('.executableTarget( name: "CoreClient", dependencies: ["Umbrapen"],'
                      ' path: "swift/Tests/CoreClient",', manifest)


class ReleaseCase(unittest.TestCase):
    """The release guard on made-up build folders."""

    # Invented, as everything here is.
    REPOSITORY = r"C:\quix\feather"
    ACCOUNT = "zebulonq"
    PROFILE = r"C:\Users\zebulonq"
    PC = "QUIXPC-77"
    NAME_IN_OTHERS = "a file of others holds a name of the building PC"
    MICROSOFT = rb"C:\a\_work\1\s\artifacts\apphost.pdb" + b"\0"

    def setUp(self) -> None:
        tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, tmp, ignore_errors=True)
        self.debug, self.release = tmp / "Debug" / "net", tmp / "Release" / "net"
        for folder in (self.debug, self.release):
            folder.mkdir(parents=True)
            for dll in ("Umbrapen.Core.dll", "Umbrapen.Session.dll",
                        *(dll for dll, _ in check_release.REQUIRED.values())):
                (folder / dll).write_bytes(b"MZ nothing of note" + self.required_in(dll))
            (folder / "Umbrapen.exe").write_bytes(b"MZ\0" + self.MICROSOFT)
        path = b"\0" + self.REPOSITORY.encode() + rb"\Umbrapen.pdb" + b"\0"
        for dll in self.debug.glob("*.dll"):
            dll.write_bytes(dll.read_bytes() + path)
            # As in a clone without a remote: no path in it.
            dll.with_suffix(".pdb").write_bytes(b"BSJB nothing of note")
        words = "".join(check_release.WORDS.values()).encode("utf-16-le")
        (self.debug / "Umbrapen.Network.dll").write_bytes(
            b"".join(check_release.MARKS.values()) + words + self.required_in("Umbrapen.Network.dll") + path)
        for name, allowed in check_release.ONLY_IN.values():
            for dll in allowed:
                self.add(dll, name.encode())
                self.add(dll, name.encode(), folder=self.debug)
        # What a self-contained release holds of others.
        (self.release / "coreclr.dll").write_bytes(b"MZ\0" + self.MICROSOFT)
        (self.release / "cs").mkdir()
        (self.release / "cs" / "Made.resources.dll").write_bytes(b"MZ nothing of note")
        (self.release / "Umbrapen.deps.json").write_text("{}", encoding="utf-8")
        (self.debug / "Umbrapen.deps.json").write_text("{}", encoding="utf-8")
        self.apphost = tmp / "apphost.exe"
        self.apphost.write_bytes(b"MZ of the SDK\0" + self.MICROSOFT)

    @staticmethod
    def required_in(dll: str) -> bytes:
        return b"".join(b"\0" + mark for place, mark in check_release.REQUIRED.values() if place == dll)

    def values(self, **changed: str) -> dict[str, set[str]]:
        real = {"repository": self.REPOSITORY, "profile": self.PROFILE, "account": self.ACCOUNT, "pc": self.PC}
        real |= changed
        return {building_pc.REPOSITORY: {real["repository"]}, building_pc.PROFILE: {real["profile"]},
                building_pc.ACCOUNT: {real["account"]}, building_pc.PC: {real["pc"]}}

    def check(self, **changed: str) -> list[str]:
        search = building_pc.Search(self.values(**changed))
        return check_release.check(self.debug, self.release, search, [self.apphost])

    def run_main(self, *argv: str) -> tuple[int, str]:
        out, err = io.StringIO(), io.StringIO()
        with (contextlib.redirect_stdout(out), contextlib.redirect_stderr(err),
              mock.patch.object(building_pc, "values", lambda root: self.values()),
              mock.patch.object(check_release, "sdk_apphosts", lambda: [self.apphost])):
            code = check_release.main(list(argv) or [str(self.debug), str(self.release)])
        return code, out.getvalue() + err.getvalue()

    def assert_nothing_told(self, text: str) -> None:
        for value in ("quix", "feather", "zebulon", "_work", str(self.debug.parents[1])):
            self.assertNotIn(value.lower(), text.lower())

    def test_a_release_without_mirroring_passes(self):
        # Also the clone without a remote: no .pdb of the Debug build holds a path here.
        self.assertEqual(self.check(), [])
        self.assertEqual(self.run_main(), (0, ""))

    def test_a_debug_build_without_a_pdb_fails_the_control(self):
        (self.debug / "Umbrapen.Core.pdb").unlink()
        self.assertEqual(self.check(), ["the Debug build has no .pdb for Umbrapen.Core.dll"])

    def test_any_pdb_in_the_release_is_found(self):
        for name, content in (("Umbrapen.pdb", b"BSJB"), ("Other.PDB", b"x"), ("cs/Other.pdb", b"x"),
                              ("Other.txt", b"BSJB hidden"), ("Other.dll", b"Microsoft C/C++ MSF 7.00\r\n")):
            with self.subTest(name):
                (self.release / name).write_bytes(content)
                self.assertIn(f"the release holds a .pdb: {name}", self.check())
                (self.release / name).unlink()

    def embedded_pdb(self, content: bytes) -> bytes:
        packer = zlib.compressobj(wbits=-15)
        packed = packer.compress(content) + packer.flush()
        return b"MZ\0MPDB" + len(content).to_bytes(4, "little") + packed

    def test_a_pdb_packed_into_a_dll_is_found_or_searched(self):
        clean, telling = b"BSJB" + b"\0" * 50, b"BSJB" + self.PROFILE.encode() + b"\\x"
        (self.release / "Other.dll").write_bytes(self.embedded_pdb(clean))
        self.assertEqual(self.check(), [])
        (self.release / "Other.dll").write_bytes(self.embedded_pdb(telling))
        self.assertEqual(self.check(), [self.NAME_IN_OTHERS])
        # The mark alone, as in .NET's own reader of such files.
        (self.release / "Other.dll").write_bytes(b"MZ\0MPDB\0\0\0\0 nothing packed")
        self.assertEqual(self.check(), [])
        # One with a long table before its first byte, as a big one has, and the same one cut short.
        mixed = b"".join(bytes([n % 251]) * (1 + n * n % 7) for n in range(4000))
        whole = self.embedded_pdb(telling + mixed)
        (self.release / "Other.dll").write_bytes(whole)
        self.assertEqual(self.check(), [self.NAME_IN_OTHERS])
        (self.release / "Other.dll").write_bytes(whole[:-200])
        self.assertEqual(self.check(), ["the guard can't read the .pdb packed into Other.dll"])
        (self.release / "Other.dll").unlink()
        (self.release / "Umbrapen.Core.dll").write_bytes(self.embedded_pdb(clean))
        self.assertEqual(self.check(), ["the release holds a .pdb: packed into Umbrapen.Core.dll"])

    def test_a_short_match_in_a_runtime_file_is_no_finding(self):
        for text in ("F:\\12", "F:\\12\\x", "D:\\a\\libsodium\\made.pdb"):
            for coding in ("utf-8", "utf-16-le"):
                with self.subTest(text, coding=coding):
                    (self.release / "coreclr.dll").write_bytes(b"MZ\0" + text.encode(coding) + b"\0\0")
                    self.assertEqual(self.check(), [])

    def test_a_real_value_in_a_file_of_others_is_found_and_not_told(self):
        cases = {
            "the profile folder": [r"C:\Users\zebulonq\made.c", "c:/USERS/ZebulonQ/made.c", r"C:\\Users\\zebulonq\\m",
                                   "/c/Users/zebulonq", "file:///C:/Users/zebulonq/x", r"xC:\Users\zebulonqmore"],
            "the repository folder": [r"C:\quix\feather\obj", "C:/QUIX/feather", r"C:\\quix\\feather"],
            "the account name": ["zebulonq", "by ZEBULONQ.", "myzebulonqfolder"],
            "the PC's name": ["quixpc-77", r"\\QUIXPC-77\c$"],
        }
        for kind, texts in cases.items():
            for text in texts:
                for coding in ("utf-8", "utf-16-le"):
                    for name in ("coreclr.dll", "cs/Made.resources.dll", "Umbrapen.Core.dll"):
                        with self.subTest(text, coding=coding, name=name):
                            kept = (self.release / name).read_bytes()
                            (self.release / name).write_bytes(b"MZ\0" + text.encode(coding) + b"\0\0")
                            code, out = self.run_main()
                            (self.release / name).write_bytes(kept)
                            self.assertEqual(code, 1)
                            told = f"{name} holds {kind} of the building PC"
                            if kind != "the repository folder" and not name.startswith("Umbrapen"):
                                told = self.NAME_IN_OTHERS
                                self.assertEqual(out, told + "\n")
                            self.assertIn(told + "\n", out)
                            self.assert_nothing_told(out)

    def test_names_in_files_of_others_are_one_line_without_a_file(self):
        # Which files of .NET hold a word, and how many, would tell the word.
        # So would the profile folder alone, which a search with a short account name finds without the name.
        for name, text in (("coreclr.dll", self.ACCOUNT), ("More.dll", self.ACCOUNT),
                           ("cs/Made.resources.dll", self.PC), ("Folder.dll", r"D:\made\home\x")):
            (self.release / name).write_bytes(b"MZ\0" + text.encode())
        (self.release / "Clean.dll").write_bytes(b"MZ nothing of note")
        search = building_pc.Search(self.values(profile=r"D:\made\home"))
        self.assertEqual(check_release.check(self.debug, self.release, search, [self.apphost]), [self.NAME_IN_OTHERS])
        # What the docstring names for finding them on one's own PC.
        self.assertEqual(check_release.files_with_a_name(self.release, search),
                         ["Folder.dll", "More.dll", "coreclr.dll", "cs/Made.resources.dll"])

    def test_finding_the_files_with_a_name_needs_a_search_that_can_be_trusted(self):
        with self.assertRaisesRegex(ValueError, "the account name of this PC is unknown"):
            check_release.files_with_a_name(self.release, building_pc.Search({**self.values(),
                                                                              building_pc.ACCOUNT: set()}))

    def test_our_own_fixed_file_names_are_always_shown(self):
        # They are the same on every PC, so they tell nothing, also when the account is called "core".
        (self.release / "Umbrapen.Core.dll").unlink()
        self.assertEqual(self.check(account="core"), ["the release has no Umbrapen.Core.dll"])
        (self.release / "Umbrapen.Core.Score.zip").write_bytes(b"PK")
        self.assertIn("the guard can't read (a name that isn't shown): a compressed or unknown kind of file",
                      self.check(account="core"))

    def test_lines_with_a_hidden_name_come_last(self):
        # Between two files that are named, the line would tell where the hidden name is in the alphabet.
        for name in ("a.zip", "annas.zip", "b.zip"):
            (self.release / name).write_bytes(b"PK")
        self.assertEqual([line.split(":")[0] for line in self.check(account="anna")],
                         ["the guard can't read a.zip", "the guard can't read b.zip",
                          "the guard can't read (a name that isn't shown)"])

    def test_a_file_name_with_a_name_in_it_is_never_shown(self):
        # Also a name that is too short or too common to search for in a file.
        refused = "the guard can't read (a name that isn't shown): a compressed or unknown kind of file"
        for account, pc, names in (("zeb", "QUIXPC-77", ("zeb/zeb-notes.zip", "ZEBRA.zip")),
                                   ("anna", "QUIXPC-77", ("annas.zip", "anna1.dll")),
                                   ("zebulonq", "Desktop", ("my-desktop.zip",))):
            for name in names:
                with self.subTest(name):
                    (self.release / name).parent.mkdir(exist_ok=True)
                    (self.release / name).write_bytes(b"PK")
                    self.assertEqual(self.check(account=account, pc=pc), [refused])
                    (self.release / name).unlink()
        # As a web address writes it.
        (self.release / "Zo%C3%ABq.zip").write_bytes(b"PK")
        self.assertEqual(self.check(account="Zoëq"), [self.NAME_IN_OTHERS, refused])

    def test_letters_beyond_a_to_z_are_found_in_every_spelling(self):
        for text in (r"C:\Users\Zoë Quix\x", r"C:\Users\ZOË QUIX\x", r"C:\\Users\\Zo\u00eb Quix\\x",
                     "file:///C:/Users/Zo%C3%AB%20Quix/x"):
            for coding in ("utf-8", "utf-16-le"):
                with self.subTest(text, coding=coding):
                    (self.release / "coreclr.dll").write_bytes(b"MZ\0" + text.encode(coding))
                    self.assertEqual(self.check(profile=r"C:\Users\Zoë Quix", account="Zoë Quix"),
                                     [self.NAME_IN_OTHERS])
                    # Each value on its own: an account name of another PC leaves the folder alone to be found.
                    self.assertEqual(self.check(profile=r"C:\Users\Zoë Quix"), [self.NAME_IN_OTHERS])

    def test_a_short_or_everyday_name_is_searched_as_part_of_a_path(self):
        note = "the account name is short or an everyday word: searched only as part of a path"
        for account in ("a", "zeb", "user", "Admin", "Administrator"):
            with self.subTest(account):
                changed = {"account": account, "profile": "D:\\Users\\" + account}
                self.assertEqual(building_pc.Search(self.values(**changed)).notes, [note])
                text = f"a user, an administrator, zeb, C:\\Users\\{account}more, \\a\\ "
                (self.release / "coreclr.dll").write_bytes(b"MZ\0" + text.encode() + text.encode("utf-16-le"))
                self.assertEqual(self.check(**changed), [])
                for coding in ("utf-8", "utf-16-le"):
                    (self.release / "coreclr.dll").write_bytes(b"MZ\0" + f"E:\\users\\{account}\\x".encode(coding))
                    self.assertEqual(self.check(**changed), [self.NAME_IN_OTHERS])

    def test_a_short_or_everyday_pc_name_is_searched_as_a_share(self):
        note = "the PC's name is short or an everyday word: searched only as part of a path"
        for pc in ("pc", "Desktop"):
            with self.subTest(pc):
                self.assertEqual(building_pc.Search(self.values(pc=pc)).notes, [note])
                (self.release / "coreclr.dll").write_bytes(b"MZ\0" + f"a {pc} https://{pc}/made \\{pc}\\up".encode())
                self.assertEqual(self.check(pc=pc), [])
                for coding in ("utf-8", "utf-16-le"):
                    (self.release / "coreclr.dll").write_bytes(b"MZ\0\0" + f"\\\\{pc}\\made".encode(coding))
                    self.assertEqual(self.check(pc=pc), [self.NAME_IN_OTHERS])

    def test_a_name_of_middle_length_is_a_word_of_its_own(self):
        for coding in ("utf-8", "utf-16-le"):
            (self.release / "coreclr.dll").write_bytes(b"MZ\0" + "Hosanna annalen".encode(coding))
            self.assertEqual(self.check(account="anna"), [])
            (self.release / "coreclr.dll").write_bytes(b"MZ\0" + "by Anna_x".encode(coding))
            self.assertEqual(self.check(account="anna"), [self.NAME_IN_OTHERS])

    def test_a_note_is_printed_and_does_not_fail(self):
        with mock.patch.object(self, "ACCOUNT", "a"), mock.patch.object(self, "PROFILE", r"C:\Users\a"):
            code, out = self.run_main()
        self.assertEqual((code, out), (0, "note: the account name is short or an everyday word:"
                                          " searched only as part of a path\n"))

    def test_a_search_that_can_not_be_trusted_fails(self):
        short = building_pc.Search(self.values(repository="F:\\12")).problems
        self.assertEqual(short, ["the path of the repository folder is too short to search for:"
                                 " build in a folder with a longer one"])
        unknown = building_pc.Search({**self.values(), building_pc.ACCOUNT: set()}).problems
        self.assertEqual(unknown, ["the account name of this PC is unknown, so the release can't be searched for it"])
        with mock.patch.object(building_pc.Search, "kinds_in", lambda self, content: []):
            blind = building_pc.Search(self.values()).problems
        self.assertEqual(len(blind), 4)
        self.assertIn("the search misses the PC's name in a made-up text", blind)
        # And the guard hands them on.
        self.assertIn(short[0], self.check(repository="F:\\12"))

    def test_a_debug_build_of_another_folder_fails_the_control(self):
        self.assertEqual(self.check(repository=r"C:\quix\other"),
                         [f"the search misses the repository folder in {dll} of the Debug build" for dll in
                          ("Umbrapen.Core.dll", "Umbrapen.Network.dll", "Umbrapen.Platform.dll", "Umbrapen.Session.dll",
                           "Umbrapen.dll")])

    def test_the_values_of_this_pc_are_known(self):
        found = building_pc.values(ROOT)
        # assertTrue, so that a failure prints no value.
        self.assertTrue(all(found[kind] for kind in building_pc.KINDS))
        self.assertTrue(str(ROOT) in found[building_pc.REPOSITORY])

    def test_microsofts_path_is_allowed_in_the_program_alone(self):
        for name in ("Umbrapen.Core.dll", "cs/Umbrapen.exe"):
            with self.subTest(name):
                for folder in (self.debug, self.release):
                    (folder / name).parent.mkdir(exist_ok=True)
                kept = (self.release / name).read_bytes() if (self.release / name).exists() else None
                (self.release / name).write_bytes(b"MZ\0" + self.MICROSOFT)
                if kept is None:
                    (self.debug / name).write_bytes(b"MZ")
                self.assertEqual(self.check(), [f"the release holds a path of the building PC, in {name}"])
                if kept is not None:
                    (self.release / name).write_bytes(kept)

    def test_a_path_in_the_program_must_be_the_apphosts_own(self):
        finding = ["the release holds a path of the building PC, in Umbrapen.exe"]
        for coding in ("utf-8", "utf-16-le"):
            for text in (r"C:\a\_work\1\s\artifacts\other.pdb", r"C:\a\_work\1\s\artifacts\apphost.pdb;D:\made\up",
                         r"C:\a\_work\1\s\artifacts\apphost.pd", r"D:\made\up\x"):
                with self.subTest(text, coding=coding):
                    (self.release / "Umbrapen.exe").write_bytes(b"MZ\0" + self.MICROSOFT + text.encode(coding)
                                                                + b"\0\0")
                    self.assertEqual(self.check(), finding)
        # The same in UTF-16, when the apphost has its path that way.
        wide = self.MICROSOFT.decode().encode("utf-16-le")
        self.apphost.write_bytes(b"MZ\0\0" + self.MICROSOFT + wide)
        for content, problems in ((wide, []), (wide.replace(b"p\0h\0o\0s\0t", b"o\0t\0h\0e\0r"), finding)):
            (self.release / "Umbrapen.exe").write_bytes(b"MZ\0\0" + content)
            self.assertEqual(self.check(), problems)
        (self.release / "Umbrapen.exe").write_bytes(b"MZ\0" + self.MICROSOFT)
        self.apphost.write_bytes(b"MZ of another SDK")
        self.assertEqual(self.check(), finding)
        self.apphost.unlink()
        self.assertEqual(self.check(), finding + ["no apphost of the SDK found to compare Umbrapen.exe with"])

    def test_a_real_value_in_the_program_is_found_even_if_the_apphost_has_it(self):
        content = b"MZ\0" + self.PROFILE.encode() + b"\\x\0"
        (self.release / "Umbrapen.exe").write_bytes(content)
        self.apphost.write_bytes(content)
        self.assertIn("Umbrapen.exe holds the profile folder of the building PC", self.check())

    def test_the_sdks_apphost_is_looked_for_where_dotnet_is(self):
        dotnet = self.release.parents[1] / "dotnet"
        places = [dotnet / "sdk/10.0.1/AppHostTemplate/apphost.exe",
                  dotnet / "packs/Microsoft.NETCore.App.Host.win-x64/10.0.1/runtimes/win-x64/native/apphost.exe",
                  dotnet / "packages/microsoft.netcore.app.host.win-x64/10.0.1/runtimes/win-x64/native/apphost.exe"]
        for place in places:
            place.parent.mkdir(parents=True)
            place.write_bytes(b"MZ")
        with mock.patch.dict(os.environ, {"DOTNET_ROOT": str(dotnet), "NUGET_PACKAGES": str(dotnet / "packages")}):
            found = check_release.sdk_apphosts()
        self.assertTrue(set(places) <= set(found))

    def test_a_file_that_the_guard_can_not_read_fails(self):
        gzip = b"\x1f\x8b\x08\0made"
        for name, content in (("made.zip", b"PK\3\4"), ("made.dll", gzip), ("made.json", gzip), ("made.txt", b"a\0b"),
                              ("made.br", b"x"), ("made", b"x"), ("page/index.html", b"<p>"), ("made.dll", b"")):
            with self.subTest(name, content=content):
                (self.release / name).parent.mkdir(exist_ok=True)
                (self.release / name).write_bytes(content)
                self.assertEqual(self.check(), [f"the guard can't read {name}: a compressed or unknown kind of file"])
                (self.release / name).unlink()

    def test_a_program_with_files_packed_into_it_fails(self):
        for start, problems in ((bytes(8), []), (b"\1" + bytes(7), ["the guard can't read Umbrapen.exe:"
                                                                    " other files are packed into it"])):
            with self.subTest(start):
                (self.release / "Umbrapen.exe").write_bytes(b"MZ" + start + check_release.BUNDLE)
                self.assertEqual(self.check(), problems)

    def test_a_link_in_the_release_fails(self):
        for name, isdir in (("made.dll", False), ("made", True)):
            with self.subTest(name):
                try:
                    (self.release / name).symlink_to(self.debug if isdir else self.apphost, target_is_directory=isdir)
                except OSError:
                    self.skipTest("this account may not make links")
                self.assertEqual(self.check(), [f"the guard can't read {name}: a link to somewhere else"])
                (self.release / name).unlink()

    def test_a_junction_in_the_release_fails(self):
        if os.name != "nt":
            self.skipTest("junctions are of Windows")
        import _winapi
        _winapi.CreateJunction(str(self.debug), str(self.release / "made"))
        self.addCleanup(os.rmdir, self.release / "made")
        self.assertEqual(self.check(), ["the guard can't read made: a link to somewhere else"])

    def test_a_telling_file_name_is_found_and_not_told(self):
        (self.release / "zebulonq.dll").write_bytes(b"zip")
        code, out = self.run_main()
        self.assertEqual((code, out.splitlines()),
                         (1, [self.NAME_IN_OTHERS, "the guard can't read (a name that isn't shown):"
                              " a compressed or unknown kind of file"]))

    def test_a_release_that_passes_is_listed_as_it_was_read(self):
        wanted = self.debug.parents[1] / "list.json"
        argv = (str(self.debug), str(self.release), "--list", str(wanted))
        content = (self.release / "coreclr.dll").read_bytes()
        read_bytes, reads = pathlib.Path.read_bytes, []

        def changes_after_the_first_look(path: pathlib.Path) -> bytes:
            if path == self.release / "coreclr.dll":
                reads.append(path)
                return content if len(reads) == 1 else b"MZ changed"
            return read_bytes(path)

        with mock.patch.object(pathlib.Path, "read_bytes", changes_after_the_first_look):
            self.assertEqual(self.run_main(*argv), (0, ""))
        listed = json.loads(wanted.read_text("utf-8"))
        self.assertEqual(listed.keys(), {path.relative_to(self.release).as_posix()
                                         for path in self.release.rglob("*") if path.is_file()})
        self.assertEqual((listed["coreclr.dll"], len(reads)), (hashlib.sha256(content).hexdigest(), 1))
        # Never over an older one, and none for a release that fails.
        self.assertEqual(self.run_main(*argv), (1, "the guard stopped on an error: FileExistsError\n"))
        wanted.unlink()
        (self.release / "Made.pdb").write_bytes(b"x")
        self.assertEqual(self.run_main(*argv)[0], 1)
        self.assertFalse(wanted.exists())

    def test_an_error_tells_nothing(self):
        def refuse(*_: object) -> bytes:
            raise PermissionError(13, "refused", self.PROFILE)
        with mock.patch.object(pathlib.Path, "read_bytes", refuse):
            code, out = self.run_main()
        self.assertEqual((code, out), (1, "the guard stopped on an error: PermissionError\n"))
        code, out = self.run_main("one", "two", self.PROFILE)
        self.assertEqual((code, out), (1, "the guard stopped on an error: ValueError\n"))

    def test_an_empty_or_wrong_folder_fails(self):
        empty = self.release.parents[1] / "zebulonq" / "net"
        self.assertEqual(self.run_main(str(self.debug), str(empty)),
                         (1, "Release build: no Umbrapen.dll. Build the app first\n"))
        empty.mkdir(parents=True)
        for folders in ((self.debug, empty), (self.debug, self.debug), (self.release, self.release),
                        (self.release, self.debug)):
            code, out = self.run_main(*map(str, folders))
            self.assertEqual(code, 1)
            self.assert_nothing_told(out)

    def test_each_mark_in_the_release_is_named(self):
        for name, mark in check_release.MARKS.items():
            with self.subTest(name):
                (self.release / "Umbrapen.Network.dll").write_bytes(b"before" + mark + b"after")
                # A mark that ends like another, as a .NET name may be stored, names both.
                self.assertIn(f"the release holds {name}", self.check())

    def test_each_mirroring_type_that_does_not_belong_with_the_listener_is_found_there(self):
        for name in (b"MirrorTimings", b"MirrorStage", b"MirrorOption",
                     b"MadeUpPictures", b"MirrorQuestionPage", b"MirrorSign", b"AskToMirror",
                     b"EnableMirroring", b"OfferTheScreen", b"SignWindow", b"PenReach", b"ScreenPictures", b"ScreenCapture", b"DuplicatedMonitor", b"DuplicateOutput",
                     b"AcquireNextFrame", b"GraphicsDevice", b"PictureFacts", b"ChangedTiles",
                     b"PictureTiles", b"TileFigures", b"MirrorSkip", b"GetFrameDirtyRects", b"GetFrameMoveRects",
                     b"DesktopRect", b"DesktopMove"):
            with self.subTest(name):
                kept = (self.release / "Umbrapen.Network.dll").read_bytes()
                self.add("Umbrapen.Network.dll", name)
                self.assertNotEqual(self.check(), [])
                (self.release / "Umbrapen.Network.dll").write_bytes(kept)
                self.assertEqual(self.check(), [])

    # The parts of mirroring that a release holds (docs/release-listener-plan.md, steps 14 to 16).

    def test_the_pictures_path_and_its_connection_are_allowed_with_the_listener_alone(self):
        # The path as code uses it, and as a constant: a byte with the length, the text, and in code one byte more.
        for mark in (b"\x0f" + "/mirror".encode("utf-16-le") + b"\0", b"\x0e" + "/mirror".encode("utf-16-le"),
                     b"MirrorSocket"):
            with self.subTest(mark):
                self.belongs_only_in(mark, "Umbrapen.Network.dll")
        for mark in (b"MayMakePicture", b"PictureWriter"):
            with self.subTest(mark):
                self.belongs_only_in(mark, "Umbrapen.Network.dll", "Umbrapen.Session.dll")
        for mark in (b"IPictureSource", b"BackdropNeed"):
            with self.subTest(mark):
                self.belongs_only_in(mark, "Umbrapen.Network.dll", "Umbrapen.Session.dll", "Umbrapen.dll")

    def test_a_path_that_only_begins_or_ends_like_the_pictures_path_is_another_one(self):
        dll = "Umbrapen.Network.dll"
        whole, kept = b"\x0f" + "/mirror".encode("utf-16-le") + b"\0", (self.release / dll).read_bytes()
        self.assertIn(whole, kept)
        for text in ("/mirror2", "/mirrors", "/mirror/", "/mirrorsign", "/a/mirror"):
            other = bytes([2 * len(text) + 1]) + text.encode("utf-16-le") + b"\0"
            with self.subTest(text, beside=True):
                self.add(dll, other)
                self.assertEqual(self.check(), [f"the release holds more than the pictures' path in {dll}"])
            with self.subTest(text, beside=False):
                (self.release / dll).write_bytes(kept.replace(whole, other))
                self.assertIn("the release misses the pictures' path", self.check())
            (self.release / dll).write_bytes(kept)

    def add(self, dll: str, *marks: bytes, folder: pathlib.Path | None = None) -> None:
        path = (folder or self.release) / dll
        path.write_bytes(path.read_bytes() + b"\0" + b"\0".join(marks) + b"\0")

    def test_the_calls_that_capture_are_allowed_in_their_own_dll_and_in_no_other(self):
        for mark in (b"DuplicateOutput", b"AcquireNextFrame", b"GraphicsDevice",
                     b"D3D11CreateDevice", b"CreateDXGIFactory1", b"GetFrameDirtyRects", b"GetFrameMoveRects",
                     b"DesktopRect", b"DesktopMove",
                     "00cddea8-939b-4b83-a340-a685226666cc".encode("utf-16-le")):
            with self.subTest(mark):
                self.belongs_only_in(mark, "Umbrapen.Platform.dll")

    def belongs_only_in(self, mark: bytes, *allowed: str) -> None:
        for dll in allowed:
            self.add(dll, mark)
            self.assertEqual(self.check(), [])
        for dll in {"Umbrapen.dll", "Umbrapen.Core.dll", "Umbrapen.Network.dll", "Umbrapen.Session.dll",
                    "Umbrapen.Platform.dll", "Umbrapen.exe"} - set(allowed):
            kept = (self.release / dll).read_bytes()
            self.add(dll, mark)
            self.assertIn(f"in {dll}, where it doesn't belong", " ".join(self.check()))
            (self.release / dll).write_bytes(kept)

    def test_what_starts_mirroring_is_allowed_in_the_program_and_nowhere_else(self):
        for mark in (b"EnableMirroring", b"AskToMirror", b"AnswerMirroring", "EnableMirroring".encode("utf-16-le")):
            with self.subTest(mark):
                self.belongs_only_in(mark, "Umbrapen.Session.dll", "Umbrapen.dll")
        with self.subTest("the monitor"):
            self.belongs_only_in(b"DuplicatedMonitor", "Umbrapen.Platform.dll", "Umbrapen.dll")
        for mark in (b"OfferTheScreen", b"TurnOnMirroring", b"OffersMirroring", b"MirrorQuestionPage", b"MirrorSign",
                     b"SignWindow", b"SignFacts", b"SignPlace", b"SignFile", b"PenReach"):
            with self.subTest(mark):
                self.belongs_only_in(mark, "Umbrapen.dll")

    def test_three_texts_that_only_look_like_mirroring_are_let_through_and_nothing_near_them(self):
        # WPF's addresses of the two pages, and the name of a message.
        self.add("Umbrapen.dll", *(f"/Umbrapen;component/{page}.xaml".encode("utf-16-le")
                                   for page in ("mirrorquestionpage", "mirrorsign")))
        self.add("Umbrapen.Core.dll", "MirrorSignal".encode("utf-16-le"))
        self.assertEqual(self.check(), [])
        for dll, text in (("Umbrapen.dll", "/mirror"), ("Umbrapen.dll", "/mirrorsign.xaml"),
                          ("Umbrapen.dll", "/Umbrapen;component/mirror"), ("Umbrapen.Session.dll", "/mirror"),
                          ("Umbrapen.Core.dll", "MirrorSign"), ("Umbrapen.Core.dll", "MirrorSigns")):
            with self.subTest(dll, text=text):
                kept = (self.release / dll).read_bytes()
                self.add(dll, text.encode("utf-16-le"))
                self.assertNotEqual(self.check(), [])
                (self.release / dll).write_bytes(kept)

    def test_a_release_offers_mirroring_only_with_all_that_belongs_to_it(self):
        # The plan, part 4, check 9: the question, the sign, the look at it, the flag, the call that keeps windows out.
        for dll, mark in (("Umbrapen.dll", b"MirrorQuestionPage\0"), ("Umbrapen.dll", b"MirrorSign\0"),
                          ("Umbrapen.dll", b"SignWindow\0"), ("Umbrapen.dll", b"LeaveOutHeap\0"),
                          ("Umbrapen.dll", b"SetWindowDisplayAffinity\0"), ("Umbrapen.dll", b"EnableMirroring\0"),
                          ("Umbrapen.dll", "Show my screen on it".encode("utf-16-le")),
                          ("Umbrapen.dll", "Show my screen on the iPad".encode("utf-16-le"))):
            with self.subTest(dll, mark=mark):
                kept = (self.release / dll).read_bytes()
                (self.release / dll).write_bytes(kept.replace(mark, b""))
                self.assertEqual([p.startswith("the release misses ") for p in self.check()], [True])
                (self.release / dll).write_bytes(kept)

    def test_an_allowed_part_that_the_debug_build_lacks_fails_the_control(self):
        # In its own DLL, and for a call also where only a development build makes it.
        for dll, mark in (("Umbrapen.Platform.dll", b"DuplicateOutput"), ("Umbrapen.Session.dll", b"EnableMirroring"),
                          ("Umbrapen.dll", b"EnableMirroring"), ("Umbrapen.dll", b"DuplicatedMonitor")):
            with self.subTest(dll, mark=mark):
                kept = (self.debug / dll).read_bytes()
                (self.debug / dll).write_bytes(kept.replace(mark + b"\0", b"\0"))
                self.assertIn(f"in {dll} of the Debug build", " ".join(self.check()))
                (self.debug / dll).write_bytes(kept)

    # The development build has none of these, so this DLL is the control (the plan, part 4, check 10).
    OTHER_CAPTURES = (
        "CopyFromScreen", "BitBlt", "StretchBlt", "PlgBlt", "MaskBlt", "TransparentBlt", "AlphaBlend", "GetPixel",
        "PrintWindow", "GraphicsCapture", "DuplicateOutput1", "80a07424-ab52-42eb-833c-0c42fd282d98",
        "GetFrontBufferData", "DwmRegisterThumbnail", "MagInitialize", "GetDisplaySurfaceData", "D3DKMTOutputDupl",
        "Windows.Media.Capture", "RDPSRAPI", "DwmGetDxSharedSurface",
    )

    def test_a_dll_of_ours_with_another_name_is_found(self):
        # It would be searched as a file of others, which may hold all of this.
        def libraries(**kinds: str) -> str:
            return json.dumps({"libraries": {f"{name.replace('_', '.')}/1.0.0": {"type": kind}
                                             for name, kind in kinds.items()}})
        deps = self.release / "Umbrapen.deps.json"
        deps.write_text(libraries(Umbrapen="project", Umbrapen_Core="project", QRCoder="package"), encoding="utf-8")
        self.assertEqual(self.check(), [])
        deps.write_text(libraries(Umbrapen="project", Helper="project"), encoding="utf-8")
        self.assertEqual(self.check(), ["the release holds a project of ours that isn't named Umbrapen: Helper"])
        deps.unlink()
        self.assertNotEqual(self.check(), [])

    def test_each_other_way_to_capture_a_screen_is_found_in_every_dll(self):
        for way in self.OTHER_CAPTURES:
            # As the name of a method, as a text, and inside a longer name.
            for mark in (way.encode(), way.encode("utf-16-le"), way.upper().encode(), b"Gdi" + way.encode() + b"W"):
                for dll in ("Umbrapen.Platform.dll", "Umbrapen.dll", "Umbrapen.Session.dll"):
                    with self.subTest(mark, dll=dll):
                        kept = (self.release / dll).read_bytes()
                        self.add(dll, mark)
                        self.assertIn(f"the release holds another way to capture a screen, in {dll}: {way}", self.check())
                        (self.release / dll).write_bytes(kept)

    def test_no_test_may_name_a_way_that_the_release_guard_does_not_know(self):
        ours = {"DuplicatedMonitor", "DuplicateOutput", "AcquireNextFrame", "StartAgent", "new Agent("}
        self.assertLessEqual(set(check_capture.NAMES) - ours, set(check_release.OTHER_CAPTURES))

    def test_the_record_of_lost_strokes_in_the_release_is_found(self):
        for mark in (b"StrokeLine\0", b"StrokeLog\0", b"StrokeFile\0",
                     "--log-lost-strokes".encode("utf-16-le"), "umbrapen-lost-strokes.log".encode("utf-16-le")):
            with self.subTest(mark):
                (self.release / "Umbrapen.Core.dll").write_bytes(b"MZ\0" + mark)
                self.assertNotEqual(self.check(), [])

    def test_a_path_of_the_building_pc_in_the_release_is_found(self):
        paths = [
            r"D:\made up\obj\Release\Umbrapen.pdb", "D:/made/up", r"C:\x.pdb", "C:/x.cs",
            r"C:\\made\\up\\Umbrapen", '{"D:\\\\made\\\\*":1}', r"\\server\share\made\up.pdb",
            r"\\\\server\\share\\made", "E:\\папка\\файл.cs", r"E:\made\up\Some.cs",
        ]
        for path in paths:
            for coding in ("utf-8", "utf-16-le"):
                with self.subTest(path, coding=coding):
                    (self.release / "Umbrapen.Core.dll").write_bytes(b"MZ\0\0" +path.encode(coding) + b"\0\0")
                    self.assertEqual(self.check(),
                                     ["the release holds a path of the building PC, in Umbrapen.Core.dll"])

    def test_a_neutral_path_and_a_web_address_are_no_path_of_the_building_pc(self):
        texts = ["/_/src/Core/obj/Umbrapen.Core.pdb", "http://schemas.microsoft.com/winfx/2006/xaml",
                 "pack://application:,,,/Umbrapen;component/app.xaml", '{"https://made.example/a/b"}', r"\\?\a",
                 "U:\\44\\"]
        for text in texts:
            for coding in ("utf-8", "utf-16-le"):
                with self.subTest(text, coding=coding):
                    (self.release / "Umbrapen.Core.dll").write_bytes(b"MZ\0\0" +text.encode(coding) + b"\0\0")
                    self.assertEqual(self.check(), [])

    def test_a_path_in_our_own_json_is_found(self):
        (self.release / "Umbrapen.deps.json").write_bytes(b'{"D:\\\\made\\\\*":"https://made.example/*"}')
        self.assertEqual(self.check(), ["the release holds a path of the building PC, in Umbrapen.deps.json"])

    def test_a_release_without_a_file_of_the_debug_build_fails(self):
        for name in ("Umbrapen.Core.dll", "Umbrapen.exe"):
            with self.subTest(name):
                kept = (self.release / name).read_bytes()
                (self.release / name).unlink()
                self.assertEqual(self.check(), [f"the release has no {name}"])
                (self.release / name).write_bytes(kept)

    def test_a_release_file_that_the_debug_build_lacks_fails(self):
        (self.release / "Umbrapen.More.dll").write_bytes(b"MZ nothing of note")
        self.assertEqual(self.check(), ["the Debug build has no Umbrapen.More.dll"])

    def test_an_older_build_in_a_folder_of_the_release_is_explained(self):
        (self.release / "win-x64").mkdir()
        for name in ("Umbrapen.dll", "Umbrapen.Core.dll"):
            (self.release / "win-x64" / name).write_bytes(b"MZ nothing of note")
        self.assertEqual(self.check(), ["the release holds files of ours in win-x64/ that the Debug build has not."
                                        " If an older build left them, delete that folder and build again"])

    def test_an_older_build_in_a_folder_of_debug_is_no_control(self):
        # Today's Debug DLLs don't hold the mark any more, the older ones do. Also when both builds left such a folder.
        (self.debug / "win-x64").mkdir()
        old = self.debug / "win-x64" / "Umbrapen.Network.dll"
        now = self.debug / "Umbrapen.Network.dll"
        old.write_bytes(now.read_bytes())
        old.with_suffix(".pdb").write_bytes(b"BSJB")
        now.write_bytes(now.read_bytes().replace(b"MirrorTimings\0", b""))
        missed = "the search misses mirroring's times in the Debug build"
        self.assertEqual(self.check(), [missed, "the release misses files of ours in win-x64/ that the Debug build has."
                                                " If an older build left them, delete that folder and build again"])
        (self.release / "win-x64").mkdir()
        (self.release / "win-x64" / "Umbrapen.Network.dll").write_bytes(b"MZ nothing of note")
        self.assertEqual(self.check(), [missed])

    def test_each_debug_file_must_show_its_path(self):
        core = self.debug / "Umbrapen.Core.dll"
        core.write_bytes(core.read_bytes().replace(self.REPOSITORY.encode() + rb"\Umbrapen.pdb", b""))
        self.assertEqual(self.check(),
                         ["the search misses a path of the building PC in Umbrapen.Core.dll of the Debug build",
                          "the search misses the repository folder in Umbrapen.Core.dll of the Debug build"])

    def test_the_delay_table_in_the_release_is_found(self):
        for name in (b"DelayModel", b"DelayFiles", b"DelayNotes", b"DelayRow", b"DelayCells", b"DelayTable",
                     b"MeasurementsPage", b"DelayTimeColumn"):
            with self.subTest(name):
                (self.release / "Umbrapen.dll").write_bytes(
                    b"MZ" + self.required_in("Umbrapen.dll") + b"\0" + name + b"\0")
                self.assertNotEqual(self.check(), [])

    def test_the_web_address_and_words_of_the_page_in_the_release_are_found(self):
        core = self.release / "Umbrapen.Core.dll"
        core.write_bytes(b"MZ\0PairingLink\0")
        self.assertEqual(self.check(), ["the release holds the code as a web address"])
        # A page keeps its words as UTF-8, code as UTF-16.
        for text, name in (("its Camera app", "the Camera app named"), ("as Safari does", "Safari named"),
                           ("this test page", "the test page named")):
            for coding in ("utf-8", "utf-16-le"):
                with self.subTest(text=text, coding=coding):
                    core.write_bytes(b"MZ\0" + text.encode(coding))
                    self.assertEqual(self.check(), [f"the release holds {name}"])

    def test_a_release_must_hold_its_listener_and_its_code(self):
        # In the DLL where each belongs, and also when all the rest is there.
        for dll, mark in (("Umbrapen.Network.dll", b"PenListener\0"), ("Umbrapen.Network.dll", "/pen".encode("utf-16-le")),
                          ("Umbrapen.Network.dll", "/mirror".encode("utf-16-le")), ("Umbrapen.Network.dll", b"MirrorSocket\0"),
                          ("Umbrapen.dll", b"PenListener\0"), ("Umbrapen.dll", b"AppCode\0")):
            with self.subTest(dll=dll, mark=mark):
                kept = (self.release / dll).read_bytes()
                (self.release / dll).write_bytes(kept.replace(mark, b""))
                self.assertEqual([p.startswith("the release misses ") for p in self.check()], [True])
                (self.release / dll).write_bytes(kept)

    def test_a_release_without_what_it_must_hold_fails(self):
        for name, (dll, _) in check_release.REQUIRED.items():
            with self.subTest(name):
                kept = (self.release / dll).read_bytes()
                (self.release / dll).write_bytes(b"nothing of note")
                self.assertIn(f"the release misses {name}", self.check())
                (self.release / dll).write_bytes(kept)

    def test_a_search_that_misses_the_debug_build_fails(self):
        for dll in self.debug.glob("*.dll"):
            dll.write_bytes(b"nothing of note")
        found = self.check()
        files = len(list(self.debug.glob("*.dll")))
        # Each file misses two things: a path of any PC, and the repository's folder.
        self.assertEqual(len(found), len(check_release.MARKS) + len(check_release.WORDS)
                         + sum(len(allowed) for _, allowed in check_release.ONLY_IN.values())
                         + len(check_release.REQUIRED) + 2 * files)
        self.assertIn("the search misses a path of the building PC in Umbrapen.dll of the Debug build", found)

    def test_a_missing_build_fails(self):
        (self.release / "Umbrapen.dll").unlink()
        self.assertEqual(self.check(),
                         ["Release build: no Umbrapen.dll. Build the app first"])


def made_up_pe(imports: dict[str, int] | None = None, machine: int = 0x8664, managed: int | None = None,
               linker: tuple[int, int] = (14, 44), version: str = "",
               file_version: tuple[int, int] | None = None) -> bytes:
    """A small Windows program file: `imports` names each DLL and which list it's in (1, or 13 for one loaded later)."""
    body, start = bytearray(0x400), 0x200  # One section, whose place in the file is its place in memory.
    wide = machine == 0x8664
    struct.pack_into("<2s58xI", body, 0, b"MZ", 0x40)
    struct.pack_into("<4sHHIIIHH", body, 0x40, b"PE\0\0", machine, 1, 0, 0, 0, 240 if wide else 224, 0)
    struct.pack_into("<HBB", body, 0x58, 0x20B if wide else 0x10B, *linker)
    folders = 0x58 + (112 if wide else 96)

    def add(content: bytes) -> int:
        place = len(body)
        body.extend(content)
        return place

    names = {name: add(name.encode() + b"\0") for name in imports or {}}
    for index, form in ((1, "<12xII"), (13, "<4xI24x")):
        some = [names[name] for name, where in (imports or {}).items() if where == index]
        if some:
            table = b"".join(struct.pack(form, *(place, 1)[:form.count("I")]) for place in some)
            struct.pack_into("<I", body, folders + index * 8, add(table + bytes(32)))
    if managed is not None:
        struct.pack_into("<I", body, folders + 14 * 8, add(struct.pack("<16xI", managed)))
    if version:
        add("FileVersion\0\0".encode("utf-16-le") + version.encode("utf-16-le") + b"\0\0")
    if file_version:
        add(struct.pack("<IIHH", 0xFEEF04BD, 0x10000, file_version[1], file_version[0]))
    section = 0x58 + (240 if wide else 224)
    struct.pack_into("<8sIIII", body, section, b".made", len(body) - start, start, len(body) - start, start)
    return bytes(body)


class SelfContainedCase(unittest.TestCase):
    """The guard for the self-contained release on a made-up output, with one thing wrong each time."""

    NET, VERSION = "10.0.16", "1.2.3"
    SHARED = ("Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App", "Microsoft.AspNetCore.App")

    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.out = self.tmp / "out"
        self.out.mkdir()
        self.expected: dict[str, set[str]] = {}
        ours = made_up_pe({"mscoree.dll": 1}, 0x14C, managed=1, version=self.VERSION + ".0")
        for name in check_release.OUR_FILES:
            if name.endswith(".dll"):
                self.put(name, ours)
        self.put("Umbrapen.exe", made_up_pe({"KERNEL32.dll": 1}, version=self.VERSION + ".0"))
        self.put("Other.dll", made_up_pe({}, managed=12))
        self.put("libsodium.dll", made_up_pe({"VCRUNTIME140.dll": 1, "api-ms-win-crt-heap-l1-1-0.dll": 1}))
        for name in ("vcruntime140.dll", "vcruntime140_cor3.dll"):
            self.put(name, made_up_pe({"KERNEL32.dll": 1}, file_version=(14, 44)))
        self.put("notices/libsodium.txt", b"made up")
        self.put("cs/Other.resources.dll", made_up_pe({}, managed=1))
        included = [{"name": name, "version": self.NET} for name in self.SHARED]
        self.config = {"runtimeOptions": {"includedFrameworks": included}}
        self.deps = {"runtimeTarget": {"name": ".NETCoreApp,Version=v10.0/win-x64"}, "libraries": {
            f"Umbrapen/{self.VERSION}": {"type": "project"}, "QRCoder/1.10.0": {"type": "package"},
            **{f"runtimepack.{n}.Runtime.win-x64/{self.NET}": {"type": "runtimepack"} for n in self.SHARED}},
            "targets": {"other": {"Made/1.0.0": {"native": {"unused.dll": {}}}}}}
        self.assets = self.deps["targets"][".NETCoreApp,Version=v10.0/win-x64"] = {
            "libsodium/1.0.22": {"native": {"runtimes/win-x64/native/libsodium.dll": {}}},
            "Other/1.0.0": {"dependencies": {"Made": "1.0.0"}, "runtime": {"lib/Other.dll": {}},
                            "resources": {"lib/cs/Other.resources.dll": {"locale": "cs"}}}}

    def put(self, name: str, content: bytes) -> None:
        """A file that a pinned package has, too."""
        self.sneak(name, content)
        if name not in check_release.OUR_FILES:
            self.expected[name] = {hashlib.sha256(content).hexdigest()}

    def sneak(self, name: str, content: bytes) -> None:
        (self.out / name).parent.mkdir(exist_ok=True)
        (self.out / name).write_bytes(content)

    def test_an_output_that_changed_after_the_search_fails(self):
        self.assertEqual(self.check(), [])
        listed = {path.relative_to(self.out).as_posix(): hashlib.sha256(path.read_bytes()).hexdigest()
                  for path in self.out.rglob("*") if path.is_file()}
        self.assertEqual(self.check(listed=listed), [])
        changed = "the output isn't the one that check_release.py read and listed"
        self.assertEqual(self.check(listed={}), [changed])
        self.assertEqual(self.check(listed=listed | {"Umbrapen.dll": "0" * 64}), [changed])

    def check(self, tested: str = "", account: str = "zebulonq", listed: dict[str, str] | None = None) -> list[str]:
        self.put("Umbrapen.runtimeconfig.json", json.dumps(self.config).encode())
        self.put("Umbrapen.deps.json", json.dumps(self.deps).encode())
        search = building_pc.Search({building_pc.REPOSITORY: {r"C:\quix\feather"}, building_pc.PC: {"QUIXPC-77"},
                                     building_pc.PROFILE: {"C:\\Users\\" + account}, building_pc.ACCOUNT: {account}})
        return check_self_contained.check(self.out, self.VERSION, self.NET,
                                          dict.fromkeys(self.SHARED, tested or self.NET), self.expected, search, listed)

    def test_a_right_output_passes(self):
        self.assertEqual(self.check(), [])

    def test_another_net_than_the_pinned_one_fails(self):
        self.config["runtimeOptions"]["includedFrameworks"][1]["version"] = "10.0.15"
        self.assertEqual(self.check(), ["runtimeconfig.json names Microsoft.WindowsDesktop.App 10.0.15, not 10.0.16"])

    def test_a_missing_or_foreign_framework_fails(self):
        self.config["runtimeOptions"]["includedFrameworks"][2]["name"] = "Made.Up"
        self.assertEqual(self.check(), ["runtimeconfig.json doesn't include Microsoft.AspNetCore.App",
                                        "runtimeconfig.json includes a framework that isn't expected"])

    def test_an_output_that_needs_an_installed_net_fails(self):
        for key in ("framework", "frameworks"):
            with self.subTest(key):
                self.config["runtimeOptions"][key] = []
                self.assertEqual(self.check(), ["the output asks for an installed .NET, so it isn't self-contained"])
                del self.config["runtimeOptions"][key]

    def test_another_kind_of_pc_in_deps_fails(self):
        self.deps["runtimeTarget"]["name"] = ".NETCoreApp,Version=v10.0/win-arm64"
        self.assertEqual(self.check(), ["deps.json isn't for win-x64"])

    def test_another_runtime_pack_in_deps_fails(self):
        del self.deps["libraries"][f"runtimepack.Microsoft.NETCore.App.Runtime.win-x64/{self.NET}"]
        self.deps["libraries"]["runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.9"] = {"type": "runtimepack"}
        self.assertEqual(self.check(), ["deps.json doesn't name exactly the three runtime packs of .NET 10.0.16"])

    def test_a_net_that_the_tests_did_not_run_on_fails(self):
        self.assertEqual(self.check("10.0.17"), [f"the newest .NET 10 here is {name} 10.0.17, the release holds"
                                                 " 10.0.16" for name in self.SHARED])

    def test_the_tests_run_on_the_newest_installed_patch(self):
        said = ("Microsoft.NETCore.App 10.0.9 [C:\\made up]\nMicrosoft.NETCore.App 10.0.16 [C:\\made up]\n"
                "Microsoft.NETCore.App 11.0.1 [C:\\made up]\nMicrosoft.NETCore.App 9.0.21 [C:\\made up]\n"
                "Microsoft.AspNetCore.App 10.0.2 [C:\\made up]\nMade.Up 10.0.99 [C:\\made up]\n")
        self.assertEqual(check_self_contained.newest_of(said, "10.0.16"),
                         {"Microsoft.NETCore.App": "10.0.16", "Microsoft.AspNetCore.App": "10.0.2"})

    def test_another_version_of_umbrapen_fails(self):
        self.put("Umbrapen.Core.dll", made_up_pe({}, 0x14C, managed=1, version="1.2.4.0"))
        self.assertEqual(self.check(), ["Umbrapen.Core.dll doesn't say version 1.2.3"])
        self.put("Umbrapen.Core.dll", made_up_pe({}, 0x14C, managed=1, version="1.2.3.0"))
        del self.deps["libraries"]["Umbrapen/1.2.3"]
        self.assertEqual(self.check(), ["deps.json doesn't name Umbrapen 1.2.3"])

    def test_a_missing_file_fails(self):
        nowhere = "deps.json names a file that isn't there: "
        for name, more in (("Other.dll", [nowhere + "Other.dll"]), ("vcruntime140_cor3.dll", []),
                           ("cs/Other.resources.dll", [nowhere + "cs/Other.resources.dll"]),
                           ("notices/libsodium.txt", []), ("Umbrapen.Core.dll", [])):
            with self.subTest(name):
                kept = (self.out / name).read_bytes()
                (self.out / name).unlink()
                self.assertEqual(self.check(), [*more, f"{name} isn't there"])
                self.sneak(name, kept)

    def test_a_file_that_no_package_brings_fails(self):
        sodium = (self.out / "libsodium.dll").read_bytes()
        for name, content in (("sodium2.dll", sodium), ("notices/libsodium.dll", sodium), ("cs/libsodium.dll", sodium),
                              ("notices/more.txt", b"made up"), ("Umbrapen.More.dll", made_up_pe()),
                              ("cs/Umbrapen.dll", made_up_pe()), ("createdump.exe", made_up_pe())):
            with self.subTest(name):
                self.sneak(name, content)
                found = self.check()
                self.assertIn(f"{name} is there, and no pinned package or list names it", found)
                self.assertTrue(all(line.startswith(name) for line in found), found)
                (self.out / name).unlink()

    def test_a_file_with_the_name_of_one_of_windows_fails(self):
        # Windows would load it in place of its own, whoever brought it.
        for name in ("version.dll", "DWMAPI.dll", "api-ms-win-made-up.dll"):
            with self.subTest(name):
                self.put(name, made_up_pe())
                self.assertEqual(self.check(), [f"{name} has the name of a DLL of Windows and would be loaded instead"])
                (self.out / name).unlink()
                del self.expected[name]
        self.put("cs/version.dll", made_up_pe())
        self.assertEqual(self.check(), [])

    def test_a_changed_file_of_others_fails(self):
        for name in ("Other.dll", "vcruntime140.dll", "cs/Other.resources.dll", "notices/libsodium.txt"):
            with self.subTest(name):
                kept = (self.out / name).read_bytes()
                self.sneak(name, kept + b"\0")
                self.assertEqual(self.check(), [f"{name} isn't the file of the pinned package or of this repository"])
                self.sneak(name, kept)

    def test_a_name_that_tells_a_value_of_this_pc_is_not_shown(self):
        self.sneak("zebulonq.dll", b"MZ made up")
        found = self.check()
        self.assertEqual(len(found), 2)
        self.assertTrue(all(line.startswith("(a name that isn't shown) ") for line in found), found)

    def test_a_search_that_can_not_be_trusted_fails(self):
        self.assertEqual(self.check(), [])
        found = check_self_contained.check(self.out, self.VERSION, self.NET, dict.fromkeys(self.SHARED, self.NET),
                                           self.expected, building_pc.Search({}))
        self.assertIn("the account name of this PC is unknown, so the release can't be searched for it", found)

    def test_a_file_for_another_kind_of_pc_fails(self):
        for name, content in (("Made.dll", made_up_pe(machine=0x14C)), ("Made.dll", made_up_pe(machine=0xAA64)),
                              ("Made.dll", made_up_pe(machine=0xAA64, managed=12)),
                              ("Made.dll", made_up_pe(machine=0x14C, managed=3)),
                              ("Made.dll", made_up_pe(machine=0x14C, managed=0))):
            with self.subTest(content[:0x60]):
                self.put(name, content)
                self.assertEqual(self.check(), ["Made.dll isn't for x64"])

    def test_a_dll_that_neither_the_output_nor_windows_has_fails(self):
        nowhere = "which neither the output nor every Windows has"
        for index in (1, 13):
            with self.subTest(index):
                self.put("Made.dll", made_up_pe({"KERNEL32.dll": 1, "MSVCP140.dll": index}))
                self.assertEqual(self.check(), [f"Made.dll needs msvcp140.dll, {nowhere}"])
        # This is the finding that the file from .NET answers.
        (self.out / "Made.dll").unlink()
        del self.expected["Made.dll"]
        (self.out / "vcruntime140.dll").unlink()
        self.assertEqual(self.check(), ["vcruntime140.dll isn't there",
                                        f"libsodium.dll needs vcruntime140.dll, {nowhere}"])

    def test_a_dll_beside_another_program_file_only_counts_in_the_same_folder(self):
        self.put("cs/msvcp140.dll", made_up_pe())
        self.put("Made.dll", made_up_pe({"MSVCP140.dll": 1}))
        self.assertEqual(self.check(), ["Made.dll needs msvcp140.dll, which neither the output nor every Windows has"])

    def test_a_libsodium_built_with_a_newer_compiler_than_the_vc_file_fails(self):
        self.put("libsodium.dll", made_up_pe({"VCRUNTIME140.dll": 1}, linker=(14, 45)))
        self.assertEqual(self.check(), ["libsodium.dll was built with a newer compiler (14.45) than vcruntime140.dll"
                                        " (14.44)"])

    def test_a_broken_program_file_fails(self):
        self.put("Made.dll", b"MZ made up")
        self.assertEqual(self.check(), ["Made.dll can't be read as a Windows program file"])

    def test_an_error_or_a_wrong_folder_tells_no_path(self):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = check_self_contained.main([str(self.tmp / "zebulonq"), str(self.tmp / "none")])
        self.assertEqual((code, out.getvalue()), (1, "the guard stopped on an error: FileNotFoundError\n"))

    def test_the_pins_are_read_from_the_projects_own_files(self):
        version, net = check_self_contained.pins(ROOT)
        self.assertRegex(version, r"^\d+\.\d+\.\d+$")
        self.assertRegex(net, r"^10\.0\.\d+$")

    def test_a_runtime_pack_must_be_the_pinned_one(self):
        def packs(version: str, *names: str) -> list[str]:
            fetched = [{"name": name, "version": f"[{version}, {version}]"} for name in names]
            assets = {"project": {"frameworks": {"net": {"downloadDependencies": fetched}}}}
            return check_self_contained.check_packs(assets, {"Made.Pack": nuget_packages.Pin("10.0.16", "good==")})

        missing = "the pinned runtime pack Made.Pack 10.0.16 wasn't fetched"
        self.assertEqual(packs("10.0.16", "Made.Pack"), [])
        self.assertEqual(packs("10.0.16", "Made.Pack", "Made.Up"), ["the runtime pack Made.Up 10.0.16 isn't pinned"])
        self.assertEqual(packs("10.0.17", "Made.Pack"), ["the runtime pack Made.Pack 10.0.17 isn't pinned", missing])
        self.assertEqual(packs("10.0.16"), [missing])

    def test_what_the_packages_bring(self):
        packages = {name: {entry: f"{name} {entry}" for entry in entries.values()}
                    for name, entries in check_self_contained.FROM_PACKAGES.items()}
        core = packages["Microsoft.NETCore.App.Runtime.win-x64"]
        core |= {"runtimes/win-x64/lib/net10.0/Made.dll": "a",
                 "runtimes/win-x64/lib/net10.0/cs/Made.resources.dll": "b",
                 "runtimes/win-x64/native/coreclr.dll": "c", "runtimes/win-x64/native/createdump.exe": "d",
                 "runtimes/win-x64/lib/net10.0/Microsoft.NETCore.App.deps.json": "e", "data/RuntimeList.xml": "f"}
        packages["Microsoft.AspNetCore.App.Runtime.win-x64"]["runtimes/win-x64/lib/net10.0/Made.dll"] = "g"
        packages["libsodium"]["runtimes/win-x86/native/libsodium.dll"] = "h"
        found = check_self_contained.expected_files(packages, ROOT)
        self.assertEqual({name: found[name] for name in ("Made.dll", "cs/Made.resources.dll", "coreclr.dll")},
                         {"Made.dll": {"a", "g"}, "cs/Made.resources.dll": {"b"}, "coreclr.dll": {"c"}})
        self.assertEqual(found["libsodium.dll"], {"libsodium runtimes/win-x64/native/libsodium.dll"})
        # Microsoft's file under both of its names.
        same = "Microsoft.WindowsDesktop.App.Runtime.win-x64 runtimes/win-x64/native/vcruntime140_cor3.dll"
        self.assertEqual([found[name] for name in ("vcruntime140.dll", "vcruntime140_cor3.dll")], [{same}, {same}])
        overview = (ROOT / "agent/src/App/Notices/overview.txt").read_bytes()
        self.assertEqual(found["notices/overview.txt"], {hashlib.sha256(overview).hexdigest()})
        self.assertFalse([name for name in found if "createdump" in name or name.endswith((".json", ".xml"))])
        del packages["QRCoder"]["LICENSE.txt"]
        self.assertEqual(check_self_contained.expected_files(packages, ROOT)["notices/qrcoder.txt"], set())

    def test_the_list_of_names_must_be_that_of_the_packages(self):
        expected = {"a.dll": {"1"}, "cs/b.dll": {"2"}}
        listed = "agent/src/App/release-files.txt"
        self.assertEqual(check_self_contained.of_list(expected, {"a.dll", "cs/b.dll"}), [])
        self.assertEqual(check_self_contained.of_list(expected, {"a.dll", "old.dll"}),
                         [f"cs/b.dll is new in the packages, and {listed} doesn't name it",
                          f"{listed} names old.dll, which the packages don't bring any more"])
        self.assertEqual(check_self_contained.names_changed(expected, {"a.dll", "old.dll"}),
                         ["+ cs/b.dll", "- old.dll"])

    def test_the_list_of_names_is_asked_before_the_build_and_after(self):
        assets = self.tmp / "assets.json"
        assets.write_text(json.dumps({"packageFolders": {}}), "utf-8")
        for first, more in (("--packs", {"check_packs": []}), ("out", {"check": []})):
            with self.subTest(first), \
                    mock.patch.object(nuget_packages, "read", return_value=({}, [])), \
                    mock.patch.object(check_self_contained, "expected_files", return_value={"new.dll": {"1"}}), \
                    mock.patch.object(check_self_contained, "listed_names", return_value=set()), \
                    mock.patch.object(check_self_contained, "newest_of", return_value={}), \
                    mock.patch.object(subprocess, "run"), \
                    mock.patch.multiple(check_self_contained, **{name: mock.Mock(return_value=found)
                                                                 for name, found in more.items()}):
                out = io.StringIO()
                with contextlib.redirect_stdout(out):
                    code = check_self_contained.main([first, str(assets)])
                self.assertEqual(code, 1)
                self.assertIn("new.dll is new in the packages", out.getvalue())

    def test_the_overview_names_every_notice(self):
        overview = (ROOT / "agent/src/App/Notices/overview.txt").read_text("utf-8")
        names = [entry for some in (check_self_contained.FROM_REPOSITORY, *check_self_contained.FROM_PACKAGES.values())
                 for entry in some if entry.startswith("notices/")]
        self.assertEqual(len(names), 11)
        for name in names:
            self.assertTrue(name == "notices/overview.txt" or name.removeprefix("notices/") in overview, name)


class NuGetCase(unittest.TestCase):
    """The packages in NuGet's folder against their pinned hashes."""

    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.folder = self.tmp / "packages" / "made.pack" / "1.0.0"
        self.archive = self.folder / "made.pack.1.0.0.nupkg"
        self.names = ("Made.Pack.nuspec", "lib/a.dll", "lib/b%2B.dll", "[Content_Types].xml", "_rels/.rels")
        unsigned = hashlib.sha512(self.zipped(self.names)).digest()
        self.pin = nuget_packages.Pin("1.0.0", base64.b64encode(unsigned).decode())
        for name in ("lib/a.dll", "lib/b+.dll"):
            (self.folder / name).parent.mkdir(parents=True, exist_ok=True)
            (self.folder / name).write_bytes(b"made up " * 9)
        self.archive.write_bytes(self.zipped((*self.names, ".signature.p7s")))

    @staticmethod
    def zipped(names: tuple[str, ...]) -> bytes:
        out = io.BytesIO()
        with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as archive:
            for name in names:
                archive.writestr(zipfile.ZipInfo(name), b"made up " * 9)
        return out.getvalue()

    def read(self) -> tuple[dict[str, dict[str, str]], list[str]]:
        return nuget_packages.read([self.tmp / "none", self.tmp / "packages"], {"Made.Pack": self.pin}, unpacked=True)

    def test_a_signature_does_not_change_the_hash_wherever_it_lies(self):
        for place in range(len(self.names) + 1):
            names = (*self.names[:place], ".signature.p7s", *self.names[place:])
            self.assertEqual(nuget_packages.unsigned(self.zipped(names)), self.zipped(self.names))
        self.assertEqual(nuget_packages.unsigned(self.zipped(self.names)), self.zipped(self.names))

    def test_a_package_with_bytes_that_the_hash_would_miss_is_refused(self):
        # A zip reader looks for the list of files right before the end, so a second list there would win.
        whole = self.archive.read_bytes()
        end = whole.rindex(b"PK\x05\x06")
        listed = whole.index(b"PK\x01\x02")
        with self.assertRaises(ValueError):
            nuget_packages.unsigned(whole[:end] + whole[listed:end] + whole[end:])
        with self.assertRaises(ValueError), warnings.catch_warnings(action="ignore"):
            nuget_packages.unsigned(self.zipped((*self.names, ".signature.p7s", ".signature.p7s")))

    def forged(self) -> bytes:
        """The right package with another a.dll in the place of the signature, and a second list that names it. The end
        of the zip gives the list's place and its size. The hash goes by the first, Python's reader by the second."""
        whole = self.archive.read_bytes()
        end, listed = whole.rindex(b"PK\x05\x06"), whole.index(b"PK\x01\x02")
        content = b"forged"
        numbers = (0, 0, 0, 0x21, zlib.crc32(content), len(content), len(content), len(b"lib/a.dll"), 0)
        entry = struct.pack("<IHHHHHIIIHH", 0x04034B50, 20, *numbers) + b"lib/a.dll" + content
        start = listed + len(entry) + 46 + len(b"lib/a.dll")  # Of the right list.
        shift = start - (listed + len(entry))
        # Its comment is the whole right list.
        line = struct.pack("<IHHHHHHIIIHHHHHII", 0x02014B50, 20, 20, *numbers, end - listed, 0, 0, 0,
                           listed + shift) + b"lib/a.dll"
        size = len(line) + end - listed
        return (whole[:listed] + entry + line + whole[listed:end + 12] + struct.pack("<II", size, start)
                + whole[end + 20:])

    def test_only_the_bytes_that_were_hashed_are_read(self):
        with zipfile.ZipFile(io.BytesIO(self.forged())) as archive:  # The control: this is what a reader sees.
            self.assertEqual([(name, archive.read(name)) for name in archive.namelist()], [("lib/a.dll", b"forged")])
        self.assertEqual(nuget_packages.hash_of(nuget_packages.unsigned(self.forged())), self.pin.content_hash)
        right = self.read()[0]
        self.archive.write_bytes(self.forged())
        self.assertEqual(self.read(), (right, []))

    def test_a_right_package_is_read(self):
        same = hashlib.sha256(b"made up " * 9).hexdigest()
        self.assertEqual(self.read(), ({"Made.Pack": {"lib/a.dll": same, "lib/b+.dll": same}}, []))

    def test_a_file_that_was_added_to_an_unpacked_package_is_refused(self):
        for name in (".nupkg.metadata", ".signature.p7s", "made.pack.1.0.0.nupkg.sha512", "made.pack.nuspec"):
            (self.folder / name).write_bytes(b"NuGet's own")
        self.assertEqual(self.read()[1], [])
        for name in ("build/Made.Pack.targets", "more.nuspec", "lib/.nupkg.metadata", "_rels/.rels"):
            with self.subTest(name):
                (self.folder / name).parent.mkdir(exist_ok=True)
                (self.folder / name).write_bytes(b"made up")
                self.assertEqual(self.read()[1], ["a file was added to the unpacked package Made.Pack 1.0.0"])
                (self.folder / name).unlink()
        # A link, which this account may not be allowed to make.
        files, _ = check_release.files_in(self.folder)
        with mock.patch.object(check_release, "files_in", return_value=(files, ["build"])):
            self.assertEqual(self.read()[1], ["a file was added to the unpacked package Made.Pack 1.0.0"])

    def test_a_changed_package_is_refused_also_when_its_note_is_right(self):
        (self.folder / ".nupkg.metadata").write_text(json.dumps({"contentHash": self.pin.content_hash}), "utf-8")
        whole = self.archive.read_bytes()
        self.archive.write_bytes(self.zipped((*self.names, "lib/c.dll", ".signature.p7s")))
        refused = ["the package Made.Pack 1.0.0 in NuGet's folder isn't the pinned one"]
        self.assertEqual(self.read(), ({"Made.Pack": {}}, refused))
        for wrong in (b"made up", whole + b"\0", b"\0" + whole, b""):
            self.archive.write_bytes(wrong)
            self.assertEqual(self.read()[1], refused)

    def test_a_changed_or_missing_unpacked_file_is_refused(self):
        refused = ["a file of the package Made.Pack 1.0.0 was changed after it was unpacked"]
        (self.folder / "lib/a.dll").write_bytes(b"other")
        self.assertEqual(self.read()[1], refused)
        (self.folder / "lib/a.dll").unlink()
        self.assertEqual(self.read()[1], refused)

    def test_a_package_that_is_not_there_is_refused(self):
        self.archive.unlink()
        self.assertEqual(self.read()[1], ["the package Made.Pack 1.0.0 isn't in NuGet's folder"])


class TheseTests(unittest.TestCase):
    def test_no_two_classes_have_the_same_name(self):
        # The later one would silently take the place of the earlier one, and its tests would never run.
        names = re.findall(r"^class (\w+)", pathlib.Path(__file__).read_text("utf-8"), re.MULTILINE)
        self.assertEqual(sorted(names), sorted(set(names)))


class GuardCase(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.list = self.tmp / "patterns.txt"
        self.list.write_text(f"# test list\n{FAKE_NAME}\n{FAKE_EMAIL}\n", encoding="utf-8")

    def file(self, name: str, content: str | bytes) -> str:
        p = self.tmp / name
        if isinstance(content, bytes):
            p.write_bytes(content)
        else:
            p.write_text(content, encoding="utf-8")
        return str(p)

    def private(self, *files: str, list_path: pathlib.Path | None = None) -> tuple[int, str]:
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = check_private.main(list(files), list_path or self.list)
        return code, out.getvalue()

    def files(self, *files: str) -> tuple[int, str]:
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = check_files.main(list(files))
        return code, out.getvalue()


class PrivateListFailsClosed(GuardCase):
    def test_missing_list_blocks_the_commit(self):
        with self.assertRaises(SystemExit) as cm:
            self.private(self.file("ok.md", "hello\n"), list_path=self.tmp / "absent.txt")
        self.assertIn("not found", str(cm.exception.code))

    def test_list_with_only_comments_blocks_the_commit(self):
        self.list.write_text("# nothing yet\n\n", encoding="utf-8")
        with self.assertRaises(SystemExit) as cm:
            self.private(self.file("ok.md", "hello\n"))
        self.assertIn("no patterns", str(cm.exception.code))

    def test_invalid_regex_blocks_without_echoing_the_pattern(self):
        self.list.write_text("secret(unclosed\n", encoding="utf-8")
        with self.assertRaises(SystemExit) as cm:
            self.private(self.file("ok.md", "hello\n"))
        self.assertNotIn("secret(unclosed", str(cm.exception.code))

    def test_default_location_is_under_the_home_folder(self):
        home = self.tmp / "home"
        (home / ".config" / "dev-guards").mkdir(parents=True)
        (home / ".config" / "dev-guards" / "private-patterns.txt").write_text(FAKE_NAME + "\n", encoding="utf-8")
        with mock.patch.object(check_private.pathlib.Path, "home", return_value=home):
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                code = check_private.main([self.file("bad.md", f"by {FAKE_NAME}\n")])
        self.assertEqual(code, 1, out.getvalue())

    def test_no_environment_variable_can_redirect_the_list(self):
        harmless = self.file("harmless.txt", "nothing-matches-this\n")
        home = self.tmp / "emptyhome"
        home.mkdir()
        with mock.patch.dict(os.environ, {"DEV_PRIVATE_LIST": harmless}), \
                mock.patch.object(check_private.pathlib.Path, "home", return_value=home):
            with self.assertRaises(SystemExit):
                check_private.main([self.file("ok.md", "hello\n")])

    def test_list_is_found_from_inside_a_fresh_worktree(self):
        # Simulate running inside a real commit's hook: git exports GIT_INDEX_FILE, which must not leak into the
        # scratch repository (or the scratch file would be staged into the real commit).
        decoy = self.tmp / "decoy-index"
        with mock.patch.dict(os.environ, {"GIT_INDEX_FILE": str(decoy)}):
            wt = make_worktree(self.tmp)
        self.assertFalse(decoy.exists(), "the test's git commands wrote to the caller's index")
        (wt / "leak.md").write_text(f"contact {FAKE_NAME}\n", encoding="utf-8")
        old = os.getcwd()
        os.chdir(wt)
        self.addCleanup(os.chdir, old)
        code, _ = self.private("leak.md")
        self.assertEqual(code, 1)


class PrivateMatches(GuardCase):
    def test_private_pattern_in_content_is_blocked_without_echoing_it(self):
        code, out = self.private(self.file("bad.md", "mail zq.example@example.invalid\n"))
        self.assertEqual(code, 1)
        self.assertIn("bad.md:1", out)
        self.assertNotIn("example.invalid", out)

    def test_private_pattern_in_file_name_is_blocked_without_echoing_the_name(self):
        code, out = self.private(self.file("zebulon quixfeather notes.md", "fine\n"))
        self.assertEqual(code, 1)
        self.assertNotIn("zebulon", out.lower())

    def test_matching_ignores_case(self):
        self.assertEqual(self.private(self.file("bad.md", "ZEBULON QUIXFEATHER\n"))[0], 1)

    def test_value_wrapped_across_lines_is_blocked(self):
        self.assertEqual(self.private(self.file("bad.md", "written by zebulon\nquixfeather today\n"))[0], 1)

    def test_value_split_by_a_non_breaking_space_is_blocked(self):
        self.assertEqual(self.private(self.file("bad.md", "zebulon\u00a0quixfeather\n"))[0], 1)

    def test_non_utf8_files_are_still_scanned(self):
        cases = {
            "cp1252.md": "café by zebulon quixfeather\n".encode("cp1252"),
            "utf16.md": "by zebulon quixfeather\n".encode("utf-16"),
            "blob.bin": b"\x00\xff\x10zebulon quixfeather\x00",
        }
        for name, data in cases.items():
            with self.subTest(name=name):
                self.assertEqual(self.private(self.file(name, data))[0], 1)

    def test_exemption_is_by_exact_repo_path_and_never_skips_the_private_list(self):
        nested = self.tmp / "elsewhere"
        nested.mkdir()
        lookalike = nested / "test_guards.py"
        lookalike.write_text("C:\\Users\\bob\\x\n", encoding="utf-8")
        self.assertEqual(self.private(str(lookalike))[0], 1)
        old = os.getcwd()
        os.chdir(self.tmp)
        self.addCleanup(os.chdir, old)
        (self.tmp / "scripts" / "tests").mkdir(parents=True)
        (self.tmp / "scripts" / "tests" / "test_guards.py").write_text(f"{FAKE_NAME}\n", encoding="utf-8")
        self.assertEqual(self.private("scripts/tests/test_guards.py")[0], 1)

    def test_absolute_user_paths_are_blocked(self):
        for text in ["C:\\Users\\bob\\x", "c:\\users\\bob", "c:/Users/bob/x", "/c/Users/bob", "/Users/bob/x",
                     "/home/bob/x", "C:\\Users\\\u00c9mile\\x"]:
            with self.subTest(text=text):
                self.assertEqual(self.private(self.file("p.md", text + "\n"))[0], 1)

    def test_placeholders_and_ci_runner_paths_are_allowed(self):
        for text in ["no absolute path like `C:\\Users\\...`", "C:\\Users\\%USERNAME%\\x", "/home/$USER/x",
                     "/home/runner/work/x", "/Users/runner/work/x"]:
            with self.subTest(text=text):
                code, out = self.private(self.file("ok.md", text + "\n"))
                self.assertEqual(code, 0, out)

    def test_symlink_target_is_checked(self):
        link = self.tmp / "link"
        try:
            os.symlink("C:/Users/bob/secret", link)
        except (OSError, NotImplementedError):
            self.skipTest("symlinks not permitted here")
        self.assertEqual(self.private(str(link))[0], 1)

    def test_text_below_a_scissors_line_is_still_checked(self):
        # `git commit -F` keeps text below a scissors line, so nothing may be cut there: neither in the message file
        # git hands the hook nor in a repository file that happens to share its name.
        scissors = "# ------------------------ >8 ------------------------"
        for rel in ["COMMIT_EDITMSG", "docs/COMMIT_EDITMSG"]:
            with self.subTest(rel=rel):
                p = self.tmp / rel
                p.parent.mkdir(parents=True, exist_ok=True)
                p.write_text(f"feat: x\n{scissors}\nby {FAKE_NAME}\n", encoding="utf-8")
                self.assertEqual(self.private(str(p))[0], 1)

    def test_runner_exemption_is_exact(self):
        self.assertEqual(self.private(self.file("p.md", "C:\\Users\\runner-x\\x\n"))[0], 1)

    def test_udid_shape_is_blocked(self):
        self.assertEqual(self.private(self.file("p.md", "device 00008103-001A2B3C4D5E6F70\n"))[0], 1)

    def test_clean_file_passes(self):
        code, out = self.private(self.file("ok.md", "pressure and tilt\n"))
        self.assertEqual(code, 0, out)


class SigningMaterial(GuardCase):
    def test_blocked_suffixes_including_inner_ones(self):
        for name in ["x.p12", "x.P12", "x.p8", "x.mobileprovision", "x.key", "x.xip", "x.ipa", "cert.p12.bak",
                     "x.crt", "x.jks", "x.mobileconfig", "x.msixbundle", ".env", ".env.local",
                     ".env.production"]:
            with self.subTest(name=name):
                self.assertEqual(self.files(self.file(name, "x"))[0], 1)

    def test_key_file_names_without_suffix(self):
        self.assertEqual(self.files(self.file("id_ed25519", "x"))[0], 1)

    def test_renamed_der_blobs_are_caught_by_content(self):
        version = b"\x02\x01\x00"  # INTEGER 0, as PKCS#8 keys start
        cases = {
            "short form (48-byte Ed25519 key)": b"\x30\x2e" + version + b"\x01" * 43,
            "one length byte": b"\x30\x81\x90" + version + b"\x01" * 0x8D,
            "two length bytes": b"\x30\x82\x01\x00" + b"\x30\x03" + version + b"\x01" * 0xFB,
            "indefinite length (CMS)": b"\x30\x80\x06\x09" + b"\x01" * 12,
            "two certificates back to back": (b"\x30\x2e" + version + b"\x01" * 43) * 2,
        }
        for label, data in cases.items():
            with self.subTest(label=label):
                self.assertEqual(self.files(self.file("key.bin", data))[0], 1)

    def test_bytes_that_only_start_like_der_pass(self):
        cases = {
            "inconsistent length": b"\x30\x05abc",
            "34-byte text starting with '0 '": b"0 " + b"plain text that is thirty-two b.",
        }
        for label, data in cases.items():
            with self.subTest(label=label):
                self.assertEqual(self.files(self.file("data.bin", data))[0], 0)

    def test_pem_header_anywhere_in_a_text_file(self):
        text = "x" * 5000 + "\n-----" + "BEGIN PRIVATE" + " KEY-----\nAAAA\n"
        self.assertEqual(self.files(self.file("notes.txt", text))[0], 1)

    def test_utf16_pem_is_caught(self):
        text = "-----" + "BEGIN CERTI" + "FICATE-----\nAAAA\n"
        self.assertEqual(self.files(self.file("cert.txt", text.encode("utf-16")))[0], 1)

    def test_prose_about_pem_passes(self):
        text = "PEM files start with -----" + "BEGIN and hold a CERTI" + "FICATE or a PRIVATE KEY.\n"
        self.assertEqual(self.files(self.file("notes.md", text))[0], 0)

    def test_env_templates_are_allowed(self):
        for name in [".env.example", ".env.sample", ".env.template"]:
            with self.subTest(name=name):
                self.assertEqual(self.files(self.file(name, "API_KEY=\n"))[0], 0)

    def test_oversized_file_is_blocked(self):
        big = self.tmp / "big.bin"
        big.write_bytes(b"\0" * 1_000_001)
        self.assertEqual(self.files(str(big))[0], 1)

    def test_normal_file_passes(self):
        self.assertEqual(self.files(self.file("ok.md", "x"))[0], 0)


class Instructions(unittest.TestCase):
    """The guard that keeps the instructions to the agents from naming what the repository doesn't have."""

    def setUp(self):
        if shutil.which("git") is None:
            self.skipTest("git not installed")
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = pathlib.Path(tmp.name)
        # A hook hands these down, and they would point git at the real repository.
        env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
        patch = mock.patch.dict(os.environ, env, clear=True)
        patch.start()
        self.addCleanup(patch.stop)
        self.git("init", "-q")
        self.write(".gitignore", "/BRIEF.md\naudit/\n")
        self.write("scripts/dev/send.sh", "")
        self.write("docs/plan.md", "")

    def git(self, *args: str) -> None:
        subprocess.run(["git", *args], cwd=self.root, check=True, capture_output=True)

    def write(self, name: str, text: str) -> None:
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def check(self, known: dict | None = None) -> list[str]:
        self.git("add", "-A")
        return check_instructions.problems(self.root, known or {})

    def test_a_missing_script_is_found_in_every_kind_of_file(self):
        documents = ["AGENTS.md", "web/CLAUDE.md", "docs/agents/brief.md", ".claude/agents/reviewer.md"]
        for document in documents:
            self.write(document, "Text.\nRun `bash scripts/ci/stamp.sh stamp` then.\n")
        self.assertEqual(self.check(), sorted(f"{document}:2: scripts/ci/stamp.sh" for document in documents))

    def test_a_missing_link_is_found(self):
        self.write("docs/agents/brief.md", "See [the plan](../plan.md) and\n[more](../gone.md#part).\n")
        self.assertEqual(self.check(), ["docs/agents/brief.md:2: ../gone.md"])

    def test_a_link_is_read_from_its_own_folder_only(self):
        self.write("docs/agents/brief.md", "[the plan](docs/plan.md)\n")
        self.assertEqual(self.check(), ["docs/agents/brief.md:1: docs/plan.md"])

    def test_names_that_exist_pass(self):
        self.write("agent/tests/Day.Tests/Rule.cs", "")
        self.write("agent/src/Core/A.cs", "")
        self.write("docs/protocol/vectors/noise/session.json", "")
        self.write("agent/AGENTS.md",
                   "`tests/Day.Tests` `Rule.cs:3` `src/Core` `../docs/plan.md`, `scripts/dev/send.sh`.\n"
                   "[plan](../docs/plan.md) [web](https://example.invalid/a.md) `Core/A.cs`\n"
                   "`docs/protocol/vectors/` and `noise/session.json`, `docs/plan.md#part`.\n")
        self.assertEqual(self.check(), [])

    def test_local_things_and_patterns_are_not_looked_at(self):
        self.write("AGENTS.md", "`BRIEF.md` `audit/` `audit/a/b.py` `~/.claude/notes.md` `C:\\Users\\...`\n"
                                "`web/*.ts` `<issue>/a.md` `/pen` `origin/main` `git diff origin/main...HEAD`\n"
                                "`Float.pi / 2` `UMBRAPEN_LONG_TESTS=16`\n")
        self.assertEqual(self.check(), [])

    def test_a_renamed_file_is_found(self):
        self.write("AGENTS.md", "`scripts/dev/send.sh`\n`send.sh`\n")
        self.assertEqual(self.check(), [])
        self.git("mv", "scripts/dev/send.sh", "scripts/dev/push.sh")
        self.assertEqual(self.check(), ["AGENTS.md:1: scripts/dev/send.sh", "AGENTS.md:2: send.sh"])

    def test_a_file_that_git_does_not_track_is_found(self):
        self.write("AGENTS.md", "`scripts/dev/new.sh`\n")
        self.git("add", "-A")
        self.write("scripts/dev/new.sh", "")
        self.assertEqual(check_instructions.problems(self.root, {}), ["AGENTS.md:1: scripts/dev/new.sh"])

    def test_wrapped_spans_and_code_blocks_are_read(self):
        self.write("AGENTS.md", "`a\nb` then `run\nx/gone.sh`\n\n```\nbash y/gone.sh\n```\n")
        self.assertEqual(self.check(), ["AGENTS.md:3: x/gone.sh", "AGENTS.md:6: y/gone.sh"])

    def test_a_long_line_of_link_openings_is_read_quickly(self):
        start = time.monotonic()
        check_instructions.names("](" * 4000)
        # A linear reading takes milliseconds, the slow pattern took over 20 s.
        self.assertLess(time.monotonic() - start, 10)

    def test_tilde_and_unclosed_fences_are_read_and_reported(self):
        self.write("AGENTS.md", "~~~\nbash y/gone.sh\n~~~\n\n```\nbash x/gone.sh\n")
        self.assertEqual(self.check(), ["AGENTS.md:5: a code fence that doesn't close",
                                        "AGENTS.md:2: y/gone.sh", "AGENTS.md:6: x/gone.sh"])

    def test_a_stray_backtick_is_reported(self):
        self.write("AGENTS.md", "Fine `docs/plan.md`.\n\nA ` stray, then\n`x/gone.sh`.\n")
        self.assertEqual(self.check()[:1], ["AGENTS.md:3: an odd number of backticks in this paragraph"])

    def test_a_reference_link_is_read(self):
        self.write("AGENTS.md", "[a]: docs/plan.md\n[b]: <docs/gone.md#part>\n[c]: https://example.invalid/a.md\n")
        self.assertEqual(self.check(), ["AGENTS.md:2: docs/gone.md"])

    def test_an_absolute_link_and_a_magic_name_are_findings(self):
        self.write("AGENTS.md", "[a](/docs/plan.md)\n`:(bad)a/x.sh`\n")
        self.assertEqual(self.check(), ["AGENTS.md:1: /docs/plan.md", "AGENTS.md:2: :(bad)a/x.sh"])

    def test_gits_own_error_text_is_not_printed(self):
        with tempfile.TemporaryDirectory() as folder, contextlib.chdir(folder), \
                contextlib.redirect_stdout(io.StringIO()) as out:
            self.assertEqual(check_instructions.main(), 1)
        self.assertEqual(out.getvalue(), "check_instructions.py: git ls-files failed\n")

    def test_instructions_that_are_a_link_are_not_followed(self):
        self.write("target.txt", "`x/gone.sh`\n")
        self.write("AGENTS.md", "target.txt")
        self.git("add", "-A")
        blob = subprocess.run(["git", "hash-object", "-w", "AGENTS.md"], cwd=self.root, check=True,
                              capture_output=True, text=True).stdout.strip()
        self.git("update-index", "--cacheinfo", f"120000,{blob},AGENTS.md")
        # As on a PC that can't make links: the file holds the target's name.
        self.write("AGENTS.md", "`x/gone.sh`\n")
        self.assertEqual(check_instructions.problems(self.root, {}), ["AGENTS.md:1: a link, not a file"])

    def test_an_entry_covers_its_name_in_its_file_alone(self):
        self.write("AGENTS.md", "`docs/other.md`\n")
        self.write("docs/agents/brief.md", "`docs/other.md`\n")
        known = {("AGENTS.md", "docs/other.md"): "another repository's"}
        self.assertEqual(self.check(known), ["docs/agents/brief.md:1: docs/other.md"])

    def test_an_entry_that_is_not_needed_fails(self):
        self.write("AGENTS.md", "`docs/plan.md`\n")
        for name in ("docs/plan.md", "docs/unnamed.md"):
            with self.subTest(name):
                self.assertEqual(self.check({("AGENTS.md", name): "why"}),
                                 [f"check_instructions.py: the entry for {name} in AGENTS.md isn't needed any more"])

    def test_no_instructions_at_all_fails(self):
        self.assertEqual(self.check(), ["check_instructions.py: no files to check"])

    def test_the_real_repository_passes(self):
        # Its own git variables, as the hook set them.
        mock.patch.stopall()
        self.assertEqual(check_instructions.problems(ROOT, check_instructions.KNOWN), [])


if __name__ == "__main__":
    unittest.main()
