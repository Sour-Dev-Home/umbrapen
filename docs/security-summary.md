# Security summary of the development toolchain (Phase 0, 2026-12-21)

Before any code was written, the toolchain for building the iPad app on Windows was audited read-only:
- [xtool](https://github.com/xtool-org/xtool) at tag `1.26.0` (`6aa880a5d767e75980f0cb7e12d02625f45809f5`);
- its Swift dependencies;
- the anisette server it talks to;
- Apple's Xcode archive;
- [usbipd-win](https://github.com/dorssel/usbipd-win) `v5.3.0`.

The full audit, with file and line evidence at pinned commits, is kept in the project's private repository. This page
is the public summary.

**Verdict: go with conditions.** xtool's own code is careful where it counts:
- SRP-6a login;
- no stored password;
- tight file permissions on its credential files;
- no telemetry found (checked against a control search).

The risks sit around it, and each has a mitigation:

| Area | Finding | Mitigation |
|---|---|---|
| Release binaries | Tags aren't signed, the AppImage has no attestation, and the release build isn't reproducible | Build from source at a pinned commit, using only the versions in the resolved file |
| Credentials at rest | The token and signing key are plaintext files, readable only by the owner (0600 in a 0700 folder) | A dedicated single-user WSL distro; log out and delete when done |
| Anisette | By default a third-party server receives a per-install ID, Apple's provisioning data and the user's IP (not the Apple ID, password or token) | Self-host the anisette server on `127.0.0.1` (one exception: condition 3) |
| Xcode archive | The archive isn't signature-checked during extraction, and the SDK tarballs aren't hashed | Download from Apple only; check recorded digests; extract as non-root in a throwaway distro |
| usbipd-win | The installer opens TCP 3240 to the local subnet; bound devices can be attached without authentication | Verify the installer; narrow the firewall rule; bind only during a session |
| Danger switches | Environment variables can turn off TLS checks or log traffic; a `--password` flag exists | Never set them; never pass the flag |

## Conditions (binding for this project)
1. A separate Apple ID for development, never the main one.
2. xtool built from source at the pinned tag, in a dedicated WSL distro, with
   `--only-use-versions-from-resolved-file`.
3. Anisette self-hosted on localhost. **One exception, accepted by the maintainer on 2026-12-22:** the first sign-in
   experiment may use the public server `mac-ani.jkcoxson.com`, and no other. Users report that Apple refuses the
   `anisette-v3-server` software that we would self-host, on public servers too
   ([issue 61](https://github.com/Dadoum/anisette-v3-server/issues/61)) `[NEEDS VERIFICATION]`. A helper on localhost
   replaces the Mac name that this server reports with a made-up one. The exception holds only for the separate account, for
   at most two sign-in attempts, failed ones included, and for the procedure that passed the security review on 2026-12-22.
   It ends with that experiment; installing an app or any later use needs a new decision. The server, and Cloudflare in
   front of it, can see what the Anisette row above names. What they log is unknown. Apple may lock the account, perhaps
   for good.
4. usbipd-win locked down: installer verified, firewall rule narrowed, devices bound only per session.
5. Inputs verified: the Xcode archive from Apple only, and the SDK tarballs checked against the recorded digests.
6. Anything released is built on a GitHub macOS runner or a Mac, never with xtool.
7. Never set xtool's TLS-off, proxy or traffic-log variables; never pass a password on the command line.

## Evidence
Every xtool finding points to source files in the audited commit `6aa880a5` of
[xtool-org/xtool](https://github.com/xtool-org/xtool/tree/6aa880a5d767e75980f0cb7e12d02625f45809f5):
- the unsigned tags: `git tag -v 1.26.0` reports no signature;
- credential storage: `KeyValueStorage.swift`, `AuthToken.swift`, `Keypair.swift`;
- the anisette default: `OmnisetteADIProvider.swift`;
- the danger switches: `AsyncHTTPClient+HTTP.swift`, `LoggingMiddleware.swift`, `AuthCommand.swift`.

The Xcode-archive and usbipd-win rows are backed by the excerpts in [`raw-sources/`](raw-sources/).

xtool's published advisory [GHSA-fjh4-3q2j-6vh6](https://github.com/xtool-org/xtool/security/advisories/GHSA-fjh4-3q2j-6vh6)
(credential file permissions) is fixed in the audited version.
