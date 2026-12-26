# 0019. The native app reaches the iPad through TestFlight

- Status: **Proposed** (2026-12-23). What is marked **M** was decided by the maintainer that day. The rest are
  recommendations. The maintainer accepted part 1 of the security summary the same day
- Deciders: the maintainer
- Amends: [0001](0001-csharp-agent-swift-app-typescript-page.md), [0005](0005-public-repo-and-private-app-repo.md),
  [0006](0006-one-folder-per-runtime-root-swift-manifest.md), [0010](0010-transport-websocket-then-udp-then-usb.md) and
  [0011](0011-security-model-noise-pairing-and-limits.md). Each says where
- Steps: [`native-app-plan.md`](../native-app-plan.md). Conditions for keys and accounts:
  [`security-summary.md`](../security-summary.md)

## Context

The Safari page forgets its key at every reload, gets no points between frames over plain http, and can be altered on the
network (ADR 0009, 0011). The native app removes all three. The first plan was to install it with xtool and a free Apple
account: a login that Apple refuses at times by other users' reports `[NEEDS VERIFICATION: never tried here]`, a cable, and a new signature every 7 days. The maintainer has now chosen the paid
program instead.

## The way to the iPad

| Decision | By | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|---|
| Program | **M** | **The Apple Developer Program as an individual,** bought by the maintainer: 99 USD a year ([source](../raw-sources/apple-enroll-as-an-individual.md)) | A free account with xtool: see "Rejected". An organisation now: only needed before a paid release (ADR 0004) | The fee. Apple shows an individual's legal name as the seller in the App Store | Before a paid release |
| Account | **M** | **The maintainer's normal Apple account.** The audit's condition of a separate one was made for xtool, which signs in to Apple in an unofficial way. The official program has no such login | A separate account | This account now controls the app too: whoever takes it can ship a changed one. So it needs two-factor authentication and a strong password used nowhere else | Before a paid release |
| Build and signing | **M** | **GitHub's macOS runner, started from a third private repository.** See "Who signs" | Xcode Cloud; xtool in WSL; a Mac of our own or a rented one for every build | Paid minutes: 0.062 USD each, with 12 USD a month included on the free plan, so about 190 minutes ([source](../raw-sources/github-environments-secrets-and-prices.md)). The signing key is ours to protect | The maintainer can use a trusted Mac |
| Delivery | **M** | **TestFlight** | A cable; ad hoc files, which need registered devices | A build lasts 90 days ([source](../raw-sources/apple-testflight.md)) | The App Store release |
| First upload | **M** | **An empty app goes to TestFlight first** | The whole app first | One more step before the app is on the iPad | — |
| Who touches the account | Rule 3 in `AGENTS.md` | **Only the maintainer** signs in, pays and enters secrets. Agents never do | — | Some steps wait for the maintainer | — |
| Agents on GitHub | **M** | **No second account: the maintainer's own is used.** What limits agents instead: a fine-grained token on the PC that doesn't reach the signing repository (`security-summary.md`, condition 2). Since 2026-12-24 it may also change and start workflows, and an SSH key that opens the maintainer's account may be on the PC | A machine account for agents. Uploading every build file from another device: too much of a restriction | GitHub can't tell an agent's actions from the maintainer's. The limit is in the token, not in the account. An agent that goes wrong can change and start the workflows of the listed repositories, use the secrets stored there and use up the free Mac minutes. Whoever controls such an SSH key can write to the signing repository too, and so use its secrets | One of the tries of condition 2 succeeds |
| Where the secrets are | **M** | **In a third private repository for signing alone,** which agents must not reach (`security-summary.md`, part 1). In the same organisation as the others (2026-12-24) | `umbrapen-app`: whoever can write there can read its secrets ([source](../raw-sources/github-environments-secrets-and-prices.md)). This repository; the PC | One more repository | — |
| Testers | | **Internal only:** the maintainer. Apple's page speaks of a review for external testers; that internal ones need none is `[NEEDS VERIFICATION: the first build]` | External testers | Nobody else can try it | The first version works |
| Xcode | | **26.6, named by its path** in the workflow. It is the default of the `macos-26` runner, and Apple takes uploads from Xcode 26 on ([source](../raw-sources/xcode-on-the-macos-26-runner.md)) | "The default", which changes with the image | An update by hand | Apple asks for a newer SDK, or the image drops it |
| Signing on GitHub | | **A distribution certificate and an App Store profile, by hand.** The profile's steps ask for no device ([source](../raw-sources/apple-signing-certificates-and-profiles.md)) | Cloud signing by Xcode: which role its key needs wasn't found, and Admin would be far too much | A renewal by hand when either expires | Apple documents a lesser role for it |
| Upload from GitHub | | **An App Store Connect API key with the role Developer,** the least that may upload ([source](../raw-sources/apple-testflight.md)) | App Manager or Admin; the Apple password | — | — |
| Approval | | **Only the maintainer can start a signed build,** from another device than the PC, proven by tries from an agent's shell that must fail, on every path except SSH (the exception above). GitHub's "required reviewers" don't exist for a private repository below the Enterprise plan. What replaces them is in the security summary | Relying on a protected environment, as ADR 0005 says | The second look that GitHub would enforce | The plan changes |

