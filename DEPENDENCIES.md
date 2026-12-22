# Dependencies

One row per direct dependency and external tool: who owns it, the pinned version, why it's here and what it can touch.
A pull request that adds or removes one changes this file too. Packages they pull in are pinned with hashes in
`agent/tests/Core.Tests/packages.lock.json` and its siblings.

## Shipped in the product

| Dependency | Owner | Pin | Why | What it can touch |
|---|---|---|---|---|
| `NSec.Cryptography` (MIT) | Klaus Hartke (ektrah) | 26.4.0, `agent/Directory.Packages.props` | X25519 and ChaCha20-Poly1305 for the encrypted session (ADR 0011). It brings the native `libsodium` package, 1.0.22, which on Windows needs the Visual C++ Redistributable (NSec's `docs/install.md`): the installer must check for it | Every key and message, inside the agent's process |

## Build and test

| Dependency | Owner | Pin | Why | What it can touch |
|---|---|---|---|---|
| .NET SDK | Microsoft | 10.0.405, `agent/global.json`, no roll-forward | Builds and tests the agent | The build |
| `xunit.v3.mtp-v2` (Apache-2.0, from the package's own `.nuspec`) | xunit.net | 4.0.4, `agent/Directory.Packages.props` | Test framework, with the .NET 10 test runner | Test projects only |
| `actions/checkout` | GitHub | v7.0.1 by commit, `.github/workflows/` | Fetches the code in CI | A read-only token |
| `actions/setup-dotnet` | GitHub | v6.1.0 by commit, `.github/workflows/agent.yml` | Installs the pinned SDK in CI | The CI machine |
| gitleaks | gitleaks | 8.30.1 by checksum, `.github/workflows/guards.yml` | Finds committed secrets | Reads the repository |
| pre-commit | pre-commit | Installed by each person, not pinned | Runs the local hooks | Runs this repository's own scripts |

## Development of the iPad app

xtool, usbipd-win, the Xcode archive and the anisette server, with their pins and conditions, are in
[`docs/security-summary.md`](docs/security-summary.md).
