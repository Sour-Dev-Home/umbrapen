"""Tests for the Windows package: its guard (check_package.py, msix_files.py), its manifest and what makes it. Every
package here is made up. Nothing is built, packed by Microsoft's tool, signed or installed.
Run from the repo root: python scripts/tests/test_package.py"""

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
import types
import unittest
import xml.etree.ElementTree as ElementTree
import zlib
from unittest import mock

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT / "scripts" / "guards"), str(ROOT / "agent" / "packaging" / "release"),
                str(ROOT / "scripts" / "tests")]
import building_pc  # noqa: E402
import check_package  # noqa: E402
import check_release  # noqa: E402
import make_package  # noqa: E402
import msix_files  # noqa: E402
import test_guards  # noqa: E402

VERSION, NET = "1.2.3", "10.0.16"
REAL = check_package.Identity("77777Quix.Umbrapen", "CN=0A1B2C3D-0000-4000-8000-0123456789AB", "Zebulonq Quixfeather")
STORE_TEST = ROOT / "agent" / "packaging" / "store-test"


def entry(name: str, content: bytes, /, **wrong: object) -> types.SimpleNamespace:
    """One file of a package, as makeappx writes it. `wrong` replaces a field."""
    fields = {"name": name, "local_name": name, "content": content, "method": 8, "flags": 8, "outer": 0, "extra": b"",
              "comment": b"", "crc": zlib.crc32(content), "size": len(content), "described": "<4sIQQ",
              "tail": b"", "before": b"", "signature": b"PK\3\4", "disk": 0, "inner": 0, "told": None}
    return types.SimpleNamespace(**(fields | wrong))


def deflated(content: bytes) -> bytes:
    deflate = zlib.compressobj(9, zlib.DEFLATED, -15)
    return deflate.compress(content) + deflate.flush()


def packed(entries: list[types.SimpleNamespace], large: bool = True, before_end: bytes = b"", after: bytes = b"",
           count: int | None = None, before_list: bytes = b"", in_list: bytes = b"",
           end_says: dict[int, int] | None = None, large_says: dict[int, int] | None = None,
           where_says: dict[int, int] | None = None) -> bytes:
    """`end_says` replaces numbers of the last 22 bytes: 0 and 1 the disks, 2 and 3 how many files, 4 and 5 the list's
    length and place, 6 the length of a comment. `large_says` those of the large form: 0 its size, 3 and 4 the disks.
    `where_says` those that lead to it: 0 its disk, 1 its place, 2 how many disks there are."""
    def changed(numbers: tuple[int, ...], says: dict[int, int] | None) -> list[int]:
        return [(says or {}).get(index, number) for index, number in enumerate(numbers)]

    body, listed = b"", b""
    for one in entries:
        data = (deflated(one.content) if one.method == 8 else one.content) + one.tail
        body += one.before
        name, at = one.name.encode(), len(body)
        told = one.told or ((0, 0, 0) if one.flags & 8 else (one.crc, len(data), one.size))
        local = one.local_name.encode()
        body += struct.pack("<4sHHHIIIIHH", one.signature, 45, one.flags, one.method, 0, *told, len(local), 0)
        body += local + data
        if one.flags & 8 and one.described:
            body += struct.pack(one.described, b"PK\7\x08", one.crc, len(data), one.size)
        # Sizes and place in the large form, as for a file over 4 GB.
        extra = struct.pack("<HHQQQ", 1, 24, one.size, len(data), at) + one.extra
        listed += struct.pack("<4sHHHHIIIIHHHHHII", b"PK\1\2", 45, 45, one.flags, one.method, 0, one.crc, 0xFFFFFFFF,
                              0xFFFFFFFF, len(name), len(extra), len(one.comment), one.disk, one.inner, one.outer,
                              0xFFFFFFFF) + name + extra + one.comment
    body, listed = body + before_list, listed + in_list
    start, count = len(body), len(entries) if count is None else count
    package = body + listed + before_end
    numbers = (count, count, len(listed), start)
    if large:
        end = len(package)
        package += struct.pack("<4sQHHIIQQQQ", b"PK\6\6", *changed((44, 45, 45, 0, 0, *numbers), large_says))
        package += struct.pack("<4sIQI", b"PK\6\7", *changed((0, end, 1), where_says))
        numbers = (0xFFFF, 0xFFFF, 0xFFFFFFFF, 0xFFFFFFFF)
    return package + struct.pack("<4sHHHHIIH", b"PK\5\6", *changed((0, 0, *numbers, 0), end_says)) + after


def is_stored(name: str) -> bool:
    """Not compressed in a made-up package, as makeappx does with pictures."""
    return name.endswith(".png")


def block_map(files: dict[str, bytes]) -> bytes:
    lines = []
    for name, content in files.items():
        hashes = [base64.b64encode(hashlib.sha256(content[at:at + 65536]).digest()).decode()
                  for at in range(0, len(content), 65536)]
        # The real ones are where each piece ends. Here all but the last are 1 byte.
        sizes = [1] * (len(hashes) - 1) + [len(deflated(content)) - 2 - (len(hashes) - 1)]
        blocks = "".join(f'<Block Hash="{one}"/>' if is_stored(name) else f'<Block Hash="{one}" Size="{size}"/>'
                         for one, size in zip(hashes, sizes))
        if len(content) > 65536:
            blocks += f'<b4:FileHash Hash="{base64.b64encode(hashlib.sha256(content).digest()).decode()}"/>'
        shown = name.replace("/", "\\")
        lines.append(f'<File Name="{shown}" Size="{len(content)}" LfhSize="{30 + len(name)}">{blocks}</File>')
    return ('<?xml version="1.0" encoding="UTF-8" standalone="no"?>\r\n<BlockMap xmlns="http://schemas.microsoft.com/appx/'
            '2010/blockmap" xmlns:b4="http://schemas.microsoft.com/appx/2021/blockmap" IgnorableNamespaces="b4"'
            ' HashMethod="http://www.w3.org/2001/04/xmlenc#sha256">' + "".join(lines)
            + "</BlockMap>").encode()


# What makeappx wrote into the first package, 2026-12-27.
CONTENT_TYPES = (b'<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/'
                 b'content-types"><Default Extension="dll" ContentType="application/x-msdownload" />'
                 b'<Default Extension="txt" ContentType="text/plain" />'
                 b'<Default Extension="json" ContentType="application/json" />'
                 b'<Default Extension="exe" ContentType="application/x-msdownload" />'
                 b'<Default Extension="png" ContentType="image/png" />'
                 b'<Default Extension="xml" ContentType="application/vnd.ms-appx.manifest+xml" />'
                 b'<Override PartName="/AppxBlockMap.xml" ContentType="application/vnd.ms-appx.blockmap+xml" /></Types>')


