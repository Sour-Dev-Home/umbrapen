- URL: https://github.com/xtool-org/xtool/security/advisories/GHSA-fjh4-3q2j-6vh6 (read via `gh api repos/xtool-org/xtool/security-advisories`)
- Read: 2026-12-21
- Licence: quoted for review
- Commit: fix is 8c65edf ("storage: set file perms on DirectoryStorage (#522)") in xtool-org/xtool

Severity: medium. Published 2026-12-18. No CVE. Vulnerable: < 1.25.1, and >= 2.0.0-beta.1 < 2.0.0-beta.4.
Patched: 1.25.1, 2.0.0-beta.4.

> On Linux, xtool saved credentials under `~/.config/xtool/data/` without setting file permissions. If the user's home
> directory and `~/.config/` were world-accessible, and an attacker already had local code execution as another user
> on the machine, they may have had the ability to read xtool credentials.
>
> macOS is unaffected, as xtool uses the system Keychain for credentials there.

This was the only advisory returned for the repository on the date read.
