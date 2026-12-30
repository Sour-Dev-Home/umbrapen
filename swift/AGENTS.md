# The shared Swift core (Swift 6.3, language mode 6)

What the iPad app will build on. So far the protocol's messages, `Sources/Umbrapen/Protocol`, with `Codec` as the way in;
and the client's session, `Sources/Umbrapen/Session`, with `PairingCode` and `ClientSession` as the way in. Its handshake and
encrypted channel, `Handshake` and `SecureChannel`, stay internal. What the hand does, `Sources/Umbrapen/Input`, has
`DrawingInput` as the way in. The picture connection of mirroring, `Sources/Umbrapen/Mirroring`, has `PictureReader` as the way
in, and `MirrorStops` for the Stop button. The manifest is [`Package.swift`](../Package.swift) at the root
(ADR 0006).

- **Check:** `bash scripts/check.sh swift` from the repository root: format, build, tests, in the pinned Docker image,
  without a network. It needs Docker to be running, and fetches the image (1.3 GB to download) the first time.
- **Then the core meets the real agent:** `SwiftCoreTests` in `agent/tests/Network.Tests/SwiftCore` starts
  `Tests/CoreClient` in a container without a network that can change nothing, and carries its datagrams to the agent's
  listener on the loopback address. For that the stage also restores, builds and runs the agent's C# tests on this PC, outside
  any container and with its network. It needs the .NET SDK. `CoreClient` uses the public API alone, but for `AllowedAddresses.all`, which lets it
  use the loopback address. It can stand in for an iPad, so no product names it.
- **CI runs the tests on macOS alone** (`.github/workflows/swift.yml`), with CryptoKit as on the iPad. The format, the Linux build
  and the meeting with the agent aren't in CI yet, so run the check before every hand-back.
- **Fix the format:** by hand `docker run --rm` with what `swift_in_container` in `scripts/check.sh` gives to `run_container`, without the two `:ro`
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
  `noise/cacophony-nnpsk0.json` and `noise/session.json`, the pictures `pictures.json`, `tiles.json` and `noise/mirroring.json`.
- **`Capabilities.takesTiles` is for an app that does all that `PictureEvent.tiles` says,** or the PC takes an old picture for the
  present one. The PC program sends tiles, a release too (ADR 0023). An app that lets packets wait asks
  `PictureReader.mayBeOnTheirWay`, with the sizes of those it holds itself and the new one.

## The pen, the fingers and the bar

- **The page has the same rules,** in `web/src/frame/frameBuilder.ts`, `web/src/input/taps.ts` and `pinch.ts`,
  `web/src/page/barRules.ts`, `viewMover.ts` and `viewPlace.ts`, and, for which press counts, `web/src/input/listen.ts` and
  `web/src/page/main.ts`. A change to any but the last two begins in `docs/protocol/vectors/input/`, which both run. The last
  two need the page's DOM, so `DrawingInputTests` and `DrawingViewTests` follow `web/tests/main.test.ts` by hand.
- **Different from the page on purpose:**
  - After 10 s without an event of the Pencil, on the surface or on the bar, fingers can press the bar again, because its lift may have
    got lost. **Taps and the view stay blocked:** it may also lie still, with a palm beside it (ADR 0013 and 0014). Its next
    event, an interruption or a new session ends that. On the page only its switches over a picture have the 10 s.
  - The app may draw an outline around a part that the PC hasn't confirmed (`isPartUnanswered`). The page draws none, and the
    outline in ADR 0014 is the PC's.
  - "Zoom in", "Zoom out" and "Move" are the app's alone (ADR 0014), so their cases are in `ZoomAndMoveTests` and not in the
    shared vectors. For them, a Pencil that lands on the bar takes back no wish that the PC hasn't answered.
  - The iPad's own switches for fingers (`DrawingInput.fingerSwitches`, ADR 0014) are the app's alone, so their cases are
    in `FingerSwitchesTests`. The core hears every touch also when they are off, because an app that held one back would
    hide a resting hand from it.
- **`DrawingInput` hears of the view through `ClientSession.inputHearsView`,** before the app's `onView`, and asks the session for
  the surface's size at every touch and tick. So the app can't forget to pass either on.
- **Subtract two times only with `microseconds(from:to:)`:** they are unsigned, and events come late and out of order.
- **The parts are structs that send nothing.** `DrawingInput` sends after their call is done, because a transport can close
  inside a send, and the status that follows comes back into `DrawingInput`.
