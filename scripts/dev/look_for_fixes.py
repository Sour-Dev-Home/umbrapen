"""Is a newer version with a fix out for something that the release holds?

Run by hand, once a week and at each security notice:
python scripts/dev/look_for_fixes.py [the folder of the release's code; without it, this script's repository]
It uses the network, so no step of scripts/check.sh calls it; only its tests run there. What to do with what it says:
docs/when-a-fix-comes-out.md.

It ends with 0: nothing newer with a known fix. 1: a fix is out, or a hole is known without one. 2: it could not be
found out, which is never an all-clear.

What the release holds comes from its lock files, never from a list here. Two sources, both public, without a login,
as their official pages described them on 2026-12-28:
- .NET's release metadata, https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json, named in
  dotnet/core, release-notes/releases-index.json. [NEEDS VERIFICATION: that each release names its `runtime.version`,
  and that `latest-runtime` is never a preview.]
- NuGet's versions and known vulnerabilities, found through https://api.nuget.org/v3/index.json
  (https://learn.microsoft.com/en-us/nuget/api/service-index, and the pages there about the resources
  `RegistrationsBaseUrl/3.6.0` and `VulnerabilityInfo/6.7.0`).

What an answer says is data. Only versions, dates and advisory numbers that match a strict pattern are printed. NuGet
names no CVE numbers, so for a package the number of GitHub's advisory (GHSA) is printed.
"""

from __future__ import annotations

import datetime
import json
import pathlib
import re
import ssl
import subprocess
import sys
import time
import typing
import urllib.request
import xml.etree.ElementTree
import zlib

ROOT = pathlib.Path(__file__).resolve().parents[2]
DOTNET = "https://builds.dotnet.microsoft.com/dotnet/release-metadata/{}/releases.json"
SERVICE_INDEX = "https://api.nuget.org/v3/index.json"
# NuGet may name other hosts. Only its own is asked.
NUGET = "https://api.nuget.org/"
REGISTRATION, VULNERABILITIES = "RegistrationsBaseUrl/3.6.0", "VulnerabilityInfo/6.7.0"
# Says neither the project's name nor a person's.
AGENT_NAME = "version-check"
LIMIT, TIMEOUT, DEADLINE = 20_000_000, 30, 120
# A list whose newest entry is older than this may have stopped being kept.
OLD_AFTER_DAYS = 100
# A package, a version of it and its advisory, published long ago. A list of holes without it doesn't work.
CONTROL = ("newtonsoft.json", "12.0.3", "GHSA-5crp-9r3c-p9vr")
# Each runtime pack of the release, and what .NET's metadata calls it.
COMPONENTS = {"Microsoft.NETCore.App.Runtime.win-x64": "runtime",
              "Microsoft.AspNetCore.App.Runtime.win-x64": "aspnetcore-runtime",
              "Microsoft.WindowsDesktop.App.Runtime.win-x64": "windowsdesktop"}
# Packages of a shipped project that the release's lock doesn't name, each with why that is right.
NOT_IN_RELEASE_LOCK = {
    "system.security.cryptography.protecteddata":
        "its DLL comes with .NET's runtime pack for Windows desktop, which is looked at",
}

# A preview's label is short: a few letters and numbers. What follows a + is never printed.
VERSION = re.compile(r"([0-9]{1,6}(?:\.[0-9]{1,6}){0,3}(?:-[A-Za-z]{1,12}(?:[.-]?[0-9]{1,8}){0,4})?)"
                     r"(?:\+[0-9A-Za-z.-]+)?")
LEADING_NUMBERS = re.compile(r"[0-9]{1,6}(?:\.[0-9]{1,6}){0,3}(?=[-+])")
NAME = re.compile(r"[A-Za-z0-9._-]{1,100}")
# For other people's packages in the list of holes, whose names and versions are never printed: the shape only.
ANY_NAME = re.compile(r"[\w.-]{1,128}")
ANY_RANGE = re.compile(r"[\[(][^\[\]()]{0,200}[\])]|[0-9][0-9A-Za-z.+-]{0,100}")
CVE = re.compile(r"CVE-[0-9]{4}-[0-9]{4,7}")
ADVISORY = re.compile(r"https://github\.com/advisories/(GHSA(?:-[0-9a-z]{4}){3})")
DATE = re.compile(r"([0-9]{4}-[0-9]{2}-[0-9]{2})")
INSTANT = re.compile(r"([0-9]{4}-[0-9]{2}-[0-9]{2})T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]{1,9})?"
                     r"(?:Z|[+-][0-9]{2}:[0-9]{2})")
