# When something goes wrong

For the maintainer. Use it when somebody reports a security hole, or when a key, token or account may be stolen. Work
from a device that isn't under suspicion. The order is: stop the thief, stop the downloads, tell users, write notes.
How to revoke, case by case, is in [the security summary](security-summary.md#how-to-revoke).

## The first hour

- [ ] **A key, token or account may be stolen: revoke it now** ("How to revoke"). Don't wait for proof. Write notes
      afterwards.
- [ ] **A hole that a stranger can use now, or a changed download:** first stop the downloads (below). Then tell users the
      quick protection (close Umbrapen; remove the iPad in the "iPads" list), without details of the hole. If the app
      itself may be changed, also tell them to delete it.
- [ ] Write down what you know, with the time: who said it, what they saw, how to reach them.
- [ ] Answer the reporter: "Thank you. I got it and I'm looking. Please keep it private for now."
- [ ] Don't write about the hole in a public issue, commit or message.
- [ ] Don't run files that the reporter sends. Read them.

## The first day

- [ ] Find out: can you repeat it? Which versions have it? Was it used? Say "not known" when you don't know.
- [ ] Open the report on GitHub: the "Security and quality" tab, "Advisories". Select the advisory with status "Triage",
      then "Accept and open as draft" ([source](raw-sources/incident-github.md)). A report that came another way needs a
      new draft advisory.
- [ ] Fix it in a temporary private fork.
- [ ] After a stolen account or token: change the password; check two-factor sign-in, email addresses, SSH keys, deploy
      keys, apps, the security log, webhooks, collaborators, recent commits and releases
      ([source](raw-sources/incident-github.md)).
- [ ] Tell the reporter what you found and what you do next.

## After that

- [ ] Fix it, with a test that fails without the fix. Have it reviewed.
- [ ] **Merge the fix before you publish the advisory:** publishing deletes the temporary private fork
      ([source](raw-sources/incident-github.md)).
- [ ] Release the fix. Then publish the advisory with the fixed version.
- [ ] Tell users (below).
- [ ] Write down what happened and what will stop it next time. Update [the threat model](threat-model.md).

## Who can stop what

Only the maintainer does these. None of them removes a copy that is already installed.

**First, stop the thief:**

| Revoke | How | Note |
|---|---|---|
| A GitHub token | Settings, "Developer settings", "Personal access tokens", "Fine-grained tokens" or "Tokens (classic)", "Delete" ([source](raw-sources/incident-github.md)) | What was done with it stays |
| SSH keys and apps | Settings, "SSH and GPG keys"; "Applications", tabs "Authorized GitHub Apps" and "Authorized OAuth Apps" ([source](raw-sources/incident-github.md)) | The same |
| An App Store Connect API key (as Admin) | "Users and Access", "Keys", "Edit" next to the active keys, "Revoke Key" ([source](raw-sources/incident-apple-remove-and-revoke.md)) | It can't be undone |
| An Apple certificate | "Certificates, Identifiers & Profiles", "Certificates", "Revoke" ([source](raw-sources/incident-apple-remove-and-revoke.md)) | With a valid membership, App Store copies go on working. You need a new certificate before you can upload the fix ([source](raw-sources/incident-apple-certificates.md)). TestFlight builds: [NEEDS VERIFICATION] |

**Then, stop the downloads:**

| Stop | How | What it doesn't do |
|---|---|---|
| A TestFlight build | App Store Connect, the app, "TestFlight", the build, "Expire Build" ([source](raw-sources/incident-apple-remove-and-revoke.md)) | Testers can't install it. What an installed one does: [NEEDS VERIFICATION] |
| The App Store listing | The app, "Pricing and Availability", "Remove App From Sale"; up to 24 hours ([source](raw-sources/incident-apple-remove-and-revoke.md)) | Earlier users get updates and can download it again, while the needed contract is active |
| The Microsoft Store listing | Partner Center, the app, "Modify availability", "Make product unavailable" ([source](raw-sources/incident-microsoft-remove-app.md)) | Installed copies go on working |
| A GitHub release | Delete it on the Releases page, or `gh release edit TAG --draft` ([source](raw-sources/incident-github.md)). Only people with push access get drafts listed | Downloaded files stay. Whether the tag and source archives are hidden: [NEEDS VERIFICATION] |

A fix in an update reaches users only when they install it. Keep a listing up if removing it would not protect anybody
and the fix comes through it.

## Telling users

Say it soon, once it is safe to say. Put it in the GitHub advisory and the release notes. Say what you know and what you
don't. Don't call it small unless you know that. Never blame the reporter or the user.

> **Security notice: (short name)**
> **What happened:** (one or two plain sentences).
> **Who is affected:** versions (…).
> **What could somebody do:** (…).
> **Do we know that it was used?** (yes / no sign of it / we can't tell).
> **What you should do now:** (update to …; remove the iPad on the PC and pair it again; …).
> **What we did:** (…).
> **Questions:** umbrapen.support@gmail.com.
> Thanks to (name, if they want it) for telling us privately.

If personal data of users may have reached somebody else, laws may require you to tell them or an authority, with time
limits. [NEEDS VERIFICATION] Get help the same day.

## Thanking reporters

- Thank them in your first answer and again when it is fixed.
- Ask whether they want to be named, and under which name. Name nobody without a yes.
- Name them in the advisory and the release notes.
- Don't promise money or a date.

## When to get help

Get help early. It is normal.

- You don't understand the report, or can't tell whether the fix is complete: ask a security person you trust. Send them
  no keys.
- An Apple account or certificate: Apple Developer Support, or Apple's account recovery
  ([source](raw-sources/incident-apple-remove-and-revoke.md)).
- A GitHub or Microsoft account: their support and account recovery
  ([Microsoft source](raw-sources/incident-microsoft-remove-app.md)). GitHub Support: [NEEDS VERIFICATION: the page].
- Money was taken, somebody makes threats, or users' data got out: a lawyer, and the police.
