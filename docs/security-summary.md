# Security summary of the development toolchain

**Since 2026-12-23 the app takes another way to the iPad:** a build service signs it, TestFlight delivers it
([ADR 0019](adr/0019-native-app-through-testflight.md)). The first part below holds that way's conditions. The second part is
the audit of xtool, which nobody uses now. It stays as history, and would count again if xtool came back.

# Part 1: signing and TestFlight (2026-12-23)

Status: **Accepted by the maintainer on 2026-12-23,** as the rules to follow. **Accepted isn't done:** condition 2 must be
met before step 6 of [the plan](native-app-plan.md) begins, and the tries in it before any secret is entered. That GitHub
signs, with a third private repository (ADR 0019, "Who signs"), and that agents get no second GitHub account was decided the
same day.

**Decided by the maintainer on 2026-12-24:** the PC's token may also change and start workflows ("The PC's token"), and an SSH
key that opens the maintainer's GitHub account may be on the PC (condition 2). Both say what is given up. The signing repository
gets no owner of its own (backlog, items 44 and 48; see the end of "The PC's token").

The signing key is made in a GitHub codespace, opened from the other device (condition 10).

## What is worth stealing

| Secret | What a thief can do with it | Where it lives |
|---|---|---|
| The Apple account | Everything below, and more | With the maintainer only |
| The signing key (distribution certificate with its private key, and the App Store profile) | Sign an app in our name | The secrets of the signing repository, and one copy in the maintainer's password manager |
| The App Store Connect API key | Upload builds and act as a developer on **every** app of the account: a team key can't be limited to one ([source](raw-sources/apple-app-store-connect-api-keys.md)) | The same two places |
| The GitHub account, or a browser signed in to it | Change the signing workflow, start it, and so use both keys above | With the maintainer only, on a device where no agent runs. The one exception is an SSH key that opens the account (condition 2) |

Sending a changed app to the iPad probably takes both keys `[NEEDS VERIFICATION: whether the API key alone can use Apple's
cloud signing]`. Until that is known, the loss of one counts as the loss of both.

## Conditions for accounts and builds

1. **Only the maintainer** signs in at Apple, pays, makes keys and enters secrets. Never in a chat, on a command line or in
   a file that an agent can read. The Apple account has two-factor authentication and a strong password used nowhere else.