class ZipCase(unittest.TestCase):
    """The reader of the untrusted file: whatever isn't written in the one plain way is refused."""

    GOOD = {"a.dll": b"MZ" * 70000, "cs/b.dll": b"", "[Content_Types].xml": b"<x/>"}

    def entries(self, **wrong: object) -> list[types.SimpleNamespace]:
        """The good files, with `wrong` in the second one."""
        return [entry(name, content, **(wrong if index == 1 else {}))
                for index, (name, content) in enumerate(self.GOOD.items())]

    def read(self, package: bytes, largest: int = 10**6) -> dict[str, bytes]:
        return msix_files.files_of(package, largest)

    def assert_refused(self, package: bytes, why: str, largest: int = 10**6) -> None:
        with self.assertRaisesRegex(msix_files.Refused, why):
            self.read(package, largest)

    def test_a_plain_package_is_read(self):
        for large in (True, False):
            for wrong in ({}, {"method": 0}, {"flags": 0}, {"described": "<4sIII"}):
                with self.subTest(large=large, **wrong):
                    self.assertEqual(self.read(packed(self.entries(**wrong), large)), self.GOOD)

    def test_names_that_lead_elsewhere_or_read_differently_are_refused(self):
        for name in ("../b.dll", "cs/../b.dll", "/b.dll", "cs//b.dll", "cs\\b.dll", "C:/b.dll", "b.dll:x", "b.dll.",
                     "b.dll ", "cs./b.dll", "b%2Fc.dll", "%2e%2e/b.dll", "b\0.dll", "b\n.dll", "b\u0131.dll", "", "cs/"):
            with self.subTest(name):
                self.assert_refused(packed(self.entries(name=name, local_name=name)), "name isn't plain")

    def test_a_name_twice_is_refused_also_in_other_letters(self):
        for name in ("a.dll", "A.DLL"):
            with self.subTest(name):
                self.assert_refused(packed(self.entries(name=name, local_name=name)), "same name")

    def test_two_answers_for_one_file_are_refused(self):
        self.assert_refused(packed(self.entries(local_name="cs/c.dll")), "differs from the list")
        self.assert_refused(packed(self.entries(flags=0, crc=7)), "isn't what the list says")

        self.assert_refused(packed(self.entries(told=(1, 2, 3))), "differs from the list")
        self.assert_refused(packed(self.entries(signature=b"PK\3\5")), "no header")
        # What the last bytes say and what the large form before them says, and the two numbers of files.
        self.assert_refused(packed(self.entries(), end_says={3: 2}), "two different things")
        self.assert_refused(packed(self.entries(), large=False, end_says={2: 2}), "expected form")

    def test_an_end_that_asks_for_more_is_refused(self):
        for number in (0, 1, 6):
            with self.subTest(number):
                self.assert_refused(packed(self.entries(), end_says={number: 1}), "expected form")

    def test_a_large_form_in_another_place_or_on_another_disk_is_refused(self):
        for says in ({"where_says": {0: 1}}, {"where_says": {1: 7}}, {"where_says": {2: 2}}, {"large_says": {0: 45}},
                     {"large_says": {3: 1}}, {"large_says": {4: 1}}):
            with self.subTest(says):
                self.assert_refused(packed(self.entries(), **says), "expected form")

    def test_links_folders_and_encrypted_files_are_refused(self):
        for wrong, why in (({"outer": 0xA1FF << 16}, "ordinary file"), ({"outer": 0x10}, "ordinary file"),
                           ({"outer": 0x400}, "ordinary file"), ({"outer": 0x40}, "ordinary file"),
                           ({"outer": 0x20}, "ordinary file"), ({"inner": 1}, "ordinary file"),
                           ({"disk": 1}, "ordinary file"),
                           ({"flags": 9}, "unknown way"), ({"method": 12}, "unknown way")):
            with self.subTest(why, **wrong):
                self.assert_refused(packed(self.entries(**wrong)), why)

    def test_data_that_no_file_owns_is_refused(self):
        good = self.entries()
        for package, why in ((packed(good, after=b"x"), "end"), (packed(good, before_end=b"x"), "end"),
                             (packed(self.entries(before=b"hidden")), "between"),
                             (packed(good, before_list=b"hidden"), "between the files and their list"),
                             (packed(good, count=2), "another length"),
                             (packed(good, in_list=b"hidden"), "another length"),
                             (packed(self.entries(tail=b"hidden")), "unpacked"),
                             (packed(self.entries(described=False)), "size and checksum"),
                             (packed(self.entries(extra=b"\x99\x99\1\0x")), "extra"),
                             (packed(self.entries(comment=b"hidden")), "comment")):
            with self.subTest(why):
                self.assert_refused(package, why)
        self.assert_refused(b"hidden" + packed(good), "end|between")

    def test_a_file_that_unpacks_to_more_than_it_says_or_than_is_allowed_is_refused(self):
        content = b"0" * 100000
        self.assert_refused(packed([entry("a.dll", content, size=5)]), "unpacked")
        self.assert_refused(packed([entry("a.dll", content, size=100005)]), "isn't what the list says")
        self.assert_refused(packed([entry("a.dll", content)]), "too large", largest=99999)
        self.assertEqual(self.read(packed([entry("a.dll", content)]), largest=100000), {"a.dll": content})

    def test_something_else_than_a_package_is_refused_and_not_an_error(self):
        good = packed(self.entries())
        for package in (b"", b"MZ", b"PK\5\6" + bytes(18) + b"x", good[:-1], good[100:], good[:-60] + good[-40:]):
            with self.subTest(len(package)):
                self.assert_refused(package, "")

    def test_a_changed_byte_anywhere_is_refused_or_changes_nothing(self):
        # Times and versions in the headers aren't checked, so a change there may pass, but never with other content.
        good = {"a.dll": b"MZ made up", "b.dll": b"MZ too"}
        package = packed([entry(*one) for one in good.items()])
        refused = 0
        for at in range(len(package)):
            changed = package[:at] + bytes([package[at] ^ 0x41]) + package[at + 1:]
            try:
                self.assertEqual(self.read(changed), good, at)
            except msix_files.Refused:
                refused += 1
        self.assertGreater(refused, len(package) * 3 // 4)


class MadeUpPackage(unittest.TestCase):
    """A right package, of which a test can change each part."""

    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.out = self.tmp / "out"
        ours = test_guards.made_up_pe({"mscoree.dll": 1}, 0x14C, managed=1, version=VERSION + ".0")
        self.release = {name: ours for name in check_release.OUR_FILES if name.endswith((".dll", ".exe"))}
        self.release |= {"Other.dll": test_guards.made_up_pe({}), "cs/Other.resources.dll": b"MZ made up",
                         "NSec.Cryptography.dll": b"MZ nsec", "QRCoder.dll": b"MZ qr", "libsodium.dll": b"MZ sodium",
                         "notices/overview.txt": b"made up", "Umbrapen.deps.json": b"{}",
                         "Umbrapen.runtimeconfig.json": self.config(NET)}
        self.listed = self.release.keys() - check_release.OUR_FILES
        self.searched = dict(self.release)  # What check_release.py read.
        self.logos = {name: b"\x89PNG made up " + name.encode() for name in check_package.LOGOS}
        self.identity, self.store = check_package.TEST, False
        self.manifest = self.filled(check_package.TEST)
        self.map: bytes | None = None
        self.content_types = CONTENT_TYPES
        self.packed_files = dict(self.release)  # What the package holds of the release.
        # The control, as the attack test's package has it: a type's name is UTF-8 in a DLL, a text is UTF-16.
        self.attack = {check_package.ATTACK_DLL: ours + b"\0AttackTestSwitch\0" + "UmbrapenPackageTest".encode("utf-16-le"),
                       check_package.MANIFEST: check_package.ATTACK_MANIFEST.read_bytes()}

    def wanted(self, version: str = VERSION) -> check_package.Wanted:
        logos = {name: b"\x89PNG made up " + name.encode() for name in check_package.LOGOS}
        return check_package.Wanted(self.identity, version, NET, self.listed, logos, self.attack)

    @staticmethod
    def put(path: pathlib.Path, content: bytes) -> None:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(content)

    @staticmethod
    def config(net: str) -> bytes:
        names = ("Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App", "Microsoft.AspNetCore.App")
        return json.dumps({"runtimeOptions": {"includedFrameworks": [{"name": n, "version": net} for n in names]}}).encode()

    @staticmethod
    def filled(identity: check_package.Identity, version: str = VERSION) -> bytes:
        return make_package.filled(make_package.TEMPLATE.read_text("utf-8"), identity, version).encode()

    def package(self) -> bytes:
        files = self.packed_files | self.logos | {"AppxManifest.xml": self.manifest}
        files["AppxBlockMap.xml"] = block_map(files) if self.map is None else self.map
        files["[Content_Types].xml"] = self.content_types
        return packed([entry(*one, method=0 if is_stored(one[0]) else 8) for one in files.items()])

    def check(self) -> list[str]:
        # The profile in two pieces, or check_private.py would take it for a real one.
        profile = "C:\\" + r"Users\zebulonq"
        search = building_pc.Search({building_pc.REPOSITORY: {r"C:\quix\feather"}, building_pc.PC: {"QUIXPC-77"},
                                     building_pc.PROFILE: {profile}, building_pc.ACCOUNT: {"zebulonq"}})
        with mock.patch.object(check_package, "SIZES", (1, 10**6)):
            return check_package.check(self.package(), self.list(), self.wanted(), search)

    def list(self) -> dict[str, str]:
        return {name: hashlib.sha256(content).hexdigest() for name, content in self.searched.items()}

    def in_manifest(self, old: str, new: str) -> None:
        self.assertEqual(self.manifest.count(old.encode()), 1, old)
        self.manifest = self.manifest.replace(old.encode(), new.encode())


class PackageGuardCase(MadeUpPackage):
    """The guard on made-up packages, with one thing wrong each time."""

    def test_a_right_package_passes(self):
        self.assertEqual(self.check(), [])

    def test_the_real_identity_passes_where_it_is_asked_for_and_only_there(self):
        # The publisher's name may well be the account's name: allowed in its three places, and nowhere else.
        self.manifest = self.filled(REAL)
        self.assertNotEqual(self.check(), [])
        self.identity = REAL
        self.assertEqual(self.check(), [])
        self.in_manifest('Id="App"', 'Id="zebulonq"')
        self.assertIn("the package's own files hold the account name of the building PC", self.check())

    def test_a_file_too_many_too_few_or_changed_fails(self):
        self.packed_files["Extra.dll"] = b"MZ"
        self.assertEqual(self.check(), ["Extra.dll is in the package, and no list names it"])
        del self.packed_files["Extra.dll"], self.packed_files["Other.dll"]
        self.assertEqual(self.check(), ["Other.dll isn't in the package"])
        self.packed_files["Other.dll"] = b"MZ changed"
        self.assertEqual(self.check(), ["Other.dll isn't the file that the release's guards read"])

    def test_a_searched_release_with_other_files_fails(self):
        self.searched["Extra.dll"] = self.packed_files["Extra.dll"] = b"MZ"
        self.assertIn("the release that was searched didn't hold exactly the listed files", self.check())

    def test_a_signature_or_another_file_of_windows_fails(self):
        for name in ("AppxSignature.p7x", "resources.pri", "AppxMetadata/CodeIntegrity.cat"):
            with self.subTest(name):
                self.packed_files[name] = b"made up"
                self.assertEqual(self.check(), [f"{name} is in the package, and no list names it"])
                del self.packed_files[name]

    def test_another_logo_fails(self):
        self.logos["logos/StoreLogo.png"] = b"\x89PNG drawn for a test"
        self.assertEqual(self.check(), ["logos/StoreLogo.png isn't the picture of this repository"])

    def test_a_pdb_or_createdump_fails_even_when_a_list_names_it(self):
        for name, content, why in (("Umbrapen.pdb", b"x", "a .pdb"), ("Other.txt", b"BSJB", "a .pdb"),
                                   ("cs/CreateDump.exe", b"MZ", "createdump")):
            with self.subTest(name):
                self.searched[name] = self.packed_files[name] = content
                self.listed = self.listed | {name}
                self.assertEqual(self.check(), [f"the package holds {why}: {name}"])
                del self.packed_files[name], self.searched[name]
                self.listed = self.listed - {name}

    def change_ours(self, name: str, content: bytes) -> None:
        self.searched[name] = self.packed_files[name] = content

    def test_another_net_fails(self):
        self.change_ours("Umbrapen.runtimeconfig.json", self.config("10.0.15"))
        self.assertEqual(self.check(), [f"the package doesn't bring exactly .NET {NET}"])
        self.change_ours("Umbrapen.runtimeconfig.json", b'{"runtimeOptions": {"framework": {"name": "x"}}}')
        self.assertEqual(self.check(), [f"the package doesn't bring exactly .NET {NET}"])

    def test_a_program_of_another_version_or_for_another_pc_fails(self):
        self.change_ours("Umbrapen.dll", test_guards.made_up_pe(version="1.2.2.0"))
        self.assertEqual(self.check(), [f"Umbrapen.dll doesn't say version {VERSION}"])
        self.change_ours("Umbrapen.dll", test_guards.made_up_pe(machine=0xAA64, version=VERSION + ".0"))
        self.assertEqual(self.check(), ["Umbrapen.dll isn't for x64"])
        self.change_ours("Umbrapen.dll", b"MZ")
        self.assertEqual(self.check(), ["Umbrapen.dll can't be read as a Windows program file"])

    def test_the_manifests_of_the_test_packages_are_refused(self):
        """The control: these were accepted by Windows, and none of them may pass for a release."""
        for path in sorted(STORE_TEST.glob("*/AppxManifest.xml")):
            for with_comments in (True, False):
                with self.subTest(path.parent.name, with_comments=with_comments):
                    text = path.read_text("utf-8")
                    self.manifest = (text if with_comments else re.sub("<!--.*?-->", "", text, flags=re.DOTALL)).encode()
                    self.assertTrue([line for line in self.check() if line.startswith("manifest: ")])
        self.assertEqual(len(list(STORE_TEST.glob("*/AppxManifest.xml"))), 4)

    def test_the_mark_or_the_identity_of_the_attack_test_fails_in_any_file(self):
        """Rule F6 of docs/own-network-check.md, on a release whose own list says that all is well."""
        for name in ("Umbrapen.Platform.dll", "Umbrapen.dll", "Umbrapen.exe", "Umbrapen.deps.json", "Other.dll",
                     "notices/overview.txt"):
            right = self.release[name]
            for text, what in (("AttackTestSwitch", check_package.SWITCH), ("UmbrapenPackageTest", check_package.IDENTITY),
                               ("umbrapenPACKAGEtest", check_package.IDENTITY)):
                for encoding in ("utf-8", "utf-16-le"):
                    with self.subTest(name, text=text, encoding=encoding):
                        self.change_ours(name, right + text.encode(encoding))
                        self.assertEqual(self.check(), [f"the package holds {what}, in {name}"])
            self.change_ours(name, right)
        self.assertEqual(self.check(), [])

    def test_the_attack_tests_own_package_fails_for_both_reasons(self):
        self.change_ours(check_package.ATTACK_DLL, self.attack[check_package.ATTACK_DLL])
        self.manifest = self.attack[check_package.MANIFEST]
        found = self.check()
        for what, file in ((check_package.SWITCH, check_package.ATTACK_DLL),
                           (check_package.IDENTITY, check_package.ATTACK_DLL), (check_package.IDENTITY, "AppxManifest.xml")):
            self.assertIn(f"the package holds {what}, in {file}", found)

    def test_the_identity_of_the_attack_test_fails_also_when_it_is_the_one_asked_for(self):
        self.identity = check_package.Identity("UmbrapenPackageTest", "CN=UmbrapenPackageTest", "Made up for a test")
        self.manifest = self.filled(self.identity)
        self.assertEqual(self.check(), [f"the package holds {check_package.IDENTITY}, in AppxManifest.xml"])

    def test_a_control_without_the_mark_or_the_identity_fails(self):
        """Then finding none in the package would mean nothing."""
        dll, manifest = self.attack[check_package.ATTACK_DLL], self.attack[check_package.MANIFEST]
        switch, identity = b"AttackTestSwitch", "UmbrapenPackageTest".encode("utf-16-le")
        for file, content, missing in (
                (check_package.ATTACK_DLL, dll.replace(switch, b"x"), check_package.SWITCH),
                (check_package.ATTACK_DLL, dll.replace(identity, b"x"), check_package.IDENTITY),
                (check_package.MANIFEST, manifest.replace(b"UmbrapenPackageTest", b"x"), check_package.IDENTITY)):
            with self.subTest(file, missing=missing), mock.patch.dict(self.attack, {file: content}):
                self.assertEqual(self.check(), [f"the search misses {missing} in {file} of the attack test's package"])

    def test_each_change_of_the_manifest_is_named(self):
        rule = 'LocalPortMin="47810" LocalPortMax="47810"'
        for old, new, where in (
                (f'Version="{VERSION}.0"', 'Version="1.2.4.0"', "Package/Identity"),
                ('ProcessorArchitecture="x64"', 'ProcessorArchitecture="arm64"', "Package/Identity"),
                ('MinVersion="10.0.22000.0"', 'MinVersion="10.0.19041.0"', "Package/Dependencies/TargetDeviceFamily"),
                ('<rescap:Capability Name="runFullTrust" />', '<rescap:Capability Name="allowElevation" />',
                 "Package/Capabilities/Capability"),
                ('<rescap:Capability Name="runFullTrust" />', '<rescap:Capability Name="runFullTrust" />'
                 '<Capability Name="internetClientServer" />', "Package/Capabilities"),
                (rule, 'LocalPortMin="47810" LocalPortMax="47811"', "FirewallRules/Rule"),
                (rule, 'LocalPortMin="1" LocalPortMax="47810"', "FirewallRules/Rule"),
                (rule, "", "FirewallRules/Rule"),
                (rule, rule + ' RemotePortMin="1"', "FirewallRules/Rule"),
                ('Profile="private"', 'Profile="all"', "FirewallRules/Rule"),
                ('Direction="in"', 'Direction="out"', "FirewallRules/Rule"),
                ('IPProtocol="TCP"', 'IPProtocol="UDP"', "FirewallRules/Rule"),
                ('<desktop2:FirewallRules Executable="Umbrapen.exe">',
                 '<desktop2:FirewallRules Executable="Other.exe">', "Extension/FirewallRules"),
                ("</desktop2:FirewallRules>", '<desktop2:Rule Direction="in" IPProtocol="TCP" Profile="private" />'
                 "</desktop2:FirewallRules>", "Extension/FirewallRules"),
                ("</uap:VisualElements>", '</uap:VisualElements><Extensions><uap:Extension Category="windows.protocol">'
                 '<uap:Protocol Name="umbrapen" /></uap:Extension></Extensions>', "Applications/Application"),
                ('uap10:TrustLevel="mediumIL"', 'uap10:TrustLevel="mediumIL" uap10:Parameters="--mirror-screen"',
                 "Applications/Application"),
                ("<DisplayName>Umbrapen</DisplayName>", "<DisplayName>Other</DisplayName>",
                 "Package/Properties/DisplayName"),
                ("</Applications>", "words</Applications>", "Package/Applications")):
            with self.subTest(new):
                self.manifest = self.filled(check_package.TEST)
                if old == "</uap:VisualElements>":  # It is an empty element in the template.
                    whole = re.search(r"<uap:VisualElements[^>]*/>", self.manifest.decode())[0]
                    self.in_manifest(whole, whole + new.removeprefix(old))
                else:
                    self.in_manifest(old, new)
                found = self.check()
                self.assertTrue(any(line.startswith("manifest: ") and where in line for line in found), found)

    def test_what_a_reader_of_the_manifest_would_skip_is_refused(self):
        for old, new in (("<Properties>", "<!-- C:\\made\\up --><Properties>"), ("<Properties>", "<?made up?><Properties>"),
                         ("<Properties>", "<![CDATA[ ]]><Properties>"),
                         ("<Package", '<!DOCTYPE Package [<!ENTITY a "b">]><Package'),
                         ("<Package", '<Package xmlns:more="made up"'), ('encoding="utf-8"', 'encoding="iso-8859-1"'),
                         ('encoding="utf-8"', 'encoding="utf-16"')):
            with self.subTest(new):
                self.manifest = self.filled(check_package.TEST)
                self.in_manifest(old, new)
                self.assertTrue([line for line in self.check() if line.startswith("manifest: ")])
        self.manifest = b"\xff\xfe<"
        self.assertTrue([line for line in self.check() if line.startswith("manifest: ")])

    def test_a_list_of_blocks_that_says_something_else_fails(self):
        # One file of more than one piece, which also has the hash of the whole.
        self.searched["Other.dll"] = self.packed_files["Other.dll"] = b"MZ" + bytes(65536)
        files = self.packed_files | self.logos | {"AppxManifest.xml": self.manifest}
        right = block_map(files)
        self.assertEqual((right.count(b"FileHash"), self.check()), (1, []))
        whole, other = (base64.b64encode(hashlib.sha256(some).digest())
                        for some in (files["Other.dll"], files["QRCoder.dll"]))
        more = files | {"Extra.dll": b"MZ"}
        wrong_maps = (right.replace(b"BlockMap", b"Made"), right.replace(b" xmlns:b4", b' xmlns:more="made up" xmlns:b4'),
                      right.replace(whole, other), right.replace(b"<b4:FileHash", b"<Block"),
                      re.sub(rb"<b4:FileHash[^>]*>", b"", right), right.replace(b'Size="65538"', b'Size="65539"'),
                      right.replace(other, whole), right.replace(b"2021/blockmap", b"2022/blockmap"),
                      right.replace(b' IgnorableNamespaces="b4"', b""), right.replace(b"<Block ", b'<Block Made="up" ', 1),
                      # The packed sizes: one that is wrong, isn't a number, is missing, or stands where none belongs.
                      right.replace(b'" Size="1"/>', b'" Size="2"/>'), right.replace(b'" Size="1"/>', b'" Size="+1"/>'),
                      right.replace(b'" Size="1"/>', b'"/>'), right.replace(b"<b4:FileHash ", b'<b4:FileHash Made="1" '),
                      re.sub(rb'" Size="(\d\d+)"/>', lambda size: b'" Size="%d"/>' % (int(size[1]) - 1), right, count=1),
                      re.sub(rb'(Name="logos[^>]*><Block )', rb'\1Size="9" ', right, count=1))
        for wrong in (block_map(more), block_map(dict(list(files.items())[1:])),
                      block_map(files | {"Other.dll": b"MZ other"}), right.replace(b'Size="', b'Made="up" Size="', 1),
                      right.replace(b"xmlenc#sha256", b"xmlenc#sha512"), right.replace(b"</BlockMap>", b"up</BlockMap>"),
                      right.replace(b'LfhSize="', b'LfhSize="1', 1), b"made up", *wrong_maps):
            with self.subTest(len(wrong)):
                self.assertNotEqual(wrong, right)
                self.map = wrong
                self.assertEqual(self.check(), ["AppxBlockMap.xml isn't exactly a list of the package's files"])

    def test_content_types_that_say_something_else_fail(self):
        for old, new in ((b"<Default ", b'<Default Made="up" '), (b'"/AppxBlockMap.xml"', b'"/Made.xml"'),
                         (b"application/x-msdownload", b"text/plain"), (b"</Types>", b"up</Types>"),
                         (b"Types", b"Made"), (b"<Types ", b'<Types Made="up" '), (b"<Types ", b'<Types xmlns:a="b" '),
                         (b'<Default Extension="png" ContentType="image/png" />', b""),
                         (b'<Default Extension="png"', b'<Default Extension="pri"'),
                         (b"<Override", b'<Default Extension="pri" ContentType="text/plain" /><Override'),
                         (b"<Override", b'<Default Extension="png" ContentType="image/png" /><Override'),
                         (b'<Default Extension="png" ContentType="image/png" />',
                          b'<Default Extension="png" ContentType="image/png"><a /></Default>')):
            with self.subTest(new):
                self.assertIn(old, CONTENT_TYPES)
                self.content_types = CONTENT_TYPES.replace(old, new) if old == b"Types" else CONTENT_TYPES.replace(old, new, 1)
                self.assertEqual(self.check(),
                                 ["[Content_Types].xml isn't the one that makeappx writes for these kinds of files"])

    def test_a_path_or_a_name_of_this_pc_in_the_packages_own_files_fails(self):
        right = self.content_types
        for value, kind in ((r"C:\quix\feather", "the repository folder"), ("QUIXPC-77", "the PC's name")):
            with self.subTest(kind):
                self.content_types = right.replace(b"x-msdownload", value.encode())
                self.assertIn(f"the package's own files hold {kind} of the building PC", self.check())
        self.content_types = right.replace(b"x-msdownload", rb"D:\some\folder\x.dll")
        self.assertIn("the package's own files hold a path of a PC", self.check())

    def test_a_size_out_of_range_fails(self):
        for sizes in ((10**6, 10**7), (1, 100)):
            with (self.subTest(sizes), mock.patch.object(check_package, "SIZES", sizes)):
                search = building_pc.Search({})
                self.assertTrue(any("in size" in line for line in
                                    check_package.check(self.package(), self.list(), self.wanted(), search)))

    def test_a_search_that_cannot_be_trusted_fails(self):
        search = building_pc.Search({})
        self.assertTrue(search.problems)
        with mock.patch.object(check_package, "SIZES", (1, 10**6)):
            self.assertEqual(check_package.check(self.package(), self.list(), self.wanted(), search), search.problems)

    def test_a_version_that_the_store_refuses_fails(self):
        for version in ("0.9.0", "1.2", "1.2.3.4", "1.2.3-beta"):
            with self.subTest(version), mock.patch.object(check_package, "SIZES", (1, 10**6)):
                self.assertIn("the version isn't three numbers, the first of them not 0",
                              check_package.check(self.package(), self.list(), self.wanted(version), building_pc.Search({})))

    def test_a_broken_package_is_one_finding(self):
        with mock.patch.object(self, "package", lambda: b"PK made up"):
            self.assertEqual(len(self.check()), 1)

    def test_no_name_from_the_package_tells_the_account(self):
        self.packed_files["zebulonq.dll"] = b"MZ"
        found = self.check()
        self.assertTrue(found)
        self.assertNotIn("zebulonq", "\n".join(found))


class IdentityCase(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.file = self.tmp / "identity.local.json"

    def write(self, **fields: object) -> None:
        self.file.write_text(json.dumps({"name": REAL.name, "publisher": REAL.publisher,
                                         "publisherDisplayName": REAL.shown} | fields), encoding="utf-8")

    def test_a_real_one_is_read(self):
        self.write()
        self.assertEqual(check_package.identity_from(self.file), REAL)
        with mock.patch.object(check_package, "LOCAL_IDENTITY", self.file):
            self.assertEqual(check_package.identity_for("--store"), REAL)
            self.assertEqual(check_package.identity_for("--test"), check_package.TEST)
            with self.assertRaises(check_package.BadIdentity):
                check_package.identity_for("--Test")

    def test_a_made_up_one_and_a_placeholder_are_refused(self):
        for fields in ({"name": "UmbrapenPackageTest"}, {"name": "UmbrapenPenTestPackage"}, {"name": check_package.TEST.name},
                       {"publisher": "CN=UmbrapenPackageTest"}, {"publisher": check_package.TEST.publisher},
                       {"publisherDisplayName": "Made up for a test"}, {"publisherDisplayName": "{{PUBLISHER_SHOWN}}"},
                       {"publisherDisplayName": "PLACEHOLDER"}, {"publisherDisplayName": ""}, {"publisherDisplayName": 7},
                       {"publisher": "Quix"}, {"name": "a b"}, {"name": "ab"}, {"more": "x"}):
            with self.subTest(**fields):
                self.write(**fields)
                with self.assertRaises(check_package.BadIdentity) as raised:
                    check_package.identity_from(self.file)
                self.assertNotIn("Quix", str(raised.exception))

    def test_the_sample_texts_of_the_how_to_are_refused(self):
        how_to = (ROOT / "agent/packaging/release/README.md").read_text(encoding="utf-8")
        sample = json.loads(re.search(r"```json\n(.*?)```", how_to, re.DOTALL)[1])
        self.assertEqual(sample.keys(), {"name", "publisher", "publisherDisplayName"})
        for field, text in sample.items():
            with self.subTest(field):
                self.write(**{field: text})
                with self.assertRaisesRegex(check_package.BadIdentity, "placeholder"):
                    check_package.identity_from(self.file)

    def test_a_publisher_of_another_form_is_refused_with_what_to_do(self):
        guid = REAL.publisher[3:]
        for publisher in ("CN=", "CN=Quix", guid, f"CN={guid}, O=Quix", f"CN={guid[:-1]}", f"CN={{{guid}}}", f"cn={guid}",
                          f"O=CN={guid}"):
            with self.subTest(publisher):
                self.write(publisher=publisher)
                with self.assertRaisesRegex(check_package.BadIdentity, "change PUBLISHER in check_package.py"):
                    check_package.identity_from(self.file)

    def test_no_file_or_an_unreadable_one_is_refused(self):
        for content in (None, "{", "[]", '"x"'):
            with self.subTest(content):
                if content is not None:
                    self.file.write_text(content, encoding="utf-8")
                with self.assertRaises(check_package.BadIdentity):
                    check_package.identity_from(self.file)

    def test_a_name_that_only_contains_the_letters_is_real(self):
        for shown in ("Contest Studio", "Testarossa", "Latest"):
            self.write(publisherDisplayName=shown)
            self.assertEqual(check_package.identity_from(self.file).shown, shown)


class TreeCase(unittest.TestCase):
    """--store asks for the recorded full check of exactly this tree."""

    def setUp(self) -> None:
        self.root = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.root, ignore_errors=True)
        self.git("init", "-q")
        (self.root / "a.txt").write_text("a\n", encoding="utf-8")
        (self.root / ".gitignore").write_text("ignored\n", encoding="utf-8")
        self.git("add", "-A")
        self.git("commit", "-qm", "a")
        self.record = self.root / ".git" / "check-full" / self.git("write-tree")
        self.record.parent.mkdir()
        self.record.write_text("check full: PASSED\n", encoding="utf-8")

    def git(self, *args: str) -> str:
        env = {name: value for name, value in os.environ.items() if not name.startswith("GIT_")}
        return subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c",
                               "commit.gpgsign=false", *args], cwd=self.root, env=env, capture_output=True, text=True,
                              check=True).stdout.strip()

    def test_a_clean_tree_with_its_record_passes(self):
        (self.root / "ignored").write_text("x", encoding="utf-8")
        self.assertEqual(check_package.problems_of_tree(self.root), [])
        with mock.patch.dict(os.environ, {"GIT_DIR": str(self.root / "elsewhere")}):
            self.assertEqual(check_package.problems_of_tree(self.root), [])

    def test_no_record_or_another_ones_fails(self):
        no_record = ["no passed full check of this tree is recorded: run bash scripts/check.sh full"]
        self.record.write_text("made up\n", encoding="utf-8")
        self.assertEqual(check_package.problems_of_tree(self.root), no_record)
        self.record.rename(self.record.with_name("0" * 40))
        self.assertEqual(check_package.problems_of_tree(self.root), no_record)

    def test_an_unclean_tree_fails(self):
        unclean = "the worktree isn't clean: commit everything first"
        (self.root / "new.txt").write_text("x", encoding="utf-8")
        self.git("config", "status.showUntrackedFiles", "no")
        self.assertEqual(check_package.problems_of_tree(self.root), [unclean])
        (self.root / "new.txt").unlink()
        (self.root / "a.txt").write_text("b\n", encoding="utf-8")
        self.assertEqual(check_package.problems_of_tree(self.root), [unclean])
        self.git("update-index", "--assume-unchanged", "a.txt")
        self.assertEqual(check_package.problems_of_tree(self.root), [unclean])