RANGE = re.compile(r"([\[(]) *([^,\[\]() ]*) *, *([^,\[\]() ]*) *([\])])")


class Unknown(Exception):
    """It can't be found out. The text is always this script's own: it is printed."""


class Held(typing.NamedTuple):
    dotnet: str
    packs: dict[str, str]
    packages: dict[str, str]


class Range(typing.NamedTuple):
    low: str | None
    with_low: bool
    high: str | None
    with_high: bool

    def holds(self, version: str) -> bool:
        at = key(version)
        if self.low is not None and (at < key(self.low) or (at == key(self.low) and not self.with_low)):
            return False
        return self.high is None or at < key(self.high) or (at == key(self.high) and self.with_high)


def matching(pattern: re.Pattern, text: object) -> str:
    """The text, if it has the pattern's form. A pattern with a group gives what the group holds."""
    found = pattern.fullmatch(text) if isinstance(text, str) and len(text) <= 250 else None
    if not found:
        raise Unknown("an answer or a file holds something in a form that this script doesn't know")
    return found[1] if pattern.groups else found[0]


def version_of(text: object) -> str:
    return matching(VERSION, text)


def key(version: str) -> tuple:
    """To compare versions as numbers. A preview comes before its release."""
    numbers, dash, preview = version.partition("-")
    parts = [int(part) for part in numbers.split(".")]
    return (tuple(parts + [0] * (4 - len(parts))), not dash,
            tuple((0, int(part), "") if part.isdigit() else (1, 0, part.lower()) for part in preview.split(".")))


def stable(version: str) -> bool:
    return "-" not in version


def day(text: object) -> datetime.date:
    return datetime.date.fromisoformat(matching(DATE, text))


def too_old(newest: datetime.date, today: datetime.date) -> bool:
    return (today - newest).days > OLD_AFTER_DAYS


# What the release holds.

def json_of(path: pathlib.Path) -> dict:
    return json.loads(path.read_text("utf-8-sig"))


def libraries_of(lock: pathlib.Path) -> list[tuple[str, str]]:
    return [(matching(NAME, name), version_of(about["resolved"]))
            for libraries in json_of(lock)["dependencies"].values()
            for name, about in libraries.items() if about["type"] != "Project"]


def held(root: pathlib.Path) -> Held:
    source = root / "agent" / "src"
    app = source / "App"
    disagree = Unknown("the lock files disagree about a version, or can't be read")
    named = [element.text or "" for element in
             xml.etree.ElementTree.parse(app / "SelfContained.props").iter("RuntimeFrameworkVersion")]
    if len(named) != 1:
        raise disagree
    dotnet = version_of(named[0].strip())
    packs = {name: pin["version"] for name, pin in json_of(app / "runtime-packs.lock.json").items()}
    if packs.keys() != COMPONENTS.keys() or set(packs.values()) != {dotnet} or not stable(dotnet):
        raise disagree
    packages: dict[str, str] = {}
    for name, version in libraries_of(app / "packages.win-x64.lock.json"):
        if packages.setdefault(name, version) != version:
            raise disagree
    if not packages:
        raise disagree
    shipped = {name.lower(): version for name, version in packages.items()}
    for lock in source.glob("*/packages*.lock.json"):
        for name, version in libraries_of(lock):
            if name.lower() in NOT_IN_RELEASE_LOCK:
                continue
            if name.lower() not in shipped:
                raise Unknown("a shipped project's lock names a package that is not in the release's lock")
            if shipped[name.lower()] != version:
                raise disagree
    return Held(dotnet, packs, packages)


def commit_of(root: pathlib.Path) -> str:
    """The commit whose lock files are read, to hold against the release's."""
    try:
        said = subprocess.run(["git", "rev-parse", "--short=12", "HEAD"], cwd=root, capture_output=True, text=True,
                              timeout=TIMEOUT).stdout.strip()
    except (OSError, subprocess.SubprocessError):
        return "unknown"
    return said if re.fullmatch("[0-9a-f]{12,64}", said) else "unknown"


# The network.

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *_: object) -> None:
        return None


def opener() -> urllib.request.OpenerDirector:
    return urllib.request.build_opener(urllib.request.HTTPSHandler(context=ssl.create_default_context()), NoRedirect())


