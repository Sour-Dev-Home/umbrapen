- URL: https://developers.cloudflare.com/workers/ci-cd/builds/ ;
  https://developers.cloudflare.com/workers/ci-cd/builds/configuration/ ;
  https://developers.cloudflare.com/workers/ci-cd/builds/build-branches/ ;
  https://developers.cloudflare.com/workers/ci-cd/builds/build-image/ ;
  https://developers.cloudflare.com/workers/ci-cd/builds/build-watch-paths/ ;
  https://developers.cloudflare.com/workers/ci-cd/builds/advanced-setups/ ;
  https://developers.cloudflare.com/workers/ci-cd/builds/limits-and-pricing/ ;
  https://developers.cloudflare.com/workers/ci-cd/builds/troubleshoot/ ;
  https://developers.cloudflare.com/workers/ci-cd/builds/git-integration/github-integration/ ;
  https://developers.cloudflare.com/pages/configuration/git-integration/github-integration/ ;
  https://developers.cloudflare.com/workers/configuration/routing/workers-dev/ ;
  https://developers.cloudflare.com/workers/wrangler/configuration/ ;
  https://developers.cloudflare.com/workers/wrangler/deprecations/ ;
  https://developers.cloudflare.com/workers/static-assets/headers/ ;
  https://developers.cloudflare.com/workers/static-assets/routing/advanced/html-handling/ ;
  https://api.github.com/apps/cloudflare-workers-and-pages ;
  https://github.com/cloudflare/workers-sdk/blob/main/packages/wrangler/telemetry.md ;
  https://registry.npmjs.org/wrangler/-/wrangler-4.177.0.tgz
- Read: 2026-12-26
- Licence: quoted for review (the pages showed none; Wrangler is MIT or Apache-2.0)
- Commit: not recorded; read as web pages, through a tool that returned excerpts. Text without quotation marks is a summary

## Connecting an existing Worker

- "go to the Workers & Pages page", "Select the Worker you want to connect to a repository", "Select Settings and then Builds",
  "Select Connect and follow the prompts". Other pages call the same place "Settings > Build".
- "the Worker name in the Cloudflare dashboard must match the name in the Wrangler configuration file" in "the specified root
  directory, or the build will fail."
- To end it: Settings, Builds, "Select Disconnect."

## Settings

- Git branch: "Select the branch you would like Cloudflare to listen to for new commits." It begins as `main`.
- "Set a build command if your project requires a build step". The deploy command "will default to `npx wrangler deploy` but you
  may customize this command." The Preview command begins as `npx wrangler preview`.
- Root directory: "Specify the path to your project." It is also where the commands run. No page says whether files outside it
  are there; an example shows a shared folder beside it.
- "Workers Builds will use the Wrangler version set in your `package.json`."
- "the updated settings will be applied to your *next* build."
- The API token: "By default, Cloudflare will automatically generate an API token for your account". Its rights: Account Settings
  read, Workers Scripts edit, Workers KV Storage edit, Workers R2 Storage edit; for all zones Workers Routes edit; User Details and
  Memberships read. They can be changed under My Profile, API Tokens. The page doesn't say whether the build command can see it.

## Branches

- "commits made on the production branch produce a production build." Settings > Build > Branch control, a dropdown.
- "The checkbox **Enable Preview Builds** allows you to enable or disable Preview Builds." "Preview builds are builds for branches
  that are not your production branch."
- Forks: the pages on Workers Builds don't mention them. The one on Pages says "preview URLs will not be created for pull requests
  created from forks of your repository."
- Build watch paths: "Workers will default to setting your project's includes paths to everything".

## The build image

- "Ubuntu 24.04". "The build image preinstalls Node.js 22.23.4 and 24.22.1." The second is used by itself.
- pnpm: "The top-level `packageManager` field" of the `package.json` in the root directory comes first. "Use an exact version to
  keep builds consistent."
- `SKIP_DEPENDENCY_INSTALL` as `1` or `true`: "disable automatic dependency installation and run a custom install command instead."
  How the automatic one is run, with or without `--frozen-lockfile`, the page doesn't say.

## The free plan

- "3,000 per month" build minutes, "1" build at a time, "20 minutes" at most for one, "2 vCPU", "8 GB" of memory, "20 GB" of disk.

## The GitHub app

- "Select **All repositories** or **Only select repositories**."
- It writes a comment with the state of the build into pull requests, and a check run for each build.
- GitHub's public description of the app `cloudflare-workers-and-pages`, `permissions`: `administration: write`, `checks: write`,
  `contents: write`, `deployments: write`, `metadata: read`, `pull_requests: write`; `events`: `pull_request`, `push`.

## What a deploy does to addresses

- "If you disable your `workers.dev` route in the Cloudflare dashboard" "but do not update your Worker's Wrangler file with
  `workers_dev = false`" "the `workers.dev` route will be re-enabled the next time you deploy your Worker with Wrangler."
- `preview_urls`: "If omitted, Wrangler does not change an existing setting."
- "To manage routes via the Cloudflare dashboard only, remove any `route` and `routes` keys from and add `workers_dev = false` to
  your Wrangler file." No page says the same of a custom domain by name.
- Wrangler 4.177.0 itself, `wrangler-dist/cli.js:61705`: `if (customDomainsOnly.length > 0) deployments.push(publishCustomDomains(`.
  So without a custom domain in `routes` a deploy asks nothing about custom domains. With one, and without a terminal, it sets
  `override_existing_origin` and `override_existing_dns_record` (`cli.js:61277-61280`).
- `html_handling: "auto-trailing-slash"`: `/file` answers 200 with `file.html`; `/file.html` and `/file/` answer 307 to `/file`.

## `_headers`: one header from two rules

- "If a header is applied twice in the `_headers` file, the values are joined with a comma separator."
- "prefix the header name with `!`", with a space after it, takes a header away. "detach (`!`) directives always run before header
  assignments." "Matching rules run in alphabetical (UTF-8 byte) order of their path or URL pattern."
- "Each line in the `_headers` file has a 2,000 character limit." "You may define up to 100 header rules."

## Wrangler's reports

- "WRANGLER_SEND_METRICS=false", or `send_metrics` as false in the configuration, switches them off.