class TestedCase(unittest.TestCase):
    def test_the_libraries_must_be_those_that_the_tests_ran_with(self):
        folder = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, folder, ignore_errors=True)
        files = {name: b"MZ " + name.encode() for name in check_package.TESTED}
        for name, place in check_package.TESTED.items():
            PackageGuardCase.put(folder / place, files[name])
        self.assertEqual(check_package.problems_of_tested(files, folder), [])
        self.assertEqual(check_package.problems_of_tested(files | {"QRCoder.dll": b"MZ other"}, folder),
                         ["QRCoder.dll isn't the one that the tests ran with"])
        (folder / check_package.TESTED["libsodium.dll"]).unlink()
        self.assertEqual(check_package.problems_of_tested(files, folder),
                         ["libsodium.dll isn't the one that the tests ran with"])


class MainCase(MadeUpPackage):
    """The command as check.sh runs it, with a made-up repository, release and identity."""
    NOT_YET = "no package may go to the Store yet: READY_FOR_STORE in check_package.py says why"
    UNCLEAN = "the worktree isn't clean: commit everything first"
    NO_RECORD = "no passed full check of this tree is recorded: run bash scripts/check.sh full"

    def setUp(self) -> None:
        super().setUp()
        self.tree = TreeCase()
        self.tree.setUp()
        self.addCleanup(self.tree.doCleanups)
        self.tests = self.tmp / "tests"
        for name, place in check_package.TESTED.items():
            self.put(self.tests / place, self.release[name])
        self.local = self.tmp / "identity.local.json"
        self.local.write_text(json.dumps({"name": REAL.name, "publisher": REAL.publisher,
                                          "publisherDisplayName": REAL.shown}), encoding="utf-8")
        self.file, self.file_list = self.tmp / "made.msix", self.tmp / "list.json"
        self.control = self.tmp / "control.dll"
        self.control.write_bytes(self.attack[check_package.ATTACK_DLL])
        self.ready = True

    def main(self, *args: str) -> tuple[int, str]:
        self.file.write_bytes(self.package())
        self.file_list.write_text(json.dumps(self.list()), encoding="utf-8")
        logos = {name: self.tmp / name for name in self.logos}
        for name, path in logos.items():
            self.put(path, self.logos[name])
        search = building_pc.Search({building_pc.REPOSITORY: {r"C:\quix\feather"}, building_pc.PC: {"QUIXPC-77"},
                                     building_pc.PROFILE: {"C:\\" + r"Users\zebulonq"}, building_pc.ACCOUNT: {"zebulonq"}})
        out, err = io.StringIO(), io.StringIO()
        with (mock.patch.multiple(check_package, ROOT=self.tree.root, LOGOS=logos, SIZES=(1, 10**6), TESTS=self.tests,
                                  LOCAL_IDENTITY=self.local, READY_FOR_STORE=self.ready),
              mock.patch.multiple(check_package.check_self_contained, pins=lambda _: (VERSION, NET),
                                  listed_names=lambda _: self.listed),
              mock.patch.multiple(building_pc, values=lambda _: {}, Search=lambda _: search),
              contextlib.redirect_stdout(out), contextlib.redirect_stderr(err)):
            code = check_package.main(list(args))
        self.assertEqual(err.getvalue(), "")
        return code, out.getvalue()

    def run_kind(self, kind: str) -> tuple[int, str]:
        self.manifest = self.filled(REAL if kind == "--store" else check_package.TEST)
        return self.main(str(self.file), str(self.file_list), str(self.control), kind)

    def test_a_right_package_of_each_kind_passes_with_its_hash(self):
        for kind, note in (("--test", "can't be uploaded"), ("--store", "not on the packaged Umbrapen DLLs")):
            with self.subTest(kind):
                code, out = self.run_kind(kind)
                self.assertEqual(code, 0, out)
                self.assertIn(hashlib.sha256(self.file.read_bytes()).hexdigest(), out)
                self.assertIn(note, out)
                self.assertNotIn("Quix", out)
        self.assertEqual(self.main("--tree"), (0, ""))

    def test_the_store_and_the_tree_are_refused_while_the_switch_is_off(self):
        self.assertIs(check_package.READY_FOR_STORE, False)  # What is committed.
        self.ready = False
        self.assertEqual(self.run_kind("--store"), (1, self.NOT_YET + "\n"))
        self.assertEqual(self.main("--tree"), (1, self.NOT_YET + "\n"))
        self.assertEqual(self.run_kind("--test")[0], 0)

    def test_the_store_needs_a_clean_tree_with_its_record_and_a_test_package_does_not(self):
        self.tree.record.unlink()
        self.assertEqual(self.run_kind("--store"), (1, self.NO_RECORD + "\n"))
        self.assertEqual(self.main("--tree"), (1, self.NO_RECORD + "\n"))
        self.assertEqual(self.run_kind("--test")[0], 0)
        (self.tree.root / "new.txt").write_text("x", encoding="utf-8")
        self.assertEqual(self.run_kind("--store"), (1, self.UNCLEAN + "\n"))
        self.assertEqual(self.main("--tree"), (1, self.UNCLEAN + "\n"))
        self.assertEqual(self.run_kind("--test")[0], 0)

    def test_the_store_needs_the_dlls_that_the_tests_ran_with(self):
        self.put(self.tests / check_package.TESTED["QRCoder.dll"], b"MZ other")
        self.assertEqual(self.run_kind("--store"), (1, "QRCoder.dll isn't the one that the tests ran with\n"))
        self.assertEqual(self.run_kind("--test")[0], 0)

    def test_a_package_with_a_problem_fails_for_both_and_shows_no_hash(self):
        self.packed_files["QRCoder.dll"] = b"MZ other"
        for kind in ("--test", "--store"):
            with self.subTest(kind):
                code, out = self.run_kind(kind)
                self.assertEqual(code, 1)
                self.assertIn("QRCoder.dll", out)
                self.assertNotIn("SHA-256 of the checked package", out)

    def test_a_package_with_the_other_identity_fails(self):
        self.manifest = self.filled(check_package.TEST)
        code, out = self.main(str(self.file), str(self.file_list), str(self.control), "--store")
        self.assertEqual(code, 1)
        self.assertIn("manifest: ", out)
        self.manifest = self.filled(REAL)
        code, out = self.main(str(self.file), str(self.file_list), str(self.control), "--test")
        self.assertIn("manifest: ", out)
        self.assertEqual(code, 1)
        self.assertNotIn("Quix", out)

    def test_a_missing_identity_says_what_to_do(self):
        self.local.unlink()
        code, out = self.run_kind("--store")
        self.assertEqual(code, 1)
        self.assertIn("README.md says how to make it", out)

    def test_an_error_shows_neither_its_text_nor_a_path(self):
        missing = str(self.tmp / "zebulonq" / "gone.msix")
        for package, control in ((missing, self.control), (self.file, missing)):
            with self.subTest(package == missing):
                self.assertEqual(self.main(str(package), str(self.file_list), str(control), "--test"),
                                 (1, "the guard stopped on an error: FileNotFoundError\n"))
        for args in ((), ("--store",), (missing, missing, "--test"), (missing, missing, missing, "--test", "more")):
            with self.subTest(args):
                self.assertEqual(self.main(*args), (1, "the guard stopped on an error: ValueError\n"))