2. **No agent can start, change or read signing, with one accepted exception: an SSH key (below). This is a gate, not a
   promise:** a program running as the maintainer's Windows user can use every login stored there. So before any secret is entered:
   - **The PC's `git` over HTTPS and `gh` use a fine-grained token** of the maintainer's account, and nothing else. What it may do is
     under "The PC's token" below.
   - **No broader login is stored in that Windows account:** not for `git` over HTTPS, `gh` or an editor, and not in a browser that
     stays signed in to GitHub or App Store Connect.
   - **The one exception: an SSH key that opens the maintainer's GitHub account may be on the PC. That is accepted** (decided by
     the maintainer on 2026-12-24: "the threat vector just isn't there to warrant it"). This says what is allowed, not what is
     there. **What is given up:** whoever controls such
     a key can write to every repository that the account can write to, the signing one included. Whoever can write there can also
     get at its secrets ([source](raw-sources/github-environments-secrets-and-prices.md)), so at both Apple keys. No condition here
     stops that beforehand. What is left is condition 4. It works only afterwards, and only when the maintainer looks, before an
     installation. It can show a build or a run that they didn't start. Copied keys that nobody has used yet may show nowhere,
     above all if the run was deleted.
   - **The maintainer uses another device** for GitHub's and Apple's settings, for the signing repository, and for reading the
     commit that is signed.
   - **The maintainer never confirms a device code or a sign-in that a program or an agent on the PC started,** on no device.
     That would give the PC a broader login.
   - **Old logins may stay on GitHub, but not on the PC** (decided by the maintainer on 2026-12-24).
     Every one that the PC can still use goes, except such an SSH key: out of the PC or, where that isn't possible, off
     GitHub. **Accepted risk:** a login that was copied away
     from the PC, or lies in a place nobody thought of, keeps working, and no try shows it.
   - **GitHub Apps,** installed in the organisation or authorised by the account, **and agents' connectors** aren't old logins:
     each one that an agent can use is removed, or limited to chosen repositories, never the signing one.
   - **From an agent's shell, each of these is tried and must fail:** see the signing repository, read or list its secrets,
     start its workflow, change the workflow, and reach App Store Connect. The signing repository and its workflow exist by
     then, with a dummy secret.
   - **Each try goes through every path except SSH:** `gh`, `git` over HTTPS, the PC's browser, **and every tool or connector that an
     agent can use** and that reaches GitHub or Apple. Over SSH a try may succeed, because of the exception above. A connector may keep its login elsewhere, so no look at the PC finds it.
     `GH_TOKEN` takes precedence over a stored login and would hide it, so `gh` and `git` are tried **with and without**
     `GH_TOKEN` and `GITHUB_TOKEN`.
   - **A control for each path,** because a failure alone proves nothing. With the token, seeing `umbrapen-app` and listing its
     workflows must succeed. Without it, `gh` must have no login at all, and a login stored for `git` must be the limited token:
     it reaches `umbrapen-app` and not the signing repository. The browser must
     show GitHub and App Store Connect signed out. A connector must reach a repository that it may see, and not the signing one.
   - **The maintainer runs the tries or watches them.** An agent's report isn't proof. The results are written down. **If one try
     succeeds, no secret is entered.**
   - The tries are made again after every new token or login on the PC, every change of the token's list of repositories, every
     new GitHub App or connector, and at each yearly renewal.
   - **If one succeeds once the real secrets are there:** take that access away and start no build. **If it was a broader login than
     the PC's token,** follow "GitHub was taken over" below. If it was the token, revoke both Apple keys at once: it could have started a
     changed workflow with them, and deleted the run and its logs
     ([source](raw-sources/github-tokens-oauth-and-org-policies.md)). Then clean the signing repository: read every commit, branch
     and run, and take out what isn't the maintainer's. Only then enter new keys. If a build could have been changed, also follow "A build was changed".
3. **The maintainer names what is signed.** "It is on `main`" doesn't mean that anyone read it. They read a commit on GitHub's
   own page and note its full SHA there, not from an agent's message. **The packages belong to it,** also our own public core:
   for each revision that changed in `Package.resolved`, they read the changes from the old revision to the new one.
4. **A build is checked before it is installed.** Recognising a build doesn't stop a forged one, so:
   - builds go to the testers' group by hand, never automatically ([source](raw-sources/apple-testflight.md));
   - automatic updates are off in the iPad's TestFlight app, which has a switch for each app (same source)
     `[NEEDS VERIFICATION: on the iPad]`;
   - before each installation the maintainer compares App Store Connect's list of builds with the runs they started. A build
     without a run is an attack until proven otherwise (see "How to revoke"). So is a run in the signing repository that they
     didn't start: then follow "GitHub was taken over", which begins with revoking both Apple keys;
   - the app shows its commit and build number.

## The PC's token (part of condition 2)

Facts about GitHub in this section are from [its own pages](raw-sources/github-tokens-oauth-and-org-policies.md), unless
another source is named.

| Setting | Chosen |
|---|---|
| Kind | Fine-grained, never classic: a classic one reaches every repository its owner can reach |
| Owner | The organisation. Such a token has no rights over the maintainer's account, so it can't add an SSH key there |
| Repositories | "Only select repositories", chosen by name: `umbrapen`, `umbrapen-app`, and other repositories of the organisation that the maintainer chooses (2026-12-23), under the rule below. **Never the signing repository** |
| May write | Contents, pull requests, issues, workflows, Actions (start, repeat and delete runs) |
| May read | Metadata, and all that it may write |
| No access | Everything else, above all secrets, administration, environments, webhooks, and every right over the organisation |
| Ends after | 90 days. GitHub's own limit for an organisation is 366 days unless it is changed |

**Workflows and Actions: read and write** were added by the maintainer on 2026-12-24. Uploading every build file from another
device was too much of a restriction. **What is given up:** an agent on the PC that goes wrong can, in the repositories on the
token's list,
- change workflows and start them, and switch them off, the guards included;
- give a changed workflow's own `GITHUB_TOKEN` more rights in that repository than this token has
  `[NEEDS VERIFICATION: which ones]`;
