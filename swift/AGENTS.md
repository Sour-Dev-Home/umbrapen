# The shared Swift core (Swift 6.3, language mode 6)

What the iPad app will build on. So far the protocol's messages, `Sources/Umbrapen/Protocol`, with `Codec` as the way in;
and the client's session, `Sources/Umbrapen/Session`, with `PairingCode` and `ClientSession` as the way in. Its handshake and
encrypted channel, `Handshake` and `SecureChannel`, stay internal. What the hand does, `Sources/Umbrapen/Input`, has
`DrawingInput` as the way in. The manifest is [`Package.swift`](../Package.swift) at the root
(ADR 0006).

- **Check:** `bash scripts/check.sh swift` from the repository root: format, build, tests, in the pinned Docker image,
  without a network. It needs Docker to be running, and fetches the image (1.3 GB to download) the first time.
- **Then the core meets the real agent:** `SwiftCoreTests` in `agent/tests/Network.Tests/SwiftCore` starts
  `Tests/CoreClient` in a container without a network that can change nothing, and carries its datagrams to the agent's
  listener on the loopback address. For that the stage also restores, builds and runs the agent's C# tests on this PC, outside
  any container and with its network. It needs the .NET SDK. `CoreClient` uses the public API alone. It can stand in for an
  iPad, so no product names it.
- **Not in CI yet,** so run the check before every hand-back.
- **Fix the format:** by hand the `docker run` line of `swift_in_container` in `scripts/check.sh`, without the two `:ro`
  of `Package.swift` and `swift`, and with
  `format --in-place --recursive --configuration swift/.swift-format Package.swift swift`.
- **No UIKit, and one dependency:** swift-crypto, on Linux only. It builds on Linux and on Apple systems. Foundation only in
  the tests.
- **No bytes from the network may crash it:** no `!`, no `try!`, no `as!`, no index or arithmetic that such a byte could
  push out of range. Errors are typed values.
- **`Float.pi / 2` is not the protocol's limit:** Swift rounds `Float.pi` down. Take `Float(Double.pi / 2)`.
- **An API newer than the app's lowest iPadOS, 26 (ADR 0009), compiles on Linux without a warning.** Check its
  availability in Apple's documentation.
- **The target is [`spec-v0.md`](../docs/protocol/spec-v0.md)** §2, §3, §5 and §7; the code rules are in
  [`code-design.md`](../docs/agents/code-design.md). The codec runs `valid.json` and `invalid.json` of
  `docs/protocol/vectors/`, `PairingCode` runs `pairing-codes.json`, the handshake and channel
  `noise/cacophony-nnpsk0.json` and `noise/session.json`; `pictures.json` and `noise/mirroring.json` wait for mirroring,
  the `start` and `wanted` of `views.json` for the gestures.

## The pen, the fingers and the bar

- **The page has the same rules,** in `web/src/frame/frameBuilder.ts`, `web/src/input/taps.ts`, `web/src/page/barRules.ts`
  and, for which press counts, `web/src/input/listen.ts` and `web/src/page/main.ts`. A change to the first three begins in
  `docs/protocol/vectors/input/`, which both run. The last two need the page's DOM, so `DrawingInputTests` follows
  `web/tests/main.test.ts` by hand.
- **Subtract two times only with `microseconds(from:to:)`:** they are unsigned, and events come late and out of order.
- **The parts are structs that send nothing.** `DrawingInput` sends after their call is done, because a transport can close
  inside a send, and the status that follows comes back into `DrawingInput`.
- **`[NEEDS VERIFICATION: on an iPad, or in Apple's documentation]`,** because no saved source says it
  ([what is saved](../docs/raw-sources/apple-uikit-pencil-input.md)):
  - that a `UITouch` stays the same object from its beginning to its end, which the app's `id` rests on, and that its events all
    go to the view it began on;
  - whether `coalescedTouches(for:)` holds the main touch too. The app must pass each touch once;
  - the `phase` of each coalesced touch. Two that "began" in one batch would send down, cancel, down, so **the app gives
    `.down` to the first one of a batch only,** and `.move` to a later one that "began" too;
  - whether a Pencil held still sends anything. The core repeats its last sample either way, for 10 s;
  - what `force` and `maximumPossibleForce` are for a Pencil, and the range of `azimuthAngle(in:)`;
  - whether a point on the iPad is as long as one of Safari's CSS px, in which the 24 of a tap were tried;
  - how a hover ends when the Pencil touches. It has an `id` of its own, and is ignored while the tip is down.

