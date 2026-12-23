- URL: https://docs.github.com/en/actions/reference/workflows-and-actions/deployments-and-environments ;
  https://docs.github.com/en/actions/reference/security/secure-use ;
  https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows ;
  https://docs.github.com/en/apps/creating-github-apps/registering-a-github-app/choosing-permissions-for-a-github-app ;
  https://docs.github.com/en/rest/authentication/permissions-required-for-fine-grained-personal-access-tokens ;
  https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches/about-protected-branches ;
  https://docs.github.com/en/get-started/learning-about-github/githubs-plans ;
  https://docs.github.com/en/billing/concepts/product-billing/github-actions ;
  https://docs.github.com/en/billing/reference/actions-runner-pricing ;
  https://docs.github.com/en/code-security/reference/supply-chain-security/supported-ecosystems-and-repositories ;
  https://github.com/pricing
- Read: 2026-12-23
- Licence: GitHub Docs content is CC-BY-4.0 (github/docs repository); the pricing page quoted for review
- Commit: n/a

## Environments (verbatim)

> If you are on a GitHub Free, GitHub Pro, or GitHub Team plan, required reviewers are only available for public
> repositories.

> If you are using GitHub Free, environment secrets are only available in public repositories. For access to environment
> secrets in private or internal repositories, you must use GitHub Pro, GitHub Team, or GitHub Enterprise.

> For users on GitHub Pro or GitHub Team plans, deployment branches and tags are also available for private repositories.

> If you enable this setting, users who initiate a deployment cannot approve the deployment job, even if they are a
> required reviewer. (about "prevent self-reviews")

## Secrets and workflow files (verbatim)

> Any user with write access to your repository has read access to all secrets configured in your repository.

> With the exception of `GITHUB_TOKEN`, secrets are not passed to the runner when a workflow is triggered from a forked
> repository.

> Workflows triggered by Dependabot pull requests are treated as though they are from a forked repository, and are also
> subject to these restrictions.

> If your app specifically needs to access or edit Actions files in the `.github/workflows` directory, request the
> "Workflows" repository permission.

Fine-grained tokens have the same "Workflows" permission (the permissions page lists it for writing a file's contents and
for creating refs).

> Pin references to actions to a commit SHA in your workflow files.

`workflow_dispatch`: "This event will only trigger a workflow run if the workflow file exists on the default branch."
"Once a workflow has run at least once, you can dispatch it against any branch or tag via the GitHub API or GitHub CLI."

Branch restrictions:
> You can enable branch restrictions in public repositories owned by a GitHub Free organization and in all repositories
> owned by an organization using GitHub Team or GitHub Enterprise Cloud.

## Plans and prices

| Plan | Price per user and month | Compute included per month | Private repository: environment secrets | Private repository: required reviewers |
|---|---|---|---|---|
| Free (organisation) | 0 USD | 12 USD | No | No |
| Team | 4 USD | 18 USD | Yes | No |
| Enterprise | 21 USD | not noted | Yes | Yes, by the first quote above |

- macOS, 3 or 4 cores: 0.062 USD a minute. "GitHub rounds the minutes and partial minutes each job uses up to the nearest
  whole minute."
- "Public repositories: This usage remains free."
- "If your account does not have a valid payment method on file, usage is blocked once you use up your quota."

## Dependabot

Its table of supported package managers lists Swift, "v5, v6".
