# When a fix comes out

The release brings its own .NET, NSec, libsodium and QRCoder. Nobody repairs them on a user's PC: a fix reaches people
only in a new version from you. After a serious one that reaches Umbrapen, you submit it within 7 days, or take the
download down and tell the testers ([plan](release-listener-plan.md), part 7).

## Once: hear about .NET's security notices

Signed in to GitHub, open <https://github.com/dotnet/announcements>, press **Watch**, then **Custom**, and pick its
issues. All announcements come: the security ones can't be had alone, but they carry the label "Security bulletins"
([source](raw-sources/dotnet-websocket-stream-and-runtime-updates.md)).

## Once a week, and at each security notice

The script has to read the lock files **of the last release**. On newer code it can say "nothing newer" while the copies
that people installed are old. Run these from the repository root, on an up-to-date `main`.

**At each release,** name its commit with a tag (`1.0.0` stands for the version, and `COMMIT` for the commit that the
package was built from):

    git tag release-1.0.0 COMMIT

**Each time,** get that code into a folder of its own, beside the repository, and have `main`'s script read it. So a
mended script reaches older releases too:

    git worktree add --detach ../umbrapen-released release-1.0.0
    python scripts/dev/look_for_fixes.py ../umbrapen-released
    git worktree remove ../umbrapen-released

Its first line names the commit of the folder it read. It is the release's if it begins the same as what
`git rev-parse "release-1.0.0^{commit}"` prints.

| It ends with | Meaning |
|---|---|
| "Nothing newer with a known fix" (0) | No known fix is out. A line with `note` is **not** "nothing to do": below |
| A line with `FIX` (1) | A fix is out, or a hole is known without one: below |
| "Could not be found out" (2) | **Not an all-clear.** Run it again. If it stays, have it mended, and look at the two sources by hand meanwhile |

It also ends with 2 when a list looks no longer kept: its newest entry is over 100 days old, or the date on which this
.NET goes out of support has passed.

**A `note` on NSec, libsodium or QRCoder:** read that package's release notes the same week. A fix may come without an
advisory, and then the script can't tell it from any other new version. If the notes name a security fix, treat it as a
report below.

The script was written without having seen a real answer. Its first real run, on 2026-12-28, read every list.

## When it reports something

1. **You decide whether it is serious,** that is, whether the 7 days start. An agent may read the advisory (by its CVE
   or GHSA number) and say whether it reaches what Umbrapen uses. .NET's numbers cover all of .NET, also parts that
   Umbrapen doesn't have. If in doubt, treat it as serious.
2. An agent prepares the update. For .NET: ["A newer .NET in the release"](../agent/AGENTS.md#a-newer-net-in-the-release).
   For a package: change `agent/Directory.Packages.props` (libsodium comes with NSec), then "A new package" in the same
   file, with its hashes, licence texts and `DEPENDENCIES.md`.
3. You try the new version, upload it, and replace the download.

**These steps are tried once** with the first update of the Store's copy, while only you have it, and before any tester gets one (your decision, 2026-12-30).

## What an update still lacks

- The script changes nothing. An update is not done before `bash scripts/check.sh package` and the full check pass.
- The package can't be uploaded yet, and the way to ship a fix has to be tried once
  ([ADR 0020](adr/0020-what-a-release-listens-for.md), condition 6).
- The Store needs up to three business days on top, and copies that are installed can't be switched off.

## What the two sources can't show

- **NuGet lists only the holes that somebody reported to it** `[NEEDS VERIFICATION]`. A fix in libsodium itself, or in
  NSec or QRCoder, without such an entry shows only as a newer version, or not at all while no new NuGet package holds
  it.
- .NET's list can be later than the announcement. When a notice names a fix and the script doesn't, believe the notice.
- `vcruntime140.dll` comes out of a .NET package: it changes only when .NET does.
- Not looked at: what builds the release (the SDK, the Windows tools), the font, and the iPad app.
