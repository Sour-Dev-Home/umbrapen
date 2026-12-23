# Security summary of the development toolchain

**Since 2026-12-23 the app takes another way to the iPad:** a build service signs it, TestFlight delivers it
([ADR 0019](adr/0019-native-app-through-testflight.md)). The first part below holds that way's conditions. The second part is
the audit of xtool, which nobody uses now. It stays as history, and would count again if xtool came back.

# Part 1: signing and TestFlight (2026-12-23)

Status: **Proposed.** Nothing here is set up yet. **The maintainer must accept this part before step 7 of
[the plan](native-app-plan.md) begins.** Who signs, Xcode Cloud or GitHub, is open in ADR 0019. Conditions 1 to 4 hold for both.

## What is worth stealing

| Secret | What a thief can do with it | Where it lives |
|---|---|---|
| The Apple account | Everything below, and more | With the maintainer only |
| The signing key (distribution certificate with its private key, and the App Store profile). **Only if GitHub signs** | Sign an app in our name | The secrets of the signing repository, and one copy in the maintainer's password manager |
| The App Store Connect API key. **Only if GitHub signs** | Upload builds and act as a developer on **every** app of the account: a team key can't be limited to one ([source](raw-sources/apple-app-store-connect-api-keys.md)) | The same two places |

Sending a changed app to the iPad probably takes both keys `[NEEDS VERIFICATION: whether the API key alone can use Apple's
cloud signing]`. Until that is known, the loss of one counts as the loss of both.

## Conditions, whoever signs

1. **Only the maintainer** signs in at Apple, pays, makes keys and enters secrets. Never in a chat, on a command line or in
   a file that an agent can read. The Apple account has two-factor authentication and a strong password used nowhere else.
2. **No agent can start, change or read signing. This is a gate, not a promise:** a program running as the maintainer's
   Windows user can use every login stored there. So before any secret is entered **or Xcode Cloud is connected**:
   - Agents use a GitHub identity of their own, with few rights. GitHub's terms allow one free machine account beside the
     personal one ([source](raw-sources/github-machine-accounts-deploy-keys-artifacts.md)).
   - No login with more rights is stored where an agent's shell can reach it: not for `git`, `gh` or SSH, and not in a browser
     that stays signed in to GitHub or App Store Connect. The maintainer uses another device or another Windows user for those.
   - **From an agent's shell, each of these is tried and must fail:** see the signing repository, read or list its secrets,
     start its workflow, change the workflow, and reach App Store Connect. The results are written down. If one try succeeds,
     neither happens.
   - The Xcode Cloud workflow exists only once it is connected, and "not found" is no passed try. So starting and editing it
     are tried right after connecting. If one try succeeds, it is disconnected. **From connecting until these tries have
     failed, no agent does anything else and none can push to `umbrapen-app`,** because Apple's first workflow may build on every push. Builds
     made in that time are expired and never go to testers.
3. **The maintainer names what is signed.** "It is on `main`" doesn't mean that anyone read it. They read a commit on GitHub's
   own page and note its full SHA there, not from an agent's message.
4. **A build is checked before it is installed.** Recognising a build doesn't stop a forged one, so:
   - builds go to the testers' group by hand, never automatically ([source](raw-sources/apple-testflight.md));
   - automatic updates are off in the iPad's TestFlight app, which has a switch for each app (same source)
     `[NEEDS VERIFICATION: on the iPad]`;
   - before each installation the maintainer compares App Store Connect's list of builds with the runs they started. A build
     without a run is an attack until proven otherwise (see "How to revoke");
   - the app shows its commit and build number.

**If Xcode Cloud signs,** also: Apple's GitHub app gets `umbrapen-app` alone; the only start condition is by hand; editing the
workflow is restricted; the build is clean, without a cache; no step passes a build to testers by itself; no secret is
stored in it. The commit in the report must be the one from condition 3 before the build goes to the group. The bundle ID and
the entitlements come from the project, so the maintainer checks both in that commit.

## Conditions if GitHub signs

GitHub offers required reviewers for a private repository only on the Enterprise plan, and environment secrets only from the
Team plan on; the organisation is on the free plan (2026-12-23;
[source](raw-sources/github-environments-secrets-and-prices.md)). These replace them:

