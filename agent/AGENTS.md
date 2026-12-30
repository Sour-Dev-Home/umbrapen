# The Windows agent (C#, .NET 10)

- **Check:** `bash scripts/check.sh agent` from the repository root: locked restore, format, build, tests. The full check
  also builds a release and runs its tests.
- **The release that people get:** `bash scripts/check.sh package` builds it for x64 with its own .NET, into
  `agent/artifacts/publish/Umbrapen.App/release_win-x64`, and searches it. By hand, before each release: no other check
  and no CI runs it. It never starts the program. `agent/packaging/sandbox/` tries the package on a clean Windows; only
  the maintainer starts it.
- **A newer .NET:** the steps are [below](#a-newer-net-in-the-release).
- **The version number** of the program is `Version` in `Directory.Build.props`, and nowhere else.
- **Random input:** those tests run a few fixed seeds. `UMBRAPEN_LONG_TESTS=30` runs 30 times as many, by hand only.
- **A day in the life:** `tests/Day.Tests` runs the real server, stores, connection and window model through hours of use
  in random order, on a made-up clock, and checks the rules in `Rule.cs` after every step. The check runs a few
  fixed days. New ones, only by hand, or a failed one again: `bash scripts/dev/day.sh`, which says how to keep a finding.
- **Leaks:** `tests/Leak.Tests` repeats what the program does for days and fails when memory, handles, windows, timers or
  listeners grow with the count. The check runs its short version. The long one, about 6 minutes, by hand:
  `UMBRAPEN_LONG_TESTS=16 dotnet run --project tests/Leak.Tests` in this folder. For the real program,
  `scripts/dev/watch-usage.ps1` writes its use of the PC to a file once a minute.
- **Fuzzer:** after a change to `src/Core/Protocol` or `src/Session`, run `bash scripts/fuzz.sh`
  ([`tests/Fuzz/README.md`](tests/Fuzz/README.md)). No check runs it.
- **Attack test:** `bash scripts/dev/attack-test.sh`, by hand: strangers and floods against the listener, between
  containers ([part A](../docs/own-network-check.md#the-attack-test)). `--short` is for trying things out, never a
  result. The check only builds `tests/Attack` and tests its judge.
- **`src/Core` is pure:** no I/O, no Windows calls, no system clock. Everything else arrives as its own project when
  it is built (ADR 0006).
- **The target is [`spec-v0.md`](../docs/protocol/spec-v0.md)** §4 to §6; the code rules are in
  [`code-design.md`](../docs/agents/code-design.md).
- **A new package** goes in `Directory.Packages.props` and `DEPENDENCIES.md`. Then run
  `dotnet restore Umbrapen.slnx` in this folder and commit the changed `packages.lock.json`. One that is shipped also
  needs steps 3, 8 and 10 below, and its files and licence in `src/App/SelfContained.props`,
  `src/App/Notices/overview.txt` and `scripts/guards/check_self_contained.py`.

## A newer .NET in the release

For whoever updates it. Commands run in this folder, `agent/`. `PACKS` is a new, empty folder outside the repository.

1. The maintainer installs the new .NET SDK, or says yes to it first. Put its version into `global.json`.
2. Put the version of its runtime into `src/App/SelfContained.props` (`RuntimeFrameworkVersion`).
3. Fetch the packages anew, past what is on the PC:
   `dotnet restore src/App/Umbrapen.App.csproj -p:SelfContainedRelease=true --packages PACKS`. It also writes
   `src/App/packages.win-x64.lock.json`.
4. Check who signed the three runtime packs:
   `dotnet nuget verify -v normal PACKS/microsoft.*.runtime.win-x64/*/*.nupkg`. For each, the author's certificate must
   name `CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US`, and the repository's
   `CN=NuGet.org Repository by Microsoft`. Stop if either differs or is missing, and tell the maintainer.
5. Copy the version and the `contentHash` of each, from `.nupkg.metadata` in its folder, into
   `src/App/runtime-packs.lock.json`.
6. Copy `LICENSE.txt` and `ThirdPartyNotices.txt` from the folder of the installed .NET, with line ends LF, to
   `src/App/Notices/dotnet-library-license.txt` and `dotnet-third-party.txt`.
7. Renew the versions, the date and the SHA-256 of both originals in
   [the source](../docs/raw-sources/dotnet-vcruntime-and-self-contained.md).
8. Print the names of files added and removed since the last release:
   `python ../scripts/guards/check_self_contained.py --names artifacts/obj/Umbrapen.App/project.assets.json`.
9. Find out what each added file is for, and whether a release should have it.
10. Bring `src/App/release-files.txt` up to date by hand. The check refuses a name that isn't in it.
11. In `DEPENDENCIES.md`, change the version in two rows: ".NET SDK" and ".NET inside the self-contained release".
12. From the repository root, run `bash scripts/check.sh package`.
