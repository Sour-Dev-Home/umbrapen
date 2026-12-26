"""Tests for scripts/guards. Run from the repo root: python scripts/tests/test_guards.py"""

from __future__ import annotations

import contextlib
import io
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "guards"))
import check_capture  # noqa: E402
import check_crypto_import  # noqa: E402
import check_files  # noqa: E402
import check_ports  # noqa: E402
import check_private  # noqa: E402
import check_release  # noqa: E402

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
                     "new GraphicsCaptureItem()", "app.StartAgent()", "using var agent = new Agent(options);"):
            with self.subTest(text):
                self.assertEqual(self.run_on(text.encode())[0], 1)

    def test_a_word_about_the_agent_passes(self):
        self.assertEqual(self.run_on(b"Assert.False(model.HasAgent); // a new agent\n"), (0, ""))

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
        self.assertEqual(self.run_on(b"ListeningSocket.Open(a)", "PageListener.cs")[0], 1)

    def test_a_file_in_utf_16_fails_too(self):
        self.assertEqual(self.run_on("new UdpClient(1)".encode("utf-16"))[0], 1)

    def test_the_one_place_is_found_and_is_the_only_one(self):
        # The control: without what is allowed, the guard finds our own port and the server behind it.
        files = {name: names for name, names in check_ports.ALLOWED.items()}
        self.assertEqual({pathlib.Path(name).name for name in files}, {"ListeningSocket.cs", "PageListener.cs"})
        with contextlib.chdir(ROOT):
            for file, names in files.items():
                with mock.patch.object(check_ports, "ALLOWED", {}), contextlib.redirect_stdout(io.StringIO()) as out:
                    self.assertEqual(check_ports.main([file]), 1)
                for name in names:
                    self.assertIn(f": {name} can open a port", out.getvalue())
            with contextlib.redirect_stdout(io.StringIO()) as out:
                self.assertEqual(check_ports.main([p.as_posix() for p in pathlib.Path("agent/src").rglob("*.cs")
                                                   if not {"bin", "obj"} & set(p.parts)]), 0, out.getvalue())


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

    def setUp(self) -> None:
        tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, tmp, ignore_errors=True)
        self.debug, self.release = tmp / "Debug" / "net", tmp / "Release" / "net"
        for folder in (self.debug, self.release):
            folder.mkdir(parents=True)
            for dll, mark in check_release.REQUIRED.values():
                (folder / dll).write_bytes(b"nothing of note\0" + mark)
        path = b"\0" + rb"C:\made\up\Umbrapen.pdb" + b"\0"
        for folder in (self.debug, self.release):
            for dll in ("Umbrapen.Core.dll", "Umbrapen.Network.dll"):
                (folder / dll).write_bytes(b"nothing of note")
        for dll in self.debug.glob("*.dll"):
            dll.write_bytes(dll.read_bytes() + path)
        (self.debug / "Umbrapen.pdb").write_bytes(path)
        words = "".join(check_release.WORDS.values()).encode("utf-16-le")
        (self.debug / "Umbrapen.Network.dll").write_bytes(b"".join(check_release.MARKS.values()) + words + path)

    def test_a_release_without_mirroring_passes(self):
        self.assertEqual(check_release.check(self.debug, self.release), [])

    def test_each_mark_in_the_release_is_named(self):
        for name, mark in check_release.MARKS.items():
            with self.subTest(name):
                (self.release / "Umbrapen.Network.dll").write_bytes(b"before" + mark + b"after")
                # A mark that ends like another, as a .NET name may be stored, names both.
                self.assertIn(f"the release holds {name}", check_release.check(self.debug, self.release))

    def test_each_mirroring_type_in_the_release_is_found(self):
        for name in (b"MayMakePicture", b"IPictureSource", b"MirrorTimings", b"MirrorStage", b"MirrorOption",
                     b"MirrorSocket", b"MadeUpPictures", b"MirrorQuestionPage", b"MirrorSign", b"AskToMirror",
                     b"ScreenPictures", b"ScreenCapture", b"DuplicatedMonitor", b"DuplicateOutput",
                     b"AcquireNextFrame", b"GraphicsDevice"):
            with self.subTest(name):
                (self.release / "Umbrapen.Network.dll").write_bytes(b"\0" + name + b"\0")
                self.assertNotEqual(check_release.check(self.debug, self.release), [])

    def test_the_record_of_lost_strokes_in_the_release_is_found(self):
        for mark in (b"StrokeLine\0", b"StrokeLog\0", b"StrokeFile\0",
                     "--log-lost-strokes".encode("utf-16-le"), "umbrapen-lost-strokes.log".encode("utf-16-le")):
            with self.subTest(mark):
                (self.release / "Umbrapen.Core.dll").write_bytes(b"\0" + mark)
                self.assertNotEqual(check_release.check(self.debug, self.release), [])

    def test_a_path_of_the_building_pc_in_the_release_is_found(self):
        paths = [
            r"D:\made up\obj\Release\Umbrapen.pdb", "D:/made/up", r"C:\x.pdb", "C:/x.cs",
            r"C:\\made\\up\\Umbrapen", '{"D:\\\\made\\\\*":1}', r"\\server\share\made\up.pdb",
            r"\\\\server\\share\\made", "E:\\папка\\файл.cs", r"E:\made\up\Some.cs",
        ]
        for path in paths:
            for coding in ("utf-8", "utf-16-le"):
                with self.subTest(path, coding=coding):
                    (self.release / "Umbrapen.Core.dll").write_bytes(b"\0\0" + path.encode(coding) + b"\0\0")
                    self.assertEqual(check_release.check(self.debug, self.release),
                                     ["the release holds a path of the building PC, in Umbrapen.Core.dll"])

    def test_a_neutral_path_and_a_web_address_are_no_path_of_the_building_pc(self):
        texts = ["/_/src/Core/obj/Umbrapen.Core.pdb", "http://schemas.microsoft.com/winfx/2006/xaml",
                 "pack://application:,,,/Umbrapen;component/app.xaml", '{"https://made.example/a/b"}', r"\\?\a",
                 "U:\\44\\"]
        for text in texts:
            for coding in ("utf-8", "utf-16-le"):
                with self.subTest(text, coding=coding):
                    (self.release / "Umbrapen.Core.dll").write_bytes(b"\0\0" + text.encode(coding) + b"\0\0")
                    self.assertEqual(check_release.check(self.debug, self.release), [])

    def test_a_path_in_a_release_pdb_is_found(self):
        (self.release / "Umbrapen.pdb").write_bytes(b'{"documents":{"D:\\\\made\\\\*":"https://made.example/*"}}')
        self.assertEqual(check_release.check(self.debug, self.release),
                         ["the release holds a path of the building PC, in Umbrapen.pdb"])

    def test_a_release_without_a_dll_of_the_debug_build_fails(self):
        (self.release / "Umbrapen.Core.dll").unlink()
        self.assertEqual(check_release.check(self.debug, self.release), ["the release has no Umbrapen.Core.dll"])

    def test_a_release_file_that_the_debug_build_lacks_fails(self):
        for name in ("Umbrapen.More.dll", "Umbrapen.More.pdb"):
            with self.subTest(name):
                (self.release / name).write_bytes(b"nothing of note")
                self.assertEqual(check_release.check(self.debug, self.release), [f"the Debug build has no {name}"])
                (self.release / name).unlink()

    def test_each_debug_file_must_show_its_path(self):
        for name in ("Umbrapen.Core.dll", "Umbrapen.pdb"):
            with self.subTest(name):
                kept = (self.debug / name).read_bytes()
                (self.debug / name).write_bytes(b"nothing of note")
                self.assertEqual(check_release.check(self.debug, self.release),
                                 [f"the search misses a path of the building PC in {name} of the Debug build"])
                (self.debug / name).write_bytes(kept)

    def test_the_delay_table_in_the_release_is_found(self):
        for name in (b"DelayModel", b"DelayFiles", b"DelayNotes", b"DelayRow", b"DelayCells", b"DelayTable",
                     b"MeasurementsPage", b"DelayTimeColumn"):
            with self.subTest(name):
                (self.release / "Umbrapen.dll").write_bytes(b"\0LeaveOutHeap\0" + name + b"\0")
                self.assertNotEqual(check_release.check(self.debug, self.release), [])

    def test_the_camera_app_named_in_the_release_is_found(self):
        # A page keeps its words as UTF-8, code as UTF-16.
        for coding in ("utf-8", "utf-16-le"):
            with self.subTest(coding):
                (self.release / "Umbrapen.Core.dll").write_bytes(b"\0" + "its Camera app".encode(coding))
                self.assertIn("the release holds the Camera app named",
                              check_release.check(self.debug, self.release))

    def test_a_release_without_the_crash_report_flag_fails(self):
        for name, (dll, _) in check_release.REQUIRED.items():
            with self.subTest(name):
                kept = (self.release / dll).read_bytes()
                (self.release / dll).write_bytes(b"nothing of note")
                self.assertIn(f"the release misses {name}", check_release.check(self.debug, self.release))
                (self.release / dll).write_bytes(kept)

    def test_a_search_that_misses_the_debug_build_fails(self):
        for dll in self.debug.glob("*.dll"):
            dll.write_bytes(b"nothing of note")
        (self.debug / "Umbrapen.pdb").unlink()
        found = check_release.check(self.debug, self.release)
        files = len(list(self.debug.glob("*.dll")))
        self.assertEqual(len(found), len(check_release.MARKS) + len(check_release.WORDS)
                         + len(check_release.REQUIRED) + files)
        self.assertIn("the search misses a path of the building PC in Umbrapen.dll of the Debug build", found)

    def test_a_missing_build_fails(self):
        (self.release / "Umbrapen.dll").unlink()
        self.assertEqual(check_release.check(self.debug, self.release),
                         ["Release build: no Umbrapen.dll. Build the app first"])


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


if __name__ == "__main__":
    unittest.main()