class MakingCase(unittest.TestCase):
    """What fills the manifest and calls Microsoft's tool, which is a stand-in here."""

    def setUp(self) -> None:
        self.tmp = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.out, self.package = self.tmp / "out", self.tmp / "package" / "Umbrapen-test.msix"
        PackageGuardCase.put(self.out / "cs" / "a.dll", b"MZ")
        self.tool = self.tmp / "makeappx.exe"
        self.tool.write_bytes(b"MZ")
        self.calls: list[list[str]] = []
        self.staged: dict[str, bytes] = {}
        self.signed = True

    def test_a_tool_without_microsofts_signature_is_never_started(self):
        self.signed = False
        self.assertEqual(self.make(), (1, "makeappx doesn't have Microsoft's valid signature\n"))
        self.assertEqual(self.calls, [])

    def test_only_a_valid_signature_of_microsoft_counts(self):
        right = f"Valid\n{make_package.MICROSOFT}\n"
        for said, code, good in ((right, 0, True), (right, 1, False), (right.replace("Valid", "HashMismatch"), 0, False),
                                 ("Valid\nCN=Made Up\n", 0, False), ("NotSigned\n\n", 0, False), ("", 0, False),
                                 (right + "more\n", 0, False)):
            done = types.SimpleNamespace(returncode=code, stdout=said, stderr="")
            with (self.subTest(said, code=code), mock.patch.dict(os.environ, {"SystemRoot": "made-up"}),
                  mock.patch.object(make_package.subprocess, "run", return_value=done)):
                self.assertEqual(make_package.is_microsofts(self.tool), good)

    @unittest.skipUnless(sys.platform == "win32", "asks Windows")
    def test_windows_itself_is_asked(self):
        self.assertFalse(make_package.is_microsofts(self.tool))
        # The control.
        shell = pathlib.Path(os.environ["SystemRoot"], "System32", "WindowsPowerShell", "v1.0", "powershell.exe")
        with mock.patch.object(make_package, "MICROSOFT", make_package.MICROSOFT.replace(
                "CN=Microsoft Corporation", "CN=Microsoft Windows")):
            self.assertTrue(make_package.is_microsofts(shell))

    def test_the_newer_powershells_folder_of_commands_is_not_passed_on(self):
        # Tried on 2026-12-27 from PowerShell 7: with its PSModulePath, Windows' own can't load the command.
        done = types.SimpleNamespace(returncode=1, stdout="", stderr="")
        with (mock.patch.dict(os.environ, {"SystemRoot": "made-up", "PSModulePath": "made-up"}),
              mock.patch.object(make_package.subprocess, "run", return_value=done) as run):
            make_package.is_microsofts(self.tool)
        self.assertNotIn("PSMODULEPATH", [name.upper() for name in run.call_args.kwargs["env"]])
        self.assertEqual(run.call_args.kwargs["env"]["SIGNED"], str(self.tool))

    def make(self, *argv: str, code: int = 0) -> tuple[int, str]:
        def run(command: list[str], **_: object) -> types.SimpleNamespace:
            self.calls.append(command)
            folder = pathlib.Path(command[command.index("/d") + 1])
            self.staged = {name: path.read_bytes() for name, path in check_release.files_in(folder)[0].items()}
            if not code:
                pathlib.Path(command[command.index("/p") + 1]).write_bytes(b"PK")
            return types.SimpleNamespace(returncode=code, stdout="error 0x80080204 in " + str(self.tmp), stderr="")

        out = io.StringIO()
        with (contextlib.redirect_stdout(out), mock.patch.object(make_package.subprocess, "run", run),
              mock.patch.object(make_package, "is_microsofts", lambda tool: self.signed and tool == self.tool),
              mock.patch.object(make_package, "makeappx", lambda: self.tool)):
            result = make_package.main(list(argv) or [str(self.out), str(self.package), "--test"])
        return result, out.getvalue()

    def test_it_packs_the_release_the_logos_and_the_filled_manifest(self):
        self.assertEqual(self.make(), (0, ""))
        # Nothing more: /nv would skip the tool's own look at the manifest.
        self.assertEqual(self.calls, [[str(self.tool), "pack", "/d", str(self.package.parent / "files"), "/p",
                                       str(self.package)]])
        self.assertEqual(self.staged.keys(), {"cs/a.dll", "AppxManifest.xml", *check_package.LOGOS})
        self.assertIn(check_package.TEST.publisher.encode(), self.staged["AppxManifest.xml"])
        for name, source in check_package.LOGOS.items():
            self.assertEqual(self.staged[name], (ROOT / source).read_bytes())
        self.assertEqual([path.name for path in self.package.parent.iterdir()], [self.package.name])

    def test_a_failure_tells_the_number_and_no_path(self):
        code, said = self.make(code=1)
        self.assertEqual(code, 1)
        self.assertIn("0x80080204", said)
        self.assertNotIn(self.tmp.name, said)

    def test_an_older_package_is_never_written_over(self):
        PackageGuardCase.put(self.package, b"PK old")
        self.assertEqual(self.make()[0], 1)
        self.assertEqual((self.calls, self.package.read_bytes()), ([], b"PK old"))

    def test_nothing_is_packed_for_the_store_and_no_identity_read_while_the_switch_is_off(self):
        store = (str(self.out), str(self.package), "--store")
        with mock.patch.object(check_package, "identity_from", return_value=REAL) as read:
            with mock.patch.object(check_package, "READY_FOR_STORE", False):
                self.assertEqual(self.make(*store), (1, MainCase.NOT_YET + "\n"))
                self.assertEqual((read.call_count, self.calls, self.package.parent.exists()), (0, [], False))
            with mock.patch.object(check_package, "READY_FOR_STORE", True):  # The control.
                self.assertEqual(self.make(*store), (0, ""))
        self.assertIn(REAL.publisher.encode(), self.staged["AppxManifest.xml"])

    def test_no_switch_or_a_missing_identity_packs_nothing(self):
        with mock.patch.multiple(check_package, LOCAL_IDENTITY=self.tmp / "none.json", READY_FOR_STORE=True):
            for argv in ((), ("--store",), ("--made-up",), ("--test", "--store")):
                with self.subTest(argv):
                    self.assertEqual(self.make(str(self.out), str(self.package), *argv)[0], 1)
        self.assertEqual(self.calls, [])

    def test_signs_in_a_name_are_written_as_xml(self):
        odd = check_package.Identity("a.b", 'CN="Q & <R>"', "Q & <R>")
        text = make_package.filled(make_package.TEMPLATE.read_text("utf-8"), odd, VERSION)
        self.assertEqual(check_package.problems_of_manifest(text.encode(), odd, VERSION), [])

    def test_a_placeholder_that_nobody_filled_is_an_error(self):
        with self.assertRaises(ValueError):
            make_package.filled("{{NAME}} {{MADE_UP}}", check_package.TEST, VERSION)