def fetch_https(url: str, through: typing.Any = None) -> bytes:
    request = urllib.request.Request(url, headers={"User-Agent": AGENT_NAME, "Accept-Encoding": "gzip"})
    body = bytearray()
    try:
        with (through or opener()).open(request, timeout=TIMEOUT) as answer:
            end = time.monotonic() + DEADLINE
            read = getattr(answer, "read1", answer.read)
            while part := read(65536):
                body += part
                if len(body) > LIMIT or time.monotonic() > end:
                    raise Unknown("an answer is too long or too slow")
            encoding = answer.headers.get("Content-Encoding", "identity")
        if encoding == "identity":
            return bytes(body)
        if encoding != "gzip":
            raise Unknown("an answer is packed in a way that this script doesn't know")
        unpack = zlib.decompressobj(31)
        content = unpack.decompress(bytes(body), LIMIT + 1)
        if len(content) > LIMIT or not unpack.eof:
            raise Unknown("an answer is too long or cut")
        return content
    except Unknown:
        raise
    except Exception:
        raise Unknown("no answer came") from None


Fetch = typing.Callable[[str], bytes]


def ask(fetch: Fetch, url: str) -> typing.Any:
    try:
        return json.loads(fetch(url).decode("utf-8-sig"))
    except Unknown:
        raise
    except Exception:
        raise Unknown("an answer is missing or can't be read") from None


def of_nuget(url: object) -> str:
    """An address that an answer names is asked only if it is NuGet's own, over HTTPS."""
    if not isinstance(url, str) or not url.startswith(NUGET):
        raise Unknown("NuGet names an address that isn't its own")
    return url


# The verdicts. A line starts with FIX, note or ok.

def of_dotnet(fetch: Fetch, version: str, today: datetime.date) -> tuple[str, str | None]:
    """The line about .NET, and why the list it comes from may be too old to say so."""
    channel = ".".join(version.split(".")[:2])
    listed = ask(fetch, DOTNET.format(channel))
    if listed["channel-version"] != channel:
        raise Unknown("the list of .NET is for another channel")
    if listed["support-phase"] == "eol":
        raise Unknown("this .NET is out of support: fixes come in a later one only")
    if listed["support-phase"] not in ("active", "maintenance"):
        raise Unknown("the list of .NET names a phase of support that this script doesn't know")
    support_ends = day(listed["eol-date"])
    known: dict[str, set[str]] = {component: set() for component in COMPONENTS.values()}
    newer: list[str] = []
    fixes: list[tuple[str, datetime.date]] = []
    dates: list[datetime.date] = []
    cves: set[str] = set()
    for release in listed["releases"]:
        if not stable(version_of(release["release-version"])):
            continue
        date, security = day(release["release-date"]), release["security"]
        if not isinstance(security, bool):
            raise Unknown("the list of .NET doesn't say whether a release is a security release")
        dates.append(date)
        named = [matching(CVE, cve["cve-id"]) for cve in release["cve-list"] or []]
        above = []
        for component, versions in known.items():
            if release[component] is None:
                continue
            found = version_of(release[component]["version"])
            versions.add(found)
            if stable(found) and key(found) > key(version):
                above.append(found)
        newer += above
        if above and (security or named):
            fixes.append((min(above, key=key), date))
            cves.update(named)
    if any(version not in versions for versions in known.values()):
        raise Unknown("the list of .NET doesn't know the held version")
    newest = max((found for found in known["runtime"] if stable(found)), key=key)
    if version_of(listed["latest-runtime"]) != newest:
        raise Unknown("the list of .NET doesn't reach its own newest version: it may be cut")
    old = None
    if support_ends < today:
        old = "the date on which this .NET goes out of support has passed"
    elif too_old(max(dates), today):
        old = f"the newest release in the list of .NET is over {OLD_AFTER_DAYS} days old"
    if fixes:
        first, date = min(fixes, key=lambda fix: key(fix[0]))
        line = (f"FIX  .NET: held {version}, first fixed {first} ({date}), newest {max(newer, key=key)}. "
                f"{', '.join(sorted(cves)) or 'No CVE number named.'}")
    elif newer:
        line = f"note .NET: held {version}, {max(newer, key=key)} is newer, with no known fix."
    else:
        line = f"ok   .NET: held {version}, nothing newer."
    return line, old


class NuGet(typing.NamedTuple):
    registration: str
    holes: dict[str, list[tuple[str, Range]]]
    old: str | None


def range_of(text: object) -> Range:
    unknown = Unknown("NuGet names affected versions in a form that this script doesn't know")
    if not isinstance(text, str):
        raise unknown
    if VERSION.fullmatch(text):
        return Range(version_of(text), True, None, False)
    if text.startswith("[") and text.endswith("]") and "," not in text:
        only = version_of(text[1:-1])
        return Range(only, True, only, True)
    found = RANGE.fullmatch(text)
    if not found:
        raise unknown
    low, high = (version_of(side) if side else None for side in found.group(2, 3))
    # One version alone needs both ends to hold it. Above its end, or without them, a range holds nothing.
    if low and high and (key(low) > key(high) or (key(low) == key(high) and (found[1], found[4]) != ("[", "]"))):
        raise unknown
    return Range(low, found[1] == "[", high, found[4] == "]")


