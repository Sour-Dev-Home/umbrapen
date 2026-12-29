# Credits

## Code and files borrowed

Source: [Sour-Dev-Home/metaphor-accessibility](https://github.com/Sour-Dev-Home/metaphor-accessibility), GPL-3.0.
Adapted from `main` on 2026-12-21; the files were confirmed present at commit
`a3023e112095f93fe4b572f4d4d3b9994ebe34fb` that day.

| What | From | Licence | Where it's used |
|---|---|---|---|
| Security-review agent definition, adapted | The maintainer's metaphor-accessibility project, `.claude/agents/security-reviewer.md` | GPL-3.0 | `.claude/agents/security-reviewer.md` (stays GPL-3.0; [`LICENSES/GPL-3.0.txt`](LICENSES/GPL-3.0.txt)) |
| Implementing-agent steps, adapted text | The maintainer's metaphor-accessibility project, `docs/agents/brief.md` and `docs/agents/workflow.md` | GPL-3.0 | `docs/agents/brief.md` (stays GPL-3.0) |
| Hook that refuses sleep loops on log files | The maintainer's metaphor-accessibility project, `.claude/hooks/refuse-log-polling.sh` | GPL-3.0 | `.claude/hooks/refuse-log-polling.sh` (stays GPL-3.0) |
| Test vector for the Noise handshake, one entry copied unchanged | [cacophony](https://github.com/haskell-cryptography/cacophony), `vectors/cacophony.txt` at `8ee9d41e34a1a596cfa3ab12aa4069ff87dc1247` | Unlicense | `docs/protocol/vectors/noise/cacophony-nnpsk0.json` |
| The two X25519 public keys of order 8, 64 bytes copied | [libsodium](https://github.com/jedisct1/libsodium), `src/libsodium/crypto_scalarmult/curve25519/ref10/x25519_ref10.c:31-38` at `9511c982fb1d046470a8b42aa36556cdb7da15de`, © 2013-2024 Frank Denis | ISC | `swift/Tests/UmbrapenTests/HandshakeTests.swift` (tests only) |
| SplitMix64, a random number generator, rewritten in Swift | Sebastiano Vigna, [`splitmix.c`](https://prng.di.unimi.it/splitmix.c) (2015), read 2026-12-23. The page names no commit; the file's SHA-256 was `920282fcf60da413d5d823b4049b4962db16816de59d5cc63507d816f2938742` | Public domain dedication, in the file | `swift/Tests/UmbrapenTests/RandomMessages.swift` (tests only) |
| Gabarito Bold, the font of the headlines, copied unchanged | [Gabarito](https://github.com/naipefoundry/gabarito), © 2023 The Gabarito Project Authors. The copy names no commit; the file's SHA-256 is `687aa53b3b730b60355c47609f01a1bdb632615f01ca83ebfc81d6b06d765e3a` | OFL-1.1, [`Gabarito-OFL.txt`](agent/src/App/Fonts/Gabarito-OFL.txt) | `agent/src/App/Fonts/`, inside the Windows program, with the licence beside it (stays OFL-1.1). Packed as WOFF2 for the website, glyphs unchanged: `site/src/fonts/gabarito-bold.woff2`, online with [`gabarito-OFL.txt`](site/public/gabarito-OFL.txt) |

## Shipped inside the Windows release

The self-contained release holds files of .NET, `VCRUNTIME140.dll`, libsodium, NSec and QRCoder, unchanged. Its folder
`notices` brings their licences; [`overview.txt`](agent/src/App/Notices/overview.txt) says which is whose.
[`DEPENDENCIES.md`](DEPENDENCIES.md) has the versions.

## Ideas borrowed (no code copied)

| Idea | From | Where it's used |
|---|---|---|
| The order of harness steps (guards, CI, agents, lessons) | The maintainer's metaphor-accessibility project and private starter-kit notes, summarised in new words | `docs/harness-plan.md` |
| A commit guard for personal information with a private pattern list | The maintainer's gpu-fleet project (`scripts/check_private.py`) | `scripts/guards/check_private.py`, rewritten to fail closed with the list outside the repository |
| How to fuzz .NET code with libFuzzer: instrument copies of the assemblies, then let the driver run the program | [SharpFuzz](https://github.com/Metalnem/sharpfuzz), MIT, `docs/libFuzzer.md` and `scripts/fuzz-libfuzzer.ps1` at `7dde242459c5459cb988fb8ace4397a9485d720f`. Both it and [libfuzzer-dotnet](https://github.com/Metalnem/libfuzzer-dotnet) are used as tools (`DEPENDENCIES.md`) | `agent/tests/Fuzz/Dockerfile`, `agent/tests/Fuzz/run.sh` |
| A smooth line through points that never falls: the harmonic mean for its slopes, and the limit within which a cubic never falls | F. N. Fritsch and J. Butland, "A method for constructing local monotone piecewise cubic interpolants" (1984), after F. N. Fritsch and R. E. Carlson, "Monotone piecewise cubic interpolation" (1980). Titles and years from memory `[NEEDS VERIFICATION]`; that the line never falls is tested | `UmbrapenApp/Logic/RisingLine.swift` in the iPad app (its own, private repository); in this repository `agent/src/Core/Pen/CurvePoints.cs` until 2026-12-28 |
| Sending only the changed rectangles of a screen, each as a JPEG of its own, with room for a palette | The Tight encoding of VNC, described in [rfbproto](https://github.com/rfbproto/rfbproto), `rfbproto.rst` at `3e750973cfce804d2885e6c44127dc5727f1a211` (no licence named; nothing copied) | `docs/adr/0023-pictures-in-tiles.md`, `docs/protocol/spec-v0.md` ("Tiles") and its codecs (not used yet) |
| Independent tiles of 64 or 128 pixels that need no earlier picture | Astropad's public page on [LIQUID](https://astropad.com/liquid-technology), read 2026-12-26 (closed product; nothing copied) | The same two |
| Empty packets at a steady beat, against guessing what is typed | [OpenSSH 9.5](https://www.openssh.com/txt/release-9.5), release notes; the danger after D. X. Song, D. Wagner and X. Tian, "Timing Analysis of Keystrokes and Timing Attacks on SSH" (2001) | `docs/adr/0023-pictures-in-tiles.md`, as the third way, not recommended |

## Third-party documentation quoted
`docs/raw-sources/` holds short excerpts of third-party documentation. Each file names its source URL, the date it was
read and its licence. They're quoted for review and commentary and stay under their owners' terms.
