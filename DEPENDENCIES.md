# Dependencies

One row per direct dependency and external tool: who owns it, the pinned version, why it's here and what it can touch.
A pull request that adds or removes one changes this file too. Packages they pull in are pinned with hashes in
`agent/tests/Core.Tests/packages.lock.json` and its siblings, and in `web/pnpm-lock.yaml` and `site/pnpm-lock.yaml`; Swift's by commit in
`Package.resolved`.

## Shipped in the product

Once a week, `python scripts/dev/look_for_fixes.py` looks for fixes of .NET, NSec, libsodium and QRCoder
([when a fix comes out](docs/when-a-fix-comes-out.md)).

**libsodium stays at 1.0.22 until a newer NSec brings another** (looked at on 2026-12-30, for 1.0.23).

- NSec 26.4.0, the newest, doesn't work with it. Its package asks for `[1.0.22, 1.0.23)`, and at its first use it throws
  unless libsodium calls itself 26.4 (ektrah/nsec at `02c51bb`: `src/Cryptography/Sodium.cs:27`,
  `src/Interop/Interop.Version.cs:9`). 1.0.23 calls itself 26.5 (jedisct1/libsodium at `b31e160`:
  `builds/msvc/version.h:9`). So don't force it with a package reference of our own.
- Its `ChangeLog` (same commit) names no security fix. For X25519 and ChaCha20 it names only more speed. Two commits that
  it doesn't name touch them too: `95a9160`, against branches on RISC-V and 32-bit PowerPC, and `10e35f9`, which refuses
  messages over 256 GiB. Neither reaches an x64 PC with our short messages.

