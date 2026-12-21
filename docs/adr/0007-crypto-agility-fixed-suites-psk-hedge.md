# 0007. Crypto agility: versioned fixed suites, one crypto module, a high-entropy PSK as a hedge

- Status: **Accepted** (2026-12-21, by the maintainer). Input to the security-model ADR, which picks the first suite.
- Deciders: the maintainer, with the `security-reviewer` agent

## Context

"What if RSA is cracked?" has two parts:
- **Our protocol uses no RSA.** The candidate is X25519 key exchange plus ChaCha20-Poly1305 or AES-GCM (ADR 0003, Q2).
- **The systems around us do:** the xtool development certificate's key is RSA-2048
  (xtool `Sources/XKit/Model/Keypair.swift:42` at `6aa880a5d767e75980f0cb7e12d02625f45809f5`), and Apple's, Microsoft's and GitHub's signing and TLS
  infrastructure. Those are theirs to migrate.

The realistic threat is a large quantum computer. It would break **both RSA and elliptic-curve key exchange (X25519)**
via Shor's algorithm. Symmetric ciphers with 256-bit keys and SHA-256-class hashes remain strong.
`[NEEDS VERIFICATION: cite NIST IR 8547 or the FIPS 203 overview before this ADR is accepted]`.

The specific risk is **"record now, decrypt later"**: someone records pen traffic today and decrypts it once a quantum
computer exists. For pen strokes on a LAN, the value of that is low, but not zero: signatures and handwriting.

## Decision

1. **One crypto module.** All key exchange, encryption and key derivation lives behind `ISessionCrypto` (agent) and
   `SessionCrypto` (iPad and web). No other file imports a crypto API; a check fails any import outside it.
2. **Fixed, versioned suites, not à-la-carte negotiation.** A suite is one named bundle (e.g. `suite 1 =
   Noise_NNpsk0_25519_ChaChaPoly_SHA256`). *Amended 2026-12-21 (ADR 0011):* the client offers **one** suite, its
   highest, in the first handshake message, because `Hello` is already encrypted. **The suite is bound into the
   handshake transcript** (the Noise prologue), and the client never retries with a lower one by itself, so a man in
   the middle can't force a downgrade.
3. **A floor and a kill path.** The agent has an allowlist with a minimum suite. Retiring an algorithm is an update
   that raises the floor. Old clients get "update required" instead of a weaker session. Pairing records store their
   suite, so a suite upgrade forces re-pairing.
4. **The PSK is the quantum hedge.** The QR pairing secret is **256 random bits**, mixed into the handshake as a
   pre-shared key. A recorded session can only be decrypted by someone who breaks the key exchange **and** has the
   PSK, and the QR secret never crosses the network. This holds only while the PSK stays secret, and gives no forward
   secrecy against a later PSK leak.
   **This is our reasoning, not a cited claim:** the Noise specification (§9.1) says the PSK is mixed into the
   encryption keys, but makes no statement about a broken key exchange (`raw-sources/noise-and-crypto-libraries.md`,
   read 2026-12-21). Since ADR 0011, the QR secret protects only pairing and a device key replaces it. That key is sent
   inside the pairing session, so it inherits that session's protection.
5. **A post-quantum suite when the libraries are there:** a hybrid of X25519 + ML-KEM (e.g. X-Wing). swift-crypto
   already ships X-Wing HPKE (it appears in its advisory
   [GHSA-9m44-rr2w-ppp7](https://github.com/advisories/GHSA-9m44-rr2w-ppp7), read 2026-12-21: "Swift Crypto: X-Wing HPKE Decapsulation
   Accepts Malformed Ciphertext Length"). Availability in
   CryptoKit, .NET and audited JS: `[NEEDS VERIFICATION]`. It becomes suite 2 without changing the message layer.
6. **Use primitives, don't invent them.** Prefer OS libraries (CryptoKit, Windows CNG). This also eases export
   compliance (ADR 0004). Use a reviewed library where the OS lacks a primitive. Every suite has test vectors.
7. **A crypto inventory** in `docs/threat-model.md`: every place an algorithm is used (pairing, channel, the
   pairing store, code signing, release attestation, TLS to the stores), who owns it, and how it is replaced.

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Agility style | Fixed suites, transcript-bound | Negotiating each algorithm separately (the TLS ≤1.2 lesson: downgrades and odd combinations) | Adding one algorithm means defining a new suite | — |
| Quantum hedge now | 256-bit PSK in the handshake | Post-quantum hybrid from day one | No forward secrecy against PSK compromise if DH falls | Hybrid suites available in all three runtimes |
| Code signing (RSA in vendors' PKI) | Vendors' responsibility; tracked in the inventory | Our own signing PKI | — | A vendor announces a migration |

## If a primitive is broken tomorrow

1. Raise the agent's suite floor in a fix release.
2. Force re-pairing.
3. Publish an advisory (incident runbook).
4. For vendor PKI breaks (Apple, Microsoft, GitHub): follow their revocation guidance and re-sign through CI.

Because of points 1–3 above, none of this touches the protocol messages or the input pipeline.
