# 0006. Repository layout: one folder per runtime, Swift manifest at the root

- Status: **Accepted** (2026-12-21, by the maintainer)
- Deciders: the maintainer
- Depends on: [0005](0005-public-repo-and-private-app-repo.md)
- Would be changed by: [0019](0019-native-app-through-testflight.md) (Proposed): the private repository has an Xcode project
  in place of its `Package.swift`

## Context

The layout has to work for:
- **code navigation:** language servers find a project root;
- **AI agents:** scope by directory, load the right rules, run the right checks;
- **review scope:** decided by directory (the source project's ADR 0014);
- **CI path filters, CODEOWNERS and outside collaborators.**

One constraint is hard: **SwiftPM needs `Package.swift` at the repository root** for a package another repo depends on,
but its targets may live in subfolders (`docs/raw-sources/swiftpm-package-at-repo-root.md`).

## Decision

Public repository (`umbrapen`, ADR 0008):

```
AGENTS.md            short: rules + a code map pointing at the folders below; CLAUDE.md = "@AGENTS.md"
README.md  LICENSE  CREDITS.md  SECURITY.md  PRIVACY.md  DEPENDENCIES.md  GLOSSARY.md  CHANGELOG.md
Package.swift        root manifest; targets point into swift/ (SwiftPM rule above)
Package.resolved
.github/             workflows/  rulesets/  CODEOWNERS  dependabot.yml  ISSUE_TEMPLATE/  PULL_REQUEST_TEMPLATE.md
.claude/             agents/  hooks/  settings.json
docs/
  adr/  protocol/ (spec, vectors/)  reference/ (API cards)  security/ (threat model, dev environment, incidents)
  agents/ (brief, lanes)  metrics/ (benchmark CSVs)  raw-sources/  learning-log.md  release-checklist.md
agent/               Windows agent, C#           ← its own AGENTS.md (C# rules), README (build/test in one command)
  Umbrapen.slnx  global.json  Directory.Build.props  Directory.Packages.props (central versions)
  src/   Core/ (pure: codec, filters, curve, mapper, watchdog)   Session/ (pairing, envelope)
         Transport/   Injection/ (Win32 sinks only)   App/ (tray UI, composition root)
  tests/ Core.Tests/  Contracts.Tests/ (shared IPenSink and codec suites)  Injection.Tests/ (local-only)
         Fuzz/  Bench/
swift/               shared Swift core, no UIKit ← its own AGENTS.md (Swift rules)
  Sources/Umbrapen/   Tests/UmbrapenTests/
web/                 Safari prototype, TypeScript ← its own AGENTS.md
  package.json  pnpm-lock.yaml  src/  tests/
firmware/            later (milestone 7)
tests/               cross-language: conformance/ (vector runner)  recordings/ (replay fixtures, demo data only)
scripts/             check.sh  check/  githooks/  dev/  ci/
```

The private repository (`umbrapen-app`, ADR 0008) mirrors the top level: `AGENTS.md`, `App/` (UIKit capture view, SwiftUI
screens), `Package.swift` depending on the public package by tag, `.github/`, and `scripts/` vendored at a tag.

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Top-level split | **By runtime** (`agent/`, `swift/`, `web/`, `firmware/`), each with its own manifest, README and `AGENTS.md` | By feature (`pairing/`, `input/`) across languages: no language server or build tool understands it | A feature spans folders, so its PR touches several | — |
| Pure vs platform code | Separate projects (`Core` vs `Injection`, `swift/` vs the private app) | One project per runtime | More project files | — |
| Swift manifest | **At the repo root, targets in `swift/`** | `swift/Package.swift`: the private app couldn't depend on it | A root file that isn't "about" the whole repo | SwiftPM gains subdirectory packages |
| Agent rules | Root `AGENTS.md` (short, with a code map) plus **one per runtime folder**, loaded when an agent works there | One long root file: every agent pays for every language's rules | Several files to keep consistent | — |
| Naming | **Product name fixed before the first project is created** (namespaces, bundle IDs, package names) | Rename later: touches every file, the SwiftPM URL and store records | — | — |

## Consequences

- An agent briefed on `agent/src/Core` loads only C# rules, runs only C# checks, and its review scope is clear from
  the path.
- Outside contributors find one command per folder in its README.
- The name is a blocking grilling question: nothing is scaffolded before it's chosen.
