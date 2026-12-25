- URL: https://github.com/Metalnem/sharpfuzz ; https://github.com/Metalnem/libfuzzer-dotnet ; https://www.nuget.org/packages/SharpFuzz/2.3.0
- Read: 2026-12-24
- Licence: MIT (both repositories' `LICENSE`; the packages SharpFuzz 2.3.0, SharpFuzz.Common 2.2.0 and dnlib 4.4.0 say MIT in their `.nuspec`)
- Commit: sharpfuzz 7dde242459c5459cb988fb8ace4397a9485d720f (the commit named in the package's `.nuspec`); libfuzzer-dotnet bd39d4e88d715ab460a929943645be2a186cde52

What `agent/tests/Fuzz` relies on, read in the source at those commits.

## SharpFuzz

- **How it instruments:** `Fuzzer.Instrument(path, matcher, options)` rewrites an assembly in place (`src/SharpFuzz/Fuzzer.cs`)
  and returns the types it changed. It puts a counter at the beginning of each method, at the targets of branches, after
  conditional branches and at the beginning of handlers: `SharedMem[id ^ PrevLocation]++; PrevLocation = id >> 1`
  (`src/SharpFuzz/Method.cs`). So one counter stands for a pair of places, an edge.
- **The numbers are the same each time** (`src/SharpFuzz/IdGenerator.cs`: a random generator with a fixed start), 16 bits
  long, and may rarely be the same for two places.
- **`Trace.SharedMem` is a public pointer that is null at first** (`src/SharpFuzz.Common/Trace.cs`), so instrumented code
  may not run before somebody sets it. `Fuzzer.LibFuzzer.Run` sets it to the driver's memory.
- **`Fuzzer.LibFuzzer.Run`** (`src/SharpFuzz/Fuzzer.LibFuzzer.cs`) reports any exception of the target as a crash and
  writes it to standard error. It doesn't see comparisons, so nothing helps the fuzzer to guess a number of several bytes
  that is compared at once.
- The package holds what the command-line tool `SharpFuzz.CommandLine` calls, so that tool isn't used.

## libfuzzer-dotnet (`libfuzzer-dotnet.cc`)

- Its documented build: `clang -fsanitize=fuzzer libfuzzer-dotnet.cc -o libfuzzer-dotnet` (sharpfuzz's `docs/libFuzzer.md`).
- It starts the program given by `--target_path` with the one argument `--target_arg`, shares memory with it (System V),
  copies its 65,536 counters to libFuzzer's extra counters after each input, and traps when the program reports an
  exception. libFuzzer then saves the input and ends with an error code.
- When the program itself dies (a stack overflow, for example) it says "The child process terminated unexpectedly." and
  exits with 1.

## clang with libFuzzer

The Swift image that `scripts/check.sh` already uses ([`swift-docker-image.md`](swift-docker-image.md)) holds clang 21.0.0
and `/usr/lib/clang/21/lib/linux/libclang_rt.fuzzer-x86_64.a`, seen in the image on 2026-12-24. So the driver is built
with it and nothing else is installed.

## .NET's HKDF on Linux with an empty input

Run on 2026-12-24 in `mcr.microsoft.com/dotnet/sdk:10.0.405-noble`
(`sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60`; .NET 10.0.16, OpenSSL 3.0.13), with a salt of
32 bytes:
- `HKDF.DeriveKey(SHA256, default, output, salt, default)`: `CryptographicException`.
- The same with an empty span of real memory as the input: works, and gives the bytes that HMAC-SHA256 gives by hand
  after RFC 5869.

In `10.0.405-azurelinux3.0` (OpenSSL 3.3.7) both failed with "missing key". Windows accepts the first: the agent's tests
finish handshakes there.