- use every secret stored there, through a changed workflow, although the token can't read secrets itself. In `umbrapen` that is
  the guards' private pattern list. **Not the website's key to Cloudflare** ([ADR 0021](adr/0021-the-website-is-built-with-astro.md)): it
  stands in an environment that waits for the maintainer's approval. With the right "Deployments" the token could approve
  ([source](raw-sources/github-environment-approval.md)), so it must never get that one either
  (tried with a dummy secret on 2026-12-26: [`website.md`](website.md), "Set up once");
- change the checks that judge its own pull request, and merge it, because `main` asks for no approval
  (`.github/rulesets/main.json`). Against such an agent a green check proves nothing;
- delete runs and their logs, so a missing run proves nothing;
- use up the free Mac minutes. Then a signed build probably has to wait too, because the minutes belong to the organisation
  `[NEEDS VERIFICATION: that all its private repositories share them]`. **Paid minutes stay off: that is the maintainer's
  decision, but nothing here checks it.** Without a payment method GitHub blocks further runs
  ([source](raw-sources/github-environments-secrets-and-prices.md)). With one, it could be a bill.

**What stays:**
- The signing repository is never on the token's list.
- Only the maintainer changes the signing workflow and starts it, from another device.
- No Apple secret is in any repository on the list.
- **Workflow files in the listed repositories change like code:** by pull request, with a security review before the commit. This
  is a rule for agents. The token itself doesn't enforce it.

**What this costs:**
- GitHub says that such a token can't call its Checks API. Whether `gh` still shows the results of checks is
  `[NEEDS VERIFICATION: with the new token]`.

**Other repositories on the same token.** The maintainer keeps the list on the token's page. **None may hold a secret, or run a
workflow, that opens GitHub more widely than this token, or Apple:** whoever can write there can use it. A workflow's own `GITHUB_TOKEN` doesn't count, because it reaches its repository
only ([source](raw-sources/github-machine-accounts-deploy-keys-artifacts.md)). What this costs: a
stolen token can read and change every repository on the list, change whatever is published from it, and take any secret stored in
it, whether a workflow uses it today or not. So each needs as few secrets as possible, and after a leak those are replaced too. The rule is checked again at each
renewal, and before a repository, a secret or a workflow is added. The token still can't reach the signing, as long as the signing repository isn't on
its list.

**If the PC works for several owners:** a token reaches one owner only, a person or an organisation. So each owner gets its own
token, with the same limits. One owned by the person also gets **no account permissions,** which could otherwise add an SSH key.
`git` keeps them apart by the repository's address once `credential.https://github.com.useHttpPath` is
`true`. `gh` takes one token at a time from `GH_TOKEN`, so it is set for each project. Git Credential Manager can be told to
ask for a token only (`credential.gitHubAuthModes` set to `pat`), so that it doesn't offer a broader login in the browser.

**Repositories made later.** The setting's wording suggests that they are left out, but GitHub's page doesn't say so
`[NEEDS VERIFICATION: by hand]`. The signing repository may be made after the token, so the token's own page and the tries above must
show that it's left out.

**What the organisation's settings can do, and what they can't:**

| Login | Can the organisation keep it out? |
|---|---|
| Classic tokens | **Yes,** by its own setting. Chosen: restricted |
| Fine-grained tokens | It can require approval, or block them all. **Approval stops nothing here:** a token made by an owner is approved by itself |
| OAuth logins of other programs | Yes, by another setting, the OAuth app access restrictions. Chosen: on |
| **OAuth logins of `gh`, Git Credential Manager, GitHub Desktop and Visual Studio Code** | **No.** GitHub calls them privileged: they get in although the restriction is on, and the organisation's audit log doesn't show them |
| SSH keys | **Not by the token settings:** "SSH keys created by personal access tokens will continue to work", also after the token is revoked. Keys made by OAuth apps lose access when the OAuth restriction is set up. For keys added by hand, no setting was found. A key that opens the account may be on the PC (condition 2) |
| Browser sessions | **No setting was found.** The maintainer signs out in the PC's browsers; one can also be revoked in their own account, under "Web sessions" |
| GitHub Apps, and tools or connectors that use one | Each installation has its own choice of repositories, so the maintainer looks at every one. One installed for all repositories probably reaches those made later too `[NEEDS VERIFICATION: GitHub's page on installing apps]` |