## Who signs

**M: GitHub signs, with a third private repository** (2026-12-23). How it signs is in part 1 of the
[security summary](../security-summary.md):

| | GitHub with a third private repository |
|---|---|
| Keys | A signing key and an API key in GitHub's secrets, with a copy of each in the password manager |
| Who starts a build | Whoever can write to the signing repository. So the PC's token must not reach it (condition 2). An SSH key that opens the account does; that is accepted |
| Which commit | The full SHA the maintainer types; any other is refused |
| What the build runs | The signing job runs no project code |
| Bundle ID and entitlements | From the fixed list; a build that differs is refused |
| Access to the code | A read-only key for `umbrapen-app`. Each private package would need its own |
| To the testers | By hand, if the group is set up so |
| Logs | On GitHub, with names masked |
| Included | About 190 minutes a month |

**Rejected: Xcode Cloud,** Apple's own build service, because its first workflow can only be made in Xcode on a Mac
([source](../raw-sources/apple-xcode-cloud.md)) and the maintainer has no access to a trusted one. A rented Mac is no way out:
the logins to Apple and GitHub would be typed into a stranger's machine. What we gave up: Apple would hold the signing key, so
there would be no keys of ours to steal.

## What each repository holds

| Public: `umbrapen` | Private: `umbrapen-app` |
|---|---|
| The Swift core: messages, handshake, session, pairing, strokes to frames. No UIKit, no Keychain, no socket | The Xcode project and the app: drawing view, camera, Keychain, WebSocket, screens, texts |
| Its tests on Linux, which cost nothing | A build with simulator tests, without secrets |
| The vectors and the protocol | The bundle ID and everything else that names the app at Apple |

A third repository, also private, holds the signing workflow, the secrets and the fixed list of what may be signed, and nothing
else.

The app uses the core by version tag, as ADR 0005 says. Since xtool is gone, the app is an **ordinary Xcode project**,
not a Swift package.

## The app

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Minimum iPadOS | **26** (decided in ADR 0009) | — | — | — |
| The device key | **In the Keychain, as `kSecAttrAccessibleWhenUnlockedThisDeviceOnly`:** readable only while the iPad is unlocked, and never moved to another device ([source](../raw-sources/apple-keychain-accessibility.md)). `kSecAttrSynchronizable` is set to false, so iCloud never gets it, and a test checks both. The app stores it before it sends `PairingKeyAck`. **The app recommends a passcode:** without one the iPad is always unlocked | `WhenPasscodeSet`: an iPad without a passcode couldn't be used. A file | Nothing works while locked, which is right for a pen. A backup can bring the key back to the same iPad | — |
| When the key goes | **When the PC says "device removed", or the user removes the PC in the app.** After every other `Bye` it stays, unlike in the page. Whether deleting the app deletes it is unknown, so **the first launch after an installation wipes what an older one left** | The page's rule: forget it after "finished" | An iPad that was removed while it was away keeps a key that opens nothing | — |
| Transport of the first version | **M:** **The PC's existing `/pen` WebSocket.** This changes the order in ADR 0010: UDP comes later, if the measurements ask for it | UDP first: a new listener open to the network, with its own limits, firewall rule and review, before the app has drawn a line | A lost packet holds up the ones behind it | The delay table on Wi-Fi shows stalls that the user can feel |
| WebSocket library | **Apple's Network framework,** which Apple recommends for new code. It can add the `Origin` that the PC checks ([source](../raw-sources/apple-local-network-and-websocket.md)) | URLSession, whose rules against plain http would need an exception | — | — |
| Another address of the PC | **M:** **The app says that it can't find the PC, and the user pairs again** | Bonjour now: it announces the PC to the network (open in ADR 0010) | One more code after a change of address | It happens in use |

### Added on 2026-12-23, while the session was built

**Decided by the maintainer that day:**

- **The app keeps trying to reconnect for as long as it is open,** about every 30 s at most. Known cost: someone who watches
  another network can recognise the iPad by its constant `key_id`.
- **It remembers one PC,** and asks before a new code replaces it.
- **When the PC turns down a pairing** (`Bye` 2 to 5 after the key arrived), the app deletes the new key and goes back to the
  earlier one. This is an exception to "After every other `Bye` it stays" above.