class RepositoryCase(unittest.TestCase):
    """What the guard has in itself, against the files that say it first."""

    def test_the_port_is_the_programs(self):
        source = (ROOT / "agent/src/App/ConnectionParts.cs").read_text("utf-8")
        self.assertEqual(re.findall(r"const int Port = (\d+);", source), [check_package.PORT])

    def test_the_marks_of_the_attack_test_are_the_programs_and_its_manifests(self):
        switch, identity = (check_package.ATTACK_MARKS[kind] for kind in (check_package.SWITCH, check_package.IDENTITY))
        sources = {path.name: path.read_text("utf-8-sig") for path in (ROOT / "agent/src").rglob("*.cs")
                   if not {"bin", "obj"} & set(path.parts)}
        source = sources.pop("AttackTestSwitch.cs")
        self.assertRegex(source, rf"\A#if ATTACK_TEST\n(?s:.*)class {switch}\n(?s:.*)const string Identity = \"{identity}\";"
                                 r"(?s:.*)\n#endif\n\Z")
        self.assertIn(f'<Identity Name="{identity}"', check_package.ATTACK_MANIFEST.read_text("utf-8"))
        # Anywhere else they would be in an ordinary build too. The one use is where the switch is.
        self.assertEqual([name for name, text in sources.items() if identity in text], [])
        self.assertEqual([name for name, text in sources.items() if switch in text], ["Firewall.cs"])
        self.assertRegex(sources["Firewall.cs"], rf"#if ATTACK_TEST\n.* = {switch}\.Identity;\n#else\n.* = null;\n#endif\n")

    def test_a_release_with_the_attack_tests_switch_never_builds_in_the_releases_folder(self):
        """The attack test's package is a self-contained release too. MSBuild takes the last path whose condition holds."""
        props = ElementTree.parse(ROOT / "agent/Directory.Build.props").getroot()
        paths = [(group.get("Condition"), group.findtext("ArtifactsPath")) for group in props.iter("PropertyGroup")
                 if group.find("ArtifactsPath") is not None]
        self.assertEqual(paths, [("'$(SelfContainedRelease)' == 'true'", "$(MSBuildThisFileDirectory)artifacts"),
                                 ("'$(UmbrapenAttackTest)' == 'true'", "$(MSBuildThisFileDirectory)artifacts/attack-test")])

    def test_the_logos_are_there_in_their_sizes(self):
        for (name, source), size in zip(check_package.LOGOS.items(), (100, 300, 88), strict=True):
            with self.subTest(name):
                content = (ROOT / source).read_bytes()
                self.assertEqual(struct.unpack_from(">II", content, 16), (size, size))

    def test_the_repository_holds_placeholders_and_no_identity(self):
        template = make_package.TEMPLATE.read_text("utf-8")
        for mark in ("{{NAME}}", "{{PUBLISHER}}", "{{PUBLISHER_SHOWN}}", "{{VERSION}}"):
            self.assertEqual(template.count(mark), 1, mark)
        file = check_package.LOCAL_IDENTITY.relative_to(ROOT).as_posix()
        self.assertIn("/" + file, (ROOT / ".gitignore").read_text("utf-8").splitlines())

    def test_every_listed_name_can_be_in_a_package(self):
        names = check_package.check_self_contained.listed_names(ROOT) | check_release.OUR_FILES | set(check_package.OWN)
        self.assertEqual([name for name in names if not msix_files.is_plain(name)], [])


if __name__ == "__main__":
    unittest.main()
