- URL: https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/manage-environments ;
  https://docs.github.com/en/actions/reference/workflows-and-actions/deployments-and-environments ;
  https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/review-deployments ;
  https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow ;
  https://docs.github.com/en/rest/actions/workflow-runs ;
  https://docs.github.com/en/rest/authentication/permissions-required-for-fine-grained-personal-access-tokens ;
  https://docs.github.com/en/code-security/dependabot/ecosystems-supported-by-dependabot/supported-ecosystems-and-repositories ;
  https://github.com/actions/upload-artifact
- Read: 2026-12-26
- Licence: GitHub Docs content is CC-BY-4.0 (github/docs repository); the action's page is quoted for review
- Commit: not recorded; read as web pages, through a tool that returned excerpts. Text without quotation marks is a summary

See also [`github-environments-secrets-and-prices.md`](github-environments-secrets-and-prices.md): required reviewers and environment
secrets are there for public repositories on the free plan.

## Making an environment

- "click **Settings**", "In the left sidebar, click **Environments**", "Click **New environment**", "Enter a name for the environment,
  then click **Configure environment**".
- "Select **Required reviewers**." "Enter up to 6 people or teams." "Optionally, to prevent users from approving workflows runs that
  they triggered, select **Prevent self-review**." "Click **Save protection rules**."
- "Deselect **Allow administrators to bypass configured protection rules**." "Click **Save protection rules**." Without that, "By
  default, administrators can bypass the protection rules and force deployments to specific environments."
- "Select the desired option in the **Deployment branches** dropdown." "If you chose **Selected branches and tags**, to add a new rule,
  click **Add deployment branch or tag rule**". In "Ref type", "**Branch**". "Enter the name pattern". "Click **Add rule**."
- "Under **Environment secrets**, click **Add environment secret**." The name, the value, "Click **Add secret**."

## What it holds back

- "a job cannot access environment secrets until one of the required reviewers approves it."

## Starting and approving a run

- "click **Actions**", "In the left sidebar, click the name of the workflow you want to run", "click the **Run workflow** button",
  "Select the **Branch** dropdown menu", "fill in the fields", "Click **Run workflow**".
- "Re-runs use the privileges of the actor who initially triggered the workflow", and "the same `GITHUB_SHA` (commit SHA) and
  `GITHUB_REF` (git ref) of the original event". The page on re-runs doesn't say whether an environment must be approved again
  (https://docs.github.com/en/actions/how-tos/manage-workflow-runs/re-run-workflows-and-jobs).
- "Navigate to the workflow run that requires review." "On the notification, click **Review deployments**." "Select the job environment(s) to approve or reject. Optionally, leave a
  comment." "To approve the job, click **Approve and deploy**. To reject the job, click **Reject**."

## Approving by the API

- `POST /repos/{owner}/{repo}/actions/runs/{run_id}/pending_deployments`: "Required reviewers with read access to the repository
  contents and deployments can use this endpoint." Classic tokens "need the `repo` scope". For a fine-grained token it stands under
  "Repository permissions for "Deployments"", write.
- Changing an environment stands under "Administration", write; its secrets under "Environments", write.

## Artifacts

- `retention-days`: "Duration after which artifact will expire in days." From 1 to 90.

## Dependabot

- pnpm: `npm` as the value, "v7, v8, v9, v10, v11, v12", version updates and security updates supported.