- **The release's code is plain text that only our app understands,** not a web address. The Camera app is tried before a
  release shows it. The text stays whatever that try shows, a web search included (decided by the maintainer on 2026-12-25; the accepted risk
  is in [0020](0020-what-a-release-listens-for.md)).

**Proposed additions to "When the key goes":** a key also goes when a new pairing has replaced it, and "device removed"
deletes only the key of its session, because the PC sends it for one key. The exact rule while two pairings are stored is in
[`spec-v0.md`](../protocol/spec-v0.md) §5, "Two stored pairings".

### In the first version

- Pair once by scanning the PC's code, then come back without a code whenever the PC's port is open
  ([ADR 0018](0018-waiting-for-a-paired-ipad.md)) and the app is in front.
- Pressure, tilt and all points between frames.
- Eraser, undo and redo, by buttons and by finger taps. The bar goes to the left or the right edge.
- The screen stays awake, but only while connected.
- Clear messages: no local network access, PC not found, code used, removed, busy, paused, update needed.
- VoiceOver labels, and texts ready for translation.

### Not in the first version

UDP and USB, mirroring, remote control, setups, finding the PC by itself, predicted points, and late corrections of
pressure: the PC injects each sample at once, so a correction has nothing left to change
(`agent/src/Session/Sessions/PenInput.cs:90`).

**Mirroring comes next, before the others** (decided by the maintainer on 2026-12-24): right after the first drawing, because
the picture's way back is what they want faster. Then instant ink and a sharp picture when the screen rests, both
in the app only (ADR 0016).

## What a release of the PC program must gain

Today only development builds listen (`agent/src/App/ConnectionParts.cs:54`), because the listener serves the Safari page.
The maintainer's own tests can use a development build. Before anyone else can use the app, a release needs:

1. **A listener with `/pen` alone:** no page, no file of any kind, no `/mirror`. The checks and limits stay as they are.
   **Changed on 2026-12-25 by the maintainer:** the first release also shows the PC's screen, so `/mirror` joins after the pen's part, with a security
   review of its own ([0020](0020-what-a-release-listens-for.md)).
2. **A guard in CI** that searches the release for the page's paths, with the development build as the control.
3. **A pairing code that isn't a web address.** Scanned with the iPad's Camera app, a web address opens in Safari over plain
   http, and whoever answers there can send a page that takes the secret (threat 14). So a release shows a code that only the
   Umbrapen app can read, and no link of any kind, since another app could claim a link. The window says to scan it in the
   app. Development builds keep the address, because the Safari page needs it; the app reads both.
4. **The conditions of ADR 0011:** a coverage-guided fuzzer before any public release, an outside review before a paid one.
5. **The firewall rule from an installer** instead of a script (ADR 0012).

## Rejected, in short

| Way | Why not |
|---|---|
| xtool with a free account | The login above, a signature that ends after 7 days ([source](../raw-sources/apple-developer-account-overview.md)), a cable, and USB software with an open port (`security-summary.md`, part 2) |
| A Windows program that installs apps | The Apple password goes into a program nobody here has audited |
| A Mac for every build, bought or rented | More cost and another machine to protect. A build service does the same work |
| Keeping the Safari page, with its key stored | Over plain http an altered page could read the key (ADR 0011) |

## Not verified

- That Apple takes a certificate request made with OpenSSL on Windows. Apple describes only a Mac's Keychain Access for this
  type `[NEEDS VERIFICATION: when the certificate is made]`.
- That an app can be built without signing in one job and signed in another
  `[NEEDS VERIFICATION: the signing workflow]`. If not, the work stops and the maintainer is asked. One job for both is not a
  way out: the project's code would run beside the keys.
- What an installed build does after its 90 days `[NEEDS VERIFICATION]`. So a new build is due before then.
- That the Keychain item survives an update through TestFlight `[NEEDS VERIFICATION: the second build]`. No Apple text
  found says so.
- **Encryption:** Apple asks about it at every upload, also for TestFlight. For the empty app the maintainer answered "no"
  (2026-12-24): it has no encryption and opens no connection, and its build settings say so. The app that connects will use
  published algorithms from Apple's library in the published Noise protocol. Which answer is right then is the maintainer's to
  give, perhaps with a lawyer (ADR 0004), before that app is uploaded. The setting must not stay "no" by itself.

## Consequences

- The iPad needs neither a cable nor Developer Mode `[NEEDS VERIFICATION: the first TestFlight build]`.
- Installing depends on Apple and GitHub: when either is down or refuses, there is no new build. The installed one goes on
  until its 90 days are over.
- A yearly fee keeps the app alive. If it isn't paid, the app must be thought of as gone within 90 days.
- The Safari page stays the tool for development until the app can do what it does, mirroring included.
