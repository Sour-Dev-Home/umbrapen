# 0021. The website is built with Astro, and GitHub Actions publishes it after the maintainer's approval

- Status: **Accepted** by the maintainer on 2026-12-26: Astro, and publishing from GitHub Actions only after they approve each
  release. The rows marked **P** are how it was carried out, and count with the maintainer's review. Set up at GitHub and
  Cloudflare on 2026-12-26, and the first release went online that day
- Deciders: the maintainer
- How to work with it: [`website.md`](../website.md). Sources: [a key for one Worker](../raw-sources/cloudflare-key-for-one-worker.md),
  [approvals at GitHub](../raw-sources/github-environment-approval.md), [Workers Builds](../raw-sources/cloudflare-workers-builds.md),
  [files on Workers](../raw-sources/cloudflare-workers-static-assets.md)

## Context

umbrapen.com went online on 2026-12-26, made by a Python script of our own without a single package, and uploaded by hand. The
site may get much bigger: help pages, news, a second language. Our script would then have to become what Astro is already, and the
maintainer knows Astro from another site. Uploading by hand means many clicks and depends on one PC.

## Decisions

| Decision | Chosen | Rejected | What we give up | Look at it again when |
|---|---|---|---|---|
| What builds the site | **Astro with TypeScript, finished files only** | Our own script: no package, but every new kind of page is ours to write | From no package to 3 direct ones and 185 that come along, any of which could change the pages while they are built. Updates to follow | Astro needs a server or install scripts for what we do, or stops getting fixes |
| How packages are kept in check (**P**) | **As in `web/`:** exact versions, a lock file with hashes, no install scripts. No React, UI kit, icon package or test library: Node's own test runner | Vitest as in `web/`: more packages for the same tests | Two ways of testing in one repository | — |
| The texts (**P**) | **Our own small converter, which stops at Markdown that it doesn't know** | Astro's Markdown: it lets everything through, so a mistake reaches visitors | Few kinds of formatting, until somebody adds one with a test | A help page needs pictures or steps |
| What is trusted (**P**) | **A check of the finished files, which knows nothing of Astro.** Without its yes there is no folder to put online | Trusting the settings of Astro | A second place to change when the site gets new kinds of files | — |
| The policy (**P**) | **In `_headers`, script by hash only** | Astro's own: for finished files it writes a `<meta>` tag, which can't forbid frames. `'self'`: any script file on the site could then run | Scripts can't be files of their own, so each page has one script inside it | A script gets big, or many pages share one |
| Types (**P**) | **TypeScript checks every `.ts` file.** Logic stands there, not in `.astro` files | `@astrojs/check`: many more packages, and it doesn't take our TypeScript 7 yet | A wrong type inside an `.astro` file shows only in the build or not at all | It takes TypeScript 7 |
| How it goes online | **A GitHub Actions workflow, started by hand for one commit of `main`,** which waits in the environment `website` until the maintainer approves (2026-12-26) | **By hand:** many clicks, one PC, and nobody sees which commit is online. **Cloudflare building from GitHub:** its app gets the right to write to this repository, its settings and its pull requests ([its rights](../raw-sources/cloudflare-workers-builds.md)), and the key it makes by itself reaches every Worker and route of the account. **A branch `website-live`** that moves after the maintainer's yes: only a promise, because whoever can write can move it | We keep a key to Cloudflare at GitHub, and must renew it. Each release takes an approval from another device | The approval can be got around, or Cloudflare offers an app that only reads |
| The key (**P**) | **The account's own, for this one Worker, role Editor, 90 days,** as a secret of the environment | A person's key, or one for all Workers. A secret of the repository: every workflow could use it without an approval | If the free plan or the upload of files doesn't allow it, there is no release until the maintainer decides anew | Cloudflare's roles change |
| Two jobs (**P**) | **One builds, without a secret. The other gets the finished files, compares their SHA-256 and sends them** | One job for both: every package that builds the site would run beside the key | A little more to read in the workflow | — |
| Wrangler (**P**) | **Alone in `site/publish/`,** pinned with everything it brings, no install scripts, and nothing younger than 7 days | Among the site's packages: they would all be installed beside the key. `npx wrangler`: only Wrangler itself would be pinned, and `npx` runs install scripts. Cloudflare's own action: one more thing that sees the key | A third lock file to keep up to date, and fixes a week later | — |
| Going back (**P**) | **Any commit of `main` with the same `site/publish` and the same workflow as the run's own.** Otherwise the run refuses | Showing the difference only: a warning can be overlooked, and somebody could have an old, well-known commit approved while something newer runs beside the key. Only the run's own commit: safer still, but then every way back needs a new change first | After an update of Wrangler, going back takes a change on `main`, or **Rollback** in Cloudflare's dashboard | — |
| The domain (**P**) | **Stays in the dashboard,** not in `wrangler.jsonc` | `routes` with `custom_domain`: a deploy would then overwrite DNS records without asking | The file doesn't show the whole setup | The domain is lost after a deploy |

## What follows

- A package that turns bad could change the pages while they are built, and also what the first job writes into its summary. Exact
  versions, hashes, a day's wait and no install scripts make that less likely, and the check refuses foreign addresses and unknown
  files. It can't see a changed sentence or a script that somebody put in on purpose, and such a package runs in the same process
  as the check. So update on purpose, and look at the site before it goes online.
- **Building and publishing on one machine would let such a package take the key.** That is why there are two jobs. What remains:
  **Wrangler and the 75 packages it brings do run beside the key** (38 from 4.177.0 on). **pnpm, Corepack, Node and the actions run
  earlier on the same machine,** and a bad one could wait there for it. Whoever takes the key can change this one Worker until it is
  withdrawn or ends, but not the account's other Workers or DNS records, if the key is as described.
- Wrangler would also run a `build` command from its settings beside the key. So `site/publish/settings.ts` allows exactly today's
  settings and files, in the tests and again in the run, before pnpm and Wrangler read them.
- An agent with the PC's token can start a run and change the workflow on `main`. It should not be able to approve a run or to read
  the secrets. The try with a dummy secret must show that before the real key exists ([`website.md`](../website.md), "Set up once").
  A changed workflow, or another one with the same names, still needs the approval, but it can also drop every check in the file and
  show a clean summary. So the maintainer looks at the history of all workflows on GitHub first, and rejects every run that they
  didn't ask for, also a practice run: once the real key is in, each approval hands it out. The approval protects only as far as
  that look goes.
- How much changed since the last release isn't shown, because nothing records which commit is online. The summary names all changes
  of what runs beside the key, and all of the site.
- A visitor notices nothing: on 2026-12-26 the old and the new pages had the same text and the same pictures, dot for dot.
