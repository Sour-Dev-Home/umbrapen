- URL: https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/managing-your-personal-access-tokens ;
  https://docs.github.com/en/organizations/managing-programmatic-access-to-your-organization/setting-a-personal-access-token-policy-for-your-organization ;
  https://docs.github.com/en/organizations/managing-programmatic-access-to-your-organization/reviewing-and-revoking-personal-access-tokens-in-your-organization ;
  https://docs.github.com/en/organizations/managing-oauth-access-to-your-organizations-data/about-oauth-app-access-restrictions ;
  https://docs.github.com/en/apps/oauth-apps/using-oauth-apps/privileged-oauth-apps ;
  https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/scopes-for-oauth-apps ;
  https://docs.github.com/en/rest/authentication/permissions-required-for-fine-grained-personal-access-tokens ;
  https://docs.github.com/en/authentication/connecting-to-github-with-ssh/managing-deploy-keys ;
  https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/differences-between-github-apps-and-oauth-apps ;
  https://docs.github.com/en/apps/creating-github-apps/authenticating-with-a-github-app/managing-private-keys-for-github-apps ;
  https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/sudo-mode ;
  https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/viewing-and-managing-your-sessions ;
  https://docs.github.com/en/account-and-profile/setting-up-and-managing-your-personal-account-on-github/managing-your-personal-account/managing-multiple-accounts ;
  https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow ;
  https://cli.github.com/manual/gh_auth_login ; https://cli.github.com/manual/gh_help_environment ;
  https://github.com/git-ecosystem/git-credential-manager/blob/main/docs/configuration.md ;
  https://github.com/git/git/blob/master/Documentation/gitcredentials.adoc
- Read: 2026-12-23
- Licence: GitHub Docs content is CC-BY-4.0 (github/docs repository); the others quoted for review
- Commit: n/a (the last two were read on their default branch that day)

## Fine-grained tokens (verbatim)

> Each token is limited to access resources owned by a single user or organization.

> Each token can be further limited to only access specific repositories for that user or organization.

> Under **Repository access**, select which repositories you want the token to access. You should choose the minimal
> repository access that meets your needs. Tokens always include read-only access to all public repositories on GitHub.

> If you selected **Only select repositories** in the previous step, under the **Selected repositories** dropdown, select
> the repositories that you want the token to access.

> Account permissions can only be used when the current user is the resource owner.

Listed as gaps: "to access multiple organizations at once", "to contribute to repositories where the user is an outside or
repository collaborator", "to call the Checks API".

Classic tokens:
> Your personal access token (classic) can access every repository that you can access.

## Rights of a fine-grained token (from the tables of the permissions page)

- "Actions", write: `POST .../actions/workflows/{workflow_id}/dispatches`, and the `rerun` calls.
- "Actions", write, also (read 2026-12-24): `DELETE .../actions/runs/{run_id}`, `DELETE .../actions/runs/{run_id}/logs`,
  `DELETE .../actions/artifacts/{artifact_id}` and `PUT .../actions/workflows/{workflow_id}/disable`.
- "Contents", write: `POST /repos/{owner}/{repo}/dispatches`.
- "Secrets", read: `GET /repos/{owner}/{repo}/actions/secrets`.
- "Administration", write: `POST /repos/{owner}/{repo}/keys` (deploy keys).
- "Workflows", write: listed as an additional permission for `PUT .../contents/{path}`, `POST .../git/refs` and
  `PATCH .../git/refs/{ref}`.
- "Git SSH keys", a user permission, write: `POST /user/keys`.

## What an organisation can set (verbatim)

> **Restrict access via personal access tokens:** Personal access tokens (classic) or fine-grained personal access tokens
> cannot access resources owned by the organization. SSH keys created by personal access tokens will continue to work.

The two types are set apart: "Select either the **Fine-grained tokens** or **Tokens (classic)** tab to enforce this policy
based on the token type."

> **Require administrator approval:** An organization owner must approve each fine-grained personal access token that can
> access the organization. Fine-grained personal access tokens created by organization owners will not need approval. This
> is the default value.

> Only fine-grained personal access tokens, not personal access tokens (classic), are subject to approval.

