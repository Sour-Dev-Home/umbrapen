- URL: https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/managing-your-personal-access-tokens ;
  https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/token-expiration-and-revocation ;
  https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/viewing-and-managing-your-sessions ;
  https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/reviewing-your-ssh-keys ;
  https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/reviewing-your-security-log ;
  https://docs.github.com/en/authentication/securing-your-account-with-two-factor-authentication-2fa/configuring-two-factor-authentication ;
  https://docs.github.com/en/authentication/securing-your-account-with-two-factor-authentication-2fa/configuring-two-factor-authentication-recovery-methods ;
  https://docs.github.com/en/authentication/securing-your-account-with-two-factor-authentication-2fa/recovering-your-account-if-you-lose-your-2fa-credentials ;
  https://docs.github.com/en/authentication/connecting-to-github-with-ssh/testing-your-ssh-connection ;
  https://docs.github.com/en/authentication/connecting-to-github-with-ssh/adding-a-new-ssh-key-to-your-github-account ;
  https://docs.github.com/en/authentication/connecting-to-github-with-ssh/managing-deploy-keys ;
  https://docs.github.com/en/authentication/managing-commit-signature-verification/about-commit-signature-verification ;
  https://docs.github.com/en/organizations/managing-programmatic-access-to-your-organization/setting-a-personal-access-token-policy-for-your-organization ;
  https://docs.github.com/en/organizations/managing-programmatic-access-to-your-organization/reviewing-and-revoking-personal-access-tokens-in-your-organization ;
  https://docs.github.com/en/organizations/managing-oauth-access-to-your-organizations-data/enabling-oauth-app-access-restrictions-for-your-organization ;
  https://docs.github.com/en/organizations/managing-oauth-access-to-your-organizations-data/about-oauth-app-access-restrictions ;
  https://docs.github.com/en/organizations/managing-oauth-access-to-your-organizations-data/disabling-oauth-app-access-restrictions-for-your-organization ;
  https://docs.github.com/en/organizations/managing-oauth-access-to-your-organizations-data/approving-oauth-apps-for-your-organization ;
  https://docs.github.com/en/apps/oauth-apps/using-oauth-apps/reviewing-your-authorized-oauth-apps ;
  https://docs.github.com/en/apps/using-github-apps/reviewing-and-revoking-authorization-of-github-apps ;
  https://docs.github.com/en/apps/using-github-apps/reviewing-and-modifying-installed-github-apps ;
  https://docs.github.com/en/rest/authentication/permissions-required-for-fine-grained-personal-access-tokens ;
  https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-rulesets/available-rules-for-rulesets ;
  https://docs.github.com/en/repositories/creating-and-managing-repositories/creating-a-new-repository ;
  https://docs.github.com/en/repositories/creating-and-managing-repositories/deleting-a-repository
- Read: 2026-12-23
- Licence: GitHub Docs, CC-BY-4.0
- Commit: n/a

Only what `github-tokens-oauth-and-org-policies.md` and `github-account-setup.md` don't have. Read as the rendered text of the
pages. Those on deploy keys, adding an SSH key, OAuth restrictions other than enabling them, rulesets, rights of a token,
setting up two-factor authentication, and making and deleting a repository were read through a fetch tool, as short quotes.

## The token's page (verbatim)

Profile picture > **Settings** > **Developer settings** > **Personal access tokens** > **Fine-grained tokens** >
**Generate new token**. Fields: **Token name**, **Expiration**, **Description**, **Resource owner**, **Repository access**,
**Selected repositories** (after **Only select repositories**), **Permissions**. Then **Generate token**.

> Organizations that you are a member of will not appear if the organization has blocked the use of fine-grained personal
> access tokens.

> If you are an owner of the organization, your request is automatically approved.

Pre-filled form: `https://github.com/settings/personal-access-tokens/new` with `name` (at most 40 characters), `description`,
`target_name` ("User or organization slug"), `expires_in` (1 to 366) and rights such as `contents=write`, `pull_requests=write`,
`issues=write`, `actions=read`. Its table also lists `workflows` with `write` alone, and `actions` with `read` or `write` (read
2026-12-24). No parameter for the repositories is listed. The page's example with `contents=read` alone gives
"a token with `contents:read` and `metadata:read`".

> `write` always includes `read`

Deleting: the same list, then "To the right of the personal access token you want to delete, click **Delete**."

> If you delete a personal access token that was used to create a deploy key, the deploy key will also be deleted.

> Although you are required to enter your username along with your personal access token, the username is not used to
> authenticate you.

> It is not possible to restore an expired or revoked token

