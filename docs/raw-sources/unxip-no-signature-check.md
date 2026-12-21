- URL: https://github.com/saagarjha/unxip/blob/6c3990517fcc4c1db6952fccf4c562fb14097601/README.md
- Read: 2026-12-21
- Licence: LGPL-3.0 per repo LICENSE [NEEDS VERIFICATION]; quoted for review
- Commit: 6c3990517fcc4c1db6952fccf4c562fb14097601 (v3.3.0, the revision pinned in xtool's Package.resolved:410-416)

README.md lines 47-48:

> [!WARNING]
> For simplicity, unxip does not perform any signature verification, so if authentication is important you should use
> another mechanism (such as a checksum) for validation. Consider downloading XIPs only from sources you trust, such as
> directly from Apple.

unxip.swift lines 901-907 (XAR header parse; the checksum-algorithm field is read and discarded):

```swift
		let magic = "xar!".utf8
		try await UnxipError.throw(.invalid, if: await !file.read(magic.count).elementsEqual(magic))
		let headerSize = try await file.read(UInt16.self)
		try await UnxipError.throw(.invalid, if: await file.read(UInt16.self) != 1)  // version
		let tocCompressedSize = try await file.read(UInt64.self)
		let tocDecompressedSize = try await file.read(UInt64.self)
		_ = try await file.read(UInt32.self)  // checksum
```
