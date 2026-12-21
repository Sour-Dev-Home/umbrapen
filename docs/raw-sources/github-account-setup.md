- URL: https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/managing-your-personal-access-tokens ;
  https://docs.github.com/en/authentication/managing-commit-signature-verification/telling-git-about-your-signing-key ;
  https://docs.github.com/en/authentication/managing-commit-signature-verification/displaying-verification-statuses-for-all-of-your-commits ;
  https://docs.github.com/en/authentication/authenticating-with-a-passkey/managing-your-passkeys ;
  https://docs.github.com/en/code-security/secret-scanning/introduction/about-secret-scanning ;
  https://docs.github.com/en/rest/repos/repos ;
  https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/enabling-features-for-your-repository/managing-github-actions-settings-for-a-repository
- Read: 2026-12-21 (through a fetch agent; short quotes)
- Licence: GitHub Docs, CC-BY-4.0; quoted for review
- Commit: n/a

Fine-grained tokens: Settings > Developer settings > Personal access tokens > Fine-grained tokens > Generate new token.
"The token will only be able to access resources owned by the selected resource owner." Repository access: "Only
select repositories". "choose the minimal repository access that meets your needs." If an org requires approval the
token is pending until an org admin reviews it; org owners are auto-approved. Permissions: Contents, Pull requests,
Issues, Actions (read/write); Workflows (write); Metadata (read). "Infinite lifetimes are allowed but may be blocked by
a maximum lifetime policy"; prefill `expires_in` 1–366 days, default 30.

SSH signing: `git config --global gpg.format ssh`; `git config --global user.signingkey /PATH/TO/.SSH/KEY.PUB`.
"SSH signature verification is available in Git 2.34 or later." `commit.gpgsign true` is shown in the GPG section.
Vigilant mode: Settings > SSH and GPG keys > "Flag unsigned commits as unverified"; enable it only if you sign all
commits.

Passkeys: Settings > Password and authentication > Passkeys > "Add a passkey". Eligible security keys can be upgraded
("Upgrade to passkey").

Secret scanning: public repos: "Secret scanning runs automatically for free." Org-owned private repos: "Available with
GitHub Secret Protection enabled on GitHub Team or GitHub Enterprise Cloud." User-owned private repos: only on
Enterprise Cloud with Managed Users or Enterprise Server. REST: PATCH /repos/{owner}/{repo} with
`security_and_analysis` (`secret_scanning`, `secret_scanning_push_protection` status enabled/disabled); needs admin.
From a summary of the page, not verbatim: PUT .../private-vulnerability-reporting, PUT .../vulnerability-alerts, PUT
.../automated-security-fixes. Re-check before use.

Actions: Settings > Actions > General > Actions permissions > "Require actions to be pinned to a full-length commit
SHA"; when enabled "all actions must be pinned to a full-length commit SHA to be used", including GitHub-authored ones.