So no setting replaces "no broader login is stored". **The tries decide. GitHub's own lists help to find what they miss:** the lists show what exists for the account
(OAuth authorisations, tokens, SSH keys, sessions) and which apps are installed, the tries show what the PC can reach. Neither is complete:
a try can miss a stored login, and GitHub says that some of its privileged apps don't appear in the list of authorised ones.
Which ones isn't said `[NEEDS VERIFICATION: whether gh and Git Credential Manager are listed]`; the security log shows them.
Whether these settings need a paid plan isn't stated `[NEEDS VERIFICATION: on the settings page]`.

**Accepted risk: the signing repository is in the same organisation as the others** (decided by the maintainer on 2026-12-24, to
keep the repositories together). A second organisation was turned down, for good. **So keeping the PC's token out depends on its list
being right.** One wrong choice there, "All repositories" or the
signing repository by name, gives the PC whatever the token may do in it, under the maintainer's name. **Since 2026-12-24 that
includes the Apple keys:** the token could write a changed workflow to a branch, start it, and so use both.

**Three things hold this** (backlog, item 48):
- the token has "Only select repositories", never "All repositories";
- **one try with the token, which must answer "Not Found" for the signing repository:** once that repository exists, before the
  first secret, and after every change or renewal of the token. It comes on top of the other tries of condition 2. The command is
  `gh api repos/Sour-Dev-Home/NAME --jq .full_name`. Compare NAME letter by letter with the repository's address on the other
  device, because a wrong name is "Not Found" too. Right after it, the same line with `umbrapen-app` must work;
- condition 4: when the maintainer looks before an installation, they can notice a build or a run that they didn't start. Then
  they revoke both Apple keys ("How to revoke").

**What doesn't help once the list is wrong:** the fixed list, the full SHA and the look before each start (conditions 3, 5 and 6).
They protect the runs that the maintainer starts. A workflow that someone else changed and started needs none of them.

**What remains, accepted by the maintainer on 2026-12-24:** between a wrong change of the list and the try, the token reaches the
keys. Condition 4 works only afterwards, and keys that were copied but not used yet may show nowhere, above all if the run was
deleted.

**Would something else do better?**

| Way | Answer |
|---|---|
| Deploy keys on the PC | No. One key for each repository, without an end date, and none for pull requests. A key with write access can do what an administrator can, says GitHub. The read-only one in condition 5 stays right |
| A GitHub App for the agents | **In one point, yes:** GitHub shows its actions as a bot's, without a second account, and its tokens last an hour. But its private key has no end date and would lie on the PC, and something must fetch a token every hour. Worth a look later; the tries stay the same |
| An environment on the free plan | No. Neither its secrets nor required reviewers exist for a private repository there ([source](raw-sources/github-environments-secrets-and-prices.md)) |

**Can the token still change what is signed? Yes, through `umbrapen-app` and `umbrapen`,** whose Swift core is part of the app.
It may write code and workflows in both and merge them to `main`. It can't touch the signing workflow, but only because that is in a
repository that isn't on its list. Four things answer that:
- **A full SHA names one content.** A later push gets another SHA and isn't signed. A branch or a tag could be moved.
- **The maintainer types it,** on the other device, after reading that commit on GitHub's own page (condition 3). They read
  every change since the last signed commit, also in the build settings, scripts and `Package.resolved`.
- **They read the core and the other packages too:** the changes between the old and the new revision of each one that changed
  in `Package.resolved`. The build takes only those revisions (condition 8), so a moved version tag changes nothing.
- **The project's code never runs beside the keys** (condition 7).

That a commit is on `main` (condition 6) proves nothing about who wrote or read it. If the reading misses something, it's signed.

**What is weaker than a second account:**
- Commits, merges, approvals, issues and the token belong to the same person. **GitHub can't tell an agent's actions from the
  maintainer's,** and neither can a reader of the history. An approval under their name proves nothing.