> For fine-grained personal access tokens, the default maximum lifetime policy for organizations requires tokens to expire
> within 366 days.

> Organization owners can view all fine-grained personal access tokens that can access resources owned by the organization.
> Organization owners can also revoke access by fine-grained personal access tokens. When a fine-grained personal access token
> is revoked, SSH keys created by the token will continue to work [...]

## OAuth logins (verbatim)

> When OAuth app access restrictions are enabled, organization members and outside collaborators cannot authorize OAuth app
> access to organization resources.

> Even if you restrict OAuth apps access in your organization, users can still authorize privileged OAuth apps and use them
> to access data from the organization.

The list of privileged OAuth apps includes "Git Credential Manager", "GitHub CLI", "GitHub Desktop", "Visual Studio" and
"Visual Studio Code".

> Some of these privileged apps are automatically included with GitHub and do not require user authorization. These apps will
> not appear in your list of authorized OAuth apps.

> These privileged apps will appear in the user security log, but will not appear in organization audit logs.

When an owner sets up the restrictions for the first time:
> **SSH keys created by OAuth apps during or after February 2014** immediately lose access to the organization's resources.

The OAuth scope `repo`: "Grants full access to public and private repositories including read and write access to code [...]".
`gh auth login`: "The minimum required scopes for the token are: repo, read:org, and gist."

## Deploy keys and GitHub Apps (verbatim)

> Deploy keys with write access can perform the same actions as an organization member with admin access, or a collaborator
> on a personal repository.

> Deploy keys are credentials that don't have an expiry date.

> An installation token identifies the app as a GitHub App bot account

> Installation access tokens are limited to specified repositories with the permissions chosen by the creator of the app.

> Installation access tokens expire after a predefined amount of time (currently 1 hour).

> Private keys do not expire and instead need to be manually revoked. (about the key of a GitHub App)

## Starting a workflow by hand (verbatim)

> Write access to the repository is required to perform these steps.

## A signed-in browser (verbatim)

> To maintain the security of your account when you perform a protected high-impact action on GitHub.com, you must
> authenticate even though you're already signed in.

Its examples include "adding a new SSH key" and "creating personal access tokens". Changing a file, starting a workflow and
entering a secret aren't among them; the list says "including but not limited to".

> GitHub has a two-hour session timeout period before prompting you for authentication again.

> You can view a list of devices that have logged into your account, and revoke any sessions that you don't recognize.

> Under "Web sessions", you can see your active web sessions.

## Several tokens on one PC (verbatim)

GitHub's page:
> for each of your accounts and for each organization that you are a member of, create a fine-grained personal access token
> that can access the desired repositories

> To configure Git to cache credentials for the full remote URL of each repository you access on GitHub, enter the following
> command. `git config --global credential.https://github.com.useHttpPath true`

Git:
> By default, Git does not consider the "path" component of an http URL to be worth matching via external helpers. This means
> that a credential stored for `https://example.com/foo.git` will also be used for `https://example.com/bar.git`.

The `gh` program:
> Take care when passing a fine-grained personal access token to --with-token as the inherent scoping to certain resources
> may cause confusing behaviour when interacting with other resources. Favour setting GH_TOKEN for fine-grained personal
> access token usage.

`GH_TOKEN`: "takes precedence over previously stored credentials."

Git Credential Manager: `credential.gitHubAuthModes` overrides "the available authentication modes presented during GitHub
authentication"; `pat` is "Personal Access Token (pat)-based authentication", and `browser` and `device` are the OAuth ones.

## Not found on these pages

- Whether "Only select repositories" leaves out a repository that is made later. The wording suggests it.
- Which privileged apps are missing from the list of authorised ones.
- An organisation's setting that keeps out SSH keys added by hand, or a signed-in browser.
- Whether the token policies need a paid plan. The page names none.
- Which error a push gets that changes a workflow file without the "Workflows" right. For OAuth, the scopes page says that a
  workflow file "can be committed without this scope if the same file (with both the same path and contents) exists on another
  branch in the same repository"; whether that holds for fine-grained tokens too isn't said.
