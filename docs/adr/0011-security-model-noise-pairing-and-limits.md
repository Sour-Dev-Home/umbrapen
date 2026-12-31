# 0011. Security model: Noise with a QR secret, a key per device, and pen input only

- Status: **Accepted** (2026-12-21, by the maintainer, grilling rounds 2 and 3)
- Deciders: the maintainer
- Settles: [0003](0003-contracts-first.md) Q1 and Q2. Builds on [0007](0007-crypto-agility-fixed-suites-psk-hedge.md)
- Threats and controls: [`docs/threat-model.md`](../threat-model.md)

## Context

The agent turns network packets into pen input, which is remote control of the PC. Nothing listens on the network until
this model is built. Library facts are in `docs/raw-sources/noise-and-crypto-libraries.md`.

## Decision

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Suite 1 | **`Noise_NNpsk0_25519_ChaChaPoly_SHA256`** | TLS or DTLS with certificates: certificates to manage, and no built-in DTLS API found in .NET `[NEEDS VERIFICATION]` | — | A post-quantum suite is available in all runtimes (ADR 0007) |
| Primitives | **NSec** (Windows), **CryptoKit** (iPad), **noble** (Safari page) | .NET's own: no X25519 in .NET 10 | A native DLL (libsodium) in the agent | .NET 12 LTS, if it has X25519 |
| Handshake layer | **Our own, small, one per language**, tested against published Noise vectors and each other | Existing Noise libraries: the .NET one is from 2018, the Swift one little used | Mistakes here are easy to miss, so the review below is required | A maintained, audited library appears |
| Pairing | **A QR code on the PC** with 256 random bits; **works once, expires after 2 minutes**. Then the PC asks the user to **allow the device** (wording in `spec-v0.md` §5) | A typed code: too short to be a key without a PAKE | Needs a camera, and one click | — |
| Someone who sees the code while it's valid | **Accepted risk,** stated below | A comparison code on both screens: a short one can be brute-forced without an extra commitment step in the handshake | Protection from an attacker who is both watching the screen and altering the network | Before a paid release, with the outside review |
| After pairing | **A new random 256-bit key per device**, sent inside the first encrypted session. The QR secret is then deleted | Keeping the QR secret as the key: a photo of it would work forever | One more message exchange | — |
| Key storage | Agent: per-user protected storage. iPad: Keychain, on this device only (the class is in [0019](0019-native-app-through-testflight.md), Proposed). **Safari page: memory only**, so it pairs again on each load (how long it stays there after Umbrapen quits: up to 10 minutes, [0018](0018-waiting-for-a-paired-ipad.md)) | Browser storage: readable by an altered page | Convenience in a development tool | — |
| Devices | Several may be paired; **one session controls the pen at a time** | Concurrent pens | — | A real need |
| Where it listens | **Only networks Windows marks private, only while switched on, and only packets from the local subnet** (a private network can still have a public IPv6 address). The firewall rule has the same limits (**but not in a Store install: since 2026-12-30 a rule without the subnet limit is accepted there, and only the program itself turns senders from outside away:** [0012](0012-when-and-where-the-agent-listens.md#the-firewall-rule-of-a-store-install)) and goes away on uninstall `[NEEDS VERIFICATION: the network-category API, and firewall rules from an MSIX package]` | All interfaces | It won't work on a network marked public until the user changes that | — |
| What it can do | **Pen input only.** The agent sends no keys (the pen itself can press Windows' touch keyboard, see "Consequences"; changed by [0013](0013-undo-and-redo-by-finger-taps.md): undo and redo, nothing else; and by [0015](0015-remote-control.md) for a period agreed to on the PC), never elevated. [0016](0016-live-mirroring.md) also sends the picture of one monitor, for a period agreed to on the PC. A tray icon shows a connection; a global hotkey pauses it | Shortcuts sent from the iPad | No express keys | Users ask: a new ADR |
| Platform | **Windows 11 only** in v1 | Windows 10 | People still on it | Demand after release |

**Tray and settings window: WPF**, with the Windows Forms `NotifyIcon` (`docs/raw-sources/ms-wpf-winui-tray.md`).
Rejected: WinUI 3, which Microsoft recommends for new apps, because it still has open requests for a tray icon and adds
a runtime. Revisit when it has one.

**No kernel drivers, ever.** The dongle is the path to real hardware.

## Accepted risk: a QR code seen while it is still valid

The handshake proves only that both sides know the QR secret. Someone on the network who sees the code during its
2 minutes, on a shared screen for example, has two ways in:
- **Scan it first,** calling their device "iPad", and hope the user clicks Allow. The user's own iPad then says the
  code was already used, and the prompt says to allow only an iPad that says it is waiting. That relies on the user
  checking.
- **Relay the pairing,** if they can also alter traffic. Everything looks normal, and they hold a device key: they can
  read strokes and draw without the iPad, until that pairing is removed.

The pairing window says to keep the code out of screen shares. Since 2026-12-23 (the maintainer's decision) every build
also asks Windows to leave the window out of screenshots, recordings and screen shares while a code or the "Allow"
question shows. That doesn't stop a camera, or a program that gets around it, and Windows gives "no guarantee"
([saved page](../raw-sources/ms-window-visibility.md)). If Windows refuses, pairing works as before and the window says
that others may see the code.

## The Safari page is a development tool

It is served over plain http. **Someone actively tampering with the network could change the page before it loads and
take its key**, and no encryption inside the page prevents that. So the page is never released, is off unless a
developer switches it on, and is removed when the native app replaces it. The native app is signed and doesn't have
this weakness.

## Required before the first network listener merges

1. The threat model is current, and each threat names its control and its test.
2. The handshake passes published Noise vectors, and all runtimes pass the shared ones.
3. A fuzz test covers the envelope and the handshake parser. On 2026-12-22 the maintainer accepted seeded random tests
   for this during development (`SecureChannelTests`, `NoiseHandshakeTests`). A coverage-guided fuzzer is still needed
   before any public release. Built on 2026-12-24 with SharpFuzz, which the maintainer approved for testing only:
   [`agent/tests/Fuzz`](../../agent/tests/Fuzz/README.md), run by hand. Its long run for the first release found nothing (2026-12-31).
4. The `security-reviewer` agent finds nothing critical or important.

**Before any paid release:** an outside expert reviews the handshake, pairing and envelope.

## Consequences

- A stolen, unlocked iPad can draw on the PC until its key is removed there. **It can also type,** without seeing the
  screen, because the pen can press Windows' touch keyboard (tried by hand, 2026-12-22, ADR 0016). Its pen can't press "Allow" directly: the
  pen is away from that question until the pairing is over, and the buttons that add, allow or remove a device ignore
  clicks within 2 s of pen input (added 2026-12-22). The pen can use every other program on the PC, though, so a
  program started with it could still allow a device later. After a theft, remove the iPad, look for iPads in the list
  that you don't know, and treat the PC as if a stranger had used it.
- Losing the agent's protected storage means pairing every device again.