def holes_of(listed: object, found: dict[str, list[tuple[str, Range]]]) -> None:
    """Adds what one page of the list says about the names in `found`. Every entry must have the documented shape."""
    shape = Unknown("NuGet's list of vulnerabilities has another shape")
    # NuGet writes an empty page as an empty array.
    if listed == []:
        return
    if not isinstance(listed, dict):
        raise shape
    for name, entries in listed.items():
        matching(ANY_NAME, name)
        if not isinstance(entries, list):
            raise shape
        for entry in entries:
            url, severity, versions = entry["url"], entry["severity"], entry["versions"]
            if not isinstance(url, str) or type(severity) is not int or not 0 <= severity <= 3:
                raise shape
            matching(ANY_RANGE, versions)
            if name.lower() in found:
                found[name.lower()].append((matching(ADVISORY, url), range_of(versions)))


def nuget(fetch: Fetch, names: list[str], today: datetime.date) -> NuGet:
    """The address of the versions, and the known holes of these names."""
    resources = {one.get("@type"): one.get("@id") for one in ask(fetch, SERVICE_INDEX)["resources"]}
    registration = of_nuget(resources.get(REGISTRATION))
    pages = ask(fetch, of_nuget(resources.get(VULNERABILITIES)))
    if not isinstance(pages, list) or not 1 <= len(pages) <= 16 or not all(page["@name"] for page in pages):
        raise Unknown("NuGet's list of vulnerabilities isn't whole")
    updated = max(day(matching(INSTANT, page["@updated"])) for page in pages)
    found: dict[str, list[tuple[str, Range]]] = {name.lower(): [] for name in [*names, CONTROL[0]]}
    for page in pages:
        holes_of(ask(fetch, of_nuget(page["@id"])), found)
    package, version, advisory = CONTROL
    if not any(number == advisory and affected.holds(version) for number, affected in found[package]):
        raise Unknown("NuGet's list of vulnerabilities lacks a hole that is long known, so it says nothing about ours")
    old = f"NuGet's list of vulnerabilities was last changed over {OLD_AFTER_DAYS} days ago"
    return NuGet(registration, found, old if too_old(updated, today) else None)


class Version(typing.NamedTuple):
    listed: bool
    published: datetime.date
    deprecated: bool
    holes: list[str]


def version_entry(entry: dict) -> Version:
    shape = Unknown("NuGet's list of versions has another shape")
    listed, holes = entry.get("listed", True), entry.get("vulnerabilities", [])
    deprecation = entry.get("deprecation")
    if not isinstance(listed, bool) or not isinstance(holes, list) or not isinstance(deprecation, (dict, type(None))):
        raise shape
    if any(hole["severity"] not in ("0", "1", "2", "3") for hole in holes):
        raise shape
    return Version(listed, day(entry["published"][:10]), deprecation is not None,
                   [matching(ADVISORY, hole["advisoryUrl"]) for hole in holes])


def old_and_odd(text: object, held_version: str) -> bool:
    """A version with a label that this script doesn't read, whose numbers aren't above the held one's."""
    if not isinstance(text, str) or VERSION.fullmatch(text):
        return False
    numbers = LEADING_NUMBERS.match(text)
    return bool(numbers) and key(numbers[0])[0] <= key(held_version)[0]


def versions_of(fetch: Fetch, registration: str, name: str, held_version: str) -> dict[str, Version]:
    """Each version that NuGet knows, but for old ones with an odd label."""
    index = ask(fetch, f"{registration.rstrip('/')}/{name.lower()}/index.json")
    cut = Unknown("NuGet's list of versions isn't whole")
    if index["count"] != len(index["items"]) or len(index["items"]) > 100:
        raise cut
    versions: dict[str, Version] = {}
    for page in index["items"]:
        whole = page if "items" in page else ask(fetch, of_nuget(page["@id"]))
        if whole["count"] != len(whole["items"]) or page["count"] != whole["count"]:
            raise cut
        for leaf in whole["items"]:
            entry = leaf["catalogEntry"]
            if not old_and_odd(entry["version"], held_version):
                versions[version_of(entry["version"])] = version_entry(entry)
    return versions