- The limit is in the token, not in the account. One broader login on the PC, made once for convenience, ends it. An SSH
  key that opens the account, which is accepted, would be such a login. A second account wouldn't have had the rights in the first place.
- **A stolen browser session on the PC would reach everything,** the signing repository included. GitHub asks for the password
  or a passkey again before some actions, such as making a token. Starting a workflow and changing a file aren't among its
  examples.
- The token itself can be stolen from the PC. The thief can then change code, workflows and releases in the chosen repositories and
  use their secrets until it is revoked, but not sign, as long as the signing repository isn't on its list.

## Conditions for signing on GitHub

GitHub offers required reviewers for a private repository only on the Enterprise plan, and environment secrets only from the
Team plan on; the organisation is on the free plan (2026-12-23;
[source](raw-sources/github-environments-secrets-and-prices.md)). These replace them:

5. **A third private repository holds only the signing workflow, its secrets and a fixed list.** The PC's token never reaches it.
   It reads `umbrapen-app` with a read-only deploy key. `umbrapen-app` holds no secret at all.
   - **The fixed list stands inside the workflow file,** and the workflow reads or runs no other file of its own repository. So
     there is one file to review, and nothing beside it can change what signing does.
   - **Before each start, the maintainer checks on the other device** that the run is for `main`, and that the newest commit there
     is the one they last reviewed. A workflow can be started for any branch
     ([source](raw-sources/github-environments-secrets-and-prices.md)). This check catches a file that was changed behind their
     back, new or old, before they start it. **It doesn't stop a run that someone else starts:** against that there is only
     keeping the PC out (condition 2, with its exception).
6. **One commit.** The workflow starts by hand only and asks for the full SHA from condition 3. It refuses a branch, a tag, a
   short SHA, and a commit that isn't on the app's `main`, and checks that what it fetched is that commit.
7. **Two jobs, and no way back to one. Neither uses a cache.** The first builds and has no Apple secret. **While it runs project
   code, the deploy key is gone** from the disk and the environment: the app's code is fetched, then the key is removed, and only
   then are the packages resolved. They are public, and resolving them already runs their manifests, which are programs. The second signs in a temporary keychain and uploads. It:
   - runs no code of the project;
   - takes the bundle ID and the entitlements from the fixed list, never from the build, and refuses a build that differs;
   - takes the build from the same run only, and **stops** when its SHA-256 isn't the one the first job gave. GitHub itself
     only warns ([source](raw-sources/github-machine-accounts-deploy-keys-artifacts.md)).

   If that doesn't work, stop and ask the maintainer.
8. **Few rights, all pinned.** Every workflow states `permissions: contents: read`. Only GitHub's own actions, by full commit
   SHA, on GitHub's own runners. Xcode by its path. No `pull_request_target`, `workflow_run` or
   `repository_dispatch`. **Packages only at the revisions in the committed `Package.resolved`: the build stops if they would
   change.** SwiftPM has an option for that ([source](raw-sources/swiftpm-force-resolved-versions.md)); the one of `xcodebuild` is
   `[NEEDS VERIFICATION: the signing workflow]`.
9. **The order:** limit the access (condition 2); review the signing workflow; the maintainer pushes it from the other device; try
   it with a dummy secret, and make the tries of condition 2, which must fail; only then the real secrets.
