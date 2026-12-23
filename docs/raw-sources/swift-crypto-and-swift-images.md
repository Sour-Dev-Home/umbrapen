- URL: https://github.com/apple/swift-crypto/blob/main/README.md ; https://github.com/apple/swift-crypto/releases ;
  https://hub.docker.com/_/swift (tags read through Docker Hub's public API)
- Read: 2026-12-23
- Licence: swift-crypto is Apache-2.0
- Commit: swift-crypto tag 5.4.0 is df01f95c89b1e93435419ed15ffd51c9d98293db; the README was read on main, not pinned

## swift-crypto README (verbatim)

> Swift Crypto is an open-source implementation of a substantial portion of the API of Apple CryptoKit suitable for use on
> Linux and ARM64 Windows platforms.

> When building Swift Crypto for use on an Apple platform where CryptoKit is already available, Swift Crypto compiles its
> entire API surface down to nothing and simply re-exports the API of CryptoKit.

> The most recent versions of Swift Crypto support Swift 6.2 and newer.

It holds "A vendored copy of BoringSSL's libcrypto."

Releases: 5.4.0 (2026-12-17), 5.3.0 (2026-12-16), 5.2.0 (2026-11-24).

## Docker images

Tags of the `swift` image for Swift 6.3 exist, among them `6.3.3-bookworm` (2026-12-19). A pin needs the image's digest,
which wasn't noted.
