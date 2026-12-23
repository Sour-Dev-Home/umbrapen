# 0005. Two repositories: a public core and a private app that depends on it

- Status: **Accepted** (2026-12-21, by the maintainer)
- Deciders: the maintainer
- Depends on: [0004](0004-release-through-the-stores-open-core-licence.md) (open core: everything public except the
  iPad app shell)
- Changed by: [0019](0019-native-app-through-testflight.md) (Proposed): the "protected environment with required reviewers"
  below doesn't exist for a private repository on our GitHub plan. So the app's repository holds no signing secrets: a third
  private repository does (decided by the maintainer on 2026-12-23)

## Context

ADR 0004 splits the product into a public, Apache-2.0 part and a proprietary, paid iPad app shell. The code has to live
somewhere that never leaks the private part, keeps the shared contracts in one place, and lets agents work on both.

## Decision

**Two repositories, with dependencies pointing one way: private → public, never the reverse.**

- **Public: `umbrapen`** (working name `pen-tablet` until ADR 0008) (Apache-2.0):
  - the protocol spec and test vectors;
  - the Windows agent;
  - the shared Swift core as a Swift package (codec, filters, prediction; no UIKit);
  - the Safari prototype page, the firmware, docs, ADRs, the learning log;
  - the harness (`check.sh`, hooks, guards).
- **Private: `umbrapen-app`** (ADR 0008) (all rights reserved, plus third-party notices):
  - the iPad app shell (UIKit capture view, SwiftUI screens, store assets);
  - its release workflow and **all Apple signing secrets**.
  - It depends on the public Swift core **pinned to a tag**, runs the public test vectors in its CI, and vendors the
    harness scripts at a pinned tag.

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Layout | **Two repos, private depends on public by tag** | **One private monorepo with a filtered public mirror** (subtree split or Copybara-style export): one bad filter or rewrite publishes private history. **Public monorepo with a private submodule**: exposes the private repo's name, breaks clones and CI for outsiders | Atomic cross-repo changes: a protocol change lands in public first (tagged), then a bump PR in private | Cross-repo PR pairs become frequent (more than about 1 in 5 app PRs) |
| Signing secrets | **Only in the private repo**, in a protected environment with required reviewers | Secrets in the public repo's CI | — | — |
| Security benefit | Pull requests from forks of the public repo can never reach Apple signing material, because the public repo has none | — | — | — |
| Version flow | Public release tag → Dependabot (or a scheduled job) opens a bump PR in private (Dependabot supports Swift packages: `github-environments-secrets-and-prices.md`) → the private CI runs the vectors and the app build | Tracking public `main` from the private repo | The app lags public `main` by one bump PR | — |
| Issues | Public issues for public code; private issues for the app; **vulnerabilities only through private advisories** (`SECURITY.md`) | One shared tracker | Some double bookkeeping | — |
| Harness | Source of truth in public; private vendors it at a tag | A third "harness" repo | One more sync step | The harness diverges between repos |

**Leak guards** (in `check.sh` and the pre-push hook of the public repo):
1. Fail if a private identifier appears: the app's bundle ID, App Store app ID, Team ID and the private
   module names (the private repo's name became public with ADR 0008). The patterns come from a local file outside the
   repository, so they aren't published.
2. Fail on signing material, personal data and absolute paths (already planned).
3. Pre-push: refuse unless the remote's visibility matches the repo's expected visibility (`gh repo view --json
   visibility`).
4. Never add the private repo as a remote of the public clone, or the reverse.

**Local layout:** both repos sit side by side on the local data drive. Agents get separate worktrees per repo. A change that spans both is
two briefs, public first.

**Where both repos live on GitHub:** the `Sour-Dev-Home` organisation (settled by ADR 0008). Visibility follows ADR
0004.

## Consequences

- **The portfolio shows the public repo:** protocol, agent, core, harness. The app is presented as a case study
  without its code.
- **The signing keys sit behind a repository fork contributors can't touch.**
- **Cost:** macOS runner minutes are billed only in the private repo, and only release and merge builds run there.