10. **The keys.** The API key is a team key with the role Developer, the least that may upload
    ([source](raw-sources/apple-testflight.md)): not an individual key, which has its user's rights, and not Admin. The signing
    key is made while no agent runs, and encrypted at once, never on the PC: in a GitHub codespace, opened from the other
    device, where the secrets are entered too (the maintainer's choice, 2026-12-24). It is opened from an empty template, never from a
    repository that the PC's token can write to, and without the account's dotfiles or extensions: set-up files could run there
    beside the key `[NEEDS VERIFICATION: GitHub's pages on codespaces]`. The codespace is deleted afterwards. If it
    doesn't work from that device `[NEEDS VERIFICATION]`, the maintainer is asked before anything is made elsewhere.
11. **Logs.** The run prints the commit, the core's version, the build number and the file's SHA-256. The maintainer's legal
    name and the Team ID, which are part of the certificate's name, are masked.

**Never in this repository:** any of this, or the bundle ID or Team ID (ADR 0005).

**What is left:** a commit that the maintainer read without seeing what it does. Trust in Apple and in GitHub's
runner. What is weaker than a second account, as listed above. Old logins that stay valid on GitHub (condition 2). The signing repository in the same organisation, which only the
token's list keeps from the PC's token, and with it the Apple keys. An SSH key that opens the account, which may be on the PC and
reaches the signing repository too. An attacker who already runs as the maintainer's Windows user can
wait for them to sign in there, which is why they use another device.

## How to revoke

Close the way in first, and look into it afterwards. Work from a device that isn't under suspicion.

| What happened | Do this, in this order |
|---|---|
| **A build was changed, or you can't tell** | 1. Remove the iPad on the PC: that ends its access at once. 2. Revoke the API key, so that no other build comes. 3. Expire the build in TestFlight. 4. Delete the app from the iPad. 5. Revoke the certificate. 6. Look for iPads in the PC's list that you don't know, and treat the PC as if a stranger had used it. 7. Read the runs and commits |
| **The PC's token leaked, or might have** | 1. Look which repositories it had, if that takes no time, and revoke it on GitHub. **If the signing repository was among them, or a broader login could have leaked too (an SSH key that opens the account counts as one), or you can't tell, do the next row now, and steps 2 to 5 after it.** 2. In its repositories, look through the workflow files on every branch and the runs. Stop and take out what isn't yours: a changed workflow would take the new secrets too. 3. Only then replace every secret stored there. The guards' private pattern list can't be replaced: treat what it holds as known. Then look through commits, merges, tags and releases since then: they carry the maintainer's name, so the name proves nothing, and runs may have been deleted. 4. Sign nothing until every commit since the last signed one is read again, in the app and in the core. 5. A new token only once the cause is known, and then the tries of condition 2 |
| **GitHub was taken over** (the account, or a login broader than the PC's token) | 1. Revoke both Apple keys at once. 2. Change the password. 3. Check sessions, passkeys, tokens, SSH keys, deploy keys, OAuth apps, GitHub Apps, connectors and members, and remove what isn't yours. 4. Cancel running jobs. 5. Look for a changed build, as above. 6. Clean the signing repository: read every commit, branch and run, and take out what isn't yours. A changed workflow left there would take the new keys too. Then do the same for the workflow files of every other repository, and replace the secrets stored there. **New secrets only once the cause is known and this is done** |
| **The Apple account was taken over** | 1. Remove the iPad on the PC. 2. Change the password, and remove unknown devices and phone numbers from the account. If you can't get in, go to Apple's account recovery and support. 3. Remove unknown users and API keys in App Store Connect; revoke all keys and certificates. 4. Expire every build. 5. Go on as for a changed build |
| **The iPad was lost** | 1. Remove it on the PC. 2. Mark it as lost at Apple. 3. Look for unknown iPads, and if it could have been unlocked, treat the PC as if a stranger had used it. The signing keys aren't on it, but it may be signed in to the Apple account: remove it there |
| The API key leaked, or might have | 1. Revoke it in App Store Connect, "Users and Access". It can't be brought back. 2. Revoke the certificate too, as long as it's unknown whether one key is enough. 3. Expire builds that you didn't start. 4. If it could have come from GitHub, or you can't tell, do the row "GitHub was taken over". New keys only once the cause is known |
| The signing key leaked | 1. Revoke the certificate. Its profile becomes invalid ([source](raw-sources/apple-signing-certificates-and-profiles.md)). 2. Revoke the API key too, for the same reason. 3. Expire builds that you didn't start. 4. If it could have come from GitHub, or you can't tell, do the row "GitHub was taken over". New keys only once the cause is known. What an installed build then does is `[NEEDS VERIFICATION]` |
| **Nothing: planned renewal** | Once a year, and before the certificate, its profile or the membership ends: make the new key, enter it, prove it with a build, then revoke the old one. The dates go into the maintainer's calendar when each is made. The PC's token is renewed every 90 days, with the tries of condition 2 |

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