## Cryptography

- **Only `Session/Noise/ProtectedKey.swift` imports the crypto library** (ADR 0007): CryptoKit on Apple systems, swift-crypto
  on Linux. `scripts/guards/check_crypto_import.py` lists the modules each file may import, and reads comments too: one
  that says "import" before another word fails.
- **A value that holds a secret is a `ProtectedKey` or takes `HiddenContent`,** so that no text form or dump shows it.
- **What the session holds in memory:** the code's secret until the pairing ends, for about 2 minutes plus the wait for the
  answer on the PC; the device key, or both while two pairings are stored, from `connect()` or its arrival until `stop()`, a
  removal or a new pairing. All are `ProtectedKey`s. The text of a code and what `PairingStorage` hands over belong to the
  app; the session keeps what it loads, as `SecretKey`s, only during the call.
- **The app can't pass its own random numbers:** a repeated ephemeral key would break the encryption.
- **`Handshake` and `SecureChannel` are classes** because a copy would use a counter again with the same key.
- **What is cleared from memory:** the storage of a `SymmetricKey`, when its last holder is gone
  ([source](../docs/raw-sources/swift-crypto-5.4.0-and-cryptokit.md)). `SecureChannel.close()` and an accepted reply drop
  them, **but that doesn't remove every trace.** Not cleared, because Swift can't promise it for an array, or for a plain
  value and the copies that the compiler makes:
  - `extracted` in `ProtectedKey.derive`, the pseudorandom key of HKDF, a `HashedAuthenticationCode`. The one of
    `SymmetricState.split()` alone gives the keys of both directions;
  - the library's HMAC state, two hash states that hold the chaining key or that pseudorandom key in mixed form
    (swift-crypto 5.4.0, `Sources/Crypto/Message Authentication Codes/HMAC/HMAC.swift`). CryptoKit's isn't known;
  - in swift-crypto 5.4.0, each 32-byte output of `HKDF.expand`, so a chaining or direction key itself (`HKDF.swift`), and
    the raw copy of the direction's key that every `seal` and `open` makes (`ChaChaPoly_boring.swift`, `AEADContext`).
    CryptoKit's aren't known;
  - `SecretKey.bytes`, so the device's key, in every copy, and the bytes of a pairing code while it is read;
  - an opened message, and the `PairingKey` or `MirrorOffer` decoded from it;
  - the buffer given to `Codec.encode`, after success. The channel doesn't own it. The client sends no message that
    holds a key; whoever encodes one overwrites the buffer.

## The packages, and what runs with a network

`check.sh` does it in two containers, and `scripts/tests/test_check.py` holds the flags of both.

1. **With a network: git, and nothing else.** It clones the two packages of `Package.resolved` at their tags and refuses a tag
   that isn't at the pinned commit. `scripts/guards/swift_pins.py` first refuses anything but Apple's packages on GitHub.
   The container gets one empty folder in `.build/` and no file of this repository. It is skipped while
   `.build/packages/` holds a folder named after these pins.
2. **Without a network: Swift.** SwiftPM runs package manifests, ours and theirs, and a manifest is a program. So they, the
   build and the tests run here, and git gives SwiftPM the clones in place of GitHub. They can't change the clones, which
   are mounted read-only; they can change the rest of `.build/`, SwiftPM's own copies included. So **delete `.build/` after a
   pin that turned out to be bad.**

**The clone with a network is acceptable** because it reads from two fixed addresses, has nothing to give away, and runs no
code it fetched. **Not covered:** Xcode, or `swift build` by hand, fetches and runs the manifests with a network.

**To change a version:** put it in `Package.swift`, and its tag and commit in `Package.resolved` by hand. Look at the
package's advisories and at the packages it names first. The build fails when the two files don't fit.
