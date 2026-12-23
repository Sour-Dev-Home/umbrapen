- URL: https://github.com/actions/runner-images/blob/main/images/macos/macos-26-arm64-Readme.md ;
  https://developer.apple.com/xcode/system-requirements ; https://developer.apple.com/support/upcoming-requirements/
- Read: 2026-12-23
- Licence: runner-images is MIT (GitHub); Apple's pages quoted for review
- Commit: runner-images 80e71e2e3e46238616d32025e8d777fdfde9def3 (main on the date read)

## The `macos-26` arm64 image

OS 26.7.3 (25G342), image version 20261215.0569.1. Installed Xcodes: **26.6 (default, 17F113,
`/Applications/Xcode_26.6.app`)**, 26.5, 26.4.1, 26.3, 26.2, 26.1.1 and 26.0.1. The page links an announcement that
Xcode 27 is generally available for another image; it isn't in this list. The image changes over time.

## Apple's system requirements

| Xcode | SDK | Deployment targets | Swift |
|---|---|---|---|
| 26.6 | iOS 26.5 (which covers iPadOS) | iPadOS 15 to 26.5 | Compiler 6.3, language mode 6 |

## Apple's upcoming requirements (verbatim), "Since April 28, 2026"

> Apps uploaded to App Store Connect must be built with Xcode 26 or later using an SDK for iOS 26, iPadOS 26, tvOS 26,
> visionOS 26, or watchOS 26.