5. **A third private repository holds only the signing workflow, its secrets and a fixed list.** Agents have no access to it.
   It reads `umbrapen-app` with a read-only deploy key. `umbrapen-app` holds no secret at all.
6. **One commit.** The workflow starts by hand only and asks for the full SHA from condition 3. It refuses a branch, a tag, a
   short SHA, and a commit that isn't on the app's `main`, and checks that what it fetched is that commit.
7. **Two jobs, and no way back to one.** The first builds and has no Apple secret. The second signs in a temporary keychain
   and uploads. It:
   - runs no code of the project;
   - takes the bundle ID and the entitlements from the fixed list, never from the build, and refuses a build that differs;
   - takes the build from the same run only, and **stops** when its SHA-256 isn't the one the first job gave. GitHub itself
     only warns ([source](raw-sources/github-machine-accounts-deploy-keys-artifacts.md));
   - uses no cache.

   If that doesn't work, stop and ask the maintainer.
8. **Few rights, all pinned.** Every workflow states `permissions: contents: read`. Only GitHub's own actions, by full commit
   SHA, on GitHub's own runners. Xcode by its path, packages by `Package.resolved`. No `pull_request_target` or `workflow_run`.
9. **The order:** limit the access (condition 2); review the workflow; the maintainer pushes it; try it with a dummy secret,
   and try the failures of condition 2; only then the real secrets.
10. **The keys.** The API key is a team key with the role Developer, the least that may upload
    ([source](raw-sources/apple-testflight.md)): not an individual key, which has its user's rights, and not Admin. The signing
    key is made while no agent runs, and encrypted at once. No unencrypted copy stays on the PC.
11. **Logs.** The run prints the commit, the core's version, the build number and the file's SHA-256. The maintainer's legal
    name and the Team ID, which are part of the certificate's name, are masked.

**Never in this repository:** any of this, or the bundle ID or Team ID (ADR 0005).

**What is left:** a commit that the maintainer read without seeing what it does. Trust in Apple, and in GitHub's runner if it
signs. An attacker who already runs as the maintainer's Windows user can wait for them to sign in.

## How to revoke

Close the way in first, and look into it afterwards. Work from a device that isn't under suspicion.

