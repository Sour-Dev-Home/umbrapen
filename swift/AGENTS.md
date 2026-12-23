# The shared Swift core (Swift 6.3, language mode 6)

What the iPad app will build on. So far only the protocol's messages: `Sources/Umbrapen/Protocol`, with `Codec` as the way
in. The manifest is [`Package.swift`](../Package.swift) at the root (ADR 0006).

- **Check:** `bash scripts/check.sh swift` from the repository root: format, build, tests, in the pinned Docker image,
  without a network. It needs Docker to be running, and fetches the image (1.3 GB to download) the first time.
- **Not in CI yet,** so run the check before every hand-back.
- **Fix the format:** by hand the `docker run` line of `swift_in_container` in `scripts/check.sh`, without the two `:ro`
  of `Package.swift` and `swift`, and with
  `format --in-place --recursive --configuration swift/.swift-format Package.swift swift`.
- **No UIKit and no dependencies.** It builds on Linux and on Apple systems. Foundation only in the tests.
- **No bytes from the network may crash it:** no `!`, no `try!`, no `as!`, no index or arithmetic that such a byte could
  push out of range. Errors are typed values.
- **`Float.pi / 2` is not the protocol's limit:** Swift rounds `Float.pi` down. Take `Float(Double.pi / 2)`.
- **An API newer than the app's lowest iPadOS, 26 (ADR 0009), compiles on Linux without a warning.** Check its
  availability in Apple's documentation.
- **The target is [`spec-v0.md`](../docs/protocol/spec-v0.md)** §2, §3 and §7; the code rules are in
  [`code-design.md`](../docs/agents/code-design.md). The codec runs `valid.json` and `invalid.json` of
  `docs/protocol/vectors/`; `pictures.json` waits for mirroring.
