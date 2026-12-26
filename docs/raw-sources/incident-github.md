- URL: https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository ;
  https://cli.github.com/manual/gh_release_edit ;
  https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/managing-your-personal-access-tokens ;
  https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/preventing-unauthorized-access ;
  https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/reviewing-your-ssh-keys ;
  https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/reviewing-your-authorized-integrations ;
  https://docs.github.com/en/code-security/how-tos/report-and-fix-vulnerabilities/fix-reported-vulnerabilities/manage-vulnerability-reports ;
  https://docs.github.com/en/code-security/how-tos/report-and-fix-vulnerabilities/fix-reported-vulnerabilities/publish-repository-advisory ;
  https://docs.github.com/en/code-security/security-advisories/publishing-a-security-advisory ;
  https://docs.github.com/en/apps/oauth-apps/using-oauth-apps/reviewing-your-authorized-oauth-apps ;
  https://docs.github.com/en/rest/releases/releases
- Read: 2026-12-25 (through a page reader that returns quoted text)
- Licence: quoted for review (GitHub, Inc.)
- Commit: n/a

## Excerpts

Publishing:
> Publishing a security advisory deletes the temporary private fork for the security advisory.

Draft releases ("List releases"):
> Only users with push access will receive listings for draft releases.

Authorized OAuth apps (Settings, Applications):
> Click the Authorized OAuth Apps tab.

A report under "Advisories" has the status `Triage`.

Unauthorized access, also:
> Enable two-factor authentication on your account
> Verify all your email addresses.
> Review the webhooks on your repositories.
> Review the list of collaborators for each repository.
> Change your GitHub password.

Releases: on the Releases page, the trash icon next to a release, then "Delete this release." `gh release edit`:
> --draft: Save the release as a draft instead of publishing it

Personal access tokens (Settings, Developer settings, Personal access tokens):
> To the right of the personal access token you want to delete, click Delete.

Unauthorized access:
> Review your SSH keys, deploy keys, and authorized OAuth apps and GitHub Apps
> Review your account's security log.
> Make sure that no new deploy keys were created.
> Review recent commits made to your repositories.

SSH keys (Settings, SSH and GPG keys):
> For those that you don't recognize, or that are out-of-date, click Delete.

Authorized GitHub Apps (Settings, Applications):
> For those that you don't recognize or that have not been used recently, click Revoke.

A privately reported vulnerability (the repository's "Security and quality" tab, then Advisories):
> Accept and open as draft
> Start a temporary private fork

Publishing an advisory:
> Scroll to the bottom of the advisory form and click Publish advisory.
> Whenever possible, you should add a fix version to a security advisory prior to publishing the advisory.
