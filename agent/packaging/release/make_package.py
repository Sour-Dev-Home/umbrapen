"""Makes the .msix from the finished self-contained release. It doesn't sign, install or upload anything.

Usage: make_package.py OUTPUT_DIR PACKAGE --test|--store

Only `bash scripts/check.sh package` runs it, after the guards of the release have passed, and check_package.py reads the
result. PACKAGE is written into a folder that must not exist yet, so an old package can't be taken for the new one.
It prints no path, because a public log may hold its output.
"""

from __future__ import annotations

import os
import pathlib
import re
import shutil
import subprocess
import sys

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "guards"))
import check_package  # noqa: E402
import check_release  # noqa: E402
import check_self_contained  # noqa: E402

TEMPLATE = HERE / "AppxManifest.template.xml"
# DEPENDENCIES.md. The version that was tried (docs/raw-sources/ms-msix-firewall-rule-for-loose-files.md).
SDK = "10.0.26100.0"
MICROSOFT = "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"


def makeappx() -> pathlib.Path:
    return pathlib.Path(os.environ["ProgramFiles(x86)"], "Windows Kits", "10", "bin", SDK, "x64", "makeappx.exe")


def is_microsofts(tool: pathlib.Path) -> bool:
    """Whether Windows finds Microsoft's valid signature on the program. That says who made it, and not which program or
    version it is: only its folder says that. Reads only, and needs no special rights."""
    shell = pathlib.Path(os.environ["SystemRoot"], "System32", "WindowsPowerShell", "v1.0", "powershell.exe")
    # Without PSModulePath: that of a newer PowerShell above us keeps this one from finding its own command.
    env = {name: value for name, value in os.environ.items() if name.upper() != "PSMODULEPATH"} | {"SIGNED": str(tool)}
    asked = ("$ErrorActionPreference = 'Stop'; $s = Get-AuthenticodeSignature -LiteralPath $env:SIGNED;"
             " [string]$s.Status; $s.SignerCertificate.Subject")
    done = subprocess.run([str(shell), "-NoProfile", "-NonInteractive", "-Command", asked], env=env, capture_output=True,
                          text=True, errors="replace", stdin=subprocess.DEVNULL)
    return done.returncode == 0 and done.stdout.split("\n") == ["Valid", MICROSOFT, ""]


def filled(template: str, identity: check_package.Identity, version: str) -> str:
    values = {"NAME": identity.name, "PUBLISHER": identity.publisher, "PUBLISHER_SHOWN": identity.shown,
              "VERSION": version + ".0"}
    # One pass, so that a value which looks like a placeholder is never filled again. An unknown one is a KeyError.
    try:
        return re.sub(r"\{\{(\w+)\}\}", lambda mark: check_package.escaped(values[mark[1]]), template)
    except KeyError:
        raise ValueError from None


def make(output: pathlib.Path, package: pathlib.Path, identity: check_package.Identity) -> list[str]:
    tool = makeappx()
    if not tool.is_file():
        return [f"the Windows SDK {SDK} isn't installed, so there is no makeappx"]
    if not is_microsofts(tool):
        return ["makeappx doesn't have Microsoft's valid signature"]
    if package.parent.exists():
        return ["the package's folder is there already. Delete it first"]
    released, links = check_release.files_in(output)
    if links or not released:
        return ["the release folder is empty or holds a link"]
    version, _ = check_self_contained.pins(ROOT)
    manifest = filled(TEMPLATE.read_text(encoding="utf-8"), identity, version)
    staged = package.parent / "files"
    sources = released | {name: ROOT / source for name, source in check_package.LOGOS.items()}
    for name, source in sources.items():
        target = staged / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, target)
    (staged / check_package.MANIFEST).write_text(manifest, encoding="utf-8", newline="\n")
    done = subprocess.run([str(tool), "pack", "/d", str(staged), "/p", str(package)], capture_output=True, text=True,
                          errors="replace", stdin=subprocess.DEVNULL)
    shutil.rmtree(staged)
    if done.returncode or not package.is_file():
        # Its messages name paths and can quote the identity. The number says what is wrong.
        numbers = sorted(set(re.findall(r"\b0x[0-9A-Fa-f]{8}\b", done.stdout + done.stderr)))
        return [f"makeappx failed: {', '.join(numbers) or 'without a number'}"]
    return []


def main(argv: list[str]) -> int:
    try:
        output, package, switch = argv
        # Before the real identity is read, also when someone starts this by hand.
        problems = check_package.problems_of_switch() if switch == "--store" else []
        if not problems:
            problems = make(pathlib.Path(output), pathlib.Path(package), check_package.identity_for(switch))
    except check_package.BadIdentity as bad:
        problems = [str(bad)]
    except Exception as error:  # Any error: its text and its traceback can hold a path.
        problems = [f"making the package stopped on an error: {type(error).__name__}"]
    for problem in problems:
        print(problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