- **`[NEEDS VERIFICATION: on an iPad, or in Apple's documentation]`,** because no saved source says it
  ([what is saved](../docs/raw-sources/apple-uikit-pencil-input.md)):
  - that a `UITouch` stays the same object from its beginning to its end, which the app's `id` rests on, and that its events all
    go to the view it began on;
  - whether `coalescedTouches(for:)` holds the main touch too. The app must pass each touch once;
  - the `phase` of each coalesced touch. Two that "began" in one batch would send down, cancel, down, so `pencil`
    makes a move of every later one. **The app therefore gives it all touches of one event in one call;**
  - whether a Pencil held still sends anything. The core repeats its last sample either way, for 10 s. If it sends
    nothing, one held still for longer ends its stroke, and fingers can press the bar beside it;
  - what `force` and `maximumPossibleForce` are for a Pencil, and the range of `azimuthAngle(in:)`;
  - whether a point on the iPad is as long as one of Safari's CSS px, in which the 24 of a tap were tried;
  - whether `UITouch.majorRadius` is half of how wide a touch is, and how wide a palm and a finger come out. A single
    touch from 130 pt on moves nothing;
  - how a hover ends when the Pencil touches. It has an `id` of its own, and is ignored while the tip is down.

## The session and mirroring

- **When the app leaves the front it calls `suspend()`, not `stop()`:** a `Bye` ends mirroring for good. Without a mirroring
  `suspend()` says `Bye` too. `connect()` brings both back.
- **An app that applies its own pen feel passes `Capabilities.ownPenFeel`** (ADR 0017). It then sends a pressure above 0 for
  every touch that draws, and 0 for one that is too light. `onCurve` tells it an older PC's curve, at most once in each
  session and right after `.connected`; a PC since 2026-12-28 sends none, and no PC puts a curve on top of this pressure
  unless it is too old to know the bit.
  The iPad app uses it.
- **`onMirroring` tells of offers and ends, `sendMirrorSignal` sends a touch or a stop.** `ClientSession` itself repeats a stop
  in each new session with that PC and takes no offer from it for 2 s after it, so the app can't forget it. It doesn't know
  when the user stops mirroring on the PC: that shows only on the picture connection.
- **`sendScreenFrames` tells when the display changes,** once a second at most and only while pictures come: the app counts that.
- **For a scanned code the app calls `scan()`, not `pair()`:** it keeps a stored pairing and takes only the address. At
  `asksToPairAgain` the yes is `pairWithScannedCode()` and the no is `connect()`. Its `needsUpdate` can be forged: it adds words
  to the question and decides nothing.
- **`search()` runs only after a tap,** and the app calls `stopSearch()` at every change of the network and when the scanner opens,
  and `suspend()` when it leaves the front.
- **Nothing of a pen session goes out before `PenSession.acknowledged` said yes** (the address rule,
  [`find-the-pc-again.md`](../docs/find-the-pc-again.md)). A new address goes through `AllowedAddresses`: `package`, so that no
  app can widen it.
- **`stop()`, `removePC()`, `scan()` and `pair()` while the mirroring PC can't hear a goodbye** owe it a stop, sent in the next session with the
  same key. After `removePC()`, or once a new pairing has replaced the old one, that key is gone and the stop is never sent; and
  one owed stop replaces another. The PC's minute is the limit then
  ([all cases](../docs/reference/connection-states.md)).
- **`MirrorStops` takes `SessionClock.continuous`,** in microseconds, and the reader's packets go in before its `tick`.
- **The walk (`Tests/UmbrapenTests/Walk`)** plays the app, two PCs and the network around the whole core, in random order and with
  a cut at every step. After every step the rules in `Walk+Rules.swift` must hold, and once all is well it must be
  connected. A failure prints its seed and the shortest sequence, which goes into `WalkFoundTests`. Its PC (`WalkPC`, `PCPen`)
  is written after the agent by hand: a change to the agent's sessions, mirroring or pen limits goes there too.
  `UMBRAPEN_WALKS=20000 bash scripts/check.sh swift` runs longer.
- **A new state or a new way between two** goes into [`connection-states.md`](../docs/reference/connection-states.md):
  `ConnectionStatesTests` compares its arrows with those that the walk took.
- **The app calls `PictureReader.tick` too, and asks `isCurrent` right before it draws.** Nothing else notices a picture
  connection that died without a word, or a decode that finished after its end.

## Cryptography

- **Only `Session/Noise/ProtectedKey.swift` imports the crypto library** (ADR 0007): CryptoKit on Apple systems, swift-crypto
  on Linux. `scripts/guards/check_crypto_import.py` lists the modules each file may import, and reads comments too: one
  that says "import" before another word fails.
- **A value that holds a secret is a `ProtectedKey` or takes `HiddenContent`,** so that no text form or dump shows it.
- **What the session holds in memory:** the code's secret until the pairing ends, for about 2 minutes plus the wait for the
  answer on the PC, and after a scan by a paired iPad until the address is confirmed, for 2 minutes at most; the device key, or both while two pairings are stored, from `connect()` or its arrival until `stop()`,
  `suspend()`, a removal or a new pairing. All are `ProtectedKey`s. A `MirrorOffer` only until the app was told of it. The text of a code and what `PairingStorage` hands over belong to the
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
  - an opened picture: its packet's bytes, the `Picture` in every copy, and what the app decodes from it. The page clears the
    opened bytes;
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