| What happened | Do this, in this order |
|---|---|
| **A build was changed, or you can't tell** | 1. Remove the iPad on the PC: that ends its access at once. 2. Revoke the API key, or switch off Xcode Cloud's workflows, so that no other build comes. 3. Expire the build in TestFlight. 4. Delete the app from the iPad. 5. Revoke the certificate. 6. Look for iPads in the PC's list that you don't know, and treat the PC as if a stranger had used it. 7. Read the runs and commits |
| **GitHub was taken over** (account, token or the PC's login) | 1. Revoke both Apple keys at once; with Xcode Cloud, switch its workflows off and uninstall Apple's GitHub app. 2. Change the password. 3. Check passkeys, tokens, SSH keys, deploy keys, OAuth apps and members, and remove what isn't yours. 4. Cancel running jobs. 5. Look for a changed build, as above. **New secrets only once the cause is known** |
| **The Apple account was taken over** | 1. Remove the iPad on the PC. 2. Change the password, and remove unknown devices and phone numbers from the account. If you can't get in, go to Apple's account recovery and support. 3. Remove unknown users and API keys in App Store Connect; revoke all keys and certificates. 4. Expire every build. 5. Go on as for a changed build |
| **The iPad was lost** | 1. Remove it on the PC. 2. Mark it as lost at Apple. 3. Look for unknown iPads, and if it could have been unlocked, treat the PC as if a stranger had used it. The signing keys aren't on it, but it may be signed in to the Apple account: remove it there |
| The API key leaked, or might have | 1. Revoke it in App Store Connect, "Users and Access". It can't be brought back. 2. Expire builds that you didn't start. 3. Revoke the certificate too, as long as it's unknown whether one key is enough |
| The signing key leaked | 1. Revoke the certificate. Its profile becomes invalid ([source](raw-sources/apple-signing-certificates-and-profiles.md)). 2. Revoke the API key too, for the same reason. What an installed build then does is `[NEEDS VERIFICATION]` |
| **Nothing: planned renewal** | Once a year, and before the certificate, its profile or the membership ends: make the new key, enter it, prove it with a build, then revoke the old one. The dates go into the maintainer's calendar when each is made. With Xcode Cloud, Apple renews the certificate itself ([source](raw-sources/apple-xcode-cloud.md)) |

The exact pages for these steps at Apple and GitHub are `[NEEDS VERIFICATION: walk through them once, before the first real
secret]`.

# Part 2: xtool (Phase 0, 2026-12-21)

**History since 2026-12-23.** Of its conditions only 6 still applies in spirit: nothing is released from xtool. The others are
about xtool, anisette, the cable and the Xcode archive, none of which is used. Why condition 1, a separate Apple account, was
dropped is in ADR 0019, "Account".

Before any code was written, the toolchain for building the iPad app on Windows was audited read-only:
- [xtool](https://github.com/xtool-org/xtool) at tag `1.26.0` (`6aa880a5d767e75980f0cb7e12d02625f45809f5`);
- its Swift dependencies;
- the anisette server it talks to;
- Apple's Xcode archive;
- [usbipd-win](https://github.com/dorssel/usbipd-win) `v5.3.0`.

The full audit, with file and line evidence at pinned commits, is kept in the project's private repository. This page
is the public summary.

**Verdict: go with conditions.** xtool's own code is careful where it counts:
- SRP-6a login;
- no stored password;
- tight file permissions on its credential files;
- no telemetry found (checked against a control search).

The risks sit around it, and each has a mitigation:

| Area | Finding | Mitigation |
|---|---|---|
| Release binaries | Tags aren't signed, the AppImage has no attestation, and the release build isn't reproducible | Build from source at a pinned commit, using only the versions in the resolved file |
| Credentials at rest | The token and signing key are plaintext files, readable only by the owner (0600 in a 0700 folder) | A dedicated single-user WSL distro; log out and delete when done |
| Anisette | By default a third-party server receives a per-install ID, Apple's provisioning data and the user's IP (not the Apple ID, password or token) | Self-host the anisette server on `127.0.0.1` |
| Xcode archive | The archive isn't signature-checked during extraction, and the SDK tarballs aren't hashed | Download from Apple only; check recorded digests; extract as non-root in a throwaway distro |
| usbipd-win | The installer opens TCP 3240 to the local subnet; bound devices can be attached without authentication | Verify the installer; narrow the firewall rule; bind only during a session |
| Danger switches | Environment variables can turn off TLS checks or log traffic; a `--password` flag exists | Never set them; never pass the flag |

## Conditions (binding if xtool is ever used)
1. A separate Apple ID for development, never the main one.
2. xtool built from source at the pinned tag, in a dedicated WSL distro, with
   `--only-use-versions-from-resolved-file`.
3. Anisette self-hosted on localhost. (The exception of 2026-12-22 for a public server was withdrawn unused on
   2026-12-23.)
4. usbipd-win locked down: installer verified, firewall rule narrowed, devices bound only per session.
5. Inputs verified: the Xcode archive from Apple only, and the SDK tarballs checked against the recorded digests.
6. Anything released is built on a GitHub macOS runner or a Mac, never with xtool.
7. Never set xtool's TLS-off, proxy or traffic-log variables; never pass a password on the command line.

## Evidence
Every xtool finding points to source files in the audited commit `6aa880a5` of
[xtool-org/xtool](https://github.com/xtool-org/xtool/tree/6aa880a5d767e75980f0cb7e12d02625f45809f5):
- the unsigned tags: `git tag -v 1.26.0` reports no signature;
- credential storage: `KeyValueStorage.swift`, `AuthToken.swift`, `Keypair.swift`;
- the anisette default: `OmnisetteADIProvider.swift`;
- the danger switches: `AsyncHTTPClient+HTTP.swift`, `LoggingMiddleware.swift`, `AuthCommand.swift`.

The Xcode-archive and usbipd-win rows are backed by the excerpts in [`raw-sources/`](raw-sources/).

xtool's published advisory [GHSA-fjh4-3q2j-6vh6](https://github.com/xtool-org/xtool/security/advisories/GHSA-fjh4-3q2j-6vh6)
(credential file permissions) is fixed in the audited version.
