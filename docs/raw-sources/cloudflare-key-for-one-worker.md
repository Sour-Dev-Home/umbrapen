- URL: https://developers.cloudflare.com/workers/authorization/workers/ ;
  https://developers.cloudflare.com/workers/authorization/ ;
  https://developers.cloudflare.com/changelog/post/2026-09-15-granular-worker-permissions/ ;
  https://developers.cloudflare.com/fundamentals/api/get-started/account-owned-tokens/ ;
  https://developers.cloudflare.com/fundamentals/account/find-account-and-zone-ids/ ;
  https://developers.cloudflare.com/workers/ci-cd/external-cicd/github-actions/ ;
  https://developers.cloudflare.com/workers/versions-and-deployments/rollbacks/
- Read: 2026-12-26
- Licence: quoted for review (the pages showed none)
- Commit: not recorded; read as web pages and through Context7 (`/cloudflare/cloudflare-docs`), which returned excerpts. Text
  without quotation marks is a summary

## Roles for one Worker

- Editor: "Can read, update, deploy, and rename existing Workers, including script content, settings, schedules, versions,
  deployments, and observability. Cannot create or delete Workers."
- Scope "Individual Workers": "Only selected Workers", for "A member, User Group, or API token".
- "A token can only perform actions allowed by the Workers role and scope assigned to that token."
- "Creating a new Worker requires Workers Admin because per-Worker permissions can only apply to Workers that already exist."
- "Custom Domains do not currently support per-Worker roles. Support is planned." Changing routes in a deploy needs more:
  "`Editor` for that Worker, plus `Workers Routes Write` for each affected zone."
- "Wrangler uses the token's permissions, so if the token is scoped to a specific Worker, Wrangler can only perform actions
  allowed for that Worker."
- The changelog of 2026-09-15: "Worker-level access controls are available today for all customers." It suggests Editor for a CI/CD
  workflow. The free plan isn't named.
- None of these pages says whether the upload of static assets works with such a token.

## Making the token

- The changelog: "go to **Manage Account** > **Account API Tokens** and create an account-owned API token. Set the scope to
  **Specified Workers**, select the Workers the token can access, and choose a role".
- The page on account-owned tokens: "Go to **Manage account** > **Settings**", then "under **Account settings**, go to **Access
  management** > **Account API tokens**". "Select **Create token**." A name. Under "**Permission policies**", "**Start from
  scratch**". The scope "**Specified Workers**" has the permission group "**Individual Workers**" with "**Metadata Read-only**,
  **Content Read-only**, **Editor**, or **Admin**". "Under Token expiration, select No expiration, 7 days, 30 days, 90 days, 1 year,
  or Custom." "Select Review token." "Create token". "The token is only shown once."
- "If you change the scope after you select permissions, those permissions stay under **Other selected permissions**. Clear them to
  remove them from the policy."
- "Account API tokens are generally available for all accounts." To make one, one must be Super Administrator or have "API Token
  Provisioning".
- How such a token is deleted isn't on that page. For a person's own tokens there is a "three dot icon" with "**Roll**" beside each.

## Using it

- `CLOUDFLARE_API_TOKEN` and `CLOUDFLARE_ACCOUNT_ID` are read by Wrangler. "Don't store the value of `CLOUDFLARE_API_TOKEN` in your
  repository".
- The account ID: **Workers & Pages**, "Account Details", the copy button next to "Account ID".

## Going back in the dashboard

- "Select your Worker > **Deployments**." "Select the three dot icon on the right of the version you would like to roll back to and
  select **Rollback**." It "applies to your Worker's routes and domains".
