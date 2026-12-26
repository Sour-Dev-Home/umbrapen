# The Windows agent (C#, .NET 10)

- **Check:** `bash scripts/check.sh agent` from the repository root: locked restore, format, build, tests.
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
  `dotnet restore Umbrapen.slnx` in this folder and commit the changed `packages.lock.json`.