| Dependency | Owner | Pin | Why | What it can touch |
|---|---|---|---|---|
| `NSec.Cryptography` (MIT) | Klaus Hartke (ektrah) | 26.4.0, `agent/Directory.Packages.props` | X25519 and ChaCha20-Poly1305 for the encrypted session (ADR 0011). It brings the native `libsodium` package, 1.0.22, which on Windows needs `VCRUNTIME140.dll` of the Visual C++ Redistributable (NSec's `docs/install.md`). The self-contained release brings that file, the row below | Every key and message, inside the agent's process |
| `QRCoder` (MIT) | Shane32/QRCoder | 1.10.0, `agent/Directory.Packages.props` | Turns the pairing link into a QR code; the app draws it itself | The pairing secret, inside the agent's process |
| ASP.NET Core shared framework (`Microsoft.AspNetCore.App`, MIT) | Microsoft (.NET) | The installed .NET 10 runtime; `agent/global.json` pins the SDK. A `FrameworkReference`, not a package | Kestrel and WebSockets for the listener (`agent/src/Network`). A development build needs this runtime on the PC; the self-contained release brings it | Every packet from the network, inside the agent's process |
| .NET inside the self-contained release: `Microsoft.NETCore.App.Runtime.win-x64`, `Microsoft.WindowsDesktop.App.Runtime.win-x64`, `Microsoft.AspNetCore.App.Runtime.win-x64` (the packages say MIT; .NET's own page names other terms for some files) | Microsoft (.NET) | 10.0.16, `agent/src/App/SelfContained.props`, hashes in `agent/src/App/runtime-packs.lock.json`, names of the files in `agent/src/App/release-files.txt` | People need no .NET on their PC. A fix of .NET reaches them only with a new release of ours | Everything the agent does |
| `vcruntime140.dll`, a copy of `vcruntime140_cor3.dll` from the package `Microsoft.WindowsDesktop.App.Runtime.win-x64` ([source](docs/raw-sources/dotnet-vcruntime-and-self-contained.md)) | Microsoft | With .NET, the row above | `libsodium` needs it, and a clean PC can lack it | Inside the agent's process, under `libsodium` |
| `System.Security.Cryptography.ProtectedData` (MIT) | Microsoft (.NET) | 10.0.16, `agent/Directory.Packages.props` | Windows' per-user protection (DPAPI) for the keys of paired devices (ADR 0011) | Those keys, inside the agent's process |
| Gabarito Bold, a font (OFL-1.1) | The Gabarito Project Authors (naipefoundry) | The file itself, `agent/src/App/Fonts/Gabarito-Bold.ttf`; its hash is in [`CREDITS.md`](CREDITS.md) | The headlines in the Windows program's window | Windows' font code reads it, inside the agent's process |
| CryptoKit (part of iPadOS) | Apple | The system's own, from iPadOS 26 (`Package.swift`) | X25519, ChaCha20-Poly1305, HMAC and HKDF for the app's encrypted session (ADR 0011). The app doesn't exist yet | Every key and message, inside the app |

## Build and test

| Dependency | Owner | Pin | Why | What it can touch |
|---|---|---|---|---|
| .NET SDK | Microsoft | 10.0.405, `agent/global.json`, no roll-forward | Builds and tests the agent | The build |
| `makeappx.exe` of the Windows SDK (Microsoft's own terms) | Microsoft | 10.0.26100.0, by the name of the SDK's folder only, `agent/packaging/release/make_package.py`; taken from the installed SDK, never downloaded. Refused without Microsoft's valid signature, which doesn't prove the version | Packs the finished release as an `.msix`, in `scripts/check.sh package` | The package. `scripts/guards/check_package.py` compares every file in it with the release |
| `signtool.exe` of the same SDK, with the five libraries that its `.manifest` files name (Microsoft's own terms) | Microsoft | As above, `agent/packaging/sandbox/kit.py`. Each one is refused without Microsoft's valid signature | Copied for the test in Windows Sandbox only, where it signs a copy of the test package with a key that is made there. The kit never runs it on the PC | Only the Sandbox. Nothing that people get |
| `createdump.exe` of .NET (MIT) | Microsoft | 10.0.16, from the pinned runtime pack, compared with its hash, `agent/packaging/sandbox/kit.py` | The control of the same test: it shows that the forced crash writes a memory dump where that file is there | Only the Sandbox. The release leaves it out (ADR 0020) |
| `xunit.v3.mtp-v2` (Apache-2.0, from the package's own `.nuspec`) | xunit.net | 4.0.4, `agent/Directory.Packages.props` | Test framework, with the .NET 10 test runner | Test projects only |
| `SharpFuzz` (MIT) | Nemanja Mijailovic (Metalnem) | 2.3.0, `agent/Directory.Packages.props` ([source](docs/raw-sources/sharpfuzz-and-libfuzzer-dotnet.md)) | Counts which code the fuzzer's inputs reach (ADR 0011, condition 3). It brings `SharpFuzz.Common` and `dnlib` (MIT) | Copies of our code in the fuzzer's container. It is never restored on the PC |
| `libfuzzer-dotnet` (MIT) | Nemanja Mijailovic (Metalnem) | By commit, `agent/tests/Fuzz/Dockerfile` | Connects SharpFuzz to libFuzzer. Built from source with the clang of the `swift` image below | The fuzzer's container: no network, one folder to write to |
| `mcr.microsoft.com/dotnet/sdk` Docker image, tag `10.0.405-noble` (.NET is MIT; Ubuntu 24.04 packages under their own licences) | Microsoft | By digest, `agent/tests/Fuzz/Dockerfile` and `scripts/dev/attack-test.sh` | Builds and runs the fuzzer; runs the attack test, which never downloads it | As above. While the image is built, the network too |
| Node.js | OpenJS Foundation | Installed by each person, not pinned; the ranges in `web/package.json` and `site/package.json` | Runs the web page's and the website's tools, and the website's tests | The build |
| pnpm (MIT) | pnpm | 12.30.1, `web/package.json` and `site/package.json` (`packageManager`), hashes in the `pnpm-lock.yaml` beside each | Installs their packages from the lockfile, with scripts off | The network and the build |
| `@noble/curves` (MIT) | paulmillr | 2.5.1, `web/package.json` | X25519 for the Safari page's handshake (ADR 0011). It brings `@noble/hashes` | Keys inside the page, which is never released |
| `@noble/ciphers` (MIT) | paulmillr | 2.5.0, `web/package.json` | ChaCha20-Poly1305 for the Safari page's session (ADR 0011) | Every key and message inside the page |
| `@noble/hashes` (MIT) | paulmillr | 2.5.1, `web/package.json` | SHA-256 and HKDF for the handshake (ADR 0011) | Keys inside the page |
| `typescript` (Apache-2.0) | Microsoft | 7.1.2, `web/package.json` and `site/package.json` | Type check | Development only |
| `vite` (MIT) | vitejs | 8.4.4, `web/package.json` | Bundles the page and serves it on localhost | Development only; a local server |
| `vitest` (MIT) | vitest-dev | 5.1.2, `web/package.json` | Tests the page's code | Development only |
| `astro` (MIT) | withastro | 7.5.3, `site/package.json` | Builds the website (ADR 0021). It brings most of the 185 other packages in `site/pnpm-lock.yaml` that are installed here, all under MIT, Apache-2.0, ISC, BSD, BlueOak-1.0.0, CC0-1.0 or MPL-2.0 (`lightningcss`). `site/pnpm-workspace.yaml` leaves `sharp` out and raises `css-select` and `css-what` | Everything on the website, while it is built. Its reports to its makers are off (`site/build.ts`) |
| `wrangler` (MIT or Apache-2.0) | Cloudflare | 4.176.0, `site/publish/package.json` (on 2026-12-26 the newest that is a week old) | Puts the built website online, only in `.github/workflows/website-release.yml` (ADR 0021). It brings 75 other packages in `site/publish/pnpm-lock.yaml`, under MIT, Apache-2.0, BSD or CC0-1.0, and `sharp` is left out | **There, the key to the website's Worker,** and so do the packages that it brings. Its reports to its makers are off (the workflow and `site/publish/wrangler.jsonc`) |
| `@types/node` (MIT) | DefinitelyTyped | 24.19.5, `site/package.json` | Node's types, for the website's build and tests | Development only |
| `actions/checkout` | GitHub | v7.0.1 by commit, `.github/workflows/` | Fetches the code in CI | A read-only token |
| `actions/setup-dotnet` | GitHub | v6.1.0 by commit, `.github/workflows/agent.yml` | Installs the pinned SDK in CI | The CI machine |
| `actions/setup-node` | GitHub | v7.2.0 by commit, `.github/workflows/web.yml` and `website-release.yml` | Installs Node.js 24 in CI, whose Corepack fetches the pnpm named above | The CI machine. In `website-release.yml` the job that later gets the key to the website's Worker |
| `actions/upload-artifact`, `actions/download-artifact` | GitHub | v7.0.2 and v8.0.2 by commit, `.github/workflows/website-release.yml` | Hand the built website from the job that builds to the one that publishes. Its SHA-256 is compared afterwards | The same job, before the key is used |
| `swift` Docker image, tag `6.3.3-noble` (Apache-2.0; Swift itself with a Runtime Library Exception; Ubuntu 24.04 packages under their own licences) | Swift project (swiftlang/swift-docker), a Docker Official Image | By digest, `scripts/check.sh` ([source](docs/raw-sources/swift-docker-image.md)) | Swift 6.3.3 and `swift format`, to build and test the Swift core. Xcode 26.6 also has Swift 6.3. Its clang builds the fuzzer's driver | Reads `Package.swift`, `Package.resolved`, `swift/` and `docs/protocol/vectors`; writes only `.build/`. No network and no extra rights. Its git alone gets a network, to clone the two packages below into an empty folder |
| `swift-crypto` (Apache-2.0; it holds a copy of BoringSSL) | Apple | 5.4.0, `Package.swift`; by commit in `Package.resolved` ([source](docs/raw-sources/swift-crypto-5.4.0-and-cryptokit.md)) | CryptoKit's API on Linux, where the Swift core is built and tested. `Package.swift` asks for it on Linux only, so none of it is in the app | Keys in tests. Its manifest runs, without a network on this PC |
| `swift-asn1` (Apache-2.0) | Apple | 1.8.1, by commit in `Package.resolved` | swift-crypto names it for a product that isn't used, so it is fetched but not built | Its manifest runs, without a network on this PC |
| `python` Docker image, tag `3.12-slim` of 2026-12-19 (Python 3.12.16 is PSF-2.0; Debian 13 packages under their own licences) | Python project (docker-library/python), a Docker Official Image | By digest, `scripts/dev/bad-wifi/Dockerfile` | Runs the measurement of TCP and UDP for the pen, by hand only | Two containers on a network of their own, with the right to change it (`NET_ADMIN`) and no folder of the PC. While the image is built, the network too |
| `iproute2` (GPL-2.0) | iproute2 project, packaged by Debian | 6.15.0-1, from snapshot.debian.org's copy of 2026-12-18, signature checked by apt, `scripts/dev/bad-wifi/Dockerfile` | `tc` delays and loses packets, `ss` shows TCP's state | As above |
| Docker | Docker | Installed by each person, not pinned | Runs these images | The PC |
| gitleaks | gitleaks | 8.30.1 by checksum, `.github/workflows/guards.yml` | Finds committed secrets | Reads the repository |
| pre-commit | pre-commit | Installed by each person, not pinned | Runs the local hooks | Runs this repository's own scripts |

## Development of the iPad app

Nothing more is used yet. Xcode on GitHub's runner and TestFlight come with the steps of
[`docs/native-app-plan.md`](docs/native-app-plan.md), and each step adds its rows here. xtool, usbipd-win, the Xcode archive
and the anisette server were dropped on 2026-12-23; their audit is in
[`docs/security-summary.md`](docs/security-summary.md), part 2.
