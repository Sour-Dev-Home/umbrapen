# Code design rules for agents (Proposed, 2026-12-21)

Agents follow whatever conventions they're shown, and fill gaps with generic habits. Left unspecified, the common
habits are:
- an interface for every class;
- comments that narrate the code;
- catch-all error handling;
- options and extension points nobody asked for.

So the rules are written down. Every rule a tool can check is enforced by the tool (formatter, analyser, linter, run
in `check.sh`). The rest are on the reviewer's checklist. Runtime-specific rules live in each folder's `AGENTS.md`;
these apply everywhere.

## Types: when a class, when not

- **Data is a value:** C# `record struct` / `readonly struct`, Swift `struct`. Not a class with getters.
- **A class only when something owns state or a lifetime:** a handle, a socket, a session, `IDisposable`. C# classes
  are `sealed` by default; Swift classes `final`.
- **An interface (protocol) only at a seam named in `docs/protocol/spec-v0.md` §6–7**, or when there are two real
  implementations. A test fake counts as one. No `IFoo` for a single `Foo`.
- **No inheritance beyond one level;** compose instead.
- **Pure logic is free functions or static methods** on a small type, taking time from `IClock`, never the system
  clock.

## Comments: why, not what

- **Comment the reason, a constraint, or a source.** Example: `// Windows: pressure 0..1024 (raw-sources/windows-synthetic-pointer-api.md)`.
- **Never restate the code.** No commented-out code, no change-log comments ("added by…").
- **Doc comments on the public members of seams only.** They state units, ranges, and what happens on bad input.
- **Every magic number** is a named constant with its source or a reason.
- **A `TODO` links an issue** (`TODO(#42): …`), or it doesn't merge.

## Size and shape

- Functions under about 40 lines; files under about 300. Over that, split by responsibility, not by line count.
- One public type per file (C#); one primary type per file (Swift).
- **Names come from `GLOSSARY.md`, with units in names** (`latencyMs`, `pressure01`, `tiltDeg`).

## Errors

- **At trust boundaries (decoding, the session, settings files): a result or `Try…` pattern**, never an exception for
  bad input. The decoder never throws.
- **Exceptions are for programmer errors and the unrecoverable.**
- **No empty or catch-all handlers,** except one top-level handler per process that logs and lifts the pen.

## Performance on the hot path (sample in → pen out)

- No allocation per sample, no LINQ, no string formatting, no logging per sample. Per-session counters only.
- Measure before optimising elsewhere. Benchmarks live in `Bench/`.

## Scope discipline

- **No speculative generality:** no options, plugin points or abstractions without an issue asking for them.
- **Rule of three before extracting shared code.**
- **No new dependency** without a `DEPENDENCIES.md` row in the same PR, and an ADR if it is security-relevant.
- **No drive-by refactors** (ADR 0002).

## Tooling that enforces the checkable part

- **C#:** `.editorconfig` + `dotnet format --verify-no-changes`; nullable enabled; analysers at warning level with
  warnings as errors.
- **Swift:** Swift 6 strict concurrency; a formatter and linter.
- **TypeScript:** `strict: true`; a formatter and linter.

Exact tools and versions: `[NEEDS VERIFICATION]` at setup (ADR 0001).
