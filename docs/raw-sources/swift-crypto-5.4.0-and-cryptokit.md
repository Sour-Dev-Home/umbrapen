- URL: https://github.com/apple/swift-crypto/tree/5.4.0 ; https://github.com/apple/swift-crypto/releases ;
  https://github.com/apple/swift-crypto/security/advisories ; https://github.com/apple/swift-asn1/releases ;
  https://developer.apple.com/documentation/cryptokit
- Read: 2026-12-23
- Licence: swift-crypto and swift-asn1 are Apache-2.0; Apple's documentation is quoted for review
- Commit: swift-crypto 5.4.0 is df01f95c89b1e93435419ed15ffd51c9d98293db; swift-asn1 1.8.1 is
  298eca20ac3bff311aea140d21ee221f1cc04460

## Versions

swift-crypto 5.4.0 (2026-12-17) is the newest release. 5.3.0 (2026-12-16) updated its copy of BoringSSL. Its `Package.swift`
needs Swift 6.2 and names one other package, swift-asn1 from 1.2.0, for the product `CryptoExtras` only. swift-asn1 1.8.1
(2026-12-16) is its newest.

## Advisories of swift-crypto (all that its page lists)

| Advisory | Severity | About | Fixed in |
|---|---|---|---|
| GHSA-rch3-xxjq-365j | critical | "X25519 key agreement accepts low-order public keys and returns an all-zero shared secret" | 5.1.2 |
| GHSA-c24m-vphm-p22w | medium | `KDF.Scrypt.deriveKey` and its memory limit | 5.1.2 |
| GHSA-jwv7-rv4f-rff2 | high | VOPRF input length | 5.0.3 |
| GHSA-8q93-f6xh-4f6f | critical | Double free when an RSA public key can't be read | 4.5.1 |
| GHSA-9m44-rr2w-ppp7 | medium | X-Wing HPKE ciphertext length | 4.3.1 |

From the first one (verbatim):

> Apple platforms use the CryptoKit backend, which rejects these key agreements.

> 2. Reject an all-zero shared secret in your own code before deriving anything from it.

## Clearing memory

Apple's CryptoKit page (verbatim): CryptoKit frees an app from

> managing raw pointers, and automatically handles tasks that make your app more secure, like overwriting sensitive data
> during memory deallocation.

swift-crypto 5.4.0, `Sources/Crypto/Util/SecureBytes.swift:358-363`, the storage of a `SymmetricKey`: its `deinit` holds

> // We always clear the whole capacity, even if we don't think we used it all.

and calls `memset_s`, which on Linux is `OPENSSL_cleanse` (`Sources/Crypto/Util/BoringSSL/Zeroization_boring.swift`).
