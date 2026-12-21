# 0002. Contracts at the seams, test-first inside them, mutation score over line coverage

- Status: **Accepted** (2026-12-21, by the maintainer)
- Deciders: the maintainer

## Context

Most code here will be written by AI agents and reviewed by a different agent. Agents are good at writing code that
passes the tests in front of them. That makes the tests the real specification, and weak tests the main way bad code
gets through. `AGENTS.md` rule 7 already requires a test that fails without each change. This ADR says which tests,
when, and how much is enough.

## Decision

### 1. Contract-driven at the seams, TDD inside them

| Where | Style | Why |
|---|---|---|
| **Seams** (`docs/protocol/spec-v0.md` §1: codec, session, `IPenSink`, `FrameTransport`, `PenCapture`) | **Contract first**: the spec, test vectors and a shared contract-test suite are written **before** any implementation, then every implementation runs the same suite | Seams cross languages and processes; one suite run against all implementations prevents drift |
| **Logic** (filters, prediction, curve, mapper, watchdog, angle conversion, pairing state machine) | **TDD**: red, green, refactor; run the new test once with the change reverted and see it fail (rule 7) | Pure functions with clear numbers: the fastest loop there is |
| **Platform glue** (the UIKit view, P/Invoke calls, the tray UI) | **Thin, then tested by integration or a written manual check** | Mocking Win32 or UIKit tests the mock. Keep the glue under ~100 lines a file so there's little to miss |
| **Spikes** (unknown APIs, feel experiments) | **No tests, throwaway branch**, then rebuilt test-first | Learning is cheaper without tests; shipping spike code is not |
| **Feel** (smoothing, prediction, pressure) | **Golden replay tests** over recorded sessions, with tolerances (jitter, lag in ms, overshoot) | Turns a human judgement into a number an agent can see move |

### 2. Tests that matter beat coverage

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Quality gate | **Mutation score** on the core and security directories (codec, session, watchdog, mapper, filters, pairing): start at **≥ 80%** of mutants killed and ratchet up | **A global line-coverage %**: agents hit it with assertion-free tests; it says code ran, not that it was checked | Mutation runs are slow (minutes), so they run on the merge queue and nightly, not per edit | If runs exceed ~10 minutes, restrict them to changed files |
| Coverage | **Reported, never gated**; used in review to find untested code in the review scope | Gating on it | — | — |
| Parser hardening | **Fuzzing** the decoder and session envelope, plus **property tests** (decode∘encode = identity, filter output bounded, curve monotonic) | Example tests only | CI time | — |

**What makes a test matter:**
- It names a behaviour or invariant, not a method.
- It fails for one reason.
- It runs in milliseconds.
- It uses no sleeps (it uses `IClock`).
- It mocks only seams we own.
- **A test that only restates the implementation gets deleted.**

### 3. Where each test runs: fail fast locally, spend heavily in CI

The rule: **anything that can fail locally fails locally first.** CI proves the result on a clean machine and runs what
is too slow or costly for the PC (it froze with 5 agents). CI is never where a bug is first found. Time budgets are
targets to measure, not measurements yet.

| Tier | When | Budget | Runs | Doesn't run |
|---|---|---|---|---|
| 0. In session | Every edit (`PostToolUse` hook) | < 5 s | Formatter and type check of the edited file | Tests |
| 1. `check.sh fast` | Pre-commit; each TDD step | < 60 s | Guards (personal data, signing material, source headers); build of affected projects; unit, contract and vector tests of affected projects; property tests at low iteration counts. Pass recorded per tree hash, so a rerun is free | Replay, fuzz, mutation |
| 2. `check.sh full` | Pre-push; before every agent hand-back | < 5 min | Everything in tier 1 across all languages; golden replay tests; the local injection self-test (Windows only); 30 s fuzz smoke per target on the saved corpus; **incremental mutation on changed files only** `[NEEDS VERIFICATION: tool support for diff-based runs]` | Full mutation, the macOS build |
| 3. CI on a PR (fast path) | Each push to a PR | ~5–10 min | Tiers 1–2 on clean Windows and Ubuntu runners (minus the injection test unless the runner allows it); CodeQL; dependency and advisory audit; the `DEPENDENCIES.md` and `PRIVACY.md` checks | macOS (cost), full mutation |
| 4. Merge queue / `main` | Before a merge lands | ~20–30 min | **Full mutation on core and security directories, gated at ≥ 80%**; 10 min fuzz per target; cross-language conformance; **the macOS iPad build** | — |
| 5. Nightly / weekly | Scheduled | Hours | 1 h fuzz runs that grow the corpus (new crashes become vectors); full mutation of all directories (report only); latency-benchmark trend; flaky-test report | — |
| 6. Release | A tag | — | Everything, plus the **human device checklist**: feel on the iPad; pressure and tilt in Krita, OneNote and Whiteboard; pairing and revoke; watchdog lift | — |

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Mutation placement | Incremental locally, full in the merge queue | Full mutation locally (minutes per run, starves the 2 build slots); CI-only mutation (agents learn about weak tests a PR too late) | A merge can still fail the queue on files the local run didn't mutate | The queue fails on mutation more than ~1 in 10 merges: widen the local scope |
| macOS build | Merge queue only | Every PR push | A Swift break in app glue surfaces at merge, not push. The Swift core is still tested on Ubuntu at every push | Repo goes public (macOS minutes free): move it to every PR |
| Fuzzing | Smoke locally, long runs scheduled | Only in CI | — | A fuzz-found bug escapes to a release |

