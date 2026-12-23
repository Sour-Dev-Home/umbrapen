# Phase 1 harness checklist

For Phase 1, after the maintainer's go. Distilled from the maintainer's private starter-kit notes (last updated
2026-12-05) and what their source project,
[metaphor-accessibility](https://github.com/Sour-Dev-Home/metaphor-accessibility), changed since. Read those for the
why; this list is the order. Adapt each item to this project; drop what doesn't fit and say so in an ADR.

## Before the first feature, on the empty repository

1. **One check command.** `scripts/check.sh <stage>` (Bash), called by git hooks, CI and tests alike, so a local pass is
   a CI pass. Stages to start: `fast`, `pre-commit`, `commit-msg`, `pre-push`, `full`. Later, an `affected` stage that
   runs only the checks a change can reach and falls back to `full` for anything shared (metaphor-accessibility PR
   #2417: about 2 minutes instead of 5–7).
   - **Started 2026-12-21:** `scripts/check.sh public|fast|full`, tested in `scripts/tests/test_check.py`. CI's `tests`
     job runs `public` (no secrets). Still to come: the build and test steps per runtime, `pre-push`, `affected`.
   - **Known gap** (security review, 2026-12-21, `[NEEDS VERIFICATION]`): gitleaks reads git diffs, so a `-diff` or
     `binary` entry in `.gitattributes` may hide a text file from it, here and in CI. Review changes to that file.
2. **Personal-information block.** General patterns (user-folder paths, email shapes, Apple Team ID and UDID shapes)
   plus a private pattern list in a git-ignored file, given to CI as a secret only `main` can read. Deny agents reading
   the private file. Lessons from gpu-fleet (2026-12-21, relayed by the maintainer):
   - **Agent worktrees there silently skipped the private list,** because a git-ignored file isn't in a new
     worktree. Here the list lives **outside the repository** at one per-user location
     (`~/.config/dev-guards/private-patterns.txt`, **no override variable**: one would let any command point the
     guard at a harmless list), and **the check fails closed:** a missing or empty list stops the commit, it never
     skips.
   - The list must include **the portfolio domain** (it nearly got committed there) and **every email address in use**.
   - A test proves the block fires from inside a fresh worktree.
   - **Built 2026-12-21,** after three security reviews: `scripts/guards/check_private.py` and `check_files.py`, with
     30 tests in `scripts/tests/test_guards.py`. They check files and commit messages, never echo a matched value,
     catch values wrapped across lines, scan non-UTF-8 files, and block signing material by name and by content.
   - **CI** (`.github/workflows/guards.yml`, two security reviews):
     - the branch's guard tests run in a job with no secrets;
     - `main`'s copy of the guards checks every tracked file with the private list from a repository secret;
     - commit messages are checked, and commit emails must be no-reply addresses;
     - gitleaks runs at a checksum-pinned version.
   - Local deny rules match command text only, so they stop mistakes; CI on `main`'s copy is the backstop.
   - **Pull requests from forks** get no secrets, so the guards job fails closed for them; the maintainer reviews such
     a PR and re-lands it from a branch in this repository.
     Whether gitleaks' default log options scan all fetched branches is `[NEEDS VERIFICATION]`; the first runs will
     show it.

     **Convention:** write commit messages to a file and use `git commit -F <file>`, because the deny rules match
     command text and a message containing ` -n` or the list's location would be refused.
3. **Signing-material block.** Fail on `.p12`, `.cer`, `.mobileprovision`, `.pem`, `.key`, `.xip`, `.ipa` and on
   anything over a size cap. `.gitignore` alone isn't a guard.
4. **Record headers.** A saved source under `docs/raw-sources/` must start with its URL, date read and licence; the
   check fails one without them. **Built 2026-12-21:** `scripts/guards/check_sources.py`.
5. **Git hooks.** `pre-commit`, `commit-msg` (typed subject, at most 72 characters), `pre-push` (build and tests when
   code changed). **Decided 2026-12-21: hooks are installed by `pre-commit install`, not `core.hooksPath`.**
   `pre-commit` refuses to install when `core.hooksPath` is set, so agents are denied changing it. A fresh clone has no
   hooks until installed, so `scripts/check.sh` must fail when `.git/hooks/pre-commit` is missing.
6. **Ruleset on `main`.** Pull requests only, required checks, merge queue with squash, exported to
   `.github/rulesets/main.json`. `CODEOWNERS`.
7. **CI.** Windows build and tests for the agent; a macOS-runner build of the iPad app from the first week, so the
   release path is proven early. GitHub-hosted runners only. Read-only workflow tokens by default.
8. **Supply-chain pins.** Every action pinned to a commit SHA; Dependabot (including GitHub Actions and SwiftPM);
   `Package.resolved` and NuGet lock files committed with locked restore; secret scanning with push protection; CodeQL;
   the .NET SDK pinned with roll-forward off. **`DEPENDENCIES.md`** (maintainer request, 2026-12-21): one row per direct
   dependency and per external tool (such as the Swift toolchain, Xcode and a project generator), with its owner, pinned
   version or SHA, **why it's here** and what it can touch, so a Dependabot or advisory alert maps straight to a reason and
   an owner. Dependabot security alerts on, and a CI check that fails when a manifest gains a package that
   `DEPENDENCIES.md` doesn't list. Seed it from the dependency table in the private Phase 0 audit.
   - **Built 2026-12-21** for the agent (items 7 and 8): the `agent` workflow, NuGet lock files with locked restore, the
     pinned SDK, Dependabot for NuGet, and `DEPENDENCIES.md`. Still to come: its CI check, CodeQL, and the iPad build.
9. **Security review stamp.** A read-only `security-reviewer` agent (`.claude/agents/`) reviews staged changes in the
   review scope (the network listener and pairing, the input injection, the installer and firewall rules, signing and
   CI, every script, the guards, `.claude/settings.json` and `.claude/hooks/`). Scope by directory, not by file list.
   If it finds nothing critical or important it writes a stamp; `pre-commit` refuses a scope commit without one, and a
   `SubagentStop` hook refuses a hand-back with unstamped scope changes. Deny the skip variable to agents.
10. **Agent deny rules,** already in `.claude/settings.json`; extend them with the skip variable and the private pattern
    file once those exist. The deny rules and hooks are themselves in the review scope.
11. **Attested releases.** A tag builds the Windows agent in CI and GitHub attests the bytes; the iPad build is signed
    on a Mac runner from secrets.

## The security model, before anything listens on the network

The brief's list, as acceptance criteria for the first networked milestone: pairing with a code shown on the PC; an
authenticated, encrypted channel; bound to USB or the local network by default; firewall rules the installer adds and
removes; `docs/threat-model.md` covering who can send input, what a stolen pairing gets them, and how to revoke it.
Fuzz the packet parser and keep its test vectors in the shared protocol spec.

## Rulebooks to keep (maintainer-approved, 2026-12-21)

Each one has a trigger that says when it must change and a guard that fails when it didn't; a rulebook without both
goes stale. Create them on the empty repository; the guards join `scripts/check.sh`.

| Rulebook | Holds | Update when | Guard |
|---|---|---|---|
| `docs/threat-model.md` | Assets, trust boundaries, the threats found in the private Phase 0 audit, the test or control behind each | A change in the review scope (listener, pairing, injection, installer, firewall, streaming, firmware, signing) | The security stamp needs a threat-model diff or an explicit "no change" line |
| `DEPENDENCIES.md` | Owner, pin, why it's here, what it can touch, per dependency and external tool | Any manifest or lock-file change | Dependabot; CI fails on a package the file doesn't list |
| `docs/security/dev-environment.md` | How the app is built and signed, as a runbook, plus a checklist for a new audit (until 2026-12-23: the xtool procedure) | The Xcode, Swift or project generator pin moves | Moving a pin needs the checklist ticked in the same PR |
| `docs/security/incident-runbook.md` | Leaked Apple ID or signing key, compromised release, reported vulnerability: revoke, rotate, yank, advise, force re-pairing | After any incident or drill | One rehearsal before the first public release |
| `SECURITY.md` | Private reporting, supported versions, response time | Each release | GitHub private vulnerability reporting on |
| `PRIVACY.md` | What is collected (nothing), what crosses the network | Any new network call or stored data | CI compares hosts in the code against the list in the file |
| `docs/protocol/` (spec + test vectors) | Packet format, ranges, versioning, rejection rules | Any packet format change | Both sides test against the shared vectors; the fuzz corpus lives here |
| `GLOSSARY.md` | One meaning per term (hover, coalesced, predicted, pressure curve, tablet area, report) | A new term in code or ADRs | Reviewers flag an undefined term |
| `docs/learning-log.md` | Failed attempts and per-milestone numbers (latency, jitter, CPU) | Each milestone and failed attempt | Part of closing a milestone |
| `docs/release-checklist.md` + `CHANGELOG.md` | Version, Mac-runner build, signing, attestations, Store submission, privacy and threat-model recheck | Each release | A tag only follows a PR with the checklist ticked |

The Phase 0 audit (`AUDIT.md`, in the private `umbrapen-app` repo) stays a dated snapshot: a pin move gets a new audit section, not edits to the old one.

## Feedback loops that take the human out of the inner loop (maintainer-approved, 2026-12-21)

The slow loops here are the iPad (no simulator, no debugger, 7-day signing, manual USB attach) and feel, which needs a
human. Each item turns one of them into something an agent can check alone. In priority order:

1. **Record once, replay forever.** A recorder (in the Safari page first) saves real Pencil sessions to
   `tests/recordings/` in the protocol's own format. Replay tests run them headlessly through filters, prediction and
   mapping, and report jitter, lag in ms and overshoot against golden outputs with tolerances.
2. **Logic off the device.** Protocol, filters, prediction and mapping live in a plain Swift package and a C# library,
   tested with `swift test` (WSL and Linux CI) and `dotnet test`. The iPad app is a thin shell.
3. **Self-checking injection.** A test window records the `WM_POINTER` messages it receives; a test injects through
   the synthetic pointer API and asserts pressure, tilt and pen type arrive intact. Locally in `check.sh`; on CI only
   if the runner's session allows it `[NEEDS VERIFICATION]`.
4. **One protocol definition.** Shared vectors in `docs/protocol/vectors/`; a cross-language conformance test (Swift
   and TypeScript encode, C# decodes, and back).
5. **Device steps as one command with readable output.** `scripts/dev/ipad-cycle.sh`, run by the maintainer, builds,
   signs, installs, launches and writes the device log to `logs/ipad-latest.log` (git-ignored). Agents read the file
   instead of asking.
6. **Latency in every packet.** Touch, send, receive and inject timestamps in each frame, with gaps logged per run;
   slow-motion video only calibrates the end-to-end figure, once per milestone.
7. **API cards** in `docs/reference/`: one page per external API (synthetic pointer, UITouch and Pencil, Pointer
   Events, usbmux), with exact signatures, ranges, pitfalls, a citation into `docs/raw-sources/` and a "last verified"
   date. Plus a short code map in `AGENTS.md`, `GLOSSARY.md`, and Context7 for libraries.
8. **Fast in-session feedback.** A `PostToolUse` hook formats the edited file and runs the quick type check for its
   language; every brief states "done = these commands pass".
9. **Measure the process.** `workflow-metrics.sh` from day one, plus review rounds per PR, CI failures after a local
   pass, and the duration of each human-in-the-loop step, to pick the next loop to automate.

## Copy, don't rewrite: the proven files

metaphor-accessibility is public and the maintainer's own (GPL-3.0); copy from `main` and adapt, crediting the file and
commit in a comment. Paths are in that repository.

| Piece | Source | Adapt |
|---|---|---|
| Check entry point and modules | `scripts/check.sh`, `scripts/check/` (`run.sh`, `rules.sh`, `message.sh`, `tree-hash.sh`, `affected.sh`, `pool.sh`, `live-log.sh`, `check-status.sh`) | Drop the game, Ghidra, WSL and Pester parts; keep stages, the recorded pass per tree, the build-slot lock and the live log |
| Git hooks | `scripts/githooks/`, `scripts/ci/pre-push-hook.sh` | As is, with this project's stages |
| Security stamp | `scripts/ci/security-stamp.sh`, `scripts/dev/require-stamp-before-handback.sh` (the `SubagentStop` hook) | New scope list: listener, pairing, injection, installer, signing, CI, scripts, guards, `.claude/` |
| Delivery | `scripts/dev/pr-auto.sh` | As is |
| PR helpers | `scripts/dev/pr-status.sh`, `scripts/dev/queue.sh`, `scripts/dev/prune-worktrees.sh` | As is |
| Workflow metrics | `scripts/dev/workflow-metrics.sh` | As is; keep check costs and PR throughput from the start |
| CI | `.github/workflows/ci.yml` | Windows build and tests, a macOS-runner iPad build, CodeQL, the vulnerability audit |
| Outside-PR gate | `.github/workflows/review-gate.yml` | `pull_request_target`, never runs the PR's code; needs a repository Actions policy set |
| Reporting jobs | `conflict-alert.yml`, `queue-watch.yml`, `flake-report.yml`, `scorecard.yml`, `slow.yml`, `smells.yml` and their `scripts/ci/` scripts | Add once there are PRs to watch |
| Release | `.github/workflows/release.yml` | Tag to attested Windows build; the iPad build signed on a Mac runner from secrets |
| Vulnerability audit | `scripts/ci/vuln-audit.sh` | Reads only committed lock files |
| GitHub outage | `scripts/ci/github-outage.sh`, `docs/contributors/how-to/handle-a-github-outage.md` | As is |

The decisions behind them, worth reading before copying (all in `docs/adr/`):

- 0008, CI fast path and a Windows gate: PRs run the fast path, the merge queue and `main` run everything.
- 0012, clean merges carry the review: a clean merge from `main` keeps the stamp; a conflict fix in scope needs a new
  review.
- 0013, check modules by concern.
- 0014, review scope by directory: a new script is in scope with no edit, and the guards review themselves.
- 0021, merge checks reuse parent passes.
- 0034, one build with a hidden dev mode: no debug and release split; debug features behind a file only developers
  create.

## GitHub setup that can't wait (Proposed, 2026-12-21)

These are cheap now and expensive later, because names live in URLs and history is permanent. "Maintainer" means it
needs the maintainer's hands or an action agents are denied; "agent, with OK" means an agent runs `gh` after the
maintainer says go for that step.

| # | Step | Who | Why now |
|---|---|---|---|
| 1 | Choose the product name and the owner. **Decided 2026-12-21: Umbrapen, in the `Sour-Dev-Home` org** (ADR 0008; trademark search still due) | Maintainer (grilling) | The SwiftPM dependency URL, namespaces and bundle ID all embed it |
| 2 | **Create both repositories as private**, including the one that will be public | Maintainer, or agent with OK (`gh repo create --private`) | The public one goes public only after the leak guards have scanned its full history |
| 3 | Flip the public repo to public. **Decided 2026-12-21: sooner, because the free plan allows rulesets, required checks, secret scanning and private vulnerability reporting only on public repos** (both the ruleset and classic branch protection returned 403 "Upgrade to GitHub Pro or make this repository public"). Gate: a pre-publication review of the full history | **Maintainer** (agents are denied `gh repo edit --visibility`) | One-way door: forks and caches keep anything published |
| 4 | Security settings on both repos: secret scanning with push protection; Dependabot alerts and security updates; private vulnerability reporting | Agent, with OK (REST API) | Must be on before the first push, not after a leak. **Secret scanning is free on public repos only** (`github-account-setup.md`) |
| 5 | Repo settings: squash-only merges, auto-merge allowed, delete head branches on merge, default `GITHUB_TOKEN` read-only, Actions limited to GitHub-owned actions, with "Require actions to be pinned to a full-length commit SHA" on (Settings → Actions → General; `github-account-setup.md`) | Agent, with OK | Every later workflow inherits them |
| 4–5 done | **Applied 2026-12-21**, read back through the API; the settings that need a public repo are applied the day it goes public | Agent, with OK | — |
| 6 | Ruleset on `main`: PRs only, required checks, merge queue (if the plan allows it; ADR 0002), no force push, no deletion; exported to `.github/rulesets/main.json` | Agent, with OK | Rules added later miss everything merged before. **Done 2026-12-21**, the day the repo went public: no deletion, no force push, linear history, signed commits, PRs with squash only, `tests` and `guards` required and up to date, no bypass. No merge queue yet. Secret scanning with push protection and private vulnerability reporting were turned on the same day |
| 7 | **A fine-grained token for agents** with the least access the work needs | **Maintainer** (creating tokens needs the maintainer's login) | Limits the damage an agent mistake or a prompt injection can do. **Done 2026-12-21** (details kept private) |
| 8 | Commit signing with an SSH key, plus vigilant mode | Maintainer | Signed history from the first commit |
| 9 | 2FA with a passkey or hardware key on the GitHub account | Maintainer | The account owns the code and, later, the release pipeline |
| 10 | GitHub Environments in the private repo, `testflight` and `app-store`, each requiring the maintainer's approval, holding the signing secrets. **Not possible on our GitHub plan (2026-12-23);** what replaces it is in `security-summary.md`, part 1 | Maintainer adds the secret values; an agent may create the empty environments with OK | The gate between staging and production (below) |
| 11 | The Apple Developer Program as an individual ([ADR 0019](adr/0019-native-app-through-testflight.md); until 2026-12-23: a separate, free Apple ID) | Maintainer | Needed before the first signed build. An organisation is still needed before a paid release (ADR 0004) |

## Agent isolation options (Proposed, 2026-12-21)

| Tool | Isolates | Use it for | Limits |
|---|---|---|---|
| **Git worktrees** (`isolation: "worktree"`) | Source files and branches | **Default for every implementer** | Same user, same caches, same network; no protection from a malicious package's install script |
| **Build-slot lock** (2 slots, machine-wide) | CPU and memory | Every build or test run | — |
| **Tool permissions per agent** (`.claude/agents/*.md`), deny rules, hooks | What an agent can call | Read-only reviewers; no xtool, usbipd, force-push or visibility change | Matches command text, so it stops mistakes, not a determined bypass |
| **A separate WSL distro for xtool credentials** | Apple tokens and signing key | Not used: xtool was dropped on 2026-12-23 (ADR 0019) | — |
| **Containers** (Docker, already installed) | Toolchain and install scripts | Linux-side builds (`swift test`, the web build with `pnpm --ignore-scripts`), fuzzing, untrusted repos under audit | Can't test Windows injection |
| **Windows Sandbox** (Pro and higher editions) | The whole OS state, discarded on close | **Installer tests**: MSIX install and uninstall, firewall rules, a first-run on a clean machine `[NEEDS VERIFICATION: synthetic pointer inside the sandbox]` | Manual or scripted start; not every agent |
| **Remote (cloud) agents** (`isolation: "remote"`) | The machine | Docs, research, CI-config fixes, reviews: no load on the PC, no access to local secrets | No Windows desktop, no device |
| **CI runners** | Everything, fresh per job | The real verdict for every PR | Billed macOS minutes in the private repo |

## Staging and production

**There is no server, so there is no hosted staging environment.** Staging means release channels, and the gate is
an approval:

| Environment | iPad | Windows | Gate |
|---|---|---|---|
| Dev | The simulator on GitHub's runner; the core's tests on Linux | Local build | `check.sh full` |
| **Staging** | TestFlight (internal, then external testers) | Microsoft Store package flight | Merge to `main`, then the maintainer starts the signed build (`security-summary.md`, part 1) |
| **Production** | App Store, phased over 7 days | Store gradual rollout | The maintainer starts it + the release checklist |

Two things stand in for a staging server:
- **A version-skew test in CI:** the new agent against the previous app release's recorded traffic, and the reverse.
- **A device and OS matrix in the release checklist:** the maintainer's iPad; Windows 11, and Windows 10 1809+
  (the API minimum, `windows-synthetic-pointer-api.md`) in a VM `[NEEDS VERIFICATION: pen injection in a VM]`.

A real staging environment is only needed if a backend ever appears (accounts, licensing, sync). That would be its own
ADR.

## Metrics to log from day one (Proposed, 2026-12-21)

**Rules for all of them:**
- **No telemetry.** Nothing leaves a user's machine unless they press "Export diagnostics" and send the file
  themselves.
- **No stroke positions in logs by default.** A stroke log can contain a signature. Recordings for replay tests are made
  by the maintainer from demo drawing only.
- **One structured format:** JSON Lines with `schema`, `ts`, `event` and fields in SI units with the unit in the name
  (`lat_ms`, `cpu_pct`). Size-capped rotation. One summary line per session.
- **Benchmarks append to `docs/metrics/*.csv`** with commit SHA, date and a non-personal machine label. These are the
  portfolio's before-and-after numbers.
- **No targets set yet.** Targets come after a baseline is measured, not from guesses. Units and definitions go in
  `GLOSSARY.md`.

| Group | Metric | Where it comes from | Why now |
|---|---|---|---|
| **Latency** (the product's point) | Touch→inject p50/p95/p99, split into **iPad processing** (touch→send), **transport** (send→receive, clock-offset corrected via Ping/Pong) and **agent pipeline** (receive→inject) | Timestamps already in the protocol (spec §3) | Every later optimisation needs a baseline from milestone 1 |
| | Glass-to-pixel end to end | Slow-motion video, once per milestone | Calibrates the logged numbers against reality |
| | Inject jitter (std dev of inject intervals vs input intervals); achieved sample rate (Hz) | Agent log | Jitter is what "feels" wrong before latency does |
| **Feel** | Filter lag (ms), prediction error (px, and ms ahead), overshoot | Replay benchmarks | Turns smoothing work into numbers |
| **Link** | Loss, reorder, duplicate, stale-drop rates; **watchdog lifts** (count); reconnects; bandwidth KB/s | Agent log | A false watchdog lift is a user-visible bug |
| **Resources** | Agent CPU %, working set, **GC count and pause time, hot-path allocations** (target 0); iPad CPU, thermal state, battery %/h | .NET runtime counters `[NEEDS VERIFICATION: API]`; iOS `ProcessInfo.thermalState` `[NEEDS VERIFICATION]`; a timed battery run per milestone | ADR 0001's exit criterion for C# is GC jitter; battery decides whether long sessions work |
| **Security** | Unauthenticated packets dropped, decode errors by `DecodeError`, replay rejects, pairing attempts and failures, handshake time | Agent log | A spike is an attack or a bug; the baseline tells which |
| **Reliability** | Agent startup time, time to first stroke after connect, crashes (agent: local crash file) | Agent log | Users judge first-run experience in seconds |
| **Engineering process** | Push→green time p50/p90, queue wait, queue failure rate, flake rate, review rounds per PR, bugs found in review vs after merge, mutation score, test count and suite time | `workflow-metrics.sh`, GitHub API | Proves the harness pays for itself; a portfolio "how it's checked" story |
| **Compute and cost** | CI minutes and $ by OS; local check durations; **agent tokens and $ per issue**; human-in-the-loop minutes per milestone; worktree disk use | GitHub billing API; Claude Code's own cost reporting or OpenTelemetry export to a local file `[NEEDS VERIFICATION]`; a log line per hand-back | Shows what the AI-driven workflow actually costs, per feature |
| **After release** | Crash reports and diagnostics users opted into, review rejections and time in review, ratings, support issues, proceeds | App Store Connect, Partner Center `[NEEDS VERIFICATION: what each provides]` | Store-side data needs no telemetry of our own |

**Baseline before building:** if the maintainer already owns a commercial iPad-tablet app, measure its
glass-to-pixel latency with the same slow-motion method. That's the bar to beat, measured, not quoted. Nothing is
bought for this.

## Development visibility (Proposed, 2026-12-21)

Build the cheap ones now; the heavy ones only when a question needs them.

| Tool | Shows | Now or later | Trade-off |
|---|---|---|---|
| **Live dev HUD in the agent** (hidden dev mode, the source project's ADR 0034) and the same overlay on the iPad | Live latency split, jitter, Hz, loss, watchdog lifts, GC pauses, battery and thermal state | **Now**: it's where feel is debugged | Code in the product, behind a developer-only switch |
| **PR bench comment** | Each PR's latency, jitter and allocation delta vs `main`, from the replay benchmarks | **Now** (with the first benchmark) | CI minutes; noisy on shared runners, so compare against a same-run baseline and report a range |
| **Generated static dashboard** (`scripts/dev/dashboard.sh` → `docs/metrics/index.html`) | Trends from the metrics CSVs: latency, mutation score, push→green, CI $, agent $ per issue, worktrees and disk | **Now** | Not live; no infrastructure to run |
| **GitHub Projects board + issue labels** | Work state across both repos; `ready-for-agent`, blocked, in queue | **Now** | Lives on GitHub, not local |
| **Session log summariser** (`scripts/dev/logstats`) | One readable summary per JSONL session log | **Now** | — |
| **OpenSSF Scorecard, CodeQL, Dependabot** (`scorecard.yml` from the source project) | Supply-chain and security posture | At repo setup | — |
| **Grafana + Prometheus/Loki in Docker** | Live time series across many sessions | **Later**, only if the HUD and dashboard can't answer a question | Upkeep, another dependency, attack surface on the PC |
| **Claude Code OpenTelemetry to a local collector** | Agent tokens, cost and tool use per session | When cost per issue needs more than the hand-back log line `[NEEDS VERIFICATION: feature]` | Another local service |

## Subagent and worktree lifecycle (Proposed, 2026-12-21)

**The principle: the context of a problem lives in GitHub, not on disk or in an agent's memory.** The issue holds the
spec, the branch on `origin` holds the code, and the PR's "Agent state" section holds the reasoning. A worktree is
disposable scratch space and an agent is disposable compute. Both can go the moment the work is pushed, because any
later round rebuilds them from those three in seconds.

**Lifecycle of one piece of work:**
1. **Spawn:** the coordinator launches an `implementer` with `isolation: "worktree"` from the latest `origin/main`. The
   worktree lives under `<repo>/.claude/worktrees/`. The agent runs `git worktree lock --reason "agent <name>"`
   first.
2. **Work:** test first, then `check.sh full` passes. The agent pushes, opens one PR with auto-merge on, and **writes
   the "Agent state" section of the PR body** (below).
3. **Hand-back:** the agent unlocks the worktree, shuts its build servers down (`dotnet build-server shutdown`) and
   reports. The coordinator then runs `prune-worktrees.sh`. The worktree is clean and its head is on a remote branch,
   so it is removed now, **not** after the merge.
4. **Queue or CI failure:** `queue-watch` notifies the coordinator, which classifies it:
   - **Tiny** (format, a stale generated file, a merge from `main` with no conflict in the review scope): the
     coordinator fixes it itself in a fresh worktree on the same branch.
   - **Flaky:** re-run once; if it fails again it's real, and a flake issue is filed either way.
   - **Real:** a **fresh implementer on the same branch and the same PR**, briefed with the Agent state section, the
     issue link and the failing log's summary lines (not the whole log). Never a new or stacked PR.
   - **A question about intent:** resume the original agent with one `SendMessage`, the only case where its
     transcript is worth paying for.
5. **Merge:** GitHub deletes the head branch automatically (repository setting); the PR, Agent state and issue remain.
   Closed-unmerged branches are kept 30 days, then deleted by a scheduled job.

**The Agent state section** (kept current at every hand-back, at most about 40 lines). It replaces the transcript as
the record, and doubles as the portfolio's review trail:
- issue, goal, acceptance criteria met (yes/no each);
- decisions taken and why; what was tried and rejected, with the number that rejected it;
- files touched; the `check.sh full` summary line and the tree hash it passed on;
- open risks, and anything the reviewer should look at first;
- "to resume": the exact next step if this PR comes back.

**Disk:**
- **The repo and its worktrees live on the drive with the most free space** (maintainer decision, 2026-12-21; the
  path stays out of committed files).
- **Shared caches, not per-worktree copies,** on that same drive: `NUGET_PACKAGES`, the npm or pnpm store (pnpm hard-links, so
  `node_modules` per worktree stays small), and the dev WSL distro's disk (import it there; flags
  `[NEEDS VERIFICATION]`). Build output (`bin/`, `obj/`, `.build/`) stays inside the worktree, so removing the worktree
  removes it.
- **Prune triggers:** after every hand-back (the coordinator), daily (a scheduled task), and in `check.sh`, which warns
  when there are more than 6 worktrees or a drive has under 30 GB free.
- **Never removed automatically:** a locked worktree (agent running), a dirty one, or one whose head isn't on `origin`.
  The prune script refuses these and says why; the coordinator decides.

## Lessons that cost days there

- **Fail early locally.** Implementers run the full check before hand-back; never offload a failing run to CI.
- **Queue push race.** Turn auto-merge on only after GitHub shows the new head (`pr-auto.sh` waits for it). Screen PRs
  that touch generated files one at a time.
- **Stuck PRs.** Read the job log and githubstatus.com before touching CI limits.
- **Shared machine.** Builds take a slot from a machine-wide lock (2 slots); more agents than slots just wait. Shut
  build servers down after each agent.
- **Worktrees.** Prune merged ones (`prune-worktrees.sh`); they fill the disk.
- **Long jobs.** Run them in the background with a completion notice; never poll a log file. For work handed to
  another machine, a submit-and-watch script that wakes the coordinator on hand-back.
- **Reviews.** Pre-PR reviewer on the diff, spec review for guard changes (a change once passed `full` and the security
  review and still failed CI), a fresh agent per later review round.

## Ways of working that measurably helped

- **Issues as specs,** grilled first, decisions written into the issue as a numbered list; `ready-for-agent` when an
  agent may build it.
- **Batch by files, not by topic:** one agent per group of issues that change the same files; unrelated issues get
  their own brief. Tiny fixes stay in the coordinating session.
- **Reviewer before the PR,** on the diff, then one full check on the final tree; never hand a failing run to CI.
- **Auto-merge on every PR at creation**; the merge queue does the rest. Never stack PRs.
- **Behind a testing flag:** behaviour that needs a human to judge (feel, latency, pressure curves) merges off by
  default with written check steps, and is flipped on after the check.
- **Measure:** keep before and after numbers for latency and frame timing, the way the source project kept walk-sweep
  numbers.