def of_package(fetch: Fetch, source: NuGet, name: str, version: str) -> str:
    versions = versions_of(fetch, source.registration, name, version)
    if version not in versions:
        raise Unknown("NuGet's list doesn't know the held version")
    mine = versions[version]
    newer = sorted((found for found, about in versions.items()
                    if about.listed and stable(found) and key(found) > key(version)), key=key)
    holes = source.holes[name.lower()]
    hit = sorted({number for number, affected in holes if affected.holds(version)} | set(mine.holes))
    if hit:
        first = next((found for found in newer if not versions[found].holes
                      and not any(affected.holds(found) for _, affected in holes)), None)
        if first is None:
            return f"FIX  {name}: held {version} has a known hole, no fixed version yet. {', '.join(hit)}"
        return (f"FIX  {name}: held {version}, first fixed {first} ({versions[first].published}), "
                f"newest {newer[-1]}. {', '.join(hit)}")
    also = f" {newer[-1]} is newer, with no known fix." if newer else ""
    if mine.deprecated or not mine.listed:
        return f"note {name}: held {version} is unlisted or deprecated by NuGet.{also}"
    if newer:
        return f"note {name}: held {version}, {newer[-1]} is newer, with no known fix."
    return f"ok   {name}: held {version}, nothing newer."


def of_pack(source: NuGet, name: str, version: str) -> str | None:
    """A known hole in a runtime pack, by NuGet's list. Newer .NET versions are of_dotnet's to say."""
    holes = source.holes[name.lower()]
    hit, first = set(), version
    # Past one affected range there may be another.
    for _ in range(len(holes) + 1):
        over = [(number, affected) for number, affected in holes if affected.holds(first)]
        if not over:
            break
        hit.update(number for number, _ in over)
        if any(affected.high is None or affected.with_high or not stable(affected.high) for _, affected in over):
            first = None
            break
        first = max((affected.high for _, affected in over), key=key)
    if not hit:
        return None
    fixed = "no fixed version named" if first is None else f"first fixed {first}"
    return f"FIX  {name}: held {version}, {fixed}. {', '.join(sorted(hit))}"


def main(argv: list[str], fetch: Fetch = fetch_https, root: pathlib.Path = ROOT,
         today: datetime.date | None = None, commit: typing.Callable[[pathlib.Path], str] = commit_of) -> int:
    if len(argv) > 1 or (argv and argv[0].startswith("-")):
        print("Usage: python scripts/dev/look_for_fixes.py [the folder of the release's code]")
        return 2
    root = pathlib.Path(argv[0]) if argv else root
    today = today or datetime.date.today()
    fixes: list[str] = []
    unknown: list[str] = []
    noted: list[str] = []

    def part(name: str, look: typing.Callable[[], typing.Any]) -> typing.Any:
        """One part's answer. A part without one is noted, and the others are still looked at."""
        try:
            result = look()
        except Unknown as why:
            unknown.append(name)
            print(f"?    {name}: {why}.")
            return None
        except Exception:
            unknown.append(name)
            print(f"?    {name}: a file or an answer is missing or has a shape that this script doesn't know.")
            return None
        if isinstance(result, str):
            print(result)
            if result.startswith("FIX"):
                fixes.append(name)
        return result

    def doubt(why: str | None) -> None:
        if why:
            raise Unknown(why)

    def dotnet(version: str) -> str:
        line, old = of_dotnet(fetch, version, today)
        # A fix in an old list is a fix all the same. "Nothing newer" from one is not said.
        if old and line.startswith("FIX"):
            print(line)
            fixes.append(".NET")
        doubt(old)
        return line

    def package(source: NuGet, name: str, version: str) -> str:
        line = of_package(fetch, source, name, version)
        if line.startswith("note"):
            noted.append(name)
        return line

    print(f"Looked at the lock files of commit {commit(root)}.")
    release = part("what the release holds", lambda: held(root))
    if release:
        part(".NET", lambda: dotnet(release.dotnet))
        source = part("NuGet", lambda: nuget(fetch, [*release.packages, *release.packs], today))
        if source:
            part("NuGet's list of holes", lambda: doubt(source.old))
            for name, version in release.packages.items():
                part(name, lambda: package(source, name, version))
            for name, version in release.packs.items():
                part(name, lambda: of_pack(source, name, version))
    if fixes:
        print("A fix is out, or a hole is known. A serious one starts the 7 days: docs/when-a-fix-comes-out.md")
    if unknown:
        print("Could not be found out, at least in part. This is not an all-clear: run it again, or look by hand.")
    elif not fixes:
        print("Nothing newer with a known fix.")
    if noted:
        print("A fix can come without an advisory: this week, read the release notes of each package with a note.")
    return 2 if unknown else 1 if fixes else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