### Feedback within 10 minutes

**The target: a developer or agent knows whether a change is good within 10 minutes of writing it, and is never
blocked waiting for the merge queue.**
- **The developer's answer comes from tiers 1–3:** under 60 s locally, under 5 min locally, then under 10 min on the PR.
- **Tier 4 (merge queue) doesn't block anyone.** Auto-merge is set when the PR opens and the author moves on. A queue
  failure comes back as a notification and goes to a fresh fix agent.

What keeps tiers 1–3 inside budget:
1. **Run only what changed.** `affected.sh` maps changed paths to projects; docs-only changes skip builds; each CI job
   has path filters.
2. **Never run the same tree twice.** A pass is recorded per tree hash, locally and in CI. A merge-queue run whose tree
   matches an already-passed PR tree reuses that pass (the source project's ADR 0021).
3. **Cache by lock file:** NuGet, SwiftPM `.build` and npm, keyed on the lock file hash.
4. **Parallel jobs, not one long job:** Windows, Ubuntu-Swift and Ubuntu-TS run side by side, and tests shard once a
   job passes 5 minutes.
5. **Cancel superseded runs:** a new push to a PR cancels its older run (`concurrency: cancel-in-progress`).
6. **Fast tests by construction:** no sleeps (`IClock`), no network in unit tests, replay fixtures under 1 MB.
7. **Budgets are checked, not hoped for.** Each stage logs its duration. A job over budget for 3 runs in a row opens an
   issue (the source project's `slow.yml`). `workflow-metrics.sh` tracks the median and p90 time from push to green.

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Keeping `main` green | **Merge queue** (build concurrency 2, groups of 1–3) | "Require branches to be up to date": every PR re-runs after each merge, serialising agents. Or neither: two PRs green on their own can break `main` together | Merge latency: a PR lands ~20–30 min after approval | Queue wait exceeds ~1 h regularly: raise concurrency or group size |
| Queue availability | Use it if the chosen repo type supports it | — | — | **`[NEEDS VERIFICATION]`: GitHub's docs pages read don't state which plans or repo types can use it.** Check by trying to enable "Require merge queue" at repo setup. Fallback: "require up to date" plus auto-merge |

### 4. Refactoring policy

- **Refactor while writing**, in TDD's third step and within the files the change already touches.
- **A refactor changes no tests.** If a test must change, it is a behaviour change and needs its own red test.
- **Separate commits:** `refactor:` commits contain no behaviour change, so review and `git bisect` stay clean.
- **No drive-by refactors** outside the brief's files. Agents note them in the hand-back; the coordinator files an
  issue.
- **Large refactors get their own issue** and must pass the same contract suites before and after.
- **Rule of three:** extract a shared abstraction at the third duplicate, not the first.

## Consequences

- Agents get an unambiguous target: the spec, vectors and contract suites exist before the code.
- Mutation testing catches the AI failure mode where tests pass but check nothing.
- **Cost:** contract suites and vectors must be written first, which takes longer before milestone 1 shows anything.
  Mitigation: the first contract is small (Hello, PenFrame and the sink invariants).
- **Mutation tools for Swift on Linux are `[NEEDS VERIFICATION]`.** If none works, the Swift core relies on shared
  vectors and property tests, and the C# mutation score carries the gate.
