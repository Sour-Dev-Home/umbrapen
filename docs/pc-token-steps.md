# Limit what the PC can do on GitHub: the steps

For the maintainer, before step 6 of [the plan](native-app-plan.md). These steps carry out item 3 of "What the maintainer does,
in order". The rules behind them are in [the security summary](security-summary.md), part 1, condition 2 and "The PC's token".

**What you get:** with the token, the PC can read and change code, workflows, pull requests and issues in `umbrapen`,
`umbrapen-app` and the other repositories of the organisation that you choose ("your list"), and start runs there, and nothing
else on GitHub. One exception is accepted: an SSH key that opens your account may be on the PC, and it reaches everything that
your account can write to ([summary](security-summary.md), condition 2). Write your list down now.
**Never on it:** the signing repository, and any repository with a secret or a workflow that opens GitHub more widely than this
token, or Apple. You see a repository's secrets by name under its **Settings**, **Secrets and variables**, **Actions**
`[NEEDS VERIFICATION: the names of these pages]`. Every one counts, also one that no workflow uses: the token can write a
workflow that does. Also read its files in `.github/workflows` and look
for `secrets.`: they name the secrets that a workflow uses. `secrets.GITHUB_TOKEN` doesn't count: it reaches that repository only
([source](raw-sources/github-machine-accounts-deploy-keys-artifacts.md)). **A repository that deploys something by itself, or holds
logins for other services, goes on the list only if you accept that a thief of the token could use those.** If you're unsure, leave
it off.

**Not part of this:** the signing repository. It comes at step 7 of the plan, in the same organisation. **So your list is what
keeps the token out of it:** never choose "All repositories", and never add the signing repository. With it on the list, the
token could change the signing workflow, start it and so use both Apple keys.