Prefixes: "Personal access tokens (classic) with the `ghp_` prefix"; "Fine-grained personal access tokens with the `github_pat_`
prefix"; "OAuth app tokens with the `gho_` prefix".

Rights: `GET /repos/{owner}/{repo}/actions/workflows` needs "Actions" read; `.../actions/secrets` "Secrets" read;
`GET /repos/{owner}/{repo}` "Metadata" read; `GET /user/keys` the user permission "Git SSH keys" read.

## The organisation's pages (verbatim)

Profile picture > **Organizations** > the organisation > **Settings** ("If you cannot see the "Settings" tab, select the
dropdown menu, then click **Settings**"). Then under **Personal access tokens**, **Settings**:

> Select either the **Fine-grained tokens** or **Tokens (classic)** tab to enforce this policy based on the token type.

> Under **Fine-grained personal access tokens** or **Restrict personal access tokens (classic) from accessing your
> organizations**, select your access policy.

> Click **Save**.

The choices: **Restrict access via personal access tokens** and **Allow access via personal access tokens**. "By default, both
[...] are enabled."

List of tokens: under **Personal access tokens**, **Active tokens**; then the token's name; **Revoke**.

OAuth: in the "Third-party Access" section, **OAuth app policy**; under "Third-party application access policy",
**Setup application access restrictions**; then **Restrict third-party application access**.

> When you create a new organization, OAuth app access restrictions are enabled by default.

> Enabling OAuth app access restrictions will revoke organization access for all previously authorized OAuth apps and SSH keys.

> All organization members will need to create new SSH keys, and the organization will need to create new deploy keys as needed.

The page "About OAuth app access restrictions" is narrower. It names "SSH keys created before February 2014" (user and deploy
keys) and "SSH keys created by OAuth apps during or after February 2014".

Undo: **OAuth app policy** > **Remove restrictions** > **Yes, remove application restrictions**. Approve one app: **Review** beside
it, then **Grant access**.

GitHub Apps of an organisation: "Third-party Access" > **GitHub Apps** > **Configure**. "Under "Repository access," select **All
repositories** or **Only select repositories**"; **Save**; also **Suspend** and **Uninstall**.

> If the GitHub App creates any repositories later, the app will automatically be granted access to those repositories as well.

> If you want to stop an app from acting on your behalf anywhere on GitHub, also de-authorize the app in the "Authorized GitHub
> Apps" tab of your user account.

## The account's pages (verbatim)

- "Integrations" > **Applications** > tabs **Installed GitHub Apps**, **Authorized GitHub Apps**, **Authorized OAuth Apps**; each with
  **Revoke** and **Revoke all** (the installed ones: **Configure**).
- "Access" > **SSH and GPG keys**: "Under "SSH keys", take note of the SSH keys associated with your account. For those that you
  don't recognize, or that are out-of-date, click **Delete**."
- "Access" > **Sessions**: "Under "Web sessions", you can see your active web sessions." **See more**, then **Revoke session**.
- "Archives" > **Security log**: "all actions performed within the last 90 days".
- "Access" > **Password and authentication** > **Enable two-factor authentication**; next to "Recovery codes", **View**, then
  **Download**, **Print** or **Copy**.
- A repository's **Settings** > **Deploy Keys**; a key may have been added with **Allow write access**.

> Revoking a mobile session signs you out of the GitHub Mobile application on that device and removes it as a second-factor
> option.

> Recovery methods available to be configured include: the account's recovery codes file, SSH key(s), Personal access tokens
> (PATs) and verified device(s).

> GitHub Support will not be able to restore access to accounts with two-factor authentication enabled if you lose your
> two-factor authentication credentials or lose access to your account recovery methods.

## SSH and signing (verbatim)

> Select the type of key, either authentication or signing.

> If you want to use the same SSH key for both authentication and signing, you need to upload it twice.

`ssh -T git@github.com`: "Hi USERNAME! You've successfully authenticated, but GitHub does not provide shell access."

> if a signing key is later revoked, expired, or otherwise altered, previously verified commits retain their verified status

Ruleset "Require signed commits": "contributors and bots can only push commits" that are signed and verified; "Unsigned commits
on the head branch can block a squash merge".

## A repository for a test (labels)

New: **New repository**, **Owner**, "Repository name", a visibility, **Create repository**. Deleting: **Settings**, "Danger Zone",
**Delete this repository**, **I want to delete this repository**, **I have read and understand these effects**, type the name,
**Delete this repository**.

## Not found on these pages

- The label that tells an authentication key from a signing key in the account's list.
- Whether a token is shown again after its page is closed.
- Whether the OAuth restriction touches signing keys.
- How a deploy key is deleted.
