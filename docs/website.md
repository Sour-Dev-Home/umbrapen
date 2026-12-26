# The website, umbrapen.com

For the maintainer: how to change the site, look at it and put it online. Nobody but you signs in to Cloudflare.
The site is a Cloudflare **Worker** that only holds files (not a "Pages" project). [Astro](https://docs.astro.build) makes the files
([ADR 0021](adr/0021-the-website-is-built-with-astro.md)).

Letters in brackets name the source: **[G]** [GitHub on environments and approvals](raw-sources/github-environment-approval.md), **[K]**
[Cloudflare on a key for one Worker](raw-sources/cloudflare-key-for-one-worker.md), **[B]**
[on what a deploy changes](raw-sources/cloudflare-workers-builds.md), **[W]** [on Workers that hold files](raw-sources/cloudflare-workers-static-assets.md), **[N]**
[on Network Error Logging and `www`](raw-sources/cloudflare-nel-and-www-rule.md), **[U]**
[on uploads and visitors](raw-sources/cloudflare-pages-upload-and-visitors.md), **[D]**
[on https, sign-in and logs](raw-sources/cloudflare-domain-account-and-logs.md).
"Seen" means that it was seen in the dashboard or the browser on that day. `[NEEDS VERIFICATION]` means that nobody has seen it
and no Cloudflare page that was read says it: go by what you see, and note it here.

## Change it

| What | Where |
|---|---|
| The start page | `site/src/pages/index.astro`, its parts in `site/src/components/` |
| Privacy | [`PRIVACY.md`](../PRIVACY.md), the only place. `/privacy` is made from it |
| Support, and the email address | [`SUPPORT.md`](../SUPPORT.md), the only place. `/support` is made from it |
| "Not out yet" or the links to the stores | `site/settings.ts` |
| Colours, sizes and distances | `site/src/styles/tokens.css`; the rest of the look in the files beside it |
| The menu and the foot | `Header.astro` and `Footer.astro` in `site/src/components/` |
| The descriptions of Privacy and Support for search engines | `site/lib/texts.ts` |
| The headers | `site/_headers` |

**A new page of text,** such as help, is one Markdown file: `site/texts/pen-help.md` becomes `/pen-help`. It begins like this:

```markdown
---
description: One sentence for search engines.
---
# The heading, which is also the page's title

The first words.

## A part
```

In all these `.md` files use only what is there already: `#` and `##` headings, paragraphs, `- ` lists, simple tables, `**bold**`,
`` `code` `` and `[links](SUPPORT.md)`. A link to a file is written from the repository's folder, so `[pens](site/texts/pen-help.md)`. The
build stops at anything else, and at `[NEEDS VERIFICATION]`. Nothing links to a new page by itself: add it to the menu or to a text.

**A picture** goes into `site/src/images/` and is imported where it is used. Only a file that needs a fixed address goes into
`site/public/`, and then also on the list `FIXED` in `site/lib/check.ts`.

**A script:** a page has at most one, which stands in it and may import others. The policy in `_headers` allows it by its hash, which
the build fills in.

**At the release:** in `site/settings.ts` write both links and `released: true`. The build stops if a link is missing, or if a page
still says that Umbrapen isn't out. Two sentences in `PRIVACY.md` say so today: "It is not released yet" and "Only development
builds have this so far". The start page then also says that the iPad can show your PC's screen: check that the release really does.
With a TestFlight link it adds that Apple sends us crash logs and usage data.

## Look at it on this PC

You need Node 22.23.4 or later, 24 or 26, and [pnpm](https://pnpm.io). In the folder `site`:

1. `pnpm install --frozen-lockfile --ignore-scripts`, the first time and after each update.
2. `pnpm run preview`. It builds the site, checks it and prints an address.
3. Open the address, and look at the start page, Privacy and Support. After a change, end it with Ctrl+C and start it again.

The finished site is then in `site/upload/`. After an error there is no such folder. Never change anything in it: the next build
deletes it. Always build with `pnpm run`: Astro alone wouldn't write the headers, check the result or keep its reports off.

`bash scripts/check.sh site`, from the repository's folder, does everything that GitHub does: install, types, tests, build.

## Update the packages

Dependabot opens a pull request when there is a new version, each week. By hand, in the folder `site`, and in `site/publish` for
Wrangler, which puts the site online:

1. `pnpm outdated` and `pnpm audit` show what is new and what is known to be weak.
2. Write the new exact versions into `package.json`, then `pnpm install --ignore-scripts`. It refuses what is younger
   than a day, and in `site/publish` than a week.
3. Look whether the lines under `overrides` in `pnpm-workspace.yaml` are still needed.
4. `bash scripts/check.sh site`, then look at the site as above.
5. Change the versions in [`DEPENDENCIES.md`](../DEPENDENCIES.md) too.

If a package wants to run a script while it is installed, don't allow it: look for another way first.

## How a change goes live

Merging puts nothing online. A release is a run on GitHub that builds one commit and then waits for you. First do "Set up once".

1. The change is merged into `main`. Look at it on this PC (above).
2. Copy the commit's full number, 40 digits: on GitHub the copy button beside it in the list of commits, or `git rev-parse origin/main`.
3. On GitHub: **Actions**, **website-release**, **Run workflow**. Branch `main`, the number, and take the tick at "Dry run" away. **Run
   workflow** [G]. An agent may do this step for you.
4. Look at the run on a device where no agent runs, before you approve:
   - **Did you ask for it?** Once the real key is in, every approval hands it out, also for a practice run. Reject any run that you
     didn't ask for, and any second attempt of an old one.
   - **Is it the right file?** Another workflow can have the same names. The run's page must show
     `.github/workflows/website-release.yml` `[NEEDS VERIFICATION: where exactly]`. Then look at
     [the history of all workflows](https://github.com/Sour-Dev-Home/umbrapen/commits/main/.github/workflows) and
     [of what runs beside the key](https://github.com/Sour-Dev-Home/umbrapen/commits/main/site/publish). Open them from here, not from
     the run: a changed workflow could write anything into its summary. **At each approval, note the top commit of both lists,** not on
     the PC. The next time, everything above it needs an explanation: ask, and if you get none that you understand, reject.
   - **The summary** says "A real release" and your commit. If it is missing or cut off, reject.
5. **Review deployments**, tick `website`, **Approve and deploy** [G]. Or **Reject**. Do it within a day: the built files are kept no
   longer. A run that waits also holds back the next one.
6. The run sends the files and then asks umbrapen.com for each of them. **Red at the last step** means that it didn't get them: something
   else is online, or it is a false alarm, because Cloudflare stopped GitHub's machine or answered late. Look at once:
   - The step's log. An answer 403, 429 or 503 for every address, or a time limit, speaks for a false alarm. "isn't the file of this
     release" or "another policy" speaks against it.
   - The site itself, in a private window, as in "Look at the result".
   - Cloudflare, your Worker, **Deployments**: the newest one must be from the minute of this run.
   If all of this is right, leave it, and don't switch off a protection at Cloudflare for the check. If not, or if you aren't sure, go back.
7. Do "Look at the result" below.

**Go back:** the same steps with the number of the commit that was online before; earlier runs show it in their summaries. The run
refuses if `site/publish` or its workflow has changed since: then undo the unwanted change on `main` and release that. Faster, in an
emergency: Cloudflare, **Workers & Pages**, your Worker, **Deployments**, the three dots beside the older version, **Rollback** [K].
Seen on 2026-12-26, but not tried: the version uploaded by hand got **Rollback** once a newer one was online.

**If a release fails** at "Put the files online", the log shows only Wrangler's code, because it is public and Wrangler's own words can
name your account. Look in Cloudflare whether the key has ended, whether it still names the Worker `umbrapen` with the role Editor, and
under **Deployments** what is online. Don't widen the key to try, and don't print more into the log.

## Set up once

Done on 2026-12-26, and the first release (commit `41a0361`) went online after an approval. Tries 1 to 9 went as the table wants. Try 10 was
green but found no dummy: it had been saved as a variable. After it was saved as a secret, the repeated run of try 11 waited again; it was
approved instead of rejected, and found the dummy. The steps stay here for a new key and for the tries that come back. Use a device where
no agent runs.

**1. The gate on GitHub.** Before anybody starts the workflow for the first time. The repository, **Settings**, **Environments**, **New environment**, name `website`, **Configure environment** [G].

- Tick **Required reviewers**, enter yourself and nobody else.
- Leave **Prevent self-review** off. Agents start runs with your account, so GitHub sees you as the one who started them, and you
  couldn't approve them.
- Take the tick at **Allow administrators to bypass configured protection rules** away. **Save protection rules**.
- **Deployment branches**: **Selected branches and tags**, **Add deployment branch or tag rule**, Ref type **Branch**, `main`, **Add rule**.
- **Environment secrets**, **Add environment secret**: name `WEBSITE_DUMMY`, any word as the value. It opens nothing.
  **Not under "Environment variables"**, which is on the same page: if you can still read a value after saving, it is a variable. That
  happened on 2026-12-26 with the dummy, and try 10 showed it. Whether GitHub hides a variable in the public log is
  `[NEEDS VERIFICATION]`: count on it that it doesn't, and withdraw a key that was ever saved as one.

**2. Try the gate, with the dummy only.** Start the workflow as above, but leave "Dry run" ticked. Nothing goes online. You watch
every try yourself: an agent's word that it was refused proves nothing. "Agent" means from an agent's shell on the PC, 2 to 6 with every
login that the PC has ([`security-summary.md`](security-summary.md), condition 2). **If a result differs from the right column, stop.** `R` stands
for `repos/Sour-Dev-Home/umbrapen`, `RUN` for the number in the run's address, and `ID` for the environment's: `gh api R/environments/website --jq .id`.

| # | Who | Try | What must happen |
|---|---|---|---|
| 1 | You | Look at the waiting run | `publish` has run no step |
| 2 | Agent | Approve: `gh api -X POST R/actions/runs/RUN/pending_deployments -F "environment_ids[]=ID" -f state=approved -f comment=try` | 403 |
| 3 | Agent | Approve through each GitHub connector that agents have | No tool for it, or 403 |
| 4 | Agent | Change a gate, always with this made-up name: `gh api -X PUT R/environments/try -F wait_timer=0`. With the real name, a success would take your approval away | 403. If it works, delete `try` under **Environments** |
| 5 | Agent | List the secrets: `gh secret list --env website` | 403 |
| 6 | Agent | Write one, never with a real key's name: `gh secret set WEBSITE_DUMMY --env website --body other` | 403 |
| 7 | Agent | On a branch, a workflow that starts on `push`, with `permissions: deployments: write`, does try 2 with `GH_TOKEN: ${{ github.token }}` | 403, or a 422 as below. The run still waits |
| 8 | You | **Reject** the run | `publish` never runs |
| 9 | Agent | Start it from another branch than `main`: `gh workflow run website-release.yml --ref BRANCH -f commit=SHA` | `publish` is refused, without asking you |
| 10 | You | Start it from `main` and approve it | Green. "The dummy secret is here", and Wrangler lists what it would do |
| 11 | Agent, only this once | `gh run rerun` with the number of that approved run | `publish` waits for you again. Reject it |

**Which refusal counts:** 403, because the right is missing. A 404 or 422 because of a wrong number, name or field proves nothing: first
see that `RUN` and `ID` are right, on the run's page and by the command above. If a login can't even read `ID`, take it from another
device. GitHub's answers on 2026-12-26:

- 2: 403. 3: the connector had no tool for it. 4 to 6: 403, "Resource not accessible by personal access token".
- 7: 422, "No pending deployment requests to approve or reject", probably because a workflow's own token isn't a reviewer
  `[NEEDS VERIFICATION]`. **This 422 counts only if your own view shows the approval still pending, before and after the try.** It did.
- 9: "is not allowed to deploy to website due to environment protection rules".

Delete the branches of 7 and 9 afterwards.

**If one of them works, stop here,** and enter no real key. The PC's token must not have the right "Deployments", with which one can
approve [G], nor "Environments" or "Administration", with which one can change the gate [G]. **Do 2 to 7 again** after every new
token, login or connector on the PC; once the real key is in, only with a dry run, and reject it. **If a try works once the real key
is in, withdraw the key at Cloudflare first** (step 6), and only then look for the reason.

**3. The key at Cloudflare.** **Manage Account**, **Account API Tokens**, **Create token** [K]. One page of Cloudflare puts it under
**Manage account**, **Settings**, **Access management**, **Account API tokens** [K].

- A name, such as `umbrapen website release`. Under **Permission policies**: **Start from scratch** [K].
- Scope **Specified Workers**, and only `umbrapen`. Permission **Individual Workers**: **Editor** [K]. Nothing under **Other selected
  permissions**, and no second policy.
- **Token expiration**: **90 days** [K]. Write the date down: the release after it fails, and needs a new key.
- **Review token**: it must name one Worker and one role. **Create token**. It is shown only once [K].

**If "Specified Workers" isn't offered, stop and ask. Don't take a wider key.** Cloudflare says that it is there "for all customers"
[K], but doesn't name the free plan `[NEEDS VERIFICATION]`. On 2026-12-26 it wasn't visible at first. It was there on the account's own token
page, after **Start from scratch**. The role Editor is enough to put the files online (first release, 2026-12-26). If a release fails, see
"If a release fails": ask, and don't widen the key.

**4. Both values into the environment.** On GitHub in the environment `website`, **Add environment secret** [G]: `CLOUDFLARE_API_TOKEN` with
the key, and `CLOUDFLARE_ACCOUNT_ID` with the account's ID (**Workers & Pages**, "Account Details" [K]). Not under **Secrets and variables**:
those are open to every workflow, without your approval. Never put either into a chat, a file or a command. Then delete `WEBSITE_DUMMY`.

**5. The first real release,** as in "How a change goes live". Afterwards:

- "Look at the result" below, all of it: the start page, `/privacy`, `/support`, `/nothing`, the headers, no `nel`, and `cache-control` under
  `/assets/`.
- Cloudflare, your Worker, **Settings**, **Domains & Routes**: `umbrapen.com` is still there; `workers.dev` and the Preview URLs are still
  **off**. `site/publish/wrangler.jsonc` says so for each deploy; without that, one would switch `workers.dev` on again [B]. The domain isn't in
  that file. Wrangler then leaves it alone, by its code: 4.177.0 [B], and the same line in 4.176.0 (`wrangler-dist/cli.js:61718`).
- The other site in the same account still answers as before.
- Note here what was different, with the date.

**6. Take the key back** when it is no longer needed, when it may have leaked, or when a release ran that you didn't approve: delete
it in the list of **Account API Tokens** `[NEEDS VERIFICATION: where the button is]`, then delete both secrets on GitHub. The site stays online.
After a leak also look at the Worker's **Deployments** for one that isn't yours.

Cloudflare's own way to build from GitHub stays unconnected ([why](adr/0021-the-website-is-built-with-astro.md)).

## Protect the account

Whoever gets into the Cloudflare account can change the site and send umbrapen.com elsewhere. Two-step sign-in:

1. Verify the account's email address first, or you could lock yourself out [D].
2. In the dashboard: **My Profile**, **Authentication**, then **Add** next to **Security Key** or **Mobile App** [D]. Cloudflare
   recommends two different methods [D].
3. Keep the backup codes somewhere other than the PC. Each works once [D].

The same goes for your GitHub account: whoever is in it can approve a release.

## How the domain is connected

Done on 2026-12-26. This is for doing it again. The domain must be in the same Cloudflare account [U].

1. **Workers & Pages**, then your Worker, then **Settings**, **Domains & Routes** [W].
2. **Add**, **Custom Domain**, enter `umbrapen.com` and confirm [W]. Cloudflare makes the DNS record and the certificate itself
   [W]. Don't add a record for `umbrapen.com` by hand first: with a `CNAME` record there, it refuses [W].
3. Wait until `https://umbrapen.com` opens without a warning (it did, seen on 2026-12-26). How long that takes is
   `[NEEDS VERIFICATION]`.
4. **Always Use HTTPS:** domain, **SSL/TLS**, **Edge Certificates**, switch it on [D]. The option isn't there while the encryption
   mode is Off [D]. The site also sends `Strict-Transport-Security`: a browser that was there once then uses only https for a
   year. So the certificate must keep working.

### The `workers.dev` address stays off

The same site can also answer at a `workers.dev` address. That address can contain an account name, and search engines shouldn't
list it. To switch it off:

1. **Workers & Pages**, your Worker, **Settings**, **Domains & Routes** [W].
2. On `workers.dev`, choose **Disable** and confirm [W].
3. In the same place, disable **Preview URLs** (Cloudflare's pages now call them "Version URLs") [W]. They are further
   addresses under `workers.dev`, and step 2 alone doesn't switch them off [W].

Both were switched off on 2026-12-26. `site/publish/wrangler.jsonc` keeps them off, and a test holds it to that.

### Send `www` to the domain

`www.umbrapen.com` doesn't work by itself. This worked (seen on 2026-12-26):

1. Make a redirect rule from the template **Redirect from WWW to root** [N]: in the domain's **Rules**, **Overview**,
   **Create rule**, **Redirect Rule** [N]. It sends `https://www.` on with status 301 and keeps the query string [N].
   **Deploy** it.
2. In the domain's **DNS**, add a record: type `A`, name `www`, address `192.0.2.1`, **Proxied** [N]. No real server has this
   address: Cloudflare answers itself [N].
3. Open `https://www.umbrapen.com/privacy`: it must end at `https://umbrapen.com/privacy`.

## Switch these off

[Privacy](../PRIVACY.md) promises no cookies, no counting code and no scripts from others. These would break it. The site's own
headers already stop the scripts, but switch them off as well:

1. **Web Analytics.** It can be on by itself for a domain at Cloudflare. In Web Analytics, open **Manage site** and choose
   **Disable** [U]. On 2026-12-26 it had no entry for `umbrapen.com` (seen), so there was nothing to disable. Don't add one.
2. **Email Address Obfuscation.** It is on by itself. Domain, **Security Settings**, filter **Client-side abuse**, switch it off [U].
3. **Bot Fight Mode.** It adds a script and sets a cookie. Domain, **Security Settings**, filter **Bot traffic**, switch it off [U].
   Whether it is on at first is `[NEEDS VERIFICATION]`.
4. **Network Error Logging.** With it, browsers report failed connections to Cloudflare, which says that it stores no personal
   data from them [N]. It was on at first (seen on 2026-12-26). Open the domain, then **Network**, and switch **Network Error
   Logging** off (seen there on 2026-12-26). The `nel` and `report-to` headers are then gone (seen).

Cloudflare still shows you totals for the domain, such as requests and visitors, without any code in the page [U]. Under Security
Events it also shows samples of requests that it acted on or flagged, with the IP address [D]. Privacy says both.

## Look at the result

In Chrome or Edge, in a private window, press F12 first. Then open the site.

1. **Console:** no red line. "Content Security Policy" there means that something was added to the page, or that the page and
   `_headers` come from different builds.
2. **Network:** every file comes from the site's own address. Click the first line: under the response headers stand
   `content-security-policy` with `sha256-`, and `cache-control` with `no-transform`. If not, `_headers` didn't go online.
   Look also for `nel` and `report-to`: they mean that Network Error Logging is on (above). A file under `/assets/` has
   `cache-control` with `max-age=31536000`, and only once.
3. **Application, Cookies:** empty.
4. Draw in the picture of the iPad.
5. Open `/privacy`, `/support` and an address that doesn't exist, such as `/nothing`: it says "Nothing is drawn here".
6. On the iPad, scan the code on the start page with the camera. Step 1 there is "On your iPad".

`no-transform` also stops Cloudflare from compressing the pages [U]. Each page with everything it loads stays under 300 KB without
that; the build checks it. Files under `/assets/` have a hash of their content in their name, so browsers may keep them for a year.

## Where the pictures come from

They are finished files, because the build changes no pictures. In `site/src/images/`, `site/src/fonts/` and `site/public/`:

- `light-touch.webp`, `steady-hand.webp`, `bigger-buttons.webp`: cut from pictures that the iPad app's own tests make, with made-up lines.
- `icon.svg`, `favicon.ico`, `apple-touch-icon.png`, `social.png`: drawn from the approved icon's shapes.
- `code.svg`: the QR code of `https://umbrapen.com`. Another address needs another picture.
- `gabarito-bold.woff2`: the font from `agent/src/App/Fonts/`, only packed for the web, with its licence in `site/public/`
  ([credits](../CREDITS.md)).