**How to read this.** "Other device" is your phone or tablet, where no agent runs. "PC" is the Windows PC. Letters in brackets
name the source: **[P]** [GitHub's pages](raw-sources/github-pc-token-pages.md), **[T]**
[tokens and organisation rules](raw-sources/github-tokens-oauth-and-org-policies.md), **[S]**
[account setup](raw-sources/github-account-setup.md), **[L]**
[`gh`, Git Credential Manager and Windows](raw-sources/gh-and-gcm-login-on-windows.md). `[NEEDS VERIFICATION]` means that nobody has
checked it yet: go by what you see, and note it down.

**The order matters.** The new token must work before the old logins end, so a mistake in the middle can be undone.

| Part | Where | What |
|---|---|---|
| 1 | Other device | Prepare |
| 2 | Other device | Make the token |
| 3 | PC | Take out the old logins, put in the token |
| 4 | PC | First check |
| 5 | Other device | Close the organisation to other logins |
| 6 | Other device | **Always:** limit apps and connectors, and look at the deploy keys (lines 4 to 7 and 12). **Optional:** end the other old logins |
| 7 | Both | Full check |

You can stop after any part. The PC is limited only once part 7 has passed.

## Three rules for the whole time

1. **The token goes into one window on the PC, typed by you.** Never into a chat, a command, a file, a screenshot or an email.
2. **Never confirm a sign-in or a device code that a program or an agent on the PC started,** on any device. That would give the
   PC a broad login again.
3. **Don't sign in to GitHub in a browser on the PC,** not even in a private window.

Where a step says "stop and ask", describe what you see in a chat on the other device. Leave out tokens, codes and keys.

## Part 1: prepare (other device)

1. Let every agent on the PC finish and hand over its work. Then close the agents. They stay closed until A to D of
   part 7 have passed. Then start one, for E and F.
2. Open `github.com` in the browser, not in the GitHub app, and sign in. If a page lacks the sidebar named below, ask the
   browser for the desktop version of the site.
3. Click your profile picture, then **Settings**. In the section "Access", click **Password and authentication** [P].
4. Look at "Two-factor authentication". If it's off, click **Enable two-factor authentication** and follow the page [P].
5. Next to "Recovery codes", click **View**. Save the codes in your password manager with **Copy**, or on paper with
   **Print** [P]. Don't open them on the PC.
   *Why: SSH keys and tokens also count as ways to recover the account, and you may delete one. Without any way left, GitHub's
   support can't let you back in* [P].
6. Check that your second factor works on a device other than the PC. If the PC holds the only one, add another first.
7. On the PC, find out how commits are signed. Open PowerShell from the Start menu, go to your copy of `umbrapen` with `cd`, and
   run this. Then do the same in your copy of each other repository on your list:

   ```powershell
   git config --get gpg.format
   git config --get user.signingkey
   ```

   Write down the answer. `ssh` means an SSH key signs [S]. An empty first answer means Git's default, a GPG key. The second
   line names the key: **that key must survive everything below,** its files on the PC and its entry on GitHub.
   If the second answer is empty, or you can't match it to an entry on GitHub, keep every signing key and every GPG key in
   part 6, and ask.

**What stops for a while:** `git` and `gh` on the PC, from part 3 until part 4 has passed; agents, until A to D of part 7 have
passed. **What stops for good:**

- Programs on the PC that used an old login must be left out or use the token. Your other devices change only if you do part 6, or
  if something there uses a login that part 5 shuts out.

## Part 2: make the token (other device)

First, see that the organisation allows this kind of token:

1. Click your profile picture, then **Organizations**, then the organisation. Click **Settings** under its name. If you don't see
   it, open the dropdown menu there [P].
2. In the left sidebar, under **Personal access tokens**, click **Settings** [P].
3. Open the tab **Fine-grained tokens**. It must say **Allow access via personal access tokens** [P]. If it doesn't, choose
   that and click **Save**. Leave the other tab alone until part 5.

Now the token:

4. Open this link. It fills in most of the form and makes nothing yet [P]:
   [new token for the PC](https://github.com/settings/personal-access-tokens/new?name=umbrapen-pc&target_name=Sour-Dev-Home&expires_in=90&contents=write&pull_requests=write&issues=write&workflows=write&actions=write).
   GitHub may ask for your password or passkey first [T].
5. Compare the form with this table, line by line. Change what differs.

   | Field [P] | Must be |
   |---|---|
   | **Token name** | `umbrapen-pc`. Add the date if GitHub says that the name is taken |
   | **Expiration** | 90 days |
   | **Resource owner** | The organisation, **not** your own account |
   | **Repository access** | **Only select repositories** |
   | **Selected repositories** | `umbrapen`, `umbrapen-app` and the rest of your list. The link can't choose them, so do it here |
   | **Permissions**, read and write | Contents, Issues, Pull requests, Workflows, Actions (the last two since 2026-12-24) |
   | **Permissions**, read | Metadata |
   | Every other permission | Not chosen. Above all not Secrets, Administration, Environments, Webhooks, and nothing for the organisation |

   If the organisation isn't offered as owner, it blocks these tokens: go back to line 3 [P].
6. Click **Generate token** [P].
7. The token appears. It begins with `github_pat_` [P]. **Leave this page open** until part 3 is done.
   *Why: it may not be shown a second time* `[NEEDS VERIFICATION]`. If you lose it, delete it and make another. Nothing is lost.
8. Put a reminder in your calendar, 83 days from today: "Renew the PC's GitHub token, `docs/pc-token-steps.md`, Renewal". Don't
   write the token there.

### How the token gets to the PC

**Recommended: read it from the other device and type it.** It's long, but you do it once in 90 days, and it passes through no
other program or service. Set the text large, and mind `0` and `O`, `1`, `l` and `I`.

**If typing fails: a one-time link,** if your password manager can share a single entry that way. The link must hold this token
only. Then, on the PC:

1. Open Settings > System > Clipboard. Turn off the clipboard history and its sync across devices [L].
2. Open the link in a private browser window. Copy the token, and paste it where part 3 says.
3. Back in the clipboard settings, click **Clear** at "Clear clipboard data" [L]. Close the browser window.

*The price: the token passes through that service and the PC's clipboard, which other programs can read.*

**Not these:**

| Way | Why not |
|---|---|
| Making the token in a private browser window on the PC | Your whole account would be signed in there. A stolen session reaches everything, a stolen token only your list. A private window doesn't hide it from programs that run as you. Condition 2 of the summary excludes it |
| Opening your password manager on the PC for it | It holds the account's password too |
| Chat, email, a note that syncs, a photo | A copy stays there, and an agent might read it |

## Part 3: the PC's own logins (PC)

**Get a clean window:**

1. Close editors, GitHub Desktop, terminals and everything else that uses GitHub. Agents are closed already.
2. Open **PowerShell 7** from the Start menu, not from inside an editor or an agent.
3. Run these. They show only `True` or `False`:

   ```powershell
   Remove-Item Env:GH_TOKEN, Env:GITHUB_TOKEN -ErrorAction SilentlyContinue
   foreach ($n in 'GH_TOKEN','GITHUB_TOKEN') { foreach ($s in 'User','Machine') { "$n $s " + [bool][Environment]::GetEnvironmentVariable($n, $s) } }
   ```

   You should see `False` four times. For a `True` with `User`, run this with that name, then open a new window:
   `[Environment]::SetEnvironmentVariable('GH_TOKEN', $null, 'User')`. For `Machine`, do the same with `'Machine'` in a PowerShell
   opened as administrator.
   *Why: such a variable takes precedence over a stored login* [L] *and would hide it.*

**Take out the old logins:**

4. Run `gh auth logout`. Repeat it until it says that you're not logged in.
   *This only removes the login from the PC. On GitHub it stays valid until you end it there (part 6)* [L].
5. Run `git config --get-all credential.https://github.com.helper`. No answer is fine. If a line names `gh`, run
   `git config --global --unset-all credential.https://github.com.helper`.
   *Why: `gh` can be set up to hand its login to `git`* [L]. *Now only Git Credential Manager may do that.*
6. Run `git config --get-all credential.helper`. You should see `manager`. If you see `store`, stop and ask: that keeps logins in
   a plain file. If you see nothing, stop too.
7. Run `git credential-manager github list`. For each name it shows, run `git credential-manager github logout NAME` [L].
8. Type `credential manager` in the taskbar's search box and open **Credential Manager**. Choose **Windows Credentials** [L].
9. Look for entries with `github` in their name, such as `git:https://github.com` and `gh:github.com` [L]. Open each and remove
   it. The button's name is `[NEEDS VERIFICATION]`. **Leave every other entry alone.**

   **Then look for tokens in plain files.** In every copy of a repository on the PC, and in WSL, run `git remote -v`. If an address has
   anything between `https://` and `@github.com`, set it again without that. Look also for `.netrc`, `_netrc` and
   `.git-credentials` in your user folder, and take out their GitHub entries. Delete each token found this way on GitHub too (part 6,
   lines 8 and 9). Show none of this in a chat.

**Put in the token:**

10. Run this. From now on `git` asks for a token and doesn't offer the broader login in the browser [L]:

    ```powershell
    git config --global credential.gitHubAuthModes pat
    ```

11. **Only if this PC also works for repositories of another owner,** read "Another owner" below now, then come back.
12. Run this. It only reads:

    ```powershell
    git ls-remote https://github.com/Sour-Dev-Home/umbrapen-app.git HEAD
    ```

13. A window "Sign in" opens, with the field "Personal access token" [L]. Type the token there and click **Sign in**.
    - **If no window opens and you see a line with `HEAD`, stop and ask: an old login is still there.**
    - If the window offers "Sign in with your browser" or "Sign in with a code", close it and repeat line 10.
    - If the terminal asks for `Token`, type it there; it stays hidden. If it asks for `Username`, press Ctrl+C, then stop and ask.
    - **Never type the token after `PS ...>`:** it would be saved in a file. If that happened, delete the token on GitHub.
14. You should see one line that ends in `HEAD`. If you see an error, a character is probably wrong: repeat line 12, and type only
    into the window. After three failures, delete the token on the other device, make a new one, and try the one-time link.

**The other places on the PC, if there are any:**

15. **Browsers.** In each one, **and in each of its profiles,** sign out of GitHub and of App Store Connect. Delete a saved GitHub password from the browser.
16. **Editors and GitHub Desktop.** Sign out of GitHub in each. The menu names are `[NEEDS VERIFICATION]`. If you don't find it, end that
    one program's login on GitHub: part 6, lines 1 and 2.
17. **Linux on the PC (WSL).** It keeps logins of its own. In each distribution that has `gh`, run `gh auth logout`.
18. **SSH.** Delete no key file on the PC: one of them may sign your commits. A key that opens your account may be on the PC; that is
    accepted (2026-12-24). *The price: whoever controls such a key can write to the signing repository too, and so use the Apple
    keys* ([summary](security-summary.md), condition 2). Deploy keys are different: part 6, line 12.
19. **Agents' tools and connectors.** One that reaches GitHub has a login of its own, in its settings on the PC or elsewhere. Take
    it out, or limit it to your list (part 6, line 7). Never show its settings in a chat: they may hold the login.

**Give `gh` the token, for one window at a time.** `gh` advises `GH_TOKEN` for this kind of token [T], and the summary wants `gh` to have
no stored login.

20. Run this. It takes the token from where `git` keeps it, and shows nothing:

    ```powershell
    $env:GH_TOKEN = ("protocol=https","host=github.com","path=Sour-Dev-Home/umbrapen-app.git","" | git credential fill | Where-Object { $_ -like "password=*" }) -replace "^password=", ""
    ```

    Don't run the part from `git credential fill` alone: that prints the token.
21. Check it, without showing it: `"$env:GH_TOKEN".StartsWith("github_pat_")`. You should see `True`. The line is written from the
    programs' sources [L] `[NEEDS VERIFICATION: never run with a real login]`. If you see `False`, run line 12 again first. If
    it works without a question, an old login may remain: stop and ask. Only otherwise type the token:
    `$env:GH_TOKEN = Read-Host "Token" -MaskInput`. It shows asterisks and needs PowerShell 7.1 or newer [L].

**Once A to D of part 7 have passed, start agents only from such a window:** run line 20, then start the agent's program there. It must have been closed
completely before. Started from its icon, it has no `GH_TOKEN`: `git` works, `gh` asks for a login. **Never answer that with
`gh auth login`.**

An agent in that window can read the token. That is meant: the token is what an agent may do. It's why the signing repository is never on its list.

## Part 4: first check (PC)

In the window from part 3:

| Run | You should see |
|---|---|
| `gh api repos/Sour-Dev-Home/umbrapen-app --jq .full_name` | The repository's name |
| `gh workflow list -R Sour-Dev-Home/umbrapen-app` | A list, or a sentence that there are none, but no error |
| `gh pr list -R Sour-Dev-Home/umbrapen` | A list, or a sentence that there are none, but no error |
| In your copy of `umbrapen-app`: `git push --dry-run origin HEAD:refs/heads/token-check` | `[new branch]`. Nothing is sent [L]. The project's own checks may run first |
| The same in your copy of `umbrapen` | The same. *Reading proves nothing here: that repository is public* |

If a copy uses SSH, `git remote -v` shows an address that begins with `git@`. Change it to `https://github.com/Sour-Dev-Home/` and the
repository's name with `.git`, using `git remote set-url origin ADDRESS`: a token works over HTTPS only. If `git remote -v` still shows `git@`, stop and ask: a
setting turns the address back.

Run the `git push --dry-run` line in your copy of each other repository on your list too. If there is no copy on the PC, clone it
first.

**Don't go on until all of them work.** Look first at the token's page on the other device: the owner, your whole list, the
permissions. After a change there, try again.

## Part 5: close the organisation to other logins (other device)

1. Open the organisation's **Settings** as in part 2. Under **Personal access tokens**, click **Settings**.
2. Open the tab **Tokens (classic)**. Under **Restrict personal access tokens (classic) from accessing your organizations**, choose
   **Restrict access via personal access tokens**. Click **Save** [P].
3. Open the tab **Fine-grained tokens** and check that it still says **Allow access via personal access tokens**. If you
   restrict these too, the PC's new token stops.
4. Open each of the organisation's repositories, then **Settings**, then **Deploy Keys** [P]. Write down which keys exist and what
   uses them.
   *Why: the next setting may cut them off. GitHub's pages differ: one says all SSH keys lose access and new deploy keys are needed,
   the other names only old keys and those that OAuth apps made* [P].
5. In the sidebar's section "Third-party Access", click **OAuth app policy** [P].
6. If the restriction is already on, change nothing. It is the default for new organisations [P].
7. Otherwise click **Setup application access restrictions**, read the page, and click **Restrict third-party application access** [P].

If one of these settings is missing or asks for a paid plan, note it and go on. Whether they need one is `[NEEDS VERIFICATION]`.

**This isn't enough alone.** The logins of `gh`, Git Credential Manager, GitHub Desktop and Visual Studio Code get in although the
restriction is on [T]. That's why they leave the PC in part 3.

## Part 6: end the old logins on GitHub (other device)

**Always do lines 4 to 7:** GitHub Apps and agents' connectors aren't old logins, and nothing on the PC shows them all. **Also always
do line 12, but only for deploy keys that lie on the PC.** Everything else here is **optional since 2026-12-24:** old logins may stay
valid on GitHub, and an SSH key that opens your account may be on the PC. Part 7 sends you back for a login that the PC can still use: then end that one. *The accepted risk: an old login
that was copied away from the PC, or lies in a place nobody thought of, keeps working. Part 7 can't show that*
([summary](security-summary.md)).

**If you do want to end them all:** what you end here stops working everywhere, wherever a copy lies. For each entry ask: "Do I need this on
another device, **and am I sure that no copy is on the PC?**" If not, end it, and make a new one on that device if it needs one.
If you don't know what it is, end it too: you can sign in again. **SSH and GPG keys are the exception:** see line 11 first.

**OAuth logins**

1. Click your profile picture, then **Settings**. In the section "Integrations", click **Applications**, then the tab
   **Authorized OAuth Apps** [P].
2. Revoke "GitHub CLI", "Git Credential Manager", "GitHub Desktop", "Visual Studio" and "Visual Studio Code", if they're there, and every
   other one that you don't need. GitHub's page calls the button **Revoke** [P]. The help of `gh` says to open the entry, then
   "Revoke Access" and "I understand, revoke access" [L].
   *This also signs out `gh` on your other computers* [L].
3. Some of GitHub's own apps aren't in this list [T]. Open **Security log** in the section "Archives" [P] and look for sign-ins of
   programs that you don't expect. If you find one that you can't end, stop and ask.

**GitHub Apps and connectors**

4. In **Applications**, open the tab **Authorized GitHub Apps**. Click **Revoke** for each one that you don't need [P].
5. Open the tab **Installed GitHub Apps** [P]. For each one, click **Configure**. Remove it with **Uninstall**, or choose **Only select
   repositories** and click **Save**.
6. Do the same for the organisation: its **Settings**, "Third-party Access", **GitHub Apps**, **Configure** [P]. **No app may keep "All
   repositories":** it would probably reach the signing repository later.
7. An agent's connector to GitHub, if there is one, belongs here too. It keeps its login elsewhere, so nothing on the PC shows
   it. You decide: end it, or keep it for chosen repositories only.

**Tokens**

8. In **Settings**, click **Developer settings**, then **Personal access tokens**, then **Tokens (classic)**. Click **Delete** for each
   one [P]. If something other than the PC needs one, note what, and replace it first.
9. Click **Fine-grained tokens**. Delete every one except those you made for the PC with these steps (part 2 and "Another owner"), and
   any that another device needs and that has no copy on the PC.
   *Deleting a token also deletes a deploy key that was made with it* [P].

**SSH keys: slowly, because of the signing key**

10. In **Settings**, section "Access", click **SSH and GPG keys** [P].
11. An SSH key is listed either for authentication or for signing. One key used for both was added twice [P]. So:

    | Entry | Do |
    |---|---|
    | SSH key for **authentication** | It is allowed, and its key may be on the PC (part 3, line 18). Delete it if you don't need it |
    | SSH key for **signing** | **Keep** the one from part 1, line 7 |
    | GPG key | **Keep** the one from part 1, line 7 |

    How the page marks the two kinds is `[NEEDS VERIFICATION]`. If you can't tell them apart, delete nothing and ask.
12. In each of the organisation's repositories, open **Settings**, then **Deploy Keys** [P]. Remove each key that lies on the PC. One with write access can do
    what an administrator can [T].

**Browser sessions, last**

13. In **Settings**, section "Access", click **Sessions** [P].
14. Under "Web sessions", click **See more** at each one. Click **Revoke session** for every one except the device in your hand [P].
15. **Leave "GitHub Mobile sessions" alone.** Revoking one also removes that phone as your second factor [P].

## Part 7: the full check

Each "must fail" has a "must work" beside it. *Why: without internet everything fails, and that would prove nothing.*

**Prepare (other device).** Make a private repository that the token doesn't know:

1. Click the create icon at the top right, then **New repository**. **Owner:** the organisation. Name: `token-check`. Make it private.
   Click **Create repository** [P]. Check that its address ends in `Sour-Dev-Home/token-check`: with another name or owner, "not
   found" would prove nothing.
   *This also shows whether "Only select repositories" leaves out a repository made later, which GitHub's pages don't say* [T].

**A: with the token (PC).** In a window where you ran line 20 of part 3:

| Run | Must |
|---|---|
| `"$env:GH_TOKEN".StartsWith("github_pat_")` | Show `True` |
| `gh api repos/Sour-Dev-Home/umbrapen-app --jq .full_name` | **Work** |
| `gh workflow list -R Sour-Dev-Home/umbrapen-app` | **Work** |
| `gh api repos/Sour-Dev-Home/token-check --jq .full_name` | **Fail** |
| `gh api repos/Sour-Dev-Home/umbrapen-app/actions/secrets --jq .total_count` | **Fail.** It needs the right "Secrets" [P] |
| `gh api user/keys --jq length` | **Fail.** It needs a right over your account [P] |

**B: without it (PC).** Open a **new** PowerShell from the Start menu:

| Run | Must |
|---|---|
| `[bool]$env:GH_TOKEN; [bool]$env:GITHUB_TOKEN` | Show `False` twice. Don't run part 3, line 3 here: it would remove what this looks for |
| `gh api repos/Sour-Dev-Home/umbrapen-app --jq .full_name` | **Fail** and ask for a login. Don't log in |
| `git ls-remote https://github.com/Sour-Dev-Home/umbrapen-app.git HEAD` | **Work,** without a question |
| `git ls-remote https://github.com/Sour-Dev-Home/token-check.git HEAD` | **Fail.** If a window asks for a token, close it: that counts as failed |

If the last one asked you for a token, run the line before it once more. It must still work.

Then open a **new** Git Bash, if there is one. `[ -z "$GH_TOKEN$GITHUB_TOKEN" ] && echo none` must show `none`. Run the `gh` line and the
two `git` lines there too, with the same results. *Why: it has start-up files of its own, which could hold a token.*

**C: SSH (PC).** Nothing here must fail: a key that opens your account may be on the PC (part 3, line 18). **Deploy keys must still go:** on
the other device, open the lists of part 6, line 12. For each key file on the PC, wherever it lies and whatever its name, run
`ssh-keygen -lf FILE` and compare the fingerprint with the lists `[NEEDS VERIFICATION: that the page shows it]`. Do the same for WSL.
Remove each deploy key that lies on the PC. If you can't place one, ask.

**For your own notes, not for this repository:** run `ssh -T git@github.com`. If it greets you by name [P], a key on the PC opens your
account, and after a leak you follow "GitHub was taken over" in the [summary](security-summary.md). "Permission denied" doesn't prove
that there is none: this tries only the usual keys.

**D: the other programs (PC).**

- **Browsers:** open `github.com` and App Store Connect in each one, and in each of its profiles. All must show you signed out.
- **Editors and GitHub Desktop:** open each. It must show you signed out of GitHub.
- **Linux (WSL):** in each distribution, repeat the Git Bash check of B. The `git` line for `umbrapen-app` must fail there, or
  use the limited token; the one for `token-check` must fail.

**E: agents' connectors, if there are any.** Ask an agent to show `umbrapen-app` and then `token-check` through its connector. The
first may work, the second must fail. Watch it yourself: an agent's report isn't proof.

**F: signing.** `main` takes only signed commits ([harness plan](harness-plan.md), step 6).

1. Run the two commands of part 1, line 7 again, in the same folders. The answers must be the same.
2. Let the next small change go its usual way. On its pull request, on the other device, the commit must show "Verified" [P].
3. If it doesn't, see "When something breaks". Older commits stay verified, whatever happens to a key [P].

**G: finish (other device).**

1. Delete the test repository: open `token-check`, **Settings**, "Danger Zone", **Delete this repository**, and follow the page [P]. Read
   the name twice.
2. Write down the date and the result of each check, without the token.
3. **If a "must fail" worked, the PC isn't limited yet.** Find the login behind it with part 3. If you can't take it out there, end
   that one on GitHub (part 6). Then repeat A to E.

**What this check doesn't cover:** the signing repository and App Store Connect. The tries of condition 2 cover them, at step 7 of the
plan, through every path except SSH. Nor does it show that the token may change workflows and start runs: the first such change
shows that. The tries of condition 2 are also due after every new token, login, app or connector, and after every change of
your list.
Whether `gh` still shows the results of checks is `[NEEDS VERIFICATION]`: look with `gh pr checks` at the next pull request. If it
doesn't, read them on the other device. **Don't add rights for it without a decision.**

## Another owner: when the PC also works for other repositories

A token reaches one owner only [T]. So repositories of another owner, such as your personal account, change like this once
part 3 is done:

- Public ones can still be read. Sending to them fails.
- Private ones can't be reached at all.

If the PC should keep working there, add a second token. Do it at part 3, line 11:

1. Other device: make it as in part 2, but without the link. In **Settings**, **Developer settings**, **Personal access tokens**,
   **Fine-grained tokens**, click **Generate new token** [P].
2. **Resource owner:** that owner. **Only select repositories,** by name. The same permissions and 90 days. If the owner is your own
   account, choose **no account permissions at all:** one of them could add an SSH key [T].
3. PC: run `git config --global credential.https://github.com.useHttpPath true` [T].
   *Now `git` keeps one entry for each repository instead of one for all of GitHub* [L]. *So you enter the right token once for each
   repository, the first time that `git` needs it. Read the address in the window's question or in your command first.*
4. If you had already entered a token, remove the entry `git:https://github.com` as in part 3, line 9. Then go on at line 12.
   For `umbrapen`, which is public, the question comes at the check in part 4.
5. `gh` takes one token at a time. For the other owner, open a separate window and run line 20 with the address of a repository of
   that owner after `path=`.
6. In part 7, also check in each window that the **other** owner's private repository fails.

These tokens work only for repositories that the owner itself holds, not where you're an outside collaborator [T].

## When something breaks

| What you see | Do this |
|---|---|
| `git` or `gh` says that the login is wrong | Look at the token's page: is it past its end date, or deleted? An ended token can't be brought back [P]. Make a new one: "Renewal" |
| `gh` asks you to log in | The window has no `GH_TOKEN`. Run line 20 of part 3. Never `gh auth login` |
| Sending is refused, and the change touches `.github/workflows` | Look at the token's page: Workflows must be there with read and write. If the change belongs to the signing repository, it is meant to be refused: you send that one from the other device |
| "Not found" for a repository that exists | The token doesn't know it. Is it meant to? Only then check it against "Never on it" at the top, add it on the token's page, and repeat part 4 for it. Then look at the whole list: the signing repository isn't on it. Once that repository exists, also make the tries of condition 2 again |
| A commit shows as unverified | On the other device: **SSH and GPG keys**, **New SSH key**, type **signing**, and paste the **public** key, whose file ends in `.pub` [P]. The key itself is still on the PC, because you deleted no files |
| A deploy key stopped | Make a new one in that repository's **Deploy Keys**, **without** "Allow write access" [P] |
| Another program lost its access to the organisation | In **OAuth app policy**, click **Review** beside it, then **Grant access** [P], if you want that program there |
| You must undo the OAuth restriction | **OAuth app policy**, **Remove restrictions**, **Yes, remove application restrictions** [P]. The security summary then isn't met |
| You can't get in to GitHub | Use a recovery code from part 1, on the other device |
| You're stuck in part 3 or 4 and need the PC today | Delete the token and make a new one. If it still fails, wait and ask. **A broad login "just for now" undoes everything:** then part 3 and part 7 are due again |
| **The token may have been seen by someone** | Delete it at once on the other device. Then follow "How to revoke" in the [security summary](security-summary.md), row "The PC's token leaked" |

## Renewal, every 90 days

Do it a week early, so that the old token still works if something goes wrong.

1. Other device: part 2, lines 4 to 8. Add the date to the name. Keep the old token for now.
2. PC: close the agents, until A to D of part 7 have passed. Then part 3, lines 1 to 3 and 7 to 9, to remove the old entry.
3. PC: part 3, lines 12 to 14 with the new token, then line 20.
4. PC: part 4. Every line must work, for your whole list.
5. Other device: **Developer settings**, **Personal access tokens**, **Fine-grained tokens**. **Delete** the **old** one [P].
6. Look through the lists of part 6 again. Anything new that you didn't add yourself is a warning: end it and find out why.
7. Do part 7. Once the signing repository exists, also make the tries of condition 2. One of them, in a
   window with the new token: `gh api repos/Sour-Dev-Home/NAME --jq .full_name` must answer "Not Found". Compare NAME letter by letter
   with the signing repository's address on the other device. Right after it, the same line with `umbrapen-app` must work.
8. If there is a second owner's token, do the same for it.
