- URL: https://noiseprotocol.org/noise.html (source `noiseprotocol/noise_spec`) ;
  https://learn.microsoft.com/en-us/dotnet/standard/security/cross-platform-cryptography ;
  https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.x25519diffiehellman ;
  https://www.nuget.org/packages/NSec.Cryptography ; https://www.nuget.org/packages/Noise.NET ;
  https://developer.apple.com/documentation/cryptokit ; https://github.com/swift-libp2p/swift-noise ;
  https://github.com/paulmillr/noble-curves ; https://github.com/paulmillr/noble-ciphers ;
  https://github.com/paulmillr/noble-hashes ;
  https://developer.mozilla.org/en-US/docs/Web/API/Crypto/getRandomValues
- Read: 2026-12-21 (through a research agent; short quotes, the rest summarised)
- Licence: quoted for review (each project's own licence is in the table)
- Commit: noise_spec ecdf084; NSec 02c51bb; Noise.NET ec4a88d; swift-noise 0adfd28; noble-curves e42fb67;
  noble-ciphers 0883e65; noble-hashes 65c54f2

**Noise specification**
- §9: "Noise provides a **pre-shared symmetric key** or **PSK** mode to support protocols where both parties have a
  32-byte shared secret key." §9.1: it mixes "the PSK into both the encryption keys and the `h` value."
- **It doesn't say a PSK protects recorded traffic if the key exchange is broken.** The whole file was searched for
  "compromise", "quantum" and "broken" with no such claim; the control terms "pre-shared" and "SetNonce" hit.
- §11.4, out-of-order messages: send `n` with each message and call `SetNonce()`. "Recipients doing this must track the
  received `n` values for which decryption was successful and reject any message which repeats such a value".

**Libraries**

| Library | Provides | Licence, latest | Independent audit found |
|---|---|---|---|
| .NET 10 built-in | HKDF, AES-GCM, ChaCha20-Poly1305 (Windows build 20142+). The X25519 page lists .NET 11, not 10 | — | — |
| NSec (on libsodium) | X25519, ChaCha20-Poly1305 | MIT, 26.4.0, 2026-04-30; needs libsodium below 1.0.23 | NSec: not established. libsodium 1.0.12/13: 2017 |
| Noise.NET | Noise | MIT, 1.0.0, 2018; last push 2020 | Not established |
| CryptoKit | X25519, ChaChaPoly, HKDF | Part of iPadOS | Not established |
| swift-noise | Noise, psk0 to psk3 | MIT, 0.1.1; 4 stars | Not established |
| noble-curves | X25519 | MIT, 2.5.1, 2026-12-18 | Trail of Bits, v2.3.0, 2026 |
| noble-ciphers | ChaCha20-Poly1305 | MIT, 2.5.0, 2026-12-08 | Cure53, v1.0.0, 2024 |
| noble-hashes | SHA-256, HKDF | MIT, 2.5.1, 2026-12-18 | Cure53, v1.0.0, 2022 |

The noble audits cover older versions than the latest ones.

**Randomness in an insecure context (MDN):** `getRandomValues()` "is the only member of the `Crypto` interface which can
be used from an insecure context." Not tested in Safari over a LAN address.
