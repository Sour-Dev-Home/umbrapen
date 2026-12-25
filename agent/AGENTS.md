# The Windows agent (C#, .NET 10)

- **Check:** `bash scripts/check.sh agent` from the repository root: locked restore, format, build, tests.
- **Random input:** those tests run a few fixed seeds. `UMBRAPEN_LONG_TESTS=30` runs 30 times as many, by hand only.
- **Fuzzer:** after a change to `src/Core/Protocol` or `src/Session`, run `bash scripts/fuzz.sh`
  ([`tests/Fuzz/README.md`](tests/Fuzz/README.md)). No check runs it.
- **`src/Core` is pure:** no I/O, no Windows calls, no system clock. Everything else arrives as its own project when
  it is built (ADR 0006).
- **The target is [`spec-v0.md`](../docs/protocol/spec-v0.md)** §4 to §6; the code rules are in
  [`code-design.md`](../docs/agents/code-design.md).
- **A new package** goes in `Directory.Packages.props` and `DEPENDENCIES.md`. Then run
  `dotnet restore Umbrapen.slnx` in this folder and commit the changed `packages.lock.json`.
